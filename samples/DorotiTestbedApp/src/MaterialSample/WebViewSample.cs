using System.Text;
using Doroti.Framework.Foundation;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Ui;
using M = Doroti.Material;

namespace MaterialSample;

/// <summary>A product-facing WebView sample with a basic attachment fallback for hosts
/// that do not yet expose the optional navigation/JavaScript command adapter.</summary>
internal sealed class WebViewSample : StatefulWidget
{
    public override IState createState() => new WebViewSampleState();
}

internal sealed class WebViewSampleState : State<WebViewSample>
{
    private const string InitialHtml = """
        <!doctype html>
        <html lang="en">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <title>Doroti WebView sample</title>
          <style>
            :root { color-scheme: light dark; font-family: system-ui, sans-serif; }
            body { margin: 0; min-height: 100vh; color: #172033; background: linear-gradient(135deg, #eef4ff, #f8efff); }
            main { max-width: 760px; margin: auto; padding: 40px 24px 80px; }
            .eyebrow { color: #6650a4; font-weight: 700; letter-spacing: .08em; text-transform: uppercase; }
            h1 { margin: 8px 0 12px; font-size: clamp(2rem, 6vw, 4rem); line-height: 1; }
            .card { margin-top: 28px; padding: 24px; border: 1px solid #c7c7d7; border-radius: 24px; background: #ffffffcc; box-shadow: 0 18px 50px #55447722; }
            .video { display: block; width: min(560px, 100%); height: auto; aspect-ratio: 16 / 9; margin: auto; border: 0; border-radius: 12px; }
            label { display: grid; gap: 8px; margin: 18px 0; font-weight: 650; }
            input, button { box-sizing: border-box; border-radius: 12px; font: inherit; }
            input { width: 100%; padding: 12px 14px; color: #172033; background: white; border: 1px solid #77778a; }
            button { padding: 12px 18px; color: white; background: #6750a4; border: 0; cursor: pointer; }
            #pulse { width: 72px; height: 72px; margin-top: 24px; border-radius: 20px; background: #7d5260; animation: pulse 1.8s ease-in-out infinite alternate; }
            @keyframes pulse { to { transform: translateX(min(45vw, 280px)) rotate(24deg); background: #386a20; } }
            @media (prefers-color-scheme: dark) {
              body { color: #eeeaf4; background: linear-gradient(135deg, #171825, #281c30); }
              .eyebrow { color: #d0bcff; } .card { background: #211f2acc; border-color: #4b4758; }
            }
          </style>
        </head>
        <body>
          <main>
            <div class="eyebrow">Native WebView</div>
            <h1>Web content inside Doroti</h1>
            <p>This page is live HTML. Try native text input, the counter, scrolling, and the CSS animation.</p>
            <section class="card">
              <h2>YouTube embed</h2>
              <!-- Keep WASM thread isolation; only this third-party embed is credentialless. -->
              <iframe class="video" width="560" height="315"
                src="https://www.youtube.com/embed/M7lc1UVf-VE?playsinline=1"
                title="YouTube video player" credentialless
                allow="accelerometer; autoplay; clipboard-write; encrypted-media; gyroscope; picture-in-picture; web-share"
                referrerpolicy="strict-origin-when-cross-origin" allowfullscreen></iframe>
            </section>
            <section class="card">
              <label>Native text input <input value="Doroti WebView input"></label>
              <button id="counter" type="button">Count: 0</button>
              <div id="pulse" aria-label="Animated block"></div>
            </section>
          </main>
          <script>
            let count = 0;
            document.querySelector('#counter').addEventListener('click', event => {
              event.currentTarget.textContent = `Count: ${++count}`;
            });
          </script>
        </body>
        </html>
        """;

    private readonly TextEditingController _address = new();
    private readonly FocusNode _addressFocus = new();
    private DorotiView? _owner;
    private WebViewController? _controller;
    private PlatformViewDescriptor? _fallback;
    private const string AppContentKey = "webview/index.html";
    private Action<WebViewEvent>? _onWebViewChanged;
    private string? _browserPage;
    private bool _hasAppPage;
    private string? _lastPageUrl;
    private long _stateQuery;
    private long _scriptAction;
    private WebViewRecovery _recovery;
    private WebViewFeatures? _features;
    private WebViewResult? _state;
    private string? _unavailable;
    private string? _error;
    private string? _scriptResult;
    private string _status = "Preparing WebView";
    private bool _initialized;
    private readonly int? _benchmarkCount = OperatingSystem.IsBrowser() &&
        Environment.GetEnvironmentVariable("DOROTI_WEB_RASTER_BENCHMARK") is "rgba" or "bitmap" &&
        int.TryParse(Environment.GetEnvironmentVariable("DOROTI_WEBVIEW_COUNT"), out var count) &&
        count is 0 or 1 or 4 ? count : null;
    private PlatformViewDescriptor? _benchmarkDescriptor;
    private bool _busy;
    private int _generation;
    private bool _panelSupported;
    private bool _panelVisible = true;
    private bool _panelSettingsVisible;
    private bool _panelFollowTheme;
    private double _panelStrength = .625;
    private double _panelTintOpacity = .2;
    private uint _panelTintRgb = 0x00ffffff;
    private readonly ValueNotifier<bool> _draggingPanel = new(false);
    private readonly ValueNotifier<Offset> _panelOffset = new(new(24, 24));
    private Offset _panelDragOrigin;
    private Offset _pointerDragOrigin;

