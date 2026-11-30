using System.Text;
using System.Text.Json;
using System.Runtime.InteropServices;
using Doroti.Ui;
using Microsoft.Web.WebView2.Core;

namespace Doroti.Host.SharedWindows;

/// <summary>Renderer-independent WebView2 commands, document lifetime and app content.</summary>
internal partial class WindowsWebViewSession : IDisposable
{
    protected readonly PlatformViewHandle _handle;
    protected readonly CoreWebView2Environment _environment;
    internal readonly CoreWebView2 Core;
    internal string? InitialHtml;
    internal bool Loaded { get; set; }

    internal WindowsWebViewSession(PlatformViewHandle handle, CoreWebView2Environment environment,
        CoreWebView2 core, WebViewOptions options, Dictionary<string, byte[]> content)
    {
        _handle = handle;
        _environment = environment;
        Core = core;
        _options = options;
        _content = content;
        _navigation = new(handle, Emit);
        _bridge = new(() => _navigation.Emit(WebViewEventKind.BridgeReady));
        _navigation.DocumentRetired += RetireDocument;
        ConnectCommands();
    }

    public void Dispose() => CloseCommands();
    internal static WebViewOptions ParseOptions(ReadOnlyMemory<byte> parameters)
    {
        var text = Encoding.UTF8.GetString(parameters.Span);
        if (
            text.StartsWith("doroti-webview:", StringComparison.Ordinal)
            && !text.StartsWith(WebViewOptions.Prefix, StringComparison.Ordinal)
        )
        {
            throw new WebViewException(
                WebViewError.Unsupported,
                "Unknown WebView creation protocol."
            );
        }

        var options = text.StartsWith(WebViewOptions.Prefix, StringComparison.Ordinal)
            ? JsonSerializer.Deserialize(
                text[WebViewOptions.Prefix.Length..],
                WebViewJsonContext.Default.WebViewOptions
            ) ?? throw new WebViewException(WebViewError.InvalidRequest, "Missing WebView options.")
            : new WebViewOptions(parameters.IsEmpty ? null : text);
        options.Validate();
        return options;
    }

    internal static async Task<CoreWebView2Environment> CreateEnvironment(string folder)
    {
        var options = new CoreWebView2EnvironmentOptions();
        options.CustomSchemeRegistrations =
        [
            new CoreWebView2CustomSchemeRegistration("doroti-app")
            {
                HasAuthorityComponent = true,
                TreatAsSecure = 1,
                AllowedOrigins = { "doroti-app://content" },
            },
        ];
        try
        {
            return await CoreWebView2Environment.CreateWithOptionsAsync(null, folder, options);
        }
        catch (Exception error)
        {
            throw new WebViewException(
                WebViewError.Unsupported,
                "WebView2 runtime/environment creation failed: " + error.Message
            );
        }
    }

    protected readonly WebViewOptions _options;
    private readonly CancellationTokenSource _commandsClosed = new();
    private CancellationTokenSource _documentChanged = new();
    private readonly WebViewNavigation _navigation;
    private readonly WebViewPageBridge _bridge;
    private sealed record IssuedNavigation(long Id, string? ExpectedUrl, bool MayStayInDocument);
    private readonly List<IssuedNavigation> _issued = [];
    private long _requestId;
    protected ulong _nativeNavigation;
    protected bool _commandsDisabled;
    internal bool BrowserUnavailable => _navigation.Recovery == WebViewRecovery.Recreate;
    private int _pending;
    private string? _activeTarget;
    private string? _documentMarker;
    private WebViewError _documentRetirement = WebViewError.NavigationChanged;
    internal Queue<string> NavigationEvents { get; } = new();

    protected void TraceNavigation(string value)
    {
        NavigationEvents.Enqueue(value);
        while (NavigationEvents.Count > 16)
        {
            NavigationEvents.Dequeue();
        }

        if (
            !string.IsNullOrEmpty(
                Environment.GetEnvironmentVariable("DOROTI_PLATFORM_VIEW_EVIDENCE")
            )
        )
        {
            Console.Error.WriteLine(
                $"doroti.webview.navigation={_handle.InstanceGeneration}:{value}"
            );
        }
    }

