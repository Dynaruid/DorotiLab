#if ANDROID
using Android.Content;
using Android.Graphics;
using Android.Webkit;
using AndroidX.WebKit;
using Doroti.Ui;
using System.Text;
using System.Text.Json;
using NativePage = AndroidX.WebKit.Page;
using NativeWebView = Android.Webkit.WebView;

namespace Doroti.Host.Maui;

/// <summary>SDK commands for the native instance owned by AndroidPlatformViewHost.</summary>
internal sealed class AndroidWebViewSession : IAsyncDisposable
{
    private const string ContentOrigin = "https://appassets.androidplatform.net";
    private const string PrivatePrefix = "doroti-transient-v1-";
    private static bool _cleanedProfiles;
    private readonly PlatformViewHandle _handle;
    private readonly WebViewOptions _options;
    private readonly Action<WebViewEvent> _changed;
    private readonly Dictionary<string, byte[]> _content;
    private readonly Client _client;
    private readonly Chrome _chrome = new();
    private readonly Messages? _messages;
    private readonly string? _privateProfile;
    private readonly IProfile? _profile;
    private readonly CancellationTokenSource _closedToken = new();
    private CancellationTokenSource _documentToken = new();
    private readonly WebViewNavigation _navigation;
    private readonly WebViewPageBridge _bridge;
    private readonly NativeNavigationListener? _nativeNavigation;
    private readonly List<(long Id, string? Url)> _issued = [];
    private long _request;
    private int _pending;
    private bool _closed, _failed, _disposed;
    private Task? _disposal;
    private string? _expectedUrl;
    private WebViewError _documentRetirement = WebViewError.NavigationChanged;
    private Navigation? _activeNativeNavigation;
    private NativePage? _committedPage;
    private bool _legacyStarted;
    private bool _legacyProbePending;
    private bool _legacyProbeAgain;
    private bool _legacyCanStayInDocument;
    private string? _legacyMarker;
    internal NativeWebView View { get; }

    internal static WebViewOptions Parse(string parameters)
    {
        if (
            parameters.StartsWith("doroti-webview:", StringComparison.Ordinal)
            && !parameters.StartsWith(WebViewOptions.Prefix, StringComparison.Ordinal)
        )
        {
            throw new WebViewException(
                WebViewError.Unsupported,
                "Unknown WebView creation protocol."
            );
        }

        var options = parameters.StartsWith(WebViewOptions.Prefix, StringComparison.Ordinal)
            ? JsonSerializer.Deserialize(
                parameters[WebViewOptions.Prefix.Length..],
                WebViewJsonContext.Default.WebViewOptions
            )
                ?? throw new WebViewException(
                    WebViewError.InvalidRequest,
                    "Missing WebView settings."
                )
            : new WebViewOptions(Html: parameters, Profile: WebViewProfile.SharedPersistent);
        options.Validate();
        return options;
    }

    internal static async Task<Dictionary<string, byte[]>> LoadContent(
        WebViewOptions options,
        IApplicationResourceHostCapability? resources,
        CancellationToken token
    )
    {
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long total = 0;
        foreach (var (path, route) in options.Resources ?? [])
        {
            var resourceHost =
                resources
                ?? throw new WebViewException(
                    WebViewError.Unsupported,
                    "Application resources are unavailable."
                );
            var entry =
                resourceHost.Resources.SingleOrDefault(item => item.Key == route.ResourceKey)
                ?? throw new WebViewException(
                    WebViewError.InvalidRequest,
                    "Resource is not in the application manifest: " + route.ResourceKey
                );
            if (entry.Length > 8 * 1024 * 1024 || (total += entry.Length) > 64 * 1024 * 1024)
            {
                throw new WebViewException(
                    WebViewError.InvalidRequest,
                    "App content exceeds 8 MiB per resource or 64 MiB per view."
                );
            }

            var bytes = await resourceHost.LoadAsync(route.ResourceKey, token);
            if (bytes.Length != entry.Length)
            {
                throw new WebViewException(
                    WebViewError.InvalidRequest,
                    "Resource length differs from manifest."
                );
            }

            result.Add(path, bytes.ToArray());
        }
        return result;
    }