    internal static bool UsesNativeOverlay(BuildContext context)
    {
        var owner = View.of(context);
        if (!owner.registeredCapabilityIds.Contains(DorotiCapabilityIds.PlatformViews))
        {
            return false;
        }

        var host = owner.RequireCapability<IPlatformViewHostCapability>(
            DorotiCapabilityIds.PlatformViews,
            DorotiUiInvocation.Managed("WebViewSample.support")
        );
        var interleaved = Query(host, PlatformViewComposition.InterleavedComposition);
        var support = interleaved.Supported
            ? interleaved
            : Query(host, PlatformViewComposition.NativeOverlay);
        return support.Supported && support.Composition == PlatformViewComposition.NativeOverlay;
    }

    private static PlatformViewSupport Query(
        IPlatformViewHostCapability host,
        PlatformViewComposition composition
    ) => host.QuerySupport(new PlatformViewRequest(0, "doroti/webview", composition));

    public override void didChangeDependencies()
    {
        base.didChangeDependencies();
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        _owner = View.of(context);
        if (!_owner.registeredCapabilityIds.Contains(DorotiCapabilityIds.PlatformViews))
        {
            _unavailable =
                "This runner does not register platform views, so the WebView sample is unavailable.";
            return;
        }

        try
        {
            var host = _owner.RequireCapability<IPlatformViewHostCapability>(
                DorotiCapabilityIds.PlatformViews,
                DorotiUiInvocation.Managed("WebViewSample.create")
            );
            var interleaved = Query(host, PlatformViewComposition.InterleavedComposition);
            var support = interleaved.Supported
                ? interleaved
                : Query(host, PlatformViewComposition.NativeOverlay);
            _panelSupported =
                interleaved.Supported
                && interleaved.Capabilities?.Effect
                    is { LiveSourceSampling: true, MaximumEffects: > 0, MaximumSigma: >= 10 };
            if (!support.Supported)
            {
                _unavailable = support.Reason ?? "This runner does not support the WebView sample.";
                return;
            }

            if (_benchmarkCount == 0)
            {
                _status = "WebView comparison · 0 views";
            }
            else if (support.WebViewCommands)
            {
                CreateController();
            }
            else
            {
                _fallback = new PlatformViewDescriptor(
                    "doroti/webview",
                    Encoding.UTF8.GetBytes(InitialHtml),
                    PlatformViewStrategyPolicy.RequireRequested,
                    support.Composition
                );
                _status = "Interactive local HTML · basic attachment API";
            }
        }
        catch (Exception exception)
        {
            _unavailable = exception.Message;
        }
    }

    private void CreateController(string? resumeUrl = null)
    {
        var owner = _owner!;
        var browser = OperatingSystem.IsBrowser();
        // Older emulator providers explicitly select a shared qualification profile.
        var profile = Environment.GetEnvironmentVariable("DOROTI_SAMPLE_WEBVIEW_PROFILE") == "shared"
            ? WebViewProfile.SharedPersistent : WebViewProfile.Ephemeral;
        _browserPage = browser &&
            Uri.TryCreate(Environment.GetEnvironmentVariable("DOROTI_WEB_APPLICATION_BASE_URL"),
                UriKind.Absolute, out var appBase)
            ? new Uri(appBase, "webview/index.html").AbsoluteUri : null;

        Dictionary<string, WebViewResource>? resources = null;
        if (!browser && !(OperatingSystem.IsLinux() && profile == WebViewProfile.SharedPersistent) &&
            owner.registeredCapabilityIds.Contains(DorotiCapabilityIds.ApplicationResources))
        {
            var catalog = owner.RequireCapability<IApplicationResourceHostCapability>(
                DorotiCapabilityIds.ApplicationResources, DorotiUiInvocation.Managed("WebViewSample.content"));
            if (catalog.Resources.Any(resource => resource.Key == AppContentKey))
            {
                resources = new()
                {
                    ["/index.html"] = new(AppContentKey, "text/html"),
                    ["/style.css"] = new("webview/style.css", "text/css"),
                };
            }
        }
        _hasAppPage = _browserPage is not null || resources is not null;
        var origins = _browserPage is { } deployed
            ? new[] { new Uri(deployed).GetLeftPart(UriPartial.Authority) }
            : resources is not null ? new[] { "doroti-app://content" } : null;
        var controller = new WebViewController(owner, new(InitialHtml,
            browser ? WebViewProfile.BrowserDefault : profile, Resources: resources, MessageOrigins: origins));
        _controller = controller;
        _onWebViewChanged = value => WebViewChanged(controller, value);
        controller.Changed += _onWebViewChanged;
        _ = InitializeControllerAsync(controller, resumeUrl);
    }

