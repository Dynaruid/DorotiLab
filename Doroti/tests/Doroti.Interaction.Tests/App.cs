using System.Collections.Concurrent;
using System.Reflection;
using Doroti.Framework;
using Doroti.Framework.Foundation;
using Doroti.Framework.Rendering;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Hosting;
using Doroti.Runtime;
using Doroti.Skia.Rendering;
using Doroti.Ui;
using SkiaSharp;
using M = Doroti.Material;
using Size = Doroti.Ui.Size;

/// <summary>
/// An application in an 800 by 600 view without a window. It uses the production bootstrap, text
/// layout and frame pipeline, and takes pointer and key input. Frames advance a virtual 60 Hz
/// clock; timers run in real time.
/// </summary>
internal sealed class App : IDisposable
{
    internal const double Width = 800, Height = 600;

    private readonly AppSynchronizationContext _context = new();
    private readonly SynchronizationContext? _previousContext = SynchronizationContext.Current;
    private readonly Action<DartFutureDiagnostic>? _previousSink = DartRuntimePrimitives.FutureDiagnosticSink;
    private static readonly ConcurrentQueue<Exception> _errors = new();
    private readonly DorotiHostSession _session;
    private readonly SkiaSceneRenderer _renderer;
    private readonly DorotiView _view;
    private TimeSpan _clock;

    internal App(Func<Widget> root, HostOperatingSystem system = HostOperatingSystem.windows)
    {
        Host = new Host(system);
        SynchronizationContext.SetSynchronizationContext(_context);
        DartRuntimePrimitives.FutureDiagnosticSink = diagnostic => _errors.Enqueue(diagnostic.Exception);
        _session = new DorotiHostSession(new DorotiWidgetEntrypoint(root), applicationDispatcher: new AppDispatcher(_context));
        var background = new Color(0xffffffff);
        _renderer = new SkiaSceneRenderer(1, Host, background, background, "interaction/cpu",
            Doroti.Skia.RuntimeEffects.DorotiSkiaRuntimeEffects.ValidationBackend, "interaction/cpu");
        var capabilities = new DorotiViewCapabilities("interaction")
            .Register<IViewHostCapability>(DorotiCapabilityIds.ViewLifecycleMetrics, Host)
            .Register<IFrameHostCapability>(DorotiCapabilityIds.ViewFrameDispatch, Host)
            .Register<IInputHostCapability>(DorotiCapabilityIds.InputEvents, Host)
            .Register<IPlatformEnvironmentHostCapability>(DorotiCapabilityIds.PlatformEnvironment, Host)
            .Register<ISceneHostCapability>(DorotiCapabilityIds.GraphicsScene, _renderer)
            .Register<IParagraphHostCapability>(DorotiCapabilityIds.GraphicsText, _renderer)
            .Register<IFontHostCapability>(DorotiCapabilityIds.GraphicsFont, _renderer)
            .Register<IImageHostCapability>(DorotiCapabilityIds.GraphicsImage, _renderer)
            .Register<IPlatformMessageHostCapability>(DorotiCapabilityIds.PlatformMessaging, Host)
            .Register<IPlatformServicesHostCapability>(DorotiCapabilityIds.PlatformServices, Host)
            .Register<IPlatformFeedbackHostCapability>(DorotiCapabilityIds.PlatformFeedback, Host)
            .Register<IPlatformViewHostCapability>(DorotiCapabilityIds.PlatformViews, new PlatformViewHost())
            .Register<ITextInputHostCapability>(DorotiCapabilityIds.TextInput, Input);
        _session.Start(deferFrameworkBootstrap: true);
        using (_session.dispatcher.EnterScope())
        {
            // Each dispatcher has its own handler, so this belongs inside the scope.
            FlutterError.onError = details => _errors.Enqueue(details.exceptionThrown);
            _view = _session.dispatcher.RegisterView(1, capabilities);
            _session.AttachView(_view);
            _renderer.AttachSurface(() => { });
            _view.ScheduleFrame(DorotiUiInvocation.Managed("interaction initial scene"));
        }
        Settle();
    }