    internal AndroidWebViewSession(
        Context context,
        PlatformViewHandle handle,
        WebViewOptions options,
        Dictionary<string, byte[]> content,
        Action<WebViewEvent> changed
    )
    {
        _handle = handle;
        _options = options;
        _content = content;
        _changed = changed;
        _navigation = new(handle, Emit);
        _bridge = new(() => _navigation.Emit(WebViewEventKind.BridgeReady));
        _navigation.DocumentRetired += RetireDocument;
        var multiProfile = WebViewFeature.IsFeatureSupported(WebViewFeature.MultiProfile);
        if (options.Profile == WebViewProfile.Ephemeral && (!multiProfile || !CanClear))
        {
            throw new WebViewException(
                WebViewError.Unsupported,
                "Transient profiles require provider isolation and acknowledged data deletion. Explicitly select SharedPersistent."
            );
        }

        if (
            options.MessageOrigins is { Length: > 0 }
            && !WebViewFeature.IsFeatureSupported(WebViewFeature.WebMessageListener)
        )
        {
            throw new WebViewException(
                WebViewError.Unsupported,
                "Provider has no origin-aware main-frame message listener."
            );
        }
        // Transient profiles may use disk. Delete abandoned Doroti-owned profiles
        // once per process, before any view in this process acquires a profile.
        if (multiProfile && !_cleanedProfiles)
        {
            var store =
                IProfileStore.Instance
                ?? throw new WebViewException(
                    WebViewError.Unsupported,
                    "Profile store unavailable."
                );
            foreach (var name in store.AllProfileNames ?? [])
            {
                if (name.StartsWith(PrivatePrefix, StringComparison.Ordinal))
                {
                    store.DeleteProfile(name);
                }
            }

            _cleanedProfiles = true;
        }
        View = new NativeWebView(context);
        _client = new Client(this);
        try
        {
            if (options.Profile == WebViewProfile.Ephemeral)
            {
                _privateProfile = PrivatePrefix + Guid.NewGuid().ToString("N");
                WebViewCompat.SetProfile(View, _privateProfile);
            }
            if (multiProfile)
            {
                _profile = WebViewCompat.GetProfile(View);
            }

            View.Settings.JavaScriptEnabled = true;
            View.Settings.DomStorageEnabled = true;
            View.Settings.AllowFileAccess = false;
            View.Settings.AllowContentAccess = false;
            View.Settings.MixedContentMode = MixedContentHandling.NeverAllow;
            View.Settings.JavaScriptCanOpenWindowsAutomatically = false;
            View.Settings.SetSupportMultipleWindows(true);
            View.Settings.MediaPlaybackRequiresUserGesture = true;
            View.SetWebViewClient(_client);
            View.SetWebChromeClient(_chrome);
            if (WebViewFeature.IsFeatureSupported(WebViewFeature.NavigationListener))
            {
                _nativeNavigation = new NativeNavigationListener(this);
                WebViewCompat.AddNavigationListener(View, _nativeNavigation);
            }
            if (options.MessageOrigins is { Length: > 0 } origins)
            {
                _messages = new Messages(this);
                WebViewCompat.AddWebMessageListener(
                    View,
                    "dorotiNative",
                    origins.Select(MapOrigin).ToArray(),
                    _messages
                );
            }
            // Do not queue a synthetic blank load before the caller's first URI.
            // Older Chromium can finish that cancelled blank load with the new
            // URL/title already active and omit the new document's finish callback.
            if (options.Html is { } html)
            {
                NavigateHtml(html);
            }

            Android.Util.Log.Info(
                "DorotiWebView",
                $"provider={WebViewCompat.GetCurrentWebViewPackage(context)?.VersionName} multiProfile={multiProfile} profile={options.Profile} clear={CanClear} navigationListener={_nativeNavigation is not null}"
            );
        }
        catch
        {
            DestroyNative();
            View.Dispose();
            throw;
        }
    }

    private static string MapOrigin(string origin) =>
        origin == "doroti-app://content" ? ContentOrigin : origin;

    private static string MapUrl(string url) =>
        url.StartsWith("doroti-app://content/", StringComparison.Ordinal)
            ? ContentOrigin + url["doroti-app://content".Length..]
            : url;

    private string? PublicUrl(string? url) =>
        _content.Count > 0 && url?.StartsWith(ContentOrigin + "/", StringComparison.Ordinal) == true
            ? "doroti-app://content" + url[ContentOrigin.Length..]
            : url;

    private bool Allows(string? url)
    {
        if (url == "about:blank")
        {
            return true;
        }

        if (
            !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("https" or "http")
            || !string.IsNullOrEmpty(uri.UserInfo)
        )
        {
            return false;
        }

        if (uri.GetLeftPart(UriPartial.Authority) == ContentOrigin)
        {
            return _content.Count > 0;
        }

        return _options.AllowedOrigins is not { } allowed
            || allowed.Contains(uri.GetLeftPart(UriPartial.Authority), StringComparer.Ordinal);
    }

    private bool CanClear => WebViewFeature.IsFeatureSupported(WebViewFeature.DeleteBrowsingData);