    private async Task InitializeControllerAsync(WebViewController controller, string? resumeUrl)
    {
        try
        {
            await controller.Ready.ConfigureAwait(false);
            var features = await controller.ExecuteAsync(new(WebViewOperation.Features)).ConfigureAwait(false);
            await UpdateAsync(controller, () => _features ??= features.Features).ConfigureAwait(false);
            if (resumeUrl is not null)
            {
                await controller.NavigateAndWaitAsync(resumeUrl).ConfigureAwait(false);
            }
            await RefreshStateAsync(controller).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            await UpdateAsync(controller, () => _error = exception.Message).ConfigureAwait(false);
        }
    }

    private async void WebViewChanged(WebViewController controller, WebViewEvent value)
    {
        if (value.Kind == WebViewEventKind.Message)
        {
            if (value.MessageName == "settings-applied")
                await UpdateAsync(controller, () => _status = "Page acknowledged settings").ConfigureAwait(false);
            return;
        }
        await UpdateAsync(controller, () =>
        {
            _recovery = value.Recovery;
            switch (value.Kind)
            {
                case WebViewEventKind.Started:
                    if (_state is { } previous) _state = previous with { IsLoading = true };
                    _status = "Loading";
                    _error = null;
                    break;
                case WebViewEventKind.Committed:
                    _status = "Document committed";
                    break;
                case WebViewEventKind.Completed:
                    _status = "Loaded";
                    _lastPageUrl = value.Url is { } url &&
                        (url.StartsWith("https://", StringComparison.Ordinal)
                        || url.StartsWith("http://", StringComparison.Ordinal)
                        || url.StartsWith("doroti-app://", StringComparison.Ordinal)) ? url : null;
                    break;
                case WebViewEventKind.LoadUnverified:
                    _status = "Frame load received. Page availability is unverified.";
                    break;
                case WebViewEventKind.Failed:
                    _status = value.FailureCode == WebViewError.NavigationStopped ? "Navigation stopped" : "Navigation failed";
                    break;
                case WebViewEventKind.ProcessFailed:
                    _status = "WebView process failed";
                    break;
                case WebViewEventKind.Diagnostic when value.Recovery == WebViewRecovery.Retry:
                    _status = "WebView renderer is unresponsive";
                    break;
            }
            if (value.Error is { } error && value.FailureCode != WebViewError.NavigationChanged)
                _error = error;
        }).ConfigureAwait(false);
        await RefreshStateAsync(controller).ConfigureAwait(false);
    }

    private async Task RefreshStateAsync(WebViewController controller)
    {
        var query = Interlocked.Increment(ref _stateQuery);
        try
        {
            var state = await controller.ExecuteAsync(new(WebViewOperation.State)).ConfigureAwait(false);
            await UpdateAsync(controller, () =>
            {
                if (query != Interlocked.Read(ref _stateQuery)) return;
                _state = state;
                if (state.Features is not null) _features = state.Features;
                if (state.Recovery != WebViewRecovery.None) _recovery = state.Recovery;
                if (!_addressFocus.hasFocus && !state.IsLoading && state.NavigationStateKnown &&
                    !string.IsNullOrWhiteSpace(state.Url) && state.Url != "about:blank" &&
                    !state.Url.StartsWith("data:", StringComparison.Ordinal))
                    _address.text = state.Url;
                if (_status is "Preparing WebView" or "Recovering WebView")
                    _status = state.IsLoading ? "Loading" : state.DocumentReady == true ? "Loaded" : _status;
            }).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            await UpdateAsync(controller, () =>
            {
                if (query == Interlocked.Read(ref _stateQuery)) _error = exception.Message;
            }).ConfigureAwait(false);
        }
    }