    private readonly SynchronizationContext _commandContext =
        SynchronizationContext.Current
        ?? throw new InvalidOperationException(
            "WebView creation requires the owner UI dispatcher."
        );
    public event Action<WebViewEvent>? WebViewChanged;

    protected void ConnectCommands()
    {
        Core.NavigationStarting += Starting;
        Core.ContentLoading += ContentLoading;
        Core.SourceChanged += SourceChanged;
        Core.HistoryChanged += HistoryChanged;
        Core.NewWindowRequested += NewWindow;
        Core.PermissionRequested += Permission;
        Core.DownloadStarting += Download;
        Core.LaunchingExternalUriScheme += ExternalUri;
        Core.ProcessFailed += ProcessFailed;
        Core.Settings.AreDefaultScriptDialogsEnabled = false;
        Core.Settings.AreHostObjectsAllowed = false;
        if (_options.Resources is { Count: > 0 })
        {
            Core.AddWebResourceRequestedFilter(
                "doroti-app://*",
                CoreWebView2WebResourceContext.All,
                CoreWebView2WebResourceRequestSourceKinds.All
            );
            Core.WebResourceRequested += ResourceRequested;
        }
    }

    private bool Allows(string? value)
    {
        if (value == "about:blank")
        {
            return true;
        }

        if (
            !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || !string.IsNullOrEmpty(uri.UserInfo)
        )
        {
            return false;
        }

        if (uri.Scheme == "doroti-app")
        {
            return uri.Host == "content"
                && uri.IsDefaultPort
                && _options.Resources is { Count: > 0 };
        }

        return uri.Scheme is "https" or "http"
            && (
                _options.AllowedOrigins is null
                || _options.AllowedOrigins.Contains(
                    uri.GetLeftPart(UriPartial.Authority),
                    StringComparer.Ordinal
                )
            );
    }

    private static bool Matches(string? expected, string? actual) =>
        expected == actual || (Uri.TryCreate(expected, UriKind.Absolute, out var target)
            && Uri.TryCreate(actual, UriKind.Absolute, out var source)
            && target.AbsoluteUri == source.AbsoluteUri);

    private void Starting(object? sender, CoreWebView2NavigationStartingEventArgs args)
    {
        if (_commandsDisabled || _navigation.Recovery == WebViewRecovery.Recreate)
        {
            args.Cancel = true;
            return;
        }

        if (args.IsRedirected)
        {
            if (!_navigation.Loading || args.NavigationId != _nativeNavigation)
            {
                args.Cancel = true;
                return;
            }
        }
        else
        {
            _activeTarget = null;
            var index = _issued.FindIndex(item => item.ExpectedUrl is null || Matches(item.ExpectedUrl, args.Uri));
            if (index >= 0)
            {
                var issued = _issued[index];
                _issued.RemoveAt(index);
                if (!_navigation.Loading || issued.Id != _navigation.Id)
                {
                    args.Cancel = true;
                    return;
                }
                _activeTarget = issued.ExpectedUrl;
            }
            else if (_issued.Any(item => item.Id == _navigation.Id && _navigation.Loading))
            {
                args.Cancel = true;
                return;
            }
            else
            {
                _navigation.Begin(args.Uri);
            }
            _nativeNavigation = args.NavigationId;
        }

        var html = !args.IsRedirected && args.Uri.StartsWith("data:text/html;charset=utf-8;base64,", StringComparison.Ordinal);
        TraceNavigation($"started:{args.NavigationId}:html={html}:allowed={Allows(args.Uri)}");
        // Only NavigateToString may introduce a data document through the navigation policy.
        if (!Allows(args.Uri) && !(html && Matches(_activeTarget, args.Uri)))
        {
            args.Cancel = true;
            FailNavigation(WebViewError.NavigationFailed, "Navigation rejected by policy.");
            return;
        }
        _activeTarget = args.Uri;
    }

    private void RetireDocument(WebViewError error)
    {
        _documentRetirement = error;
        _documentMarker = null;
        _bridge.Retire(error);
        _documentChanged.Cancel();
        _documentChanged.Dispose();
        _documentChanged = new();
        Loaded = false;
    }