    private void RetireDocument(WebViewError error)
    {
        _documentRetirement = error;
        _bridge.Retire(error);
        _documentToken.Cancel();
        _documentToken.Dispose();
        _documentToken = new();
    }

    private void Navigate(string? url, Action issue, long request = 0, bool canStayInDocument = false)
    {
        ResetNavigationObservations(url);
        var id = _navigation.Begin(PublicUrl(url), request);
        _legacyCanStayInDocument = canStayInDocument;
        _issued.Add((id, url));
        if (_issued.Count > 32) _issued.RemoveAt(0);
        try
        {
            issue();
        }
        catch (Exception error)
        {
            _issued.RemoveAll(item => item.Id == id);
            _navigation.Fail(WebViewError.NavigationFailed, error.Message);
            throw;
        }
    }

    private void ResetNavigationObservations(string? url)
    {
        _activeNativeNavigation = null;
        _committedPage = null;
        _legacyStarted = false;
        _legacyProbePending = false;
        _legacyProbeAgain = false;
        _legacyCanStayInDocument = false;
        _expectedUrl = url;
    }

    private void NavigateHtml(string html, long request = 0) =>
        Navigate("about:blank", () => View.LoadDataWithBaseURL("about:blank", html, "text/html", "UTF-8", null), request);

    private static bool Matches(string? expected, string? actual) =>
        expected == actual || (Uri.TryCreate(expected, UriKind.Absolute, out var target) &&
            Uri.TryCreate(actual, UriKind.Absolute, out var source) && target.AbsoluteUri == source.AbsoluteUri);

    private bool AcceptStart(string? url, bool initiatedByPage)
    {
        var index = initiatedByPage ? -1 : _issued.FindIndex(item =>
            item.Url is null || Matches(item.Url, url) || item.Url == "about:blank" &&
                url?.StartsWith("data:text/html", StringComparison.Ordinal) == true);
        if (index >= 0)
        {
            var issued = _issued[index];
            _issued.RemoveAt(index);
            if (!_navigation.Loading || issued.Id != _navigation.Id)
            {
                return false;
            }
        }
        else
        {
            if (_issued.Any(item => item.Id == _navigation.Id && _navigation.Loading))
            {
                return false;
            }
            if (!_navigation.Loading || !_legacyStarted || initiatedByPage)
            {
                ResetNavigationObservations(url);
                _navigation.Begin(PublicUrl(url));
            }
        }
        _expectedUrl = url;
        return true;
    }

    private bool Available => !_closed && !_failed;

    private void NativeStarted(Navigation navigation)
    {
        if (!Available || !AcceptStart(navigation.Url, navigation.WasInitiatedByPage())) return;
        _activeNativeNavigation = navigation;
        TraceNavigation("native-started", navigation.Url, navigation);
    }

    private void NativeCompleted(Navigation navigation)
    {
        if (!Available) return;
        if (!_navigation.Loading || !Equals(_activeNativeNavigation, navigation))
        {
            TraceNavigation("native-ignored-completion", navigation.Url, navigation);
            return;
        }
        _activeNativeNavigation = null;
        _expectedUrl = navigation.Url;
        TraceNavigation("native-completed", navigation.Url, navigation);
        if (!navigation.DidCommit() || navigation.DidCommitErrorPage())
        {
            if (navigation.DidCommitErrorPage()) _navigation.Commit(PublicUrl(navigation.Url));
            var description = WebViewFeature.IsFeatureSupported(WebViewFeature.NavigationGetWebResourceError)
                ? navigation.WebResourceError?.Description?.ToString()
                : null;
            _navigation.Fail(WebViewError.NavigationFailed, description ?? "Android WebView navigation failed.");
            return;
        }

        if (navigation.IsSameDocument)
        {
            _navigation.Complete(PublicUrl(navigation.Url));
            return;
        }

        _committedPage = navigation.Page;
        _navigation.Commit(PublicUrl(navigation.Url));
        // A cached page is already loaded and will not emit a new PageLoadEvent.
        ProbeDocument(navigation.Url);
    }

    private sealed class NativeNavigationListener(AndroidWebViewSession owner)
        : Java.Lang.Object, INavigationListener
    {
        public void OnNavigationStarted(Navigation? navigation)
        {
            if (navigation is not null) owner.NativeStarted(navigation);
        }
        public void OnNavigationRedirected(Navigation? navigation)
        {
            if (navigation is not null && Equals(owner._activeNativeNavigation, navigation))
            {
                owner._expectedUrl = navigation.Url;
            }
        }
        public void OnNavigationCompleted(Navigation? navigation)
        {
            if (navigation is not null) owner.NativeCompleted(navigation);
        }
        public void OnPageLoadEvent(NativePage? page)
        {
            if (page is not null && owner.Available && owner._navigation.Loading &&
                Equals(owner._committedPage, page))
            {
                owner.Complete(page.Url);
            }
        }
    }