    /// <summary>A Material application whose home is a scaffold with this body.</summary>
    internal static App Material(Widget body, Widget? drawer = null, TargetPlatform? platform = null,
        GlobalKey<M.ScaffoldState>? scaffold = null) => new(() => new M.MaterialApp(
            debugShowCheckedModeBanner: false,
            theme: platform is { } value ? M.ThemeData.Create(platform: value) : null,
            home: new M.Scaffold(key: scaffold, drawer: drawer, body: body)));

    internal Host Host { get; }
    internal TextInputHost Input { get; } = new();

    /// <summary>Runs framework code as an event of this view: microtasks wait until it is over.</summary>
    internal T Run<T>(Func<T> callback)
    {
        T result = default!;
        _view.DispatchPlatformEventAsync(() => result = callback()).AsTask().GetAwaiter().GetResult();
        return result;
    }

    internal void Run(Action callback) => Run<object?>(() => { callback(); return null; });

    /// <summary>One frame: posted work, then the frame callback if one is scheduled.</summary>
    internal void Pump(int frames = 1)
    {
        for (var i = 0; i < frames; i++)
        {
            _context.Drain();
            Host.TakeFrame()?.Invoke(_clock);
            _context.Drain();
            _clock += TimeSpan.FromTicks(166_667);
        }
    }

    /// <summary>
    /// Frames until none is scheduled, up to ten seconds of the virtual clock. What follows a future
    /// can come back from another thread, so it takes a few quiet milliseconds to be done.
    /// </summary>
    internal void Settle()
    {
        Pump(2);
        for (int i = 0, quiet = 0; i < 600 && quiet < 4; i++)
        {
            var work = Host.HasFrame || _context.HasWork;
            quiet = work ? 0 : quiet + 1;
            if (!work) Thread.Sleep(3);
            Pump();
        }
    }

