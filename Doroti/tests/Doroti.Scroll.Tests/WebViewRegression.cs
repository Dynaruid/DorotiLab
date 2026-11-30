using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Doroti.Framework.Services;
using Doroti.Ui;

internal static class WebViewRegression
{
    internal static async Task RunAsync()
    {
        using var dispatcher = new PlatformDispatcher();
        var host = new ViewHost();
        var view = dispatcher.RegisterView(host.OwnerViewId, new DorotiViewCapabilities("webview-regression")
            .Register<IViewHostCapability>(DorotiCapabilityIds.ViewLifecycleMetrics, host)
            .Register<IPlatformViewHostCapability>(DorotiCapabilityIds.PlatformViews, host));
        await using var controller = new WebViewController(view);
        await controller.Ready;
        host.FinishDuringCommand = true;
        var first = await controller.NavigateAndWaitAsync("https://example.test/first");
        Check(first.NavigationId == 1 && first.DocumentGeneration == 1, "Synchronous navigation completion");
        Check((await controller.WaitForDocumentAsync()) == first, "Already prepared document");

        host.FinishDuringCommand = false;
        var old = controller.NavigateAndWaitAsync("https://example.test/old");
        var next = controller.NavigateAndWaitAsync("https://example.test/next");
        await Fails(old, WebViewError.NavigationChanged);
        host.Finish("https://example.test/next");
        var active = await next;
        Check(active.Url?.EndsWith("/next") == true && active.DocumentGeneration == 2, "Only the requested navigation resolves");
        await Fails(controller.EvaluateJavaScriptAsync("null", first), WebViewError.NavigationChanged);

        var anchor = controller.NavigateAndWaitAsync("https://example.test/next#anchor");
        host.Navigation.Complete("https://example.test/next#anchor");
        Check((await anchor).DocumentGeneration == active.DocumentGeneration, "Fragment preserves document generation");

        var failure = controller.NavigateAndWaitAsync("https://example.test/failed");
        host.Navigation.Fail(WebViewError.NavigationFailed, "controlled failure");
        host.Navigation.Complete("https://example.test/failed");
        await Fails(failure, WebViewError.NavigationFailed);
        Check((await controller.WaitForDocumentAsync()).DocumentGeneration == active.DocumentGeneration, "Precommit failure preserves the old document");

        var typedNull = await controller.EvaluateJavaScriptAsync("null", active, WebViewTestJsonContext.Default.String);
        Check(typedNull.Value is null && !typedNull.IsUndefined, "Typed JSON null");
        var undefined = await controller.EvaluateJavaScriptAsync("undefined", active, WebViewTestJsonContext.Default.String);
        Check(undefined.Value is null && undefined.IsUndefined, "Typed undefined");

        using var cancellation = new CancellationTokenSource();
        var canceled = controller.NavigateAndWaitAsync("https://example.test/canceled", cancellationToken: cancellation.Token);
        cancellation.Cancel();
        try { await canceled; throw new InvalidOperationException("Cancellation should end the wait."); }
        catch (OperationCanceledException) { }
        await Fails(controller.NavigateAndWaitAsync("https://example.test/timed-out", TimeSpan.FromMilliseconds(50)), WebViewError.Timeout);
        var closing = controller.NavigateAndWaitAsync("https://example.test/closing");
        await controller.DisposeAsync();
        await Fails(closing, WebViewError.Closed);

        await CheckBridgeAsync();
        Console.WriteLine("PASS: WebView document waits, targeted evaluation, bridge origin and request lifetime");
    }

    private static async Task CheckBridgeAsync()
    {
        const string origin = "https://example.test";
        var ready = 0;
        var bridge = new WebViewPageBridge(() => ready++);
        var script = bridge.Install(1, origin, "message => {}");
        var nonce = Regex.Match(script, "const nonce = \"([a-f0-9]+)\";").Groups[1].Value;
        string Message(string kind, long request = 0, long generation = 1) =>
            JsonSerializer.Serialize(new { version = 1, nonce, documentGeneration = generation, kind, requestId = request, json = "null" });
        bridge.Receive(Message("ready"), "https://outside.test");
        bridge.Receive(Message("ready", generation: 99), origin);
        Check(ready == 0, "Wrong origin and generation are ignored");
        bridge.Receive(Message("ready"), origin);
        bridge.Receive(Message("ready"), origin);
        Check(ready == 1, "One bridge acknowledgement");
        var command = new WebViewCommand(WebViewOperation.CallPage, "null", 1) { FunctionName = "applySettings" };
        var call = bridge.CallAsync(1, command, _ => Task.FromResult(true), default);
        bridge.Receive(Message("reply", 2), origin);
        Check(!call.IsCompleted, "Unknown request id is ignored");
        bridge.Receive(Message("reply", 1), origin);
        Check((await call).Json == "null", "JSON reply");
        var retired = bridge.CallAsync(2, command, _ => Task.FromResult(true), default);
        bridge.Retire(WebViewError.NavigationChanged);
        bridge.Receive(Message("reply", 2), origin);
        await Fails(retired, WebViewError.NavigationChanged);
    }