    private void Complete(string? url, string? marker = null)
    {
        _legacyMarker = marker ?? Guid.NewGuid().ToString("N");
        var script = $"window.__dorotiWebViewMarker = {WebViewScripts.Quote(_legacyMarker)};";
        if (_messages is not null &&
            Uri.TryCreate(View.Url, UriKind.Absolute, out var source) &&
            _options.MessageOrigins?.Select(MapOrigin).Contains(source.GetLeftPart(UriPartial.Authority), StringComparer.Ordinal) == true)
        {
            script += _bridge.Install(_navigation.Generation, source.GetLeftPart(UriPartial.Authority),
                "message => window.dorotiNative.postMessage(JSON.stringify(message))");
        }
        View.EvaluateJavascript(script, null);
        _navigation.Complete(PublicUrl(url ?? View.Url));
    }

    private void ProbeDocument(string? url)
    {
        if (_legacyProbePending)
        {
            _legacyProbeAgain = true;
            return;
        }
        var id = _navigation.Id;
        _legacyProbePending = true;
        var marker = Guid.NewGuid().ToString("N");
        var previous = _nativeNavigation is null && _legacyMarker is { } last
            ? WebViewScripts.Quote(last) : "null";
        var script = $$"""
            (() => {
                if (document.readyState !== "complete" || location.protocol === "chrome-error:") return false;
                if ({{previous}} !== null && {{previous}} === window.__dorotiWebViewMarker) return false;
                window.__dorotiWebViewMarker = {{WebViewScripts.Quote(marker)}};
                return true;
            })()
            """;
        var callback = new ValueCallback(value =>
        {
            if (!Available || id != _navigation.Id) return;
            _legacyProbePending = false;
            var probeAgain = _legacyProbeAgain;
            _legacyProbeAgain = false;
            if (!_navigation.Loading || !Matches(url, _expectedUrl)) return;
            if (value != "true")
            {
                if (probeAgain) ProbeDocument(url);
                return;
            }
            _navigation.Commit(PublicUrl(url));
            Complete(url, marker);
        });
        View.EvaluateJavascript(script, callback);
    }

    private void Emit(WebViewEvent value)
    {
        if (_closed) return;
        if (value.Kind is WebViewEventKind.Completed or WebViewEventKind.Failed)
        {
            TraceNavigation(value.Kind.ToString(), value.Url, failure: value.FailureCode);
        }
        try
        {
            _changed(value);
        }
        catch (Exception error)
        {
            Android.Util.Log.Error("DorotiWebView", error.ToString());
        }
    }

    private void Verify()
    {
        AndroidPlatformViewDispatcher.VerifyThread();
        if (_closed)
        {
            throw new WebViewException(WebViewError.Closed, "WebView is closed.");
        }

        if (_failed)
        {
            throw new WebViewException(
                WebViewError.ProcessFailed,
                "Renderer terminated; recreate the controller. Document state is not recovered."
            );
        }
    }

    private WebViewResult Snapshot(
        long request,
        string? json = null,
        bool undefined = false,
        WebViewFeatures? features = null
    )
    {
        return new(
            request,
            _navigation.Id,
            _navigation.Generation,
            json,
            undefined,
            Available ? PublicUrl(View.Url) : _navigation.Url,
            Available ? View.Title : null,
            _navigation.Loading,
            Available && View.CanGoBack(),
            Available && View.CanGoForward(),
            features
        ) { DocumentReady = _navigation.Ready, BridgeReady = _bridge.Ready, Recovery = _navigation.Recovery };
    }