    /// <summary>Real time, for timers, with the frames that fall in it.</summary>
    internal void Wait(int milliseconds)
    {
        var until = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < until)
        {
            Thread.Sleep(5);
            Pump();
        }
    }

    /// <summary>The pixels of the last frame, one for each logical pixel.</summary>
    internal SKBitmap Paint()
    {
        using var surface = SKSurface.Create(new SKImageInfo((int)Width, (int)Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        var painted = _renderer.Paint(surface, (int)Width, (int)Height, Host.ResizeTarget);
        if (painted.Completion is { } completion) _renderer.CompletePaint(completion);
        using var image = surface.Snapshot();
        return SKBitmap.FromImage(image);
    }

    internal void Down(Offset at, PointerDeviceKind kind = PointerDeviceKind.touch, long buttons = 1)
    {
        Host.Pointer(_clock, PointerChange.add, at, 0, kind);
        Host.Pointer(_clock, PointerChange.down, at, buttons, kind);
        Pump();
    }

    internal void Move(Offset at, PointerDeviceKind kind = PointerDeviceKind.touch)
    {
        Host.Pointer(_clock, PointerChange.move, at, 1, kind);
        Pump();
    }

    internal void Up(Offset at, PointerDeviceKind kind = PointerDeviceKind.touch)
    {
        Host.Pointer(_clock, PointerChange.up, at, 0, kind);
        Host.Pointer(_clock, PointerChange.remove, at, 0, kind);
        Pump();
    }

    internal void Tap(Offset at)
    {
        Down(at);
        Up(at);
    }

    /// <summary>Drags in steps of one frame. A hold at the end removes the fling.</summary>
    internal void Drag(Offset from, Offset by, int steps = 20, int hold = 0)
    {
        Down(from);
        for (var i = 1; i <= steps; i++) Move(from + by * (i / (double)steps));
        for (var i = 0; i < hold; i++) Move(from + by);
        Up(from + by);
    }

    internal void Key(PhysicalKeyboardKey physical, LogicalKeyboardKey logical)
    {
        Host.Key(_clock, KeyEventType.down, physical.usbHidUsage, logical.keyId);
        Pump();
        Host.Key(_clock, KeyEventType.up, physical.usbHidUsage, logical.keyId);
        Pump();
    }

    /// <summary>The state of a widget that is in the tree.</summary>
    internal T State<T>(GlobalKey<T> key) where T : class, IState =>
        Run(() => key.currentState) ?? throw new InvalidOperationException($"no {typeof(T).Name} is in the tree");

    internal IEnumerable<Element> Elements(Element? under = null)
    {
        var result = new List<Element>();
        void Visit(Element element)
        {
            result.Add(element);
            element.visitChildren(Visit);
        }
        Run(() => Visit(under ?? WidgetsBinding.instance.rootElement!));
        return result;
    }

    internal IEnumerable<Element> All<T>(Element? under = null) where T : Widget =>
        Elements(under).Where(element => element.widget is T);

    internal Element One<T>(Element? under = null) where T : Widget => All<T>(under).Single();

    internal Element Text(string text) => All<Text>().Single(element => ((Text)element.widget).data == text);

    internal Rect Bounds(Element element) => Run(() =>
    {
        var box = (RenderBox)element.findRenderObject()!;
        return box.localToGlobal(Offset.zero) & box.size;
    });

    /// <summary>
    /// The framework must have reported no error since the case began. Every case ends with this
    /// check; a case calls it itself to name the step that failed.
    /// </summary>
    internal static void CheckNoErrors(string message)
    {
        if (_errors.TryDequeue(out var error)) throw new InvalidOperationException($"{message}: {error.Message}", error);
    }

    /// <summary>The messages of the errors reported since the case began, which then count as expected.</summary>
    internal static List<string> TakeErrors()
    {
        var messages = new List<string>();
        while (_errors.TryDequeue(out var error)) messages.Add(error.Message);
        return messages;
    }

    /// <summary>Drops the errors whose message has this text, or all of them.</summary>
    internal static void ForgetErrors(string text = "")
    {
        for (var i = _errors.Count; i > 0 && _errors.TryDequeue(out var error); i--)
            if (!error.Message.Contains(text, StringComparison.Ordinal)) _errors.Enqueue(error);
    }

    public void Dispose()
    {
        try
        {
            using (_session.dispatcher.EnterScope())
            {
                _session.DetachView(_view);
                _view.Dispose();
            }
            _session.Dispose();
            _renderer.Dispose();
        }
        finally
        {
            DartRuntimePrimitives.FutureDiagnosticSink = _previousSink;
            SynchronizationContext.SetSynchronizationContext(_previousContext);
        }
    }

    private sealed class AppSynchronizationContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback, object?)> _queue = new();
        public override void Post(SendOrPostCallback d, object? state) => _queue.Enqueue((d, state));
        public override void Send(SendOrPostCallback d, object? state) => d(state);
        public override SynchronizationContext CreateCopy() => this;
        internal bool HasWork => !_queue.IsEmpty;
        internal void Drain()
        {
            for (var i = 0; i < 10_000 && _queue.TryDequeue(out var work); i++) work.Item1(work.Item2);
        }
    }

    private sealed class AppDispatcher(AppSynchronizationContext context) : IDorotiApplicationDispatcher
    {
        private readonly int _thread = Environment.CurrentManagedThreadId;
        public bool HasThreadAccess => Environment.CurrentManagedThreadId == _thread;

        public async ValueTask InvokeAsync(Action callback, CancellationToken cancellationToken = default) =>
            await InvokeAsync<object?>(() => { callback(); return null; }, cancellationToken);

        public ValueTask<T> InvokeAsync<T>(Func<T> callback, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (HasThreadAccess) return ValueTask.FromResult(callback());
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            context.Post(_ =>
            {
                try { completion.TrySetResult(callback()); }
                catch (Exception error) { completion.TrySetException(error); }
            }, null);
            return new(completion.Task);
        }
    }
}

