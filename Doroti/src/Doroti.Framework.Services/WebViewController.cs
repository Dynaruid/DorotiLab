using Doroti.Ui;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Channels;

namespace Doroti.Framework.Services;

/// <summary>Owns one native PlatformView across widget detach/rebuild. Dispose explicitly after use.</summary>
public sealed class WebViewController : IAsyncDisposable
{
    private readonly PlatformViewClient _client;
    private readonly IWebViewHostCapability _web;
    private readonly IReadOnlyDictionary<string, WebViewResource> _resources;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _eventGate = new();
    private readonly HashSet<Action<WebViewEvent>> _observers = [];
    private long _navigationRequest;
    private int _closed;
    private int _attached;
    public DorotiView Owner { get; }
    public Task<PlatformViewHandle> Ready => _client.Ready;
    public event Action<WebViewEvent>? Changed;
    public event Action? Focused;

    public WebViewController(DorotiView owner, WebViewOptions? options = null)
    {
        Owner = owner;
        options ??= new();
        options.Validate();
        _resources = options.Resources is { } resources
            ? new Dictionary<string, WebViewResource>(resources, StringComparer.Ordinal)
            : new Dictionary<string, WebViewResource>();
        var host = owner.RequireCapability<IPlatformViewHostCapability>(
            DorotiCapabilityIds.PlatformViews,
            DorotiUiInvocation.Managed("WebViewController.create")
        );
        var support = host.QuerySupport(
            new PlatformViewRequest(
                0,
                "doroti/webview",
                PlatformViewComposition.InterleavedComposition
            )
        );
        if (!support.Supported)
            support = host.QuerySupport(new PlatformViewRequest(0, "doroti/webview", PlatformViewComposition.NativeOverlay));
        if (!support.Supported || !support.WebViewCommands)
        {
            throw new WebViewException(
                WebViewError.Unsupported,
                support.Reason ?? "This backend has no WebView controller adapter."
            );
        }

        _web =
            host as IWebViewHostCapability
            ?? throw new WebViewException(
                WebViewError.Unsupported,
                "Host has no WebView command adapter."
            );
        _client = new PlatformViewClient(
            host,
            new PlatformViewDescriptor(
                "doroti/webview",
                options.Encode(),
                PlatformViewStrategyPolicy.RequireRequested,
                support.Composition
            )
        );
        _web.WebViewChanged += OnChanged;
        _client.Focused += OnFocused;
    }

    private void OnFocused() => Focused?.Invoke();

    private void OnChanged(WebViewEvent value)
    {
        if (_closed != 0 || !Ready.IsCompletedSuccessfully || value.Handle != Ready.Result)
        {
            return;
        }

        lock (_eventGate)
        {
            foreach (var observer in _observers)
            {
                observer(value);
            }
        }
        Owner.DispatchPlatformEvent(() =>
        {
            if (_closed == 0)
            {
                Changed?.Invoke(value);
            }
        });
    }

    public Task<WebViewResult> ExecuteAsync(
        WebViewCommand command,
        CancellationToken cancellationToken = default
    )
    {
        if (_closed != 0)
        {
            throw new WebViewException(WebViewError.Closed, "WebView is closed.");
        }

        if (!Ready.IsCompletedSuccessfully)
        {
            throw new WebViewException(
                WebViewError.NotReady,
                "Await Ready before issuing commands."
            );
        }

        return _web.ExecuteWebViewAsync(Ready.Result, command, cancellationToken);
    }

    public ValueTask SetFocusAsync(bool focused) => _client.SetFocusAsync(focused);

    /// <summary>Wait for the document produced by this specific navigation request.</summary>
    public Task<WebViewDocument> NavigateAndWaitAsync(
        string url, TimeSpan? timeout = null, CancellationToken cancellationToken = default
    ) => NavigateAndWaitAsync(new WebViewCommand(WebViewOperation.Navigate, url), timeout, cancellationToken);

    /// <summary>Wait for a navigation command, including history, reload or supplied HTML.</summary>
    public Task<WebViewDocument> NavigateAndWaitAsync(
        WebViewCommand command, TimeSpan? timeout = null, CancellationToken cancellationToken = default
    )
    {
        if (command.Operation is not (WebViewOperation.Navigate or WebViewOperation.LoadHtml or
            WebViewOperation.Reload or WebViewOperation.Back or WebViewOperation.Forward))
        {
            throw new WebViewException(WebViewError.InvalidRequest, "Choose a document navigation command.");
        }
        return WaitAsync(async token =>
        {
            var handle = await Ready.WaitAsync(token).ConfigureAwait(false);
            var request = Interlocked.Increment(ref _navigationRequest);
            var ended = new TaskCompletionSource<WebViewEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Observe(WebViewEvent value)
            {
                if (value.NavigationRequestId == request && IsTerminal(value.Kind))
                {
                    ended.TrySetResult(value);
                }
            }
            AddObserver(Observe);
            try
            {
                await ExecuteAsync(command with { NavigationRequestId = request }, token)
                    .WaitAsync(token).ConfigureAwait(false);
                return ReadDocument(handle, await ended.Task.WaitAsync(token).ConfigureAwait(false));
            }
            finally
            {
                RemoveObserver(Observe);
            }
        }, timeout, cancellationToken);
    }