    private async Task UpdateAsync(WebViewController controller, Action change)
    {
        if (_owner is not { } owner) return;
        var lifetime = CancellationToken.None;
        try
        {
            lifetime = owner.InvocationLifetime;
            await owner.DispatchPlatformEventAsync(() =>
            {
                if (mounted && context.mounted && ReferenceEquals(_controller, controller)) setState(change);
            }, lifetime).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (ObjectDisposedException) { }
    }

    private async void Run(WebViewOperation operation, string? text = null)
    {
        if (_controller is not { } controller || _busy) return;
        setState(() => _error = null);
        try
        {
            if (operation == WebViewOperation.Stop)
                await controller.ExecuteAsync(new(operation)).ConfigureAwait(false);
            else
                await controller.NavigateAndWaitAsync(new WebViewCommand(operation, text)).ConfigureAwait(false);
            await RefreshStateAsync(controller).ConfigureAwait(false);
        }
        catch (WebViewException error) when (error.Code == WebViewError.NavigationChanged) { }
        catch (Exception error)
        {
            await UpdateAsync(controller, () => _error = error.Message).ConfigureAwait(false);
        }
    }

    private async void OpenAppPage()
    {
        if (_controller is not { } controller || _busy) return;
        setState(() => _error = null);
        try
        {
            if (_browserPage is { } page) await controller.NavigateAndWaitAsync(page).ConfigureAwait(false);
            else await controller.LoadAppContentAndWaitAsync(AppContentKey).ConfigureAwait(false);
            await RefreshStateAsync(controller).ConfigureAwait(false);
        }
        catch (WebViewException error) when (error.Code == WebViewError.NavigationChanged) { }
        catch (Exception error)
        {
            await UpdateAsync(controller, () => _error = error.Message).ConfigureAwait(false);
        }
    }

    private async void RunScript(string? pageFunction = null, bool retire = false)
    {
        if (_controller is not { } controller || _busy) return;
        var action = Interlocked.Increment(ref _scriptAction);
        setState(() =>
        {
            _error = null;
            _scriptResult = null;
        });
        try
        {
            var document = await controller.WaitForDocumentAsync().ConfigureAwait(false);
            var script = pageFunction is null
                ? controller.EvaluateJavaScriptAsync("document.title", document)
                : controller.CallPageAsync(pageFunction, """{"theme":"forest"}""", document);
            if (retire)
            {
                if (script.IsCompleted) await script.ConfigureAwait(false);
                await controller.NavigateAndWaitAsync(new WebViewCommand(WebViewOperation.LoadHtml, InitialHtml))
                    .ConfigureAwait(false);
            }
            var result = await script.ConfigureAwait(false);
            await UpdateAsync(controller, () =>
            {
                if (action != _scriptAction || _state?.DocumentGeneration > result.DocumentGeneration) return;
                _scriptResult = result.IsUndefined ? "undefined" : result.Json;
            }).ConfigureAwait(false);
        }
        catch (WebViewException error) when (retire && error.Code == WebViewError.NavigationChanged)
        {
            await UpdateAsync(controller, () =>
            {
                if (action == _scriptAction) _scriptResult = "Page call ended when the document changed.";
            }).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            await UpdateAsync(controller, () =>
            {
                if (action == _scriptAction) _error = error.Message;
            }).ConfigureAwait(false);
        }
    }

    private async void Recover()
    {
        if (_controller is not { } controller || _busy) return;
        var recovery = _recovery;
        var resumeUrl = _lastPageUrl;
        setState(() =>
        {
            _busy = true;
            _error = null;
            _status = "Recovering WebView";
        });
        try
        {
            if (recovery is WebViewRecovery.Reload or WebViewRecovery.Retry)
            {
                try
                {
                    await controller.NavigateAndWaitAsync(new WebViewCommand(WebViewOperation.Reload),
                        TimeSpan.FromSeconds(8)).ConfigureAwait(false);
                    await UpdateAsync(controller, () =>
                    {
                        _recovery = WebViewRecovery.None;
                        _busy = false;
                    }).ConfigureAwait(false);
                    await RefreshStateAsync(controller).ConfigureAwait(false);
                    return;
                }
                catch (WebViewException error) when (error.Code != WebViewError.Closed) { }
            }
            controller.Changed -= _onWebViewChanged;
            await controller.DisposeAsync().ConfigureAwait(false);
            await UpdateAsync(controller, () =>
            {
                _generation++;
                _state = null;
                _features = null;
                _scriptResult = null;
                _recovery = WebViewRecovery.None;
                _busy = false;
                _status = "Preparing WebView";
                try { CreateController(resumeUrl); }
                catch (Exception error) { _unavailable = error.Message; }
            }).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            await UpdateAsync(controller, () =>
            {
                _busy = false;
                _error = error.Message;
            }).ConfigureAwait(false);
        }
    }

    private void Navigate()
    {
        var text = _address.text.Trim();
        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }

        if (
            !Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
        )
        {
            setState(() => _error = "Enter an absolute HTTP or HTTPS URL.");
            return;
        }
        _address.text = uri.AbsoluteUri;
        _addressFocus.unfocus();
        Run(WebViewOperation.Navigate, uri.AbsoluteUri);
    }

    private void ReloadFallback() =>
        setState(() =>
        {
            _generation++;
            _error = null;
        });

