#if MACOS || IOS || MACCATALYST
#if MACOS
using AppKit;
#endif
using CoreGraphics;
using Doroti.Ui;
using Foundation;
using System.Text.Json;
using WebKit;

namespace Doroti.Host.Maui;

/// <summary>Commands/delegates for the WKWebView owned by the AppKit/UIKit adapters.
/// No second view, compositor, private WebKit API, or reflection serialization.</summary>
internal sealed class AppleWebViewSession : IDisposable
{
    private sealed class NativeWebView(
        WKWebViewConfiguration configuration,
        Action beforeFocus,
        Action focused
    ) : WKWebView(CGRect.Empty, configuration)
    {
        public override bool BecomeFirstResponder()
        {
            beforeFocus();
            var accepted = base.BecomeFirstResponder();
            if (accepted)
            {
                focused();
            }

            return accepted;
        }

#if MACOS
        public override void MouseDown(NSEvent theEvent)
        {
            beforeFocus();
            base.MouseDown(theEvent);
        }
#endif
    }

    private sealed class NavigationDelegate(AppleWebViewSession owner) : WKNavigationDelegate
    {
        public override void DecidePolicy(
            WKWebView webView,
            WKNavigationAction action,
            Action<WKNavigationActionPolicy> decisionHandler
        )
        {
            var url = action.Request.Url?.AbsoluteString;
            var allowed = !owner._closed && action.TargetFrame is not null && owner.Allows(url);
            if (!allowed && action.TargetFrame?.MainFrame == true && owner._state.Loading &&
                owner._expectedUrl == url)
            {
                owner.Fail(WebViewError.NavigationFailed, "Navigation rejected by policy.");
            }
            decisionHandler(allowed ? WKNavigationActionPolicy.Allow : WKNavigationActionPolicy.Cancel);
        }

        public override void DidStartProvisionalNavigation(WKWebView webView, WKNavigation? navigation) =>
            owner.Started(navigation);

        public override void DidReceiveServerRedirectForProvisionalNavigation(WKWebView webView, WKNavigation? navigation)
        {
            if (owner.MatchesNavigation(navigation)) owner._expectedUrl = webView.Url?.AbsoluteString;
        }

        public override void DidCommitNavigation(WKWebView webView, WKNavigation? navigation) =>
            owner.Committed(navigation);

        public override void DidFinishNavigation(WKWebView webView, WKNavigation? navigation) =>
            owner.Finished(navigation);

        public override void DidFailNavigation(WKWebView webView, WKNavigation? navigation, NSError error) =>
            owner.NavigationFailed(navigation, error);

        public override void DidFailProvisionalNavigation(WKWebView webView, WKNavigation? navigation, NSError error) =>
            owner.NavigationFailed(navigation, error);

        public override void ContentProcessDidTerminate(WKWebView webView) => owner.ProcessTerminated();
    }

    private sealed class UiDelegate : WKUIDelegate
    {
        public override WKWebView? CreateWebView(
            WKWebView webView,
            WKWebViewConfiguration configuration,
            WKNavigationAction navigationAction,
            WKWindowFeatures windowFeatures
        ) => null;
    }

    private sealed class MessageHandler(AppleWebViewSession owner)
        : NSObject,
            IWKScriptMessageHandler
    {
        public void DidReceiveScriptMessage(
            WKUserContentController controller,
            WKScriptMessage message
        ) => owner.ReceiveMessage(message);
    }