    private void Navigate(Action action, string? target, bool mayStayInDocument, long request)
    {
        var id = _navigation.Begin(target, request);
        var issued = new IssuedNavigation(id, target, mayStayInDocument);
        _issued.Add(issued);
        if (_issued.Count > 32)
        {
            _issued.RemoveAt(0);
        }
        _nativeNavigation = 0;
        _activeTarget = target;
        InitialHtml = null;
        try
        {
            action();
        }
        catch (Exception error)
        {
            _issued.Remove(issued);
            FailNavigation(WebViewError.NavigationFailed, error.Message);
            throw;
        }
    }

    protected void NavigateHtml(string html, long request = 0) =>
        Navigate(() => Core.NavigateToString(html),
            "data:text/html;charset=utf-8;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(html)),
            false, request);

    private void SourceChanged(object? sender, CoreWebView2SourceChangedEventArgs args)
    {
        if (_commandsDisabled || _navigation.Recovery is WebViewRecovery.Recreate or WebViewRecovery.Reload)
        {
            // A reload already in flight can commit a new document after a renderer failure.
            if (_commandsDisabled || _navigation.Recovery == WebViewRecovery.Recreate || !_navigation.Loading)
            {
                return;
            }
        }

        var source = Core.Source;
        if (args.IsNewDocument)
        {
            if (_navigation.Loading && _nativeNavigation != 0)
            {
                _navigation.Commit(source);
            }
            return;
        }
        var index = _issued.FindIndex(item => item.MayStayInDocument &&
            (item.ExpectedUrl is null || Matches(item.ExpectedUrl, source)));
        if (index >= 0)
        {
            var issued = _issued[index];
            _issued.RemoveAt(index);
            if (issued.Id == _navigation.Id && _navigation.Loading)
            {
                _navigation.Complete(source);
                return;
            }
        }
        _navigation.Observe(source);
    }

    private void HistoryChanged(object? sender, object args)
    {
        if (!_commandsDisabled && _navigation.Recovery != WebViewRecovery.Recreate)
        {
            _navigation.Emit(WebViewEventKind.StateChanged);
        }
    }

    private void ContentLoading(object? sender, CoreWebView2ContentLoadingEventArgs args)
    {
        if (!_commandsDisabled && _navigation.Loading && args.NavigationId == _nativeNavigation)
        {
            _navigation.Commit(Core.Source);
        }
    }

    private void FailNavigation(WebViewError code, string? message)
    {
        if (_navigation.Recovery == WebViewRecovery.Reload)
        {
            _navigation.ProcessIssue("WebView reload failed: " + message, WebViewRecovery.Recreate, lostDocument: true);
        }
        else
        {
            _navigation.Fail(code, message);
        }
    }

    protected void CompleteNavigation(CoreWebView2NavigationCompletedEventArgs args)
    {
        if (_commandsDisabled || !_navigation.Loading || args.NavigationId != _nativeNavigation)
        {
            return;
        }
        _nativeNavigation = 0;
        if (!args.IsSuccess)
        {
            FailNavigation(args.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled
                ? WebViewError.NavigationStopped : WebViewError.NavigationFailed, args.WebErrorStatus.ToString());
            return;
        }

        _navigation.Commit(Core.Source);
        _documentMarker = Guid.NewGuid().ToString("N");
        var initialization = Core.ExecuteScriptAsync(
            $"window.__dorotiWebViewMarker = {WebViewScripts.Quote(_documentMarker)}").AsTask();
        WebViewScripts.ObserveFault(initialization);
        _navigation.Complete(Core.Source);
        Loaded = true;
        var generation = _navigation.Generation;
        _commandContext.Post(_ =>
        {
            if (!_commandsDisabled && generation == _navigation.Generation && _navigation.Ready)
            {
                _ = InstallBridge();
            }
        }, null);
    }

    private async Task InstallBridge()
    {
        if (!TryMessageOrigin(Core.Source, out var origin))
        {
            return;
        }
        try
        {
            await Core.ExecuteScriptAsync(_bridge.Install(_navigation.Generation, origin,
                "message => window.chrome.webview.postMessage(message)"));
        }
        catch (Exception error)
        {
            System.Diagnostics.Trace.TraceInformation("WebView bridge: " + error.Message);
        }
    }

    private bool TryMessageOrigin(string? url, out string origin)
    {
        origin = Uri.TryCreate(url, UriKind.Absolute, out var source)
            ? source.GetLeftPart(UriPartial.Authority)
            : "";
        return _options.MessageOrigins?.Contains(origin, StringComparer.Ordinal) == true;
    }