    /// <summary>Wait for the current document. An opaque browser frame has an unverified outcome.</summary>
    public Task<WebViewDocument> WaitForDocumentAsync(
        TimeSpan? timeout = null, CancellationToken cancellationToken = default
    ) => WaitAsync(async token =>
    {
        var handle = await Ready.WaitAsync(token).ConfigureAwait(false);
        var events = Channel.CreateUnbounded<WebViewEvent>();
        void Observe(WebViewEvent value)
        {
            if (IsTerminal(value.Kind) || value.Kind is WebViewEventKind.Started or WebViewEventKind.ProcessFailed)
            {
                events.Writer.TryWrite(value);
            }
        }
        AddObserver(Observe);
        try
        {
            var state = await ExecuteAsync(new(WebViewOperation.State), token).WaitAsync(token).ConfigureAwait(false);
            var target = state.NavigationId;
            if (!state.IsLoading)
            {
                if (state.Recovery is WebViewRecovery.Reload or WebViewRecovery.Recreate)
                {
                    throw new WebViewException(WebViewError.ProcessFailed, "Recover the WebView before waiting for a document.");
                }
                if (state.DocumentReady ?? state.DocumentGeneration > 0)
                {
                    return new(handle, target, state.DocumentGeneration, state.Url, state.NavigationStateKnown);
                }
                if (!state.NavigationStateKnown && state.DocumentGeneration > 0)
                {
                    return new(handle, target, state.DocumentGeneration, null, false);
                }
            }

            while (true)
            {
                var value = await events.Reader.ReadAsync(token).ConfigureAwait(false);
                if (value.NavigationId < target) continue;
                if (target == 0 || (!state.IsLoading && value.NavigationId > target && value.Kind == WebViewEventKind.Started))
                {
                    target = value.NavigationId;
                }
                if (value.Kind == WebViewEventKind.ProcessFailed)
                {
                    throw new WebViewException(WebViewError.ProcessFailed, value.Error ?? "WebView process failed.");
                }
                if (value.NavigationId > target)
                {
                    throw new WebViewException(WebViewError.NavigationChanged, "The awaited navigation was replaced.");
                }
                if (IsTerminal(value.Kind))
                {
                    return ReadDocument(handle, value);
                }
            }
        }
        finally
        {
            RemoveObserver(Observe);
        }
    }, timeout, cancellationToken);

    /// <summary>Wait for the document's main frame to acknowledge its page bridge.</summary>
    public async Task WaitForBridgeAsync(
        WebViewDocument document, TimeSpan? timeout = null, CancellationToken cancellationToken = default
    )
    {
        VerifyDocument(document);
        await WaitAsync(async token =>
        {
            var ended = new TaskCompletionSource<WebViewEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Observe(WebViewEvent value)
            {
                if (value.DocumentGeneration > document.DocumentGeneration ||
                    value.DocumentGeneration == document.DocumentGeneration && value.Kind == WebViewEventKind.BridgeReady)
                {
                    ended.TrySetResult(value);
                }
            }
            AddObserver(Observe);
            try
            {
                var state = await ExecuteAsync(new(WebViewOperation.State), token).WaitAsync(token).ConfigureAwait(false);
                if (state.DocumentGeneration != document.DocumentGeneration)
                {
                    throw new WebViewException(WebViewError.NavigationChanged, "The target document was retired.");
                }
                if (!state.BridgeReady)
                {
                    var value = await ended.Task.WaitAsync(token).ConfigureAwait(false);
                    if (value.DocumentGeneration != document.DocumentGeneration)
                    {
                        throw new WebViewException(value.FailureCode ?? WebViewError.NavigationChanged, "The target document was retired.");
                    }
                }
                return true;
            }
            finally
            {
                RemoveObserver(Observe);
            }
        }, timeout, cancellationToken).ConfigureAwait(false);
    }

    public Task<WebViewResult> EvaluateJavaScriptAsync(
        string script, WebViewDocument document, WebViewJavaScriptMode mode = WebViewJavaScriptMode.Immediate,
        CancellationToken cancellationToken = default
    )
    {
        VerifyDocument(document);
        if (!Enum.IsDefined(mode))
        {
            throw new WebViewException(WebViewError.InvalidRequest, "Unknown JavaScript evaluation mode.");
        }
        return ExecuteAsync(new(WebViewOperation.EvaluateJavaScript, script, document.DocumentGeneration)
        {
            JavaScriptMode = mode,
        }, cancellationToken);
    }