    private readonly PlatformViewHandle _handle;
    private readonly WebViewOptions _options;
    private readonly Action<WebViewEvent> _changed;
    private readonly WKWebsiteDataStore _store;
    private readonly WKWebViewConfiguration _configuration;
    private readonly NavigationDelegate _navigation;
    private readonly UiDelegate _ui = new();
    private readonly MessageHandler? _messages;
    private readonly AppleWebViewContent? _content;
    private readonly WebViewNavigation _state;
    private readonly WebViewPageBridge _bridge;
    private readonly List<WKNavigation> _recentNavigations = [];
    private readonly List<IDisposable> _observations = [];
    private readonly Dictionary<long, TaskCompletionSource<string?>> _scripts = [];
    private readonly Dictionary<long, TaskCompletionSource<WebViewResult>> _profileDeletes = [];
    private readonly CancellationTokenSource _lifetime = new();
    private long _requestId;
    private WKNavigation? _activeNavigation;
    private WKBackForwardListItem? _historyTarget;
    private string? _expectedUrl;
    private bool _mayStayInDocument;
    private bool _identityCheck;
    private bool _unidentifiedFailureMayMatch;
    private string? _documentMarker;
    private bool _started;
    private bool _closed;
    private bool _disposeStoreWhenIdle;
    private WebViewError _retirement = WebViewError.NavigationChanged;
    internal WKWebView View { get; }

    internal AppleWebViewSession(
        PlatformViewHandle handle,
        string parameters,
        Action beforeFocus,
        Action focused,
        Action<WebViewEvent> changed,
        IApplicationResourceHostCapability? resources
    )
    {
        _handle = handle;
        _changed = changed;
        _state = new(handle, Emit);
        _bridge = new(() => _state.Emit(WebViewEventKind.BridgeReady));
        _state.DocumentRetired += RetireDocument;
        if (
            parameters.StartsWith("doroti-webview:", StringComparison.Ordinal)
            && !parameters.StartsWith(WebViewOptions.Prefix, StringComparison.Ordinal)
        )
        {
            throw new WebViewException(
                WebViewError.Unsupported,
                "Unknown WebView creation protocol version."
            );
        }

        _options = parameters.StartsWith(WebViewOptions.Prefix, StringComparison.Ordinal)
            ? JsonSerializer.Deserialize(
                parameters[WebViewOptions.Prefix.Length..],
                WebViewJsonContext.Default.WebViewOptions
            )
                ?? throw new WebViewException(
                    WebViewError.InvalidRequest,
                    "Missing WebView settings."
                )
            : new WebViewOptions(parameters);
        if (!parameters.StartsWith(WebViewOptions.Prefix, StringComparison.Ordinal) && parameters.StartsWith('{'))
        {
            using var legacy = JsonDocument.Parse(parameters);
            if (legacy.RootElement.TryGetProperty("html", out var html)) _options = new(html.GetString());
        }
        _options.Validate();
        if (_options.Resources is { Count: > 0 } && resources is null)
        {
            throw new WebViewException(
                WebViewError.Unsupported,
                "Host has no application resources."
            );
        }

        _store =
            _options.Profile == WebViewProfile.SharedPersistent
                ? WKWebsiteDataStore.DefaultDataStore
                : WKWebsiteDataStore.NonPersistentDataStore;
        _configuration = new WKWebViewConfiguration { WebsiteDataStore = _store };
#if IOS || MACCATALYST
        _configuration.AllowsInlineMediaPlayback = true;
#endif
        if (_options.Resources is { Count: > 0 } routes)
        {
            _content = new AppleWebViewContent(
                resources
                    ?? throw new WebViewException(
                        WebViewError.Unsupported,
                        "Host has no application resources."
                    ),
                routes
            );
            _configuration.SetUrlSchemeHandler(_content, "doroti-app");
        }
        if (_options.MessageOrigins is { Length: > 0 })
        {
            _messages = new MessageHandler(this);
            _configuration.UserContentController.AddScriptMessageHandler(_messages, "doroti");
        }
        _navigation = new NavigationDelegate(this);
        View = new NativeWebView(_configuration, beforeFocus, focused)
        {
            NavigationDelegate = _navigation,
            UIDelegate = _ui,
        };
#if IOS || MACCATALYST
        var bundleId = NSBundle.MainBundle.BundleIdentifier;
        using var initialBaseUrl = string.IsNullOrWhiteSpace(bundleId) ? null : new NSUrl($"https://{bundleId.ToLowerInvariant()}/");
#else
        NSUrl? initialBaseUrl = null;
#endif
        foreach (var key in new[] { "URL", "canGoBack", "canGoForward", "loading" })
        {
            _observations.Add(View.AddObserver(key, NSKeyValueObservingOptions.New, _ => PropertiesChanged()));
        }
        BeginNavigation(() => View.LoadHtmlString(_options.Html ?? "<!doctype html><meta charset=utf-8>",
            initialBaseUrl!), initialBaseUrl?.AbsoluteString);
    }