internal sealed class Host(HostOperatingSystem system) : IViewHostCapability, IFrameHostCapability, IInputHostCapability,
    IPlatformEnvironmentHostCapability, ISkiaSceneRendererHost, IPlatformMessageHostCapability,
    IPlatformServicesHostCapability, IPlatformFeedbackHostCapability, IViewFocusRequestCapability
{
    private Action<TimeSpan>? _frame;
    private long _input;
    private Offset? _pointer;

    internal string? Clipboard { get; set; }

    /// <summary>What the framework sent to the platform, and what the platform answers.</summary>
    internal List<(string Channel, byte[] Data)> Messages { get; } = [];
    internal Func<string, ReadOnlyMemory<byte>?>? Reply { get; set; }

    public ViewMetrics Metrics { get; } = new(new Size(App.Width, App.Height), 1, ViewPadding.zero, ViewPadding.zero,
        ViewPadding.zero, AppLifecycleState.resumed, 1, 1);
    public PlatformConfiguration Configuration { get; } = new([], Brightness.light, false, false, system);
    public long InputSequence => _input;
    public long SurfaceGeneration => Metrics.surfaceGeneration;
    public DorotiResizeEpoch ResizeTarget => new(1, App.Width, App.Height, (int)App.Width, (int)App.Height, 1, 1, 0);
    public DorotiViewEpoch ViewEpoch => new(1, 1, Metrics.generation, App.Width, App.Height, (int)App.Width, (int)App.Height, 1, 1, 0);

    public event Action<ViewMetrics>? MetricsChanged { add { } remove { } }
    public event Action<AppLifecycleState>? LifecycleChanged { add { } remove { } }
    public event Action? CloseRequested { add { } remove { } }
    public event Action? Closed { add { } remove { } }
    public event Action<PlatformConfiguration>? ConfigurationChanged { add { } remove { } }
    public event Action<PointerDataPacket>? PointerData;
    public event Action<KeyData>? KeyData;
    public event Action<RawFocusData>? FocusData { add { } remove { } }
    public event Action<int, SemanticsAction, object?>? SemanticsAction { add { } remove { } }
    public event Action<long, TimeSpan>? InputReceived;

    internal bool HasFrame => _frame is not null;
    public void ScheduleFrame(Action<TimeSpan> callback) => _frame = callback;
    internal Action<TimeSpan>? TakeFrame() => Interlocked.Exchange(ref _frame, null);
    public void RequestInvalidate() { }
    public ValueTask<ReadOnlyMemory<byte>?> SendAsync(string channel, ReadOnlyMemory<byte>? data,
        CancellationToken cancellationToken = default)
    {
        Messages.Add((channel, data?.ToArray() ?? []));
        return ValueTask.FromResult(Reply?.Invoke(channel));
    }

    public void SetMessageHandler(string channel, PlatformMessageHandler? handler) { }
    public ValueTask<string?> GetClipboardTextAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(Clipboard);
    public ValueTask SetClipboardTextAsync(string text, CancellationToken cancellationToken = default)
    {
        Clipboard = text;
        return ValueTask.CompletedTask;
    }
    public ValueTask<PlatformFeedbackResult> PlaySoundAsync(PlatformSystemSound sound, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(new PlatformFeedbackResult(PlatformFeedbackStatus.Scheduled));
    public ValueTask<PlatformFeedbackResult> HapticAsync(PlatformHaptic haptic, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(new PlatformFeedbackResult(PlatformFeedbackStatus.Scheduled));
    public void RequestFocus(ViewFocusState state, ViewFocusDirection direction) { }
    public void SetCursor(DorotiMouseCursorKind cursor) { }
    public void UpdateSemantics(SemanticsUpdate update) { }
    public void ClearSemantics() { }
    public void Show() { }
    public void Resize(Size logicalSize) { }
    public void Close() { }
    public void Dispose() { }

    internal void Pointer(TimeSpan time, PointerChange change, Offset at, long buttons, PointerDeviceKind kind)
    {
        var delta = at - (_pointer ?? at);
        _pointer = change == PointerChange.remove ? null : at;
        InputReceived?.Invoke(++_input, time);
        // A browser and Android number the mouse or the first finger the same way every time.
        PointerData?.Invoke(new PointerDataPacket(
            [new(1, time, change, kind, 1, at.dx, at.dy, delta.dx, delta.dy, buttons, pointerIdentifier: 1)]));
    }

    internal void Pointers(params PointerData[] data)
    {
        InputReceived?.Invoke(++_input, data[^1].timeStamp);
        PointerData?.Invoke(new PointerDataPacket(data));
    }

    internal void Key(TimeSpan time, KeyEventType type, long physical, long logical)
    {
        InputReceived?.Invoke(++_input, time);
        KeyData?.Invoke(new(1, time, type, physical, logical, false));
    }
}

/// <summary>An on-screen keyboard that shows nothing and can press its action key.</summary>
internal sealed class TextInputHost : ITextInputHostCapability
{
    public event Action<DorotiTextEditingState>? EditingStateChanged { add { } remove { } }
    public event Action<DorotiTextInputAction>? ActionPerformed;
    public void SetClient(DorotiTextInputConfiguration configuration, DorotiTextEditingState initialState) { }
    public void UpdateState(DorotiTextEditingState state) { }
    public void SetCaretRect(Rect logicalRect) { }
    public void ClearClient() { }
    internal void Press(DorotiTextInputAction action) => ActionPerformed?.Invoke(action);
}

/// <summary>Knows every platform view by its number, so a scene can hold one. It shows nothing.</summary>
internal sealed class PlatformViewHost : IPlatformViewHostCapability
{
    public ulong OwnerViewId => 1;
    public event Action<PlatformViewHandle>? ViewFocused { add { } remove { } }
    public PlatformViewHandle Resolve(long instanceId) => new(OwnerViewId, instanceId, 1);
    public PlatformViewState GetState(PlatformViewHandle handle) => PlatformViewState.Ready;
    public PlatformViewSupport QuerySupport(PlatformViewRequest request) => throw new NotSupportedException();
    public ValueTask<PlatformViewHandle> CreateAsync(PlatformViewRequest request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
    public ValueTask AttachAsync(PlatformViewPlacement placement, CancellationToken cancellationToken = default) => default;
    public ValueTask DetachAsync(PlatformViewHandle handle, CancellationToken cancellationToken = default) => default;
    public ValueTask SetFocusAsync(PlatformViewHandle handle, bool focused, CancellationToken cancellationToken = default) => default;
    public ValueTask DisposeAsync(PlatformViewHandle handle) => default;
}

/// <summary>Framework members that are not public.</summary>
internal static class Internal
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static object New(Type sibling, string type, params object?[] args)
    {
        var target = sibling.Assembly.GetType($"{sibling.Namespace}.{type}", throwOnError: true)!;
        return target.GetConstructors(Any).Single().Invoke(args);
    }

    private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>Calls a static method of a class that is found by its name next to another one.</summary>
    internal static object? Call(Type sibling, string type, string method, params object?[] args)
    {
        var target = sibling.Assembly.GetType($"{sibling.Namespace}.{type}", throwOnError: true)!;
        try
        {
            return (target.GetMethod(method, AnyStatic) ?? throw new MissingMethodException(type, method)).Invoke(null, args);
        }
        catch (TargetInvocationException error) when (error.InnerException is { } inner)
        {
            throw inner;
        }
    }

    /// <summary>Calls a method that is not public.</summary>
    internal static object? Invoke(object instance, string method, params object?[] args)
    {
        for (var type = instance.GetType(); type is not null; type = type.BaseType)
        {
            if (type.GetMethod(method, Any | BindingFlags.DeclaredOnly) is not { } found) continue;
            try { return found.Invoke(instance, args); }
            catch (TargetInvocationException error) when (error.InnerException is { } inner) { throw inner; }
        }
        throw new MissingMethodException(instance.GetType().Name, method);
    }

    /// <summary>A static field or property of a class that is found by its name next to another one.</summary>
    internal static object? Static(Type sibling, string type, string member)
    {
        var target = sibling.Assembly.GetType($"{sibling.Namespace}.{type}", throwOnError: true)!;
        if (target.GetField(member, AnyStatic) is { } field) return field.GetValue(null);
        return (target.GetProperty(member, AnyStatic) ?? throw new MissingMemberException(type, member)).GetValue(null);
    }

    internal static object? Get(object instance, string property)
    {
        for (var type = instance.GetType(); type is not null; type = type.BaseType)
            if (type.GetProperty(property, Any | BindingFlags.DeclaredOnly) is { } found) return found.GetValue(instance);
        throw new MissingMemberException(instance.GetType().Name, property);
    }
}