    public async Task<WebViewJavaScriptResult<T>> EvaluateJavaScriptAsync<T>(
        string script, WebViewDocument document, JsonTypeInfo<T> jsonTypeInfo,
        WebViewJavaScriptMode mode = WebViewJavaScriptMode.Immediate, CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);
        var result = await EvaluateJavaScriptAsync(script, document, mode, cancellationToken).ConfigureAwait(false);
        if (result.IsUndefined) return new(default, true);
        try
        {
            return new(JsonSerializer.Deserialize(result.Json ?? "", jsonTypeInfo), false);
        }
        catch (JsonException error)
        {
            throw new WebViewException(WebViewError.Serialization, error.Message);
        }
    }

    public Task<WebViewResult> CallPageAsync(
        string functionName, string? argumentsJson, WebViewDocument document,
        CancellationToken cancellationToken = default
    )
    {
        VerifyDocument(document);
        return ExecuteAsync(new(WebViewOperation.CallPage, argumentsJson, document.DocumentGeneration)
        {
            FunctionName = functionName,
        }, cancellationToken);
    }

    private void VerifyDocument(WebViewDocument document)
    {
        if (_closed != 0) throw new WebViewException(WebViewError.Closed, "WebView is closed.");
        if (!Ready.IsCompletedSuccessfully || document.Handle != Ready.Result || document.DocumentGeneration == 0)
        {
            throw new WebViewException(WebViewError.InvalidRequest, "The document belongs to another WebView or has never committed.");
        }
        if (!document.NavigationStateKnown)
        {
            throw new WebViewException(WebViewError.Unsupported, "The browser cannot verify this document.");
        }
    }

    private static bool IsTerminal(WebViewEventKind kind) =>
        kind is WebViewEventKind.Completed or WebViewEventKind.Failed or WebViewEventKind.LoadUnverified;

    private static WebViewDocument ReadDocument(PlatformViewHandle handle, WebViewEvent value)
    {
        if (value.Kind == WebViewEventKind.Failed)
        {
            throw new WebViewException(value.FailureCode ?? WebViewError.NavigationFailed, value.Error ?? "Navigation failed.");
        }
        return new(handle, value.NavigationId, value.DocumentGeneration, value.Url, value.Kind == WebViewEventKind.Completed);
    }

    private void AddObserver(Action<WebViewEvent> observer)
    {
        lock (_eventGate) _observers.Add(observer);
    }

    private void RemoveObserver(Action<WebViewEvent> observer)
    {
        lock (_eventGate) _observers.Remove(observer);
    }

    private async Task<T> WaitAsync<T>(
        Func<CancellationToken, Task<T>> start, TimeSpan? timeout, CancellationToken cancellationToken
    )
    {
        if (_closed != 0) throw new WebViewException(WebViewError.Closed, "WebView is closed.");
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        wait.CancelAfter(timeout ?? TimeSpan.FromSeconds(30));
        try
        {
            return await start(wait.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new WebViewException(_closed != 0 ? WebViewError.Closed : WebViewError.Timeout,
                _closed != 0 ? "WebView is closed." : "Timed out waiting for the WebView.");
        }
    }

    public Task<WebViewResult> LoadAppContentAsync(
        string resourceKey,
        CancellationToken cancellationToken = default
    ) => ExecuteAsync(new(WebViewOperation.Navigate, AppContentUrl(resourceKey)), cancellationToken);

    public Task<WebViewDocument> LoadAppContentAndWaitAsync(
        string resourceKey, TimeSpan? timeout = null, CancellationToken cancellationToken = default
    ) => NavigateAndWaitAsync(AppContentUrl(resourceKey), timeout, cancellationToken);

    private string AppContentUrl(string resourceKey)
    {
        var paths = _resources
            .Where(pair => pair.Value.ResourceKey == resourceKey)
            .Select(pair => pair.Key)
            .ToArray();
        if (paths.Length != 1)
        {
            throw new WebViewException(
                WebViewError.InvalidRequest,
                "App content requires one registered URL path for this resource key."
            );
        }

        return "doroti-app://content" + paths[0];
    }

    public void AttachWidget()
    {
        if (_closed != 0)
        {
            throw new WebViewException(WebViewError.Closed, "WebView is closed.");
        }

        if (Interlocked.CompareExchange(ref _attached, 1, 0) != 0)
        {
            throw new InvalidOperationException(
                "A WebViewController can be attached to one widget at a time."
            );
        }
    }

    public void DetachWidget() => Interlocked.Exchange(ref _attached, 0);

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _closed, 1) == 0)
        {
            _lifetime.Cancel();
            _web.WebViewChanged -= OnChanged;
            _client.Focused -= OnFocused;
            Changed = null;
            Focused = null;
        }
        return _client.DisposeAsync();
    }
}