    private bool Allows(string? url)
    {
        if (url == "about:blank")
        {
            return true;
        }

        if (
            _content is not null
            && Uri.TryCreate(url, UriKind.Absolute, out var appUri)
            && appUri.Scheme == "doroti-app"
            && appUri.Host == "content"
            && string.IsNullOrEmpty(appUri.UserInfo)
        )
        {
            return true;
        }

        if (
            !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || !string.IsNullOrEmpty(uri.UserInfo)
        )
        {
            return false;
        }

        return _options.AllowedOrigins is not { } allowed
            || allowed.Contains(uri.GetLeftPart(UriPartial.Authority), StringComparer.Ordinal);
    }

    private void BeginNavigation(
        Func<WKNavigation?> start, string? target, long request = 0,
        bool mayStayInDocument = false, WKBackForwardListItem? history = null)
    {
        _unidentifiedFailureMayMatch = !_state.Loading || target != _expectedUrl;
        _activeNavigation = null;
        _historyTarget = history;
        _expectedUrl = target;
        _mayStayInDocument = mayStayInDocument;
        _identityCheck = false;
        _started = false;
        var id = _state.Begin(target, request);
        try
        {
            var navigation = start();
            if (id != _state.Id || !_state.Loading) return;
            if (navigation is not null && navigation.Handle != IntPtr.Zero)
            {
                RememberNavigation(navigation);
                _activeNavigation = navigation;
            }
            else if (!mayStayInDocument)
            {
                throw new WebViewException(WebViewError.NavigationFailed, "WebKit rejected navigation.");
            }
        }
        catch (Exception error)
        {
            Fail(WebViewError.NavigationFailed, error.Message);
            throw;
        }
    }

    private void RememberNavigation(WKNavigation navigation)
    {
        if (_recentNavigations.Any(item => item.Handle == navigation.Handle)) return;
        _recentNavigations.Add(navigation);
        // Retain recent objects across delegate calls so recycled native handles
        // cannot alias a recently retired navigation.
        if (_recentNavigations.Count > 64) _recentNavigations.RemoveAt(0);
    }

    private void Started(WKNavigation? navigation)
    {
        if (_closed || _state.Recovery == WebViewRecovery.Recreate || navigation is null || navigation.Handle == IntPtr.Zero) return;
        if (!MatchesNavigation(navigation))
        {
            if (_recentNavigations.Any(item => item.Handle == navigation.Handle)) return;
            if (_state.Loading && _activeNavigation is null && !_started)
            {
                _activeNavigation = navigation;
            }
            else
            {
                _historyTarget = null;
                _expectedUrl = View.Url?.AbsoluteString;
                _mayStayInDocument = false;
                _identityCheck = false;
                _state.Begin(_expectedUrl);
                _activeNavigation = navigation;
            }
        }
        RememberNavigation(navigation);
        _started = true;
    }

    private bool MatchesNavigation(WKNavigation? navigation) =>
        !_closed && _state.Loading && navigation is not null && navigation.Handle != IntPtr.Zero &&
        _activeNavigation?.Handle == navigation.Handle;

    private bool HistoryTargetActive =>
        _historyTarget is { } target && target.Handle != IntPtr.Zero &&
        View.BackForwardList.CurrentItem?.Handle == target.Handle &&
        View.Url?.AbsoluteString == target.Url.AbsoluteString;

    private void Committed(WKNavigation? navigation)
    {
        if (_closed || !_state.Loading || (!MatchesNavigation(navigation) &&
            !(navigation is null && HistoryTargetActive)))
        {
            return;
        }
        _state.Commit(View.Url?.AbsoluteString);
    }