    internal Task<WebViewResult> ExecuteAsync(WebViewCommand command, CancellationToken token)
    {
        AndroidPlatformViewDispatcher.VerifyThread();
        token.ThrowIfCancellationRequested();
        if (_closed || _failed && command.Operation is not (WebViewOperation.State or WebViewOperation.Features))
        {
            Verify();
        }
        if (!Enum.IsDefined(command.Operation))
        {
            throw new WebViewException(WebViewError.Unsupported, "Unknown WebView operation.");
        }

        if (command.DocumentGeneration != 0 && command.DocumentGeneration != _navigation.Generation)
        {
            throw new WebViewException(
                WebViewError.NavigationChanged,
                "Command belongs to an old document."
            );
        }

        if (Encoding.UTF8.GetByteCount(command.Text ?? "") > 2 * 1024 * 1024)
        {
            throw new WebViewException(WebViewError.InvalidRequest, "Command exceeds 2 MiB.");
        }

        var request = ++_request;
        switch (command.Operation)
        {
            case WebViewOperation.Features:
                return Task.FromResult(
                    Snapshot(
                        request,
                        features: new(
                            true,
                            true,
                            WebViewFeature.IsFeatureSupported(WebViewFeature.MultiProfile)
                                && CanClear,
                            true,
                            CanClear,
                            ScriptMessages: _messages is not null,
                            AppContentScheme: _content.Count > 0
                        ) { BackForward = true, PageCalls = _messages is not null }
                    )
                );
            case WebViewOperation.State:
                break;
            case WebViewOperation.Navigate:
                var url = MapUrl(command.Text ?? "");
                if (!Allows(url) || url == "about:blank")
                {
                    throw new WebViewException(
                        WebViewError.InvalidRequest,
                        "URL rejected by navigation policy."
                    );
                }

                Navigate(url, () => View.LoadUrl(url), command.NavigationRequestId, canStayInDocument: true);
                break;
            case WebViewOperation.LoadHtml:
                NavigateHtml(command.Text ?? "", command.NavigationRequestId);
                break;
            case WebViewOperation.Reload:
                if (_navigation.Generation == 0)
                {
                    throw new WebViewException(
                        WebViewError.NotReady,
                        "Load a document before reloading."
                    );
                }

                Navigate(View.Url, View.Reload, command.NavigationRequestId);
                break;
            case WebViewOperation.Stop:
                ResetNavigationObservations(null);
                _navigation.Fail(WebViewError.NavigationStopped, "Navigation was stopped.");
                View.StopLoading();
                break;
            case WebViewOperation.Back:
                if (!View.CanGoBack())
                {
                    throw new WebViewException(
                        WebViewError.InvalidRequest,
                        "No back history entry."
                    );
                }

                var back = View.CopyBackForwardList();
                Navigate(back.GetItemAtIndex(back.CurrentIndex - 1)?.Url, View.GoBack,
                    command.NavigationRequestId, canStayInDocument: true);
                break;
            case WebViewOperation.Forward:
                if (!View.CanGoForward())
                {
                    throw new WebViewException(
                        WebViewError.InvalidRequest,
                        "No forward history entry."
                    );
                }

                var forward = View.CopyBackForwardList();
                Navigate(forward.GetItemAtIndex(forward.CurrentIndex + 1)?.Url, View.GoForward,
                    command.NavigationRequestId, canStayInDocument: true);
                break;
            case WebViewOperation.EvaluateJavaScript:
                if (_navigation.Loading || !_navigation.Ready)
                {
                    throw new WebViewException(
                        WebViewError.NotReady,
                        "Load a document and wait for completion."
                    );
                }

                if (command.JavaScriptMode == WebViewJavaScriptMode.AwaitPromise)
                {
                    throw new WebViewException(WebViewError.Unsupported, "Android WebView evaluates immediate JavaScript results.");
                }
                return Evaluate(request, command.Text ?? "undefined", token);
            case WebViewOperation.CallPage:
                if (_messages is null) throw new WebViewException(WebViewError.Unsupported, "Page messaging is disabled.");
                return CallPage(request, command, token);
            case WebViewOperation.ClearData:
                return ClearData(request, token);
        }
        return Task.FromResult(Snapshot(request));
    }