    private Widget ControllerToolbar()
    {
        var navigation = _features?.Navigation == true && !_busy &&
            _recovery is not (WebViewRecovery.Recreate or WebViewRecovery.Reload);
        var script = navigation && _features?.JavaScript == true &&
            _state is { IsLoading: false, DocumentReady: not false };
        var pageCalls = script && _features?.PageCalls == true && _state?.BridgeReady == true;
        Widget Tool(string label, IconData icon, Action? action) =>
            new M.IconButton(tooltip: label, onPressed: action, icon: new Icon(icon, semanticLabel: label));
        Widget[] commands =
        [
            Tool("Back", M.Icons.arrow_back, navigation && _state?.CanGoBack == true
                ? () => Run(WebViewOperation.Back) : null),
            Tool("Forward", M.Icons.arrow_forward, navigation && _state?.CanGoForward == true
                ? () => Run(WebViewOperation.Forward) : null),
            Tool("Reload", M.Icons.refresh, navigation && _features?.Supports(WebViewOperation.Reload) == true &&
                _state?.IsLoading == false ? () => Run(WebViewOperation.Reload) : null),
            Tool("Stop loading", M.Icons.close, navigation && _features?.Supports(WebViewOperation.Stop) == true &&
                _state?.IsLoading == true ? () => Run(WebViewOperation.Stop) : null),
            Tool("Local sample", M.Icons.home, navigation ? () => Run(WebViewOperation.LoadHtml, InitialHtml) : null),
        ];
        Widget[] address =
        [
            new Expanded(child: new M.TextField(controller: _address, focusNode: _addressFocus, enabled: navigation,
                textInputAction: TextInputAction.go, onSubmitted: _ => Navigate(),
                decoration: new M.InputDecoration(labelText: "Address", prefixIcon: new Icon(M.Icons.language),
                    border: new M.OutlineInputBorder()))),
            new SizedBox(width: 8),
            new M.FilledButton(onPressed: navigation ? Navigate : null, child: new Text("Go")),
        ];
        var status = _state is { IsLoading: false, NavigationStateKnown: true, Title: { Length: > 0 } title } &&
            _status == "Loaded" ? title : _status;
        Widget[] scriptActions =
        [
            new M.TextButton(onPressed: script ? () => RunScript() : null, child: new Text("Read title with JS")),
            .. _panelSupported ? new Widget[] { PanelToggle() } : [],
        ];
        var actions = new List<Widget>();
        if (_hasAppPage)
        {
            actions.Add(new M.TextButton(onPressed: navigation ? OpenAppPage : null, child: new Text("Open app page")));
        }
        if (_features?.PageCalls == true)
        {
            actions.Add(new M.TextButton(onPressed: pageCalls ? () => RunScript("applySettings") : null,
                child: new Text("Send page settings")));
            actions.Add(new M.TextButton(onPressed: pageCalls ? () => RunScript("fail") : null,
                child: new Text("Page error")));
            actions.Add(new M.TextButton(onPressed: pageCalls ? () => RunScript("slow", retire: true) : null,
                child: new Text("Call then navigate")));
        }
        if (_recovery != WebViewRecovery.None)
        {
            actions.Add(new M.TextButton(onPressed: _busy ? null : Recover, child: new Text("Recover WebView")));
        }
        return new Padding(padding: EdgeInsets.CreateAll(12), child: new LayoutBuilder(builder: (_, limits) =>
        {
            var narrow = limits.maxWidth < 520;
            return new Column(mainAxisSize: MainAxisSize.min, children:
            [
                narrow
                    ? new Column(children:
                    [
                        new Wrap(children: commands.ToList()),
                        new SizedBox(height: 4),
                        new Row(children: address.ToList()),
                    ])
                    : new Row(children: [.. commands, .. address]),
                new SizedBox(height: 8),
                narrow
                    ? new Column(crossAxisAlignment: CrossAxisAlignment.start, children:
                    [
                        new Text(status),
                        new Wrap(children: scriptActions.ToList()),
                    ])
                    : new Row(children:
                    [
                        new Expanded(child: new Text(status, maxLines: 1, overflow: TextOverflow.ellipsis)),
                        .. scriptActions,
                    ]),
                .. actions.Count > 0 ? new Widget[] { new Wrap(children: actions) } : [],
            ]);
        }));
    }

    private Widget FallbackToolbar() =>
        new Padding(
            padding: EdgeInsets.CreateSymmetric(horizontal: 16, vertical: 10),
            child: new Row(
                children:
                [
                    new Icon(M.Icons.language),
                    new SizedBox(width: 12),
                    new Expanded(child: new Text(_status)),
                    new M.TextButton(onPressed: ReloadFallback, child: new Text("Reset page")),
                    .. _panelSupported ? new Widget[] { PanelToggle() } : [],
                ]
            )
        );

    private void TogglePanel() =>
        setState(() =>
        {
            _panelVisible = !_panelVisible;
            _draggingPanel.value = false;
        });

    private Widget PanelToggle() =>
        new M.TextButton(
            onPressed: TogglePanel,
            child: new Row(
                mainAxisSize: MainAxisSize.min,
                children:
                [
                    new Icon(M.Icons.blur_on, size: 18),
                    new SizedBox(width: 6),
                    new Text(_panelVisible ? "Hide panel" : "Show panel"),
                ]
            )
        );