    private static async Task Fails(Task task, WebViewError code)
    {
        try { await task; }
        catch (WebViewException error) when (error.Code == code) { return; }
        throw new InvalidOperationException($"Expected WebView error {code}.");
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    private sealed class ViewHost : IViewHostCapability, IPlatformViewHostCapability, IWebViewHostCapability
    {
        public ulong OwnerViewId => 1;
        private static readonly PlatformViewHandle Handle = new(1, 1, 1);
        public ViewHost() => Navigation = new(Handle, value => WebViewChanged?.Invoke(value));
        public WebViewNavigation Navigation { get; }
        public bool FinishDuringCommand { get; set; }
        public ViewMetrics Metrics { get; } = new(new Size(320, 240), 1, new(), new(), new(), AppLifecycleState.resumed, 1, 1);
        public DorotiViewEpoch ViewEpoch { get; } = new(1, 1, 1, 320, 240, 320, 240, 1, 1, 0);
        public event Action<ViewMetrics>? MetricsChanged { add { } remove { } }
        public event Action<AppLifecycleState>? LifecycleChanged { add { } remove { } }
        public event Action? CloseRequested { add { } remove { } }
        public event Action? Closed { add { } remove { } }
        public event Action<PlatformViewHandle>? ViewFocused { add { } remove { } }
        public event Action<WebViewEvent>? WebViewChanged;
        public void Show() { }
        public void Resize(Size logicalSize) { }
        public void Close() { }
        public void Dispose() { }
        public long AllocateInstanceId() => 1;
        public PlatformViewSupport QuerySupport(PlatformViewRequest request) =>
            new("test", "test", request.ViewType, true, request.Composition, PlatformViewEffects.None, WebViewCommands: true);
        public ValueTask<PlatformViewHandle> CreateAsync(PlatformViewRequest request, CancellationToken token) => new(Handle);
        public PlatformViewHandle Resolve(long instanceId) => Handle;
        public PlatformViewState GetState(PlatformViewHandle handle) => PlatformViewState.Ready;
        public ValueTask AttachAsync(PlatformViewPlacement placement, CancellationToken token) => default;
        public ValueTask DetachAsync(PlatformViewHandle handle, CancellationToken token) => default;
        public ValueTask SetFocusAsync(PlatformViewHandle handle, bool focused, CancellationToken token) => default;
        public ValueTask DisposeAsync(PlatformViewHandle handle) => default;
        public void Finish(string url)
        {
            Navigation.Commit(url);
            Navigation.Complete(url);
        }
        public Task<WebViewResult> ExecuteWebViewAsync(PlatformViewHandle handle, WebViewCommand command, CancellationToken token)
        {
            if (command.DocumentGeneration > 0 && command.DocumentGeneration != Navigation.Generation)
            {
                return Task.FromException<WebViewResult>(new WebViewException(WebViewError.NavigationChanged, "Document retired."));
            }
            if (command.Operation == WebViewOperation.Navigate)
            {
                Navigation.Begin(command.Text, command.NavigationRequestId);
                if (FinishDuringCommand) Finish(command.Text!);
            }
            return Task.FromResult(new WebViewResult(1, Navigation.Id, Navigation.Generation,
                Json: command.Text == "null" ? "null" : null, IsUndefined: command.Text == "undefined",
                Url: Navigation.Url, IsLoading: Navigation.Loading) { DocumentReady = Navigation.Ready });
        }
    }
}

[JsonSerializable(typeof(string))]
internal sealed partial class WebViewTestJsonContext : JsonSerializerContext;