    private void Finished(WKNavigation? navigation)
    {
        if (_closed || !_state.Loading || (!MatchesNavigation(navigation) &&
            !(navigation is null && HistoryTargetActive)))
        {
            return;
        }
        if (_state.Committed || !_mayStayInDocument)
        {
            _state.Commit(View.Url?.AbsoluteString);
            CompleteDocument();
        }
        else
        {
            InspectDocument();
        }
    }

    private void NavigationFailed(WKNavigation? navigation, NSError error)
    {
        if (_closed || !_state.Loading) return;
        if (!MatchesNavigation(navigation))
        {
            // A provisional failure can lack a Navigation object. The reported
            // failing URL must independently identify the requested load.
            var failedUrl = error.UserInfo["NSErrorFailingURLStringKey"]?.ToString()
                ?? error.UserInfo["NSErrorFailingURLKey"]?.ToString();
            if (navigation is not null || !_unidentifiedFailureMayMatch || (!_started && _historyTarget is null) ||
                string.IsNullOrEmpty(failedUrl) ||
                failedUrl != _expectedUrl || View.IsLoading) return;
        }
        Fail(error.Domain == "NSURLErrorDomain" && error.Code == -999
            ? WebViewError.NavigationStopped : WebViewError.NavigationFailed, error.LocalizedDescription);
    }

    private void Fail(WebViewError error, string? message)
    {
        if (_state.Recovery == WebViewRecovery.Reload)
        {
            _state.ProcessIssue("WebKit reload failed: " + message, WebViewRecovery.Recreate, lostDocument: true);
        }
        else
        {
            _state.Fail(error, message);
        }
    }

    private void PropertiesChanged()
    {
        if (_closed || _state.Recovery == WebViewRecovery.Recreate) return;
        var url = View.Url?.AbsoluteString;
        if (!_state.Loading)
        {
            if (!_state.Ready || View.IsLoading) return;
            if (_state.Url != url && _documentMarker is not null)
            {
                // WebKit may expose a provisional URL before the new page starts.
                // Confirm the same JavaScript document before publishing it.
                InspectDocument();
            }
            else
            {
                _state.Emit(WebViewEventKind.StateChanged);
            }
            return;
        }
        if (!View.IsLoading && _mayStayInDocument && (HistoryTargetActive || _expectedUrl == url))
        {
            InspectDocument();
        }
    }

    private void InspectDocument()
    {
        if (_identityCheck) return;
        _identityCheck = true;
        var id = _state.Id;
        var generation = _state.Generation;
        var url = View.Url?.AbsoluteString;
        View.EvaluateJavaScript(
            "document.readyState === 'complete' ? JSON.stringify([location.href, window.__dorotiWebViewMarker || '']) : null",
            (value, error) =>
            {
                if (_closed || id != _state.Id || generation != _state.Generation) return;
                _identityCheck = false;
                if (error is not null || value is not NSString observation || url != View.Url?.AbsoluteString) return;
                if (!TryReadIdentity(observation.ToString(), url, out var marker)) return;
                var same = _documentMarker is not null && marker == _documentMarker;
                if (!_state.Loading)
                {
                    if (same) _state.Observe(url);
                    else if (!View.IsLoading && _state.Ready)
                    {
                        _state.Begin(url);
                        _state.Commit(url);
                        CompleteDocument();
                    }
                    return;
                }
                if (!_mayStayInDocument || (!HistoryTargetActive && url != _expectedUrl)) return;
                if (!same)
                {
                    _state.Commit(url);
                    CompleteDocument();
                }
                else
                {
                    _state.Complete(url);
                }
            });
    }