    private Widget PanelSettings()
    {
        Widget Slider(string label, double value, Action<double> changed) =>
            new SizedBox(
                width: 220,
                child: new Row(
                    children:
                    [
                        new Text(label),
                        new Expanded(child: new M.Slider(value: value, onChanged: changed)),
                    ]
                )
            );
        return new Padding(
            padding: EdgeInsets.CreateSymmetric(horizontal: 12),
            child: new Wrap(
                children:
                [
                    new M.TextButton(
                        onPressed: () =>
                            setState(() => _panelSettingsVisible = !_panelSettingsVisible),
                        child: new Text(
                            _panelSettingsVisible ? "Close blur settings" : "Blur settings"
                        )
                    ),
                    .. _panelSettingsVisible
                        ? new Widget[]
                        {
                            Slider(
                                $"Blur: {_panelStrength * 16:0.0}",
                                _panelStrength,
                                value => setState(() => _panelStrength = value)
                            ),
                            Slider(
                                $"Tint: {_panelTintOpacity:P0}",
                                _panelTintOpacity,
                                value => setState(() => _panelTintOpacity = value)
                            ),
                            new M.TextButton(
                                onPressed: () =>
                                    setState(() =>
                                    {
                                        _panelFollowTheme = false;
                                        _panelTintRgb = _panelTintRgb switch
                                        {
                                            0x00ffffff => 0x00211f26,
                                            0x00211f26 => 0x003c82f6,
                                            _ => 0x00ffffff,
                                        };
                                    }),
                                child: new Text(
                                    "Tint color: "
                                        + (
                                            _panelTintRgb switch
                                            {
                                                0x00ffffff => "White",
                                                0x00211f26 => "Dark",
                                                _ => "Blue",
                                            }
                                        )
                                )
                            ),
                            new M.TextButton(
                                onPressed: () =>
                                    setState(() => _panelFollowTheme = !_panelFollowTheme),
                                child: new Text(
                                    _panelFollowTheme ? "Follow theme: ON" : "Follow theme: OFF"
                                )
                            ),
                        }
                        : [],
                ]
            )
        );
    }