    protected void ReceiveMessage(CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (_commandsDisabled || !TryMessageOrigin(args.Source, out var origin) ||
            _bridge.Receive(args.WebMessageAsJson, origin) is not { } message)
        {
            return;
        }
        Emit(new(_handle, _navigation.Id, _navigation.Generation, WebViewEventKind.Message,
            args.Source, MessageName: message.Name, MessageJson: message.Json, MessageRequestId: message.Id));
    }

    private async Task<WebViewResult> CallPage(long request, WebViewCommand command, CancellationToken token)
    {
        var generation = _navigation.Generation;
        var result = await _bridge.CallAsync(request, command,
            async script => await Core.ExecuteScriptAsync(script) == "true", token);
        if (generation != _navigation.Generation)
        {
            throw new WebViewException(_documentRetirement, "The target page was retired.");
        }
        return Snapshot(request, result.Json, result.Undefined);
    }

    private void NewWindow(object? sender, CoreWebView2NewWindowRequestedEventArgs args) =>
        args.Handled = true;

    private void Permission(object? sender, CoreWebView2PermissionRequestedEventArgs args)
    {
        args.State = CoreWebView2PermissionState.Deny;
        args.SavesInProfile = false;
        args.Handled = true;
    }

    private void Download(object? sender, CoreWebView2DownloadStartingEventArgs args)
    {
        args.Cancel = true;
        args.Handled = true;
    }

    private void ExternalUri(
        object? sender,
        CoreWebView2LaunchingExternalUriSchemeEventArgs args
    ) => args.Cancel = true;

    internal static WebViewRecovery RecoveryFor(CoreWebView2ProcessFailedKind kind) => kind switch
    {
        CoreWebView2ProcessFailedKind.BrowserProcessExited => WebViewRecovery.Recreate,
        CoreWebView2ProcessFailedKind.RenderProcessExited => WebViewRecovery.Reload,
        CoreWebView2ProcessFailedKind.RenderProcessUnresponsive => WebViewRecovery.Retry,
        _ => WebViewRecovery.None,
    };