    private sealed class ValueCallback(Action<string?> completed) : Java.Lang.Object, IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value) => completed(value?.ToString());
    }

    private Task<string?> StartScript(string script)
    {
        if (_pending >= 16)
        {
            throw new WebViewException(WebViewError.Busy, "At most 16 native operations may be pending.");
        }

        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var callback = new ValueCallback(value =>
        {
            if (completion.TrySetResult(value)) Interlocked.Decrement(ref _pending);
        });
        Interlocked.Increment(ref _pending);
        try
        {
            View.EvaluateJavascript(script, callback);
        }
        catch
        {
            Interlocked.Decrement(ref _pending);
            callback.Dispose();
            throw;
        }
        _ = completion.Task.ContinueWith(_ => callback.Dispose(), TaskScheduler.Default);
        return completion.Task;
    }

    private async Task<WebViewResult> Evaluate(long request, string script, CancellationToken token)
    {
        var generation = _navigation.Generation;
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(token, _closedToken.Token, _documentToken.Token);
        wait.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            var result = await StartScript(WebViewScripts.Evaluate(script, documentMarker: _legacyMarker)).WaitAsync(wait.Token);
            Verify();
            if (generation != _navigation.Generation)
            {
                throw new WebViewException(_documentRetirement, "The target document was retired.");
            }
            var value = WebViewScripts.ReadResult(result);
            return Snapshot(request, value.Json, value.Undefined);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new WebViewException(_closed ? WebViewError.Closed
                    : generation != _navigation.Generation ? _documentRetirement : WebViewError.Timeout,
                "Evaluation invalidated or timed out.");
        }
    }

    private async Task<WebViewResult> CallPage(long request, WebViewCommand command, CancellationToken token)
    {
        var generation = _navigation.Generation;
        var value = await _bridge.CallAsync(request, command, async script => await StartScript(script) == "true", token);
        Verify();
        if (generation != _navigation.Generation)
        {
            throw new WebViewException(_documentRetirement, "The target document was retired.");
        }
        return Snapshot(request, value.Json, value.Undefined);
    }

    private async Task<WebViewResult> ClearData(long request, CancellationToken token)
    {
        if (!CanClear)
        {
            throw new WebViewException(
                WebViewError.Unsupported,
                "Provider cannot acknowledge complete browsing-data deletion."
            );
        }

        if (_pending >= 16)
        {
            throw new WebViewException(WebViewError.Busy, "Too many pending operations.");
        }

        var completion = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var callback = new Java.Lang.Runnable(() =>
        {
            Interlocked.Decrement(ref _pending);
            completion.TrySetResult();
        });
        Interlocked.Increment(ref _pending);
        try
        {
            WebStorageCompat.DeleteBrowsingData(
                _profile?.WebStorage ?? WebStorage.Instance,
                callback
            );
        }
        catch
        {
            Interlocked.Decrement(ref _pending);
            callback.Dispose();
            throw;
        }
        _ = completion.Task.ContinueWith(_ => callback.Dispose(), TaskScheduler.Default);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            token,
            _closedToken.Token
        );
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        await completion.Task.WaitAsync(timeout.Token);
        return Snapshot(request);
    }

    private sealed class Client(AndroidWebViewSession owner) : WebViewClient
    {
        public override bool ShouldOverrideUrlLoading(NativeWebView? view, IWebResourceRequest? request)
        {
            var url = request?.Url?.ToString();
            if (!owner.Available || !owner.Allows(url))
            {
                if (owner._nativeNavigation is null && request is { IsForMainFrame: true, IsRedirect: true } &&
                    owner._legacyStarted)
                {
                    owner._navigation.Fail(WebViewError.NavigationFailed, "Redirect rejected by policy.");
                }
                return true;
            }
            if (owner._nativeNavigation is null && owner._legacyStarted &&
                request is { IsForMainFrame: true, IsRedirect: true } && owner._navigation.Loading)
            {
                owner._expectedUrl = url;
            }
            return false;
        }

        public override void OnPageStarted(NativeWebView? view, string? url, Bitmap? favicon)
        {
            if (!owner.Available) return;
            owner.TraceNavigation("started", url);
            if (owner._nativeNavigation is not null) return;
            if (!owner.Allows(url))
            {
                owner.View.StopLoading();
                owner._navigation.Fail(WebViewError.NavigationFailed, "Navigation rejected.");
                return;
            }
            if (owner.AcceptStart(url, initiatedByPage: false)) owner._legacyStarted = true;
        }

        public override void DoUpdateVisitedHistory(NativeWebView? view, string? url, bool isReload)
        {
            if (!owner.Available || owner._nativeNavigation is not null) return;
            if (!owner._navigation.Loading)
            {
                if (owner._navigation.Ready) owner._navigation.Observe(owner.PublicUrl(url));
                return;
            }

            if (isReload || owner._legacyStarted || !owner._legacyCanStayInDocument ||
                !owner._navigation.Ready || !Matches(owner._expectedUrl, url) ||
                owner._navigation.Url is not { } previous || url is null ||
                previous.Split('#')[0] != owner.PublicUrl(url)?.Split('#')[0] || previous == owner.PublicUrl(url))
            {
                return;
            }
            owner._issued.RemoveAll(item => item.Id == owner._navigation.Id);
            owner._navigation.Complete(owner.PublicUrl(url));
        }

        public override void OnPageCommitVisible(NativeWebView? view, string? url)
        {
            if (owner.Available && owner._nativeNavigation is null && owner._navigation.Loading &&
                owner._legacyStarted && Matches(owner._expectedUrl, url) && Matches(owner.View.Url, url))
            {
                owner._navigation.Commit(owner.PublicUrl(url));
            }
        }

        public override void OnPageFinished(NativeWebView? view, string? url)
        {
            if (!owner.Available) return;
            owner.TraceNavigation("finished", url);
            if (owner._navigation.Loading && Matches(owner._expectedUrl, url) &&
                (owner._nativeNavigation is null ? owner._legacyStarted : owner._navigation.Committed))
            {
                owner.ProbeDocument(url);
            }
        }

        public override void OnReceivedError(NativeWebView? view, IWebResourceRequest? request, WebResourceError? error)
        {
            if (request?.IsForMainFrame == true)
            {
                owner.LegacyError(request.Url?.ToString(), error?.Description?.ToString());
            }
        }

        public override void OnReceivedSslError(NativeWebView? view, SslErrorHandler? handler, Android.Net.Http.SslError? error)
        {
            // Keep the platform's certificate rejection. The main-frame terminal signal
            // is the identified navigation failure or the main-frame WebResourceError.
            handler?.Cancel();
        }

        public override bool OnRenderProcessGone(NativeWebView? view, RenderProcessGoneDetail? detail)
        {
            if (owner._closed || owner._failed) return true;
            owner._failed = true;
            owner._navigation.ProcessIssue("Android WebView renderer terminated.", WebViewRecovery.Recreate, lostDocument: true);
            owner.View.Visibility = Android.Views.ViewStates.Invisible;
            return true;
        }

        public override WebResourceResponse? ShouldInterceptRequest(
            NativeWebView? view,
            IWebResourceRequest? request
        ) => owner.Resource(request);
    }

    private void LegacyError(string? url, string? message)
    {
        if (!Available || _nativeNavigation is not null || !_legacyStarted ||
            !_navigation.Loading || !Matches(_expectedUrl, url))
        {
            return;
        }

        var id = _navigation.Id;
        // WebViewClient supplies no navigation identity on older providers. Let
        // newer start/commit callbacks move the state before accepting an error.
        View.Post(() =>
        {
            if (Available && _navigation.Id == id && _navigation.Loading &&
                !_navigation.Committed && Matches(_expectedUrl, url) &&
                (Matches(View.Url, url) || Matches(View.OriginalUrl, url) || View.Progress == 100))
            {
                _navigation.Fail(WebViewError.NavigationFailed, message);
            }
        });
    }

    private void TraceNavigation(string kind, string? url, Navigation? native = null, WebViewError? failure = null)
    {
        if (
            Available
            && Environment.GetEnvironmentVariable("DOROTI_ANDROID_WEBVIEW_EVIDENCE") is not null
        )
        {
            Android.Util.Log.Info(
                "DorotiWebView",
                $"{kind} instance={_handle.InstanceId} navigation={_navigation.Id} request={_navigation.RequestId} " +
                $"document={_navigation.Generation} native={native?.GetHashCode()} failure={failure} " +
                $"url={url} expected={_expectedUrl} progress={View.Progress}"
            );
        }
    }

    private sealed class Chrome : WebChromeClient
    {
        public override void OnPermissionRequest(PermissionRequest? request) => request?.Deny();

        public override bool OnCreateWindow(
            NativeWebView? view,
            bool isDialog,
            bool isUserGesture,
            Android.OS.Message? resultMsg
        ) => false;

        public override bool OnShowFileChooser(
            NativeWebView? webView,
            IValueCallback? filePathCallback,
            FileChooserParams? fileChooserParams
        )
        {
            filePathCallback?.OnReceiveValue(null);
            return true;
        }

        public override void OnGeolocationPermissionsShowPrompt(
            string? origin,
            GeolocationPermissions.ICallback? callback
        ) => callback?.Invoke(origin, false, false);
    }

    private sealed class Messages(AndroidWebViewSession owner)
        : Java.Lang.Object,
            WebViewCompat.IWebMessageListener
    {
        public void OnPostMessage(
            NativeWebView? view,
            WebMessageCompat? message,
            Android.Net.Uri? origin,
            bool mainFrame,
            JavaScriptReplyProxy? reply
        )
        {
            if (!owner.Available || !mainFrame || origin?.ToString() is not { } source ||
                message?.Data is not { } text || owner._bridge.Receive(text, source) is not { } received)
            {
                return;
            }
            owner.Emit(new(owner._handle, owner._navigation.Id, owner._navigation.Generation,
                WebViewEventKind.Message, owner.PublicUrl(owner.View.Url), MessageName: received.Name,
                MessageJson: received.Json, MessageRequestId: received.Id));
        }
    }

    private WebResourceResponse? Resource(IWebResourceRequest? request)
    {
        if (
            !Uri.TryCreate(request?.Url?.ToString(), UriKind.Absolute, out var uri)
            || uri.Host != "appassets.androidplatform.net"
        )
        {
            return null;
        }

        WebResourceResponse Response(
            int status,
            string reason,
            byte[] bytes,
            int start,
            int count,
            IDictionary<string, string> headers,
            string mime = "text/plain"
        ) =>
            new(
                mime,
                "UTF-8",
                status,
                reason,
                headers,
                new MemoryStream(bytes, start, count, writable: false)
            );
        if (
            _closed
            || uri.Scheme != "https"
            || !uri.IsDefaultPort
            || uri.UserInfo.Length != 0
            || uri.AbsolutePath.Contains('%')
            || !_content.TryGetValue(uri.AbsolutePath, out var bytes)
            || _options.Resources?.TryGetValue(uri.AbsolutePath, out var route) != true
            || route is null
            || request?.Method is not ("GET" or "HEAD")
        )
        {
            return Response(404, "Not Found", [], 0, 0, new Dictionary<string, string>());
        }

        var headers = new Dictionary<string, string>
        {
            ["Cache-Control"] = "no-store",
            ["Accept-Ranges"] = "bytes",
            ["X-Content-Type-Options"] = "nosniff",
        };
        var start = 0;
        var end = bytes.Length - 1;
        var status = 200;
        var range = request
            .RequestHeaders?.FirstOrDefault(pair =>
                pair.Key.Equals("Range", StringComparison.OrdinalIgnoreCase)
            )
            .Value;
        if (range is not null)
        {
            var parts = range.StartsWith("bytes=", StringComparison.Ordinal)
                ? range[6..].Split('-')
                : [];
            var valid = parts.Length == 2 && !range.Contains(',');
            if (valid && parts[0].Length == 0)
            {
                valid = int.TryParse(parts[1], out var suffix) && suffix > 0;
                if (valid)
                {
                    start = Math.Max(0, bytes.Length - suffix);
                }
            }
            else if (valid)
            {
                valid = int.TryParse(parts[0], out start) && start >= 0;
                if (valid && parts[1].Length > 0)
                {
                    valid = int.TryParse(parts[1], out end);
                }
                end = Math.Min(end, bytes.Length - 1);
            }
            if (!valid || start > end || start >= bytes.Length)
            {
                return Response(
                    416,
                    "Range Not Satisfiable",
                    [],
                    0,
                    0,
                    new Dictionary<string, string> { ["Content-Range"] = $"bytes */{bytes.Length}" }
                );
            }

            status = 206;
            headers["Content-Range"] = $"bytes {start}-{end}/{bytes.Length}";
        }
        var length = Math.Max(0, end - start + 1);
        headers["Content-Length"] = length.ToString(
            System.Globalization.CultureInfo.InvariantCulture
        );
        return Response(
            status,
            status == 206 ? "Partial Content" : "OK",
            bytes,
            start,
            request.Method == "HEAD" ? 0 : length,
            headers,
            route.MimeType
        );
    }

    internal void CloseCommands()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        _closedToken.Cancel();
        _documentToken.Cancel();
        _bridge.Retire(WebViewError.Closed);
        if (_nativeNavigation is not null)
        {
            WebViewCompat.RemoveNavigationListener(View, _nativeNavigation);
        }
        if (_messages is not null)
        {
            WebViewCompat.RemoveWebMessageListener(View, "dorotiNative");
        }

        if (!_failed)
        {
            View.StopLoading();
        }
    }

    private void DestroyNative()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CloseCommands();
        View.Destroy();
        _client.Dispose();
        _chrome.Dispose();
        _messages?.Dispose();
        _nativeNavigation?.Dispose();
        _documentToken.Dispose();
        _closedToken.Dispose();
    }

    public ValueTask DisposeAsync() => new(_disposal ??= DisposeCoreAsync());

    private async Task DisposeCoreAsync()
    {
        DestroyNative();
        try
        {
            if (_privateProfile is not null && _profile is not null)
            {
                // Loaded profiles cannot be deleted in this process, even after
                // WebView.destroy(). Clear their data with an acknowledgement now;
                // remove the empty profile shell before loading profiles next run.
                var completion = new TaskCompletionSource(
                    TaskCreationOptions.RunContinuationsAsynchronously
                );
                var callback = new Java.Lang.Runnable(() => completion.TrySetResult());
                WebStorageCompat.DeleteBrowsingData(_profile.WebStorage, callback);
                _ = completion.Task.ContinueWith(_ => callback.Dispose(), TaskScheduler.Default);
                await completion.Task.WaitAsync(TimeSpan.FromSeconds(15));
            }
        }
        finally
        {
            _profile?.Dispose();
        }
    }
}
#endif