    private Widget WebViewSurface(Widget webView) =>
        new LayoutBuilder(
            builder: (context, constraints) =>
            {
                var width = Math.Min(320, constraints.maxWidth);
                var height = Math.Min(180, constraints.maxHeight);
                var maxX = Math.Max(0, constraints.maxWidth - width);
                var maxY = Math.Max(0, constraints.maxHeight - height);
                var pixelRatio = MediaQuery.devicePixelRatioOf(context);
                var theme = M.Theme.of(context);
                var tintRgb = _panelFollowTheme
                    ? theme.brightness == Brightness.dark
                        ? 0x00211f26u
                        : 0x00ffffffu
                    : _panelTintRgb;
                var panelForeground = new Color(tintRgb == 0x00ffffff ? 0xff172033u : 0xffffffffu);
                return new Stack(
                    children:
                    [
                        // Keep this slot stable so toggling/moving the panel preserves the browser.
                        new Positioned(
                            left: 0,
                            top: 0,
                            right: 0,
                            bottom: 0,
                            child: new RepaintBoundary(child: webView)
                        ),
                        .. _panelSupported && _panelVisible && width >= 180 && height >= 112
                            ? new Widget[]
                            {
                                // Only the transform listens to motion; keep layout, pictures and the browser stable.
                                // The outer boundary must cover the travel area: a panel-sized parent
                                // rejects new pointer downs after the translated child leaves its bounds.
                                new Positioned(
                                    left: 0,
                                    top: 0,
                                    right: 0,
                                    bottom: 0,
                                    child: new RepaintBoundary(
                                        child: new Align(
                                            alignment: Alignment.topLeft,
                                            child: new ValueListenableBuilder<Offset>(
                                                valueListenable: _panelOffset,
                                                builder: (_, offset, child) =>
                                                    Transform.CreateTranslate(
                                                        // Keep the panel's raster phase stable while moving; the
                                                        // native host can then move its cached pixels directly.
                                                        offset: new Offset(
                                                            Math.Clamp(
                                                                Math.Round(offset.dx * pixelRatio)
                                                                    / pixelRatio,
                                                                0,
                                                                maxX
                                                            ),
                                                            Math.Clamp(
                                                                Math.Round(offset.dy * pixelRatio)
                                                                    / pixelRatio,
                                                                0,
                                                                maxY
                                                            )
                                                        ),
                                                        child: child
                                                    ),
                                                child: new SizedBox(
                                                    width: width,
                                                    height: height,
                                                    child: new RepaintBoundary(
                                                        child: new PointerInterceptor(
                                                            new PlatformEffect(
                                                                style: new(
                                                                    Strength: _panelStrength,
                                                                    Tint: tintRgb
                                                                        | (
                                                                            (uint)
                                                                                Math.Round(
                                                                                    _panelTintOpacity
                                                                                        * 255
                                                                                ) << 24
                                                                        )
                                                                ),
                                                                child: new M.Material(
                                                                    type: M.MaterialType.transparency,
                                                                    textStyle: theme.textTheme.bodyMedium!.copyWith(
                                                                        color: panelForeground
                                                                    ),
                                                                    child: new Container(
                                                                        decoration: new BoxDecoration(
                                                                            border: Border.CreateAll(
                                                                                color: theme
                                                                                    .colorScheme
                                                                                    .outlineVariant
                                                                            )
                                                                        ),
                                                                        child: new Column(
                                                                            crossAxisAlignment: CrossAxisAlignment.stretch,
                                                                            children:
                                                                            [
                                                                                new Row(
                                                                                    children:
                                                                                    [
                                                                                        new Expanded(
                                                                                            child: new ValueListenableBuilder<bool>(
                                                                                                valueListenable: _draggingPanel,
                                                                                                builder: (
                                                                                                    _,
                                                                                                    dragging,
                                                                                                    child
                                                                                                ) =>
                                                                                                    new MouseRegion(
                                                                                                        cursor: dragging
                                                                                                            ? SystemMouseCursors.grabbing
                                                                                                            : SystemMouseCursors.grab,
                                                                                                        child: child
                                                                                                    ),
                                                                                                child: new GestureDetector(
                                                                                                    behavior: HitTestBehavior.opaque,
                                                                                                    onPanStart: details =>
                                                                                                    {
                                                                                                        _draggingPanel.value =
                                                                                                            true;
                                                                                                        _panelDragOrigin =
                                                                                                            new Offset(
                                                                                                                Math.Clamp(
                                                                                                                    _panelOffset
                                                                                                                        .value
                                                                                                                        .dx,
                                                                                                                    0,
                                                                                                                    maxX
                                                                                                                ),
                                                                                                                Math.Clamp(
                                                                                                                    _panelOffset
                                                                                                                        .value
                                                                                                                        .dy,
                                                                                                                    0,
                                                                                                                    maxY
                                                                                                                )
                                                                                                            );
                                                                                                        _pointerDragOrigin =
                                                                                                            details.globalPosition;
                                                                                                    },
                                                                                                    onPanUpdate: details =>
                                                                                                    {
                                                                                                        var delta =
                                                                                                            details.globalPosition
                                                                                                            - _pointerDragOrigin;
                                                                                                        _panelOffset.value =
                                                                                                            new Offset(
                                                                                                                Math.Clamp(
                                                                                                                    _panelDragOrigin.dx
                                                                                                                        + delta.dx,
                                                                                                                    0,
                                                                                                                    maxX
                                                                                                                ),
                                                                                                                Math.Clamp(
                                                                                                                    _panelDragOrigin.dy
                                                                                                                        + delta.dy,
                                                                                                                    0,
                                                                                                                    maxY
                                                                                                                )
                                                                                                            );
                                                                                                    },
                                                                                                    onPanEnd: _ =>
                                                                                                        _draggingPanel.value =
                                                                                                            false,
                                                                                                    onPanCancel: () =>
                                                                                                        _draggingPanel.value =
                                                                                                            false,
                                                                                                    child: new SizedBox(
                                                                                                        height: 48,
                                                                                                        child: new Padding(
                                                                                                            padding: EdgeInsets.CreateSymmetric(
                                                                                                                horizontal: 12
                                                                                                            ),
                                                                                                            child: new Row(
                                                                                                                children:
                                                                                                                [
                                                                                                                    new Icon(
                                                                                                                        M.Icons.drag_indicator,
                                                                                                                        color: panelForeground,
                                                                                                                        size: 20
                                                                                                                    ),
                                                                                                                    new SizedBox(
                                                                                                                        width: 8
                                                                                                                    ),
                                                                                                                    new Expanded(
                                                                                                                        child: new Text(
                                                                                                                            "Floating panel",
                                                                                                                            maxLines: 1,
                                                                                                                            overflow: TextOverflow.ellipsis,
                                                                                                                            style: theme.textTheme.titleSmall!.copyWith(
                                                                                                                                color: panelForeground
                                                                                                                            )
                                                                                                                        )
                                                                                                                    ),
                                                                                                                ]
                                                                                                            )
                                                                                                        )
                                                                                                    )
                                                                                                )
                                                                                            )
                                                                                        ),
                                                                                        new M.IconButton(
                                                                                            tooltip: "Hide panel",
                                                                                            onPressed: TogglePanel,
                                                                                            icon: new Icon(
                                                                                                M.Icons.close,
                                                                                                color: panelForeground
                                                                                            )
                                                                                        ),
                                                                                    ]
                                                                                ),
                                                                                new M.Divider(
                                                                                    height: 1
                                                                                ),
                                                                                new Expanded(
                                                                                    child: new SingleChildScrollView(
                                                                                        child: new Padding(
                                                                                            padding: EdgeInsets.CreateAll(
                                                                                                16
                                                                                            ),
                                                                                            child: new Column(
                                                                                                crossAxisAlignment: CrossAxisAlignment.start,
                                                                                                children:
                                                                                                [
                                                                                                    new Text(
                                                                                                        "Backdrop blur",
                                                                                                        style: theme.textTheme.titleMedium!.copyWith(
                                                                                                            color: panelForeground
                                                                                                        )
                                                                                                    ),
                                                                                                    new SizedBox(
                                                                                                        height: 8
                                                                                                    ),
                                                                                                    new Text(
                                                                                                        "Drag the header to move this panel. The page remains interactive outside it."
                                                                                                    ),
                                                                                                    .. _benchmarkCount.HasValue
                                                                                                        ? new Widget[] { new SizedBox(height: 240) }
                                                                                                        : [],
                                                                                                ]
                                                                                            )
                                                                                        )
                                                                                    )
                                                                                ),
                                                                            ]
                                                                        )
                                                                    )
                                                                )
                                                            )
                                                        )
                                                    )
                                                )
                                            )
                                        )
                                    )
                                ),
                            }
                            : [],
                    ]
                );
            }
        );