    private static bool TryReadIdentity(string observation, string? url, out string? marker)
    {
        marker = null;
        try
        {
            using var result = JsonDocument.Parse(observation);
            var parts = result.RootElement;
            if (parts.ValueKind != JsonValueKind.Array || parts.GetArrayLength() != 2 ||
                parts[0].ValueKind != JsonValueKind.String || parts[0].GetString() != url ||
                parts[1].ValueKind != JsonValueKind.String) return false;
            marker = parts[1].GetString();
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private void CompleteDocument()
    {
        var url = View.Url?.AbsoluteString;
        _documentMarker = Guid.NewGuid().ToString("N");
        var script = $"window.__dorotiWebViewMarker = {WebViewScripts.Quote(_documentMarker)};";
        if (_messages is not null && TryOrigin(url, out var origin))
        {
            script += _bridge.Install(_state.Generation, origin,
                "message => window.webkit.messageHandlers.doroti.postMessage(JSON.stringify(message))");
        }
        var generation = _state.Generation;
        // Queue the identity marker before publishing completion to managed callers.
        View.EvaluateJavaScript(script, (_, error) =>
        {
            if (!_closed && generation == _state.Generation && error is not null)
            {
                System.Diagnostics.Trace.TraceInformation(error.LocalizedDescription);
            }
        });
        _state.Complete(url);
    }

    private bool TryOrigin(string? url, out string origin)
    {
        origin = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority) : "";
        return _options.MessageOrigins?.Contains(origin, StringComparer.Ordinal) == true;
    }

    private void ReceiveMessage(WKScriptMessage message)
    {
        if (_closed || !message.FrameInfo.MainFrame || message.Body is not NSString body) return;
        var origin = message.FrameInfo.SecurityOrigin;
        var actualOrigin = origin.Protocol + "://" + origin.Host;
        if (origin.Port != 0 && !(origin.Protocol == "https" && origin.Port == 443) &&
            !(origin.Protocol == "http" && origin.Port == 80)) actualOrigin += ":" + origin.Port;
        if (_bridge.Receive(body.ToString(), actualOrigin) is { } received)
        {
            Emit(new(_handle, _state.Id, _state.Generation, WebViewEventKind.Message,
                message.FrameInfo.Request.Url?.AbsoluteString, MessageName: received.Name,
                MessageJson: received.Json, MessageRequestId: received.Id));
        }
    }

    private void RetireDocument(WebViewError error)
    {
        _documentMarker = null;
        _identityCheck = false;
        _retirement = error;
        _bridge.Retire(error);
        foreach (var pending in _scripts.Values)
        {
            pending.TrySetException(new WebViewException(error, "The target document was retired."));
        }
    }

    private void ProcessTerminated()
    {
        if (_closed || _state.Recovery == WebViewRecovery.Recreate) return;
        var recovery = _state.Recovery == WebViewRecovery.Reload && _state.Loading
            ? WebViewRecovery.Recreate : WebViewRecovery.Reload;
        _state.ProcessIssue("WebKit content process terminated.", recovery, lostDocument: true);
        _scripts.Clear();
        _activeNavigation = null;
    }

    private void Emit(WebViewEvent value)
    {
        if (_closed) return;
        try
        {
            _changed(value);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceError(exception.ToString());
        }
    }

    private WebViewResult Snapshot(long request, string? json = null, bool undefined = false,
        WebViewFeatures? features = null) =>
        new(request, _state.Id, _state.Generation, json, undefined, _state.Url,
            _state.Ready ? View.Title : null, _state.Loading, View.CanGoBack, View.CanGoForward, features)
        { DocumentReady = _state.Ready, BridgeReady = _bridge.Ready, Recovery = _state.Recovery };

    internal Task<WebViewResult> ExecuteAsync(
        WebViewCommand command,
        CancellationToken cancellationToken
    )
    {
        AppleWebViewUi.VerifyThread();
        cancellationToken.ThrowIfCancellationRequested();
        if (_closed)
        {
            throw new WebViewException(WebViewError.Closed, "WebView is closed.");
        }

        var recovery = _state.Recovery;
        if ((recovery is WebViewRecovery.Recreate or WebViewRecovery.Reload) &&
            command.Operation is not (WebViewOperation.State or WebViewOperation.Features or WebViewOperation.ClearData) &&
            !(recovery == WebViewRecovery.Reload && command.Operation == WebViewOperation.Reload))
        {
            throw new WebViewException(WebViewError.ProcessFailed, "Recover the failed WebView before issuing this command.");
        }

        if (!Enum.IsDefined(command.Operation))
        {
            throw new WebViewException(WebViewError.Unsupported, "Unknown WebView operation.");
        }

        if (command.DocumentGeneration != 0 && command.DocumentGeneration != _state.Generation)
        {
            throw new WebViewException(
                WebViewError.NavigationChanged,
                "Command refers to a stale document."
            );
        }

        if (System.Text.Encoding.UTF8.GetByteCount(command.Text ?? "") > 2 * 1024 * 1024)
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
                            ScriptMessages: _messages is not null,
                            AppContentScheme: _content is not null
                        ) {
                            BackForward = true,
                            JavaScriptPromises = true,
                            PageCalls = _messages is not null,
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
                        "URL is outside the HTTP(S)/app-content navigation policy."
                    );
                }