    private void ProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs args)
    {
        if (_commandsDisabled || _navigation.Recovery == WebViewRecovery.Recreate)
        {
            return;
        }
        var recovery = RecoveryFor(args.ProcessFailedKind);
        if (_navigation.Recovery == WebViewRecovery.Reload && recovery == WebViewRecovery.Reload && _navigation.Loading)
        {
            recovery = WebViewRecovery.Recreate;
        }
        var lost = recovery is WebViewRecovery.Reload or WebViewRecovery.Recreate;
        if (lost)
        {
            _issued.Clear();
            _nativeNavigation = 0;
        }
        else if (_navigation.Recovery == WebViewRecovery.Reload ||
            _navigation.Recovery == WebViewRecovery.Retry && recovery == WebViewRecovery.None)
        {
            _navigation.Emit(WebViewEventKind.Diagnostic, args.ProcessFailedKind.ToString());
            return;
        }
        _navigation.ProcessIssue(args.ProcessFailedKind.ToString(), recovery, lost);
    }

    internal static bool IsClosedController(COMException error) => unchecked((uint)error.HResult)
        is 0x8007139f or 0x80000013 or 0x80010108;

    protected void ControllerDisconnected()
    {
        if (_commandsDisabled || BrowserUnavailable) return;
        _issued.Clear();
        _nativeNavigation = 0;
        _navigation.ProcessIssue("BrowserProcessExited", WebViewRecovery.Recreate, lostDocument: true);
    }

    private void Emit(WebViewEvent value)
    {
        if (_commandsDisabled)
        {
            return;
        }
        try
        {
            WebViewChanged?.Invoke(value);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceError(exception.ToString());
        }
    }

    private WebViewResult Snapshot(
        long request,
        string? json = null,
        bool undefined = false,
        WebViewFeatures? features = null
    )
    {
        if (_commandsDisabled)
        {
            throw new WebViewException(WebViewError.Closed, "WebView is closed.");
        }

        var available = _navigation.Recovery != WebViewRecovery.Recreate;
        return new(
            request,
            _navigation.Id,
            _navigation.Generation,
            json,
            undefined,
            available ? Core.Source : _navigation.Url,
            available ? Core.DocumentTitle : null,
            _navigation.Loading || InitialHtml is not null,
            available && Core.CanGoBack,
            available && Core.CanGoForward,
            features
        )
        {
            DocumentReady = _navigation.Ready,
            BridgeReady = _bridge.Ready,
            Recovery = _navigation.Recovery,
        };
    }

    public Task<WebViewResult> ExecuteAsync(
        WebViewCommand command,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_commandsDisabled)
        {
            throw new WebViewException(WebViewError.Closed, "WebView is closed.");
        }

        var recovery = _navigation.Recovery;
        if ((recovery is WebViewRecovery.Recreate or WebViewRecovery.Reload) &&
            command.Operation is not (WebViewOperation.State or WebViewOperation.Features) &&
            !(recovery == WebViewRecovery.Reload && command.Operation == WebViewOperation.Reload))
        {
            throw new WebViewException(WebViewError.ProcessFailed, "Recover the failed WebView before issuing this command.");
        }

        if (!Enum.IsDefined(command.Operation))
        {
            throw new WebViewException(WebViewError.Unsupported, "Unknown command.");
        }

        if (
            command.DocumentGeneration != 0
            && command.DocumentGeneration != _navigation.Generation
        )
        {
            throw new WebViewException(
                WebViewError.NavigationChanged,
                "Command refers to an old document."
            );
        }

        if (Encoding.UTF8.GetByteCount(command.Text ?? "") > 2 * 1024 * 1024)
        {
            throw new WebViewException(WebViewError.InvalidRequest, "Command exceeds 2 MiB.");
        }

        var request = ++_requestId;
        switch (command.Operation)
        {
            case WebViewOperation.Features:
                return Task.FromResult(
                    Snapshot(
                        request,
                        features: new(
                            true,
                            true,
                            true,
                            true,
                            true,
                            ScriptMessages: _options.MessageOrigins is { Length: > 0 },
                            AppContentScheme: _options.Resources is { Count: > 0 }
                        ) {
                            BackForward = true,
                            PageCalls = _options.MessageOrigins is { Length: > 0 },
                        }
                    )
                );
            case WebViewOperation.State:
                break;
            case WebViewOperation.Navigate:
                if (!Allows(command.Text) || command.Text == "about:blank")
                {
                    throw new WebViewException(
                        WebViewError.InvalidRequest,
                        "URL rejected by navigation policy."
                    );
                }

                Navigate(() => Core.Navigate(command.Text), command.Text, true, command.NavigationRequestId);
                break;
            case WebViewOperation.LoadHtml:
                NavigateHtml(command.Text ?? "", command.NavigationRequestId);
                break;
            case WebViewOperation.Reload:
                Navigate(Core.Reload, _navigation.Url, false, command.NavigationRequestId);
                break;
            case WebViewOperation.Stop:
                Core.Stop();
                _nativeNavigation = 0;
                _navigation.Fail(WebViewError.NavigationStopped, "Navigation was stopped.");
                break;
            case WebViewOperation.Back:
                if (!Core.CanGoBack)
                {
                    throw new WebViewException(
                        WebViewError.InvalidRequest,
                        "No back history entry."
                    );
                }

                Navigate(Core.GoBack, null, true, command.NavigationRequestId);
                break;
            case WebViewOperation.Forward:
                if (!Core.CanGoForward)
                {
                    throw new WebViewException(
                        WebViewError.InvalidRequest,
                        "No forward history entry."
                    );
                }

                Navigate(Core.GoForward, null, true, command.NavigationRequestId);
                break;
            case WebViewOperation.EvaluateJavaScript:
                if (_navigation.Loading || !_navigation.Ready || InitialHtml is not null)
                {
                    throw new WebViewException(
                        WebViewError.NotReady,
                        "Wait for document load."
                    );
                }

                if (command.JavaScriptMode == WebViewJavaScriptMode.AwaitPromise)
                {
                    throw new WebViewException(WebViewError.Unsupported, "WebView2 evaluates immediate JavaScript results.");
                }
                return Evaluate(request, command.Text ?? "undefined", cancellationToken);
            case WebViewOperation.CallPage:
                if (_options.MessageOrigins is not { Length: > 0 })
                {
                    throw new WebViewException(WebViewError.Unsupported, "Page messaging is disabled.");
                }
                return CallPage(request, command, cancellationToken);
            case WebViewOperation.ClearData:
                return ClearData(request, cancellationToken);
        }
        return Task.FromResult(Snapshot(request));
    }

    private async Task<WebViewResult> Evaluate(
        long request,
        string script,
        CancellationToken cancellationToken
    )
    {
        if (_pending >= 16)
        {
            throw new WebViewException(
                WebViewError.Busy,
                "At most 16 WebView operations can be pending."
            );
        }

        Interlocked.Increment(ref _pending);
        var generation = _navigation.Generation;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _commandsClosed.Token,
            _documentChanged.Token
        );
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        Task<string>? native = null;
        try
        {
            native = Core.ExecuteScriptAsync(WebViewScripts.Evaluate(script, documentMarker: _documentMarker)).AsTask();
            var result = await native.WaitAsync(timeout.Token);
            if (generation != _navigation.Generation)
            {
                throw new WebViewException(_documentRetirement, "The target document was retired.");
            }

            var value = WebViewScripts.ReadResult(result);
            return Snapshot(request, value.Json, value.Undefined);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new WebViewException(
                _commandsDisabled ? WebViewError.Closed
                    : generation != _navigation.Generation ? _documentRetirement
                    : WebViewError.Timeout,
                "WebView evaluation invalidated or timed out."
            );
        }
        finally
        {
            // Canceling a caller does not cancel Chromium execution. Keep its
            // admission slot until the native callback really completes.
            if (native is { IsCompleted: false })
            {
                _ = ReleaseNative(native);
            }
            else
            {
                Interlocked.Decrement(ref _pending);
            }
        }
    }

    private async Task ReleaseNative(Task native)
    {
        try
        {
            await native.ConfigureAwait(false);
        }
        catch (Exception error)
        {
            System.Diagnostics.Trace.TraceInformation(
                "Retired WebView operation: " + error.Message
            );
        }
        finally
        {
            Interlocked.Decrement(ref _pending);
        }
    }

    private async Task<WebViewResult> ClearData(
        long request,
        CancellationToken cancellationToken
    )
    {
        if (_pending >= 16)
        {
            throw new WebViewException(
                WebViewError.Busy,
                "At most 16 WebView operations can be pending."
            );
        }

        Interlocked.Increment(ref _pending);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _commandsClosed.Token
        );
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        Task? native = null;
        try
        {
            native = Core
                .Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.AllProfile)
                .AsTask();
            await native.WaitAsync(timeout.Token);
            // Runtime AllProfile does not clear the registered custom-scheme
            // DOM origin. Explicitly clear that fixed, host-owned origin too.
            if (_content.Count != 0)
            {
                native = Core.CallDevToolsProtocolMethodAsync(
                        "Storage.clearDataForOrigin",
                        "{\"origin\":\"doroti-app://content\",\"storageTypes\":\"all\"}"
                    )
                    .AsTask();
                await native.WaitAsync(timeout.Token);
            }
            return Snapshot(request);
        }
        finally
        {
            if (native is { IsCompleted: false })
            {
                _ = ReleaseNative(native);
            }
            else
            {
                Interlocked.Decrement(ref _pending);
            }
        }
    }

    protected void CloseCommands()
    {
        if (_commandsDisabled)
        {
            return;
        }

        _commandsDisabled = true;
        _commandsClosed.Cancel();
        _documentChanged.Cancel();
        _bridge.Retire(WebViewError.Closed);
        _issued.Clear();
        WebViewChanged = null;
        try
        {
            Core.NavigationStarting -= Starting;
            Core.ContentLoading -= ContentLoading;
            Core.SourceChanged -= SourceChanged;
            Core.HistoryChanged -= HistoryChanged;
            Core.NewWindowRequested -= NewWindow;
            Core.PermissionRequested -= Permission;
            Core.DownloadStarting -= Download;
            Core.LaunchingExternalUriScheme -= ExternalUri;
            Core.ProcessFailed -= ProcessFailed;
            Core.WebResourceRequested -= ResourceRequested;
        }
        catch (COMException error) when (IsClosedController(error)) { }
    }
}