    public override Widget build(BuildContext context)
    {
        if (_unavailable is { } unavailable)
        {
            return new Center(
                child: new Padding(
                    padding: EdgeInsets.CreateAll(32),
                    child: new Column(
                        mainAxisSize: MainAxisSize.min,
                        children:
                        [
                            new Icon(M.Icons.web_asset_outlined, size: 48),
                            new SizedBox(height: 16),
                            new Text("WebView unavailable"),
                            new SizedBox(height: 8),
                            new Text(unavailable),
                        ]
                    )
                )
            );
        }

        Widget webView =
            _controller is { } controller ? (Widget)new WebViewWidget(controller, key: new ValueKey<int>(_generation))
            : _fallback is { } fallback && _owner is { } owner
                ? new PlatformView(owner, fallback, key: new ValueKey<int>(_generation))
            : _benchmarkCount == 0 ? new ColoredBox(color: new Color(0xffe5e7eb))
            : new Center(child: new M.CircularProgressIndicator());
        if (_benchmarkCount == 4 && _owner is { } benchmarkOwner)
        {
            var descriptor = _benchmarkDescriptor ??= new PlatformViewDescriptor("doroti/webview",
                new WebViewOptions(InitialHtml, WebViewProfile.BrowserDefault).Encode(),
                PlatformViewStrategyPolicy.RequireRequested, PlatformViewComposition.InterleavedComposition);
            Widget ViewSlot(int index) => new PlatformView(benchmarkOwner, descriptor, key: new ValueKey<int>(index));
            webView = new Column(children:
            [
                new Expanded(child: new Row(children: [new Expanded(child: webView), new Expanded(child: ViewSlot(2))])),
                new Expanded(child: new Row(children: [new Expanded(child: ViewSlot(3)), new Expanded(child: ViewSlot(4))])),
            ]);
        }
        // Toolbar/ink animations must not invalidate the surrounding app bar and
        // navigation raster while a native browser is interleaved with this page.
        return new RepaintBoundary(
            child: new Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children:
                [
                    new ClipRect(
                        child: new RepaintBoundary(
                            child: _controller is null ? FallbackToolbar() : ControllerToolbar()
                        )
                    ),
                    .. _panelSupported
                        ? new Widget[] { new RepaintBoundary(child: PanelSettings()) }
                        : [],
                    .. _busy ? new Widget[] { new M.LinearProgressIndicator() } : [],
                    .. _error is { } error
                        ? new Widget[]
                        {
                            new Padding(
                                padding: EdgeInsets.CreateSymmetric(horizontal: 16, vertical: 6),
                                child: new Text(error)
                            ),
                        }
                        : [],
                    .. _scriptResult is { } result
                        ? new Widget[]
                        {
                            new Padding(
                                padding: EdgeInsets.CreateSymmetric(horizontal: 16, vertical: 6),
                                child: new Text($"JavaScript result: {result}")
                            ),
                        }
                        : [],
                    new Expanded(
                        child: new Padding(
                            padding: EdgeInsetsGeometry.CreateFromLTRB(12, 0, 12, 12),
                            child: new ClipRect(child: WebViewSurface(webView))
                        )
                    ),
                ]
            )
        );
    }

    public override void dispose()
    {
        var controller = _controller;
        _controller = null;
        _owner = null;
        if (controller is not null)
        {
            controller.Changed -= _onWebViewChanged;
            _ = controller.DisposeAsync();
        }
        _panelOffset.dispose();
        _draggingPanel.dispose();
        _addressFocus.dispose();
        _address.dispose();
        base.dispose();
    }
}