                using (var url = new NSUrl(command.Text!))
                using (var nativeRequest = new NSUrlRequest(url))
                {
                    BeginNavigation(() => View.LoadRequest(nativeRequest), command.Text, command.NavigationRequestId, mayStayInDocument: true);
                }

                break;
            case WebViewOperation.LoadHtml:
                BeginNavigation(() => View.LoadHtmlString(command.Text ?? "", null!), "about:blank", command.NavigationRequestId);
                break;
            case WebViewOperation.Reload:
                BeginNavigation(View.Reload, _state.Url, command.NavigationRequestId);
                break;
            case WebViewOperation.Back:
                if (!View.CanGoBack)
                {
                    throw new WebViewException(
                        WebViewError.InvalidRequest,
                        "No back history entry."
                    );
                }

                var back = View.BackForwardList.BackItem;
                BeginNavigation(View.GoBack, back?.Url.AbsoluteString, command.NavigationRequestId, mayStayInDocument: true, history: back);
                break;
            case WebViewOperation.Forward:
                if (!View.CanGoForward)
                {
                    throw new WebViewException(
                        WebViewError.InvalidRequest,
                        "No forward history entry."
                    );
                }

                var forward = View.BackForwardList.ForwardItem;
                BeginNavigation(View.GoForward, forward?.Url.AbsoluteString, command.NavigationRequestId, mayStayInDocument: true, history: forward);
                break;
            case WebViewOperation.Stop:
                _activeNavigation = null;
                _state.Fail(WebViewError.NavigationStopped, "Navigation was stopped.");
                View.StopLoading();
                break;
            case WebViewOperation.EvaluateJavaScript:
                if (_state.Loading || !_state.Ready)
                {
                    throw new WebViewException(
                        WebViewError.NotReady,
                        "Wait for document load before evaluating JavaScript."
                    );
                }

                return Evaluate(request, command.Text ?? "undefined",
                    command.JavaScriptMode == WebViewJavaScriptMode.AwaitPromise, cancellationToken);
            case WebViewOperation.CallPage:
                if (_messages is null) throw new WebViewException(WebViewError.Unsupported, "Page messaging is disabled.");
                return CallPage(request, command, cancellationToken);
            case WebViewOperation.ClearData:
                return Clear(request, cancellationToken);
        }
        return Task.FromResult(Snapshot(request));
    }

    private Task<string?> StartScript(long request, string script, bool awaitPromise)
    {
        if (_scripts.Count >= 32)
        {
            throw new WebViewException(WebViewError.Busy, "At most 32 WebKit scripts may be pending.");
        }

        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _scripts.Add(request, completion);
        void Complete(NSObject? value, NSError? error)
        {
            if (!_scripts.Remove(request)) return;
            if (error is null) completion.TrySetResult(value?.ToString());
            else completion.TrySetException(new WebViewException(WebViewError.JavaScript, error.LocalizedDescription));
        }

        try
        {
            if (awaitPromise)
            {
                View.CallAsyncJavaScript(script, null, null, WKContentWorld.Page, (value, error) => Complete(value, error));
            }
            else
            {
                View.EvaluateJavaScript(script, (value, error) => Complete(value, error));
            }
        }
        catch
        {
            _scripts.Remove(request);
            throw;
        }
        return completion.Task;
    }

    private async Task<WebViewResult> Evaluate(long request, string script, bool awaitPromise,
        CancellationToken cancellationToken)
    {
        var generation = _state.Generation;
        var result = await AwaitResult(StartScript(request,
            WebViewScripts.Evaluate(script, awaitPromise, stringify: true, documentMarker: _documentMarker), awaitPromise), cancellationToken);
        VerifyDocument(generation);
        var value = WebViewScripts.ReadResult(result);
        return Snapshot(request, value.Json, value.Undefined);
    }

    private async Task<WebViewResult> CallPage(long request, WebViewCommand command, CancellationToken cancellationToken)
    {
        var generation = _state.Generation;
        var value = await _bridge.CallAsync(request, command,
            async script => await StartScript(request, $"String({script})", awaitPromise: false) == "true", cancellationToken);
        VerifyDocument(generation);
        return Snapshot(request, value.Json, value.Undefined);
    }

    private void VerifyDocument(long generation)
    {
        if (_closed) throw new WebViewException(WebViewError.Closed, "WebView was closed.");
        if (generation != _state.Generation) throw new WebViewException(_retirement, "The target document was retired.");
    }

    private Task<WebViewResult> Clear(long request, CancellationToken cancellationToken)
    {
        if (_profileDeletes.Count >= 16)
        {
            throw new WebViewException(WebViewError.Busy, "At most 16 profile deletions may be pending.");
        }
        var completion = new TaskCompletionSource<WebViewResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var accepted = Snapshot(request);
        _profileDeletes.Add(request, completion);
        try
        {
            _store.RemoveDataOfTypes(WKWebsiteDataStore.AllWebsiteDataTypes, NSDate.DistantPast, () =>
            {
                if (_profileDeletes.Remove(request)) completion.TrySetResult(accepted);
                if (_disposeStoreWhenIdle && _profileDeletes.Count == 0)
                {
                    _disposeStoreWhenIdle = false;
                    _store.Dispose();
                }
            });
        }
        catch
        {
            _profileDeletes.Remove(request);
            throw;
        }
        return AwaitResult(completion.Task, cancellationToken);
    }

    private async Task<T> AwaitResult<T>(Task<T> execution, CancellationToken cancellationToken)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        try
        {
            return await execution.WaitAsync(TimeSpan.FromSeconds(30), wait.Token);
        }
        catch (TimeoutException)
        {
            throw new WebViewException(WebViewError.Timeout, "WebKit command exceeded 30 seconds.");
        }
        catch (OperationCanceledException) when (_closed && !cancellationToken.IsCancellationRequested)
        {
            throw new WebViewException(WebViewError.Closed, "WebView was closed.");
        }
        finally
        {
            if (!execution.IsCompletedSuccessfully) WebViewScripts.ObserveFault(execution);
        }
    }

    internal void Close()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        _lifetime.Cancel();
        RetireDocument(WebViewError.Closed);
        foreach (var observation in _observations) observation.Dispose();
        _observations.Clear();
        View.StopLoading();
        _content?.Close();
        if (_messages is not null)
        {
            _configuration.UserContentController.RemoveScriptMessageHandler("doroti");
        }

        View.NavigationDelegate = null!;
        View.UIDelegate = null!;
    }

    public void Dispose()
    {
        Close();
        _navigation.Dispose();
        _ui.Dispose();
        _messages?.Dispose();
        _content?.Dispose();
        _configuration.Dispose();
        _recentNavigations.Clear();
        _scripts.Clear();
        _lifetime.Dispose();
        if (_options.Profile == WebViewProfile.Ephemeral)
        {
            if (_profileDeletes.Count == 0) _store.Dispose();
            else _disposeStoreWhenIdle = true;
        }
    }
}
#endif
