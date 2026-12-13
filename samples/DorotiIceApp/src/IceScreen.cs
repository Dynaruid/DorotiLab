using Doroti.Framework.Foundation;
using Doroti.Framework.Gestures;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Scheduler;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Runtime;
using Doroti.Ui;
using static DorotiIceApp.Typography;
using PointerDownEvent = Doroti.Framework.Gestures.PointerDownEvent;
using PointerEvent = Doroti.Framework.Gestures.PointerEvent;

namespace DorotiIceApp;

internal sealed class IceScreen : StatefulWidget
{
    public override IState createState() => new ScreenState();

    private sealed class ScreenState : State<IceScreen>, WidgetsBindingObserver
    {
        private readonly IceController _ice = new();
        private readonly FocusNode _scene = new(debugLabel: "Window"), _controls = new(debugLabel: "Controls"),
            _lantern = new(debugLabel: "Lantern");
        private IceSettings _settings = IceSettings.Default;
        private GraphicsFeatureSupport? _features;
        private int _attempt;
        private long _budget;
        private bool _open, _expanded, _keyboard;
        private string? _dragging;

        public override void initState()
        {
            base.initState();
            WidgetsBinding.instance.addObserver(this);
            _ice.addListener(Rebuild);
            _ice.SettingsChanged += Change;
            _scene.addListener(Rebuild);
            _controls.addListener(Rebuild);
            HardwareKeyboard.instance.addHandler(KeyUsed);
            GestureBinding.instance.pointerRouter.addGlobalRoute(PointerUsed);
            Probe();
        }

        private void Rebuild() { if (mounted) setState(() => { }); }
        private void Change(IceSettings settings) { if (mounted) setState(() => _settings = settings); }

        // The outline around the window shows only while the keyboard is in use.
        private bool KeyUsed(KeyEvent e)
        {
            if (!_keyboard && mounted) setState(() => _keyboard = true);
            return false;
        }

        private void PointerUsed(PointerEvent e)
        {
            if (_keyboard && e is PointerDownEvent && mounted) setState(() => _keyboard = false);
        }

        // The renderer attaches its effect backend while recording the first scene.
        private void Probe() => SchedulerBinding.instance.addPostFrameCallback(_ =>
        {
            if (!mounted) return;
            var scene = View.of(context).GetCapabilityOrDefault<ISceneHostCapability>(DorotiCapabilityIds.GraphicsScene);
            // Read between frames, when no effect of this app is holding memory.
            setState(() =>
            {
                _features = scene?.Features;
                _budget = Math.Max(_budget, _features?.EffectBudgetBytes ?? 0);
            });
            if (_features?.Wgsl != true && ++_attempt < 6) Probe();
        });

        public override void didChangeAppLifecycleState(AppLifecycleState state)
        {
            if (state == AppLifecycleState.resumed)
            {
                _attempt = 0;
                Probe();
                _ice.SetVisible(true);
                SchedulerBinding.instance.scheduleFrame();
            }
            // Losing activation cancels the gesture; leaving the screen also stops every frame.
            else if (state == AppLifecycleState.inactive) _ice.CancelInput();
            else _ice.SetVisible(false);
        }

        private void Open()
        {
            _ice.CancelInput();
            setState(() => _open = true);
            SchedulerBinding.instance.addPostFrameCallback(_ => { if (mounted && _open) _lantern.requestFocus(); });
        }

        private void Close()
        {
            setState(() =>
            {
                _open = false;
                _dragging = null;
            });
            _controls.requestFocus();
        }

        // Esc folds Rendering first; the next one closes the controls.
        private KeyEventResult Keys(FocusNode node, KeyEvent e)
        {
            if (!_open || e.logicalKey != LogicalKeyboardKey.escape) return KeyEventResult.ignored;
            if (e is KeyDownEvent)
            {
                if (_expanded) setState(() => _expanded = false);
                else Close();
            }
            return KeyEventResult.handled;
        }

        public override Widget build(BuildContext context)
        {
            bool reduced = MediaQuery.disableAnimationsOf(context) || App.ReducedMotion;
            double text = MediaQuery.textScalerOf(context).scale(14) / 14;
            var fade = Duration.Create(milliseconds: reduced ? 0 : 160);
            return new LayoutBuilder(builder: (_, box) =>
            {
                double width = box.maxWidth, height = box.maxHeight;
                _ice.Configure(_settings, _features, _budget, MediaQuery.devicePixelRatioOf(context), reduced, width, height);
                bool wide = width >= height;
                double panel = wide ? Math.Clamp(width * .36, 264, 360) + 56 : width;
                bool compact = (wide ? panel - 56 : panel) < 300 || text > 1.25;
                string? hint = _open ? null : _ice.Hint;
                bool ring = _keyboard && !_open && _scene.hasPrimaryFocus;

                List<Widget> ui =
                [
                    Positioned.CreateFill(child: new IgnorePointer(child: new DecoratedBox(decoration: new BoxDecoration(
                        border: Border.CreateAll(color: ring ? Foam : new Color(0x00000000), width: 2))))),
                    new Positioned(left: 20, top: 8, child: new IgnorePointer(child: new SizedBox(height: 44,
                        child: new Align(alignment: Alignment.centerLeft,
                            child: new Semantics(header: true, child: Label("Vesper", 15, Foam, spacing: .4)))))),
                    new Positioned(left: 20, right: 20, bottom: 20, child: new IgnorePointer(child: new AnimatedSwitcher(
                        duration: fade, child: hint is null ? new SizedBox(key: new ValueKey<string>("")) : new Align(
                            key: new ValueKey<string>(hint), heightFactor: 1, child: new Semantics(liveRegion: true, child: new DecoratedBox(
                                decoration: new BoxDecoration(color: new Color(0x8005090e), borderRadius: BorderRadius.CreateCircular(8)),
                                child: new Padding(padding: EdgeInsets.CreateSymmetric(horizontal: 14, vertical: 8),
                                    child: Label(hint, 14, White, FontWeight.w400))))))))
                ];
                if (_open)
                {
                    // A tap outside only closes the controls; it never reaches the window.
                    ui.Add(Positioned.CreateFill(child: new Semantics(label: "Close controls", button: true, onTap: Close,
                        child: new GestureDetector(behavior: HitTestBehavior.opaque, onTap: Close))));
                    var settings = new GestureDetector(behavior: HitTestBehavior.opaque, onTap: () => { },
                        child: new SettingsPanel(_ice, _features, Change, wide, compact, _expanded,
                            value => setState(() => _expanded = value), _dragging,
                            value => setState(() => _dragging = value), _lantern));
                    // Part of the scene always stays in view next to the controls.
                    ui.Add(wide
                        ? new Positioned(left: 0, top: 0, bottom: 0, width: Math.Min(panel, width * .62), child: settings)
                        : new Positioned(left: 0, right: 0, bottom: 0, child: new ConstrainedBox(
                            constraints: new BoxConstraints(maxHeight: Math.Max(height * .52, Math.Min(height - 120, 260))),
                            child: settings)));
                }
                ui.Add(new Positioned(right: 12, top: 8, child: new Semantics(container: true,
                    hint: _open ? null : "Lantern, flame, ice and rendering settings",
                    child: new DecoratedBox(position: DecorationPosition.foreground, decoration: new BoxDecoration(
                        borderRadius: BorderRadius.CreateCircular(8), border: Border.CreateAll(width: 2,
                            color: _keyboard && _controls.hasPrimaryFocus ? Foam : new Color(0x00000000))),
                    child: new TextButton(focusNode: _controls, onPressed: _open ? Close : Open,
                        style: TextButton.styleFrom(foregroundColor: White, overlayColor: White,
                            backgroundColor: new Color(0x6605090e), minimumSize: new Size(88, 44),
                            padding: EdgeInsets.CreateSymmetric(horizontal: 16),
                            shape: new RoundedRectangleBorder(borderRadius: BorderRadius.CreateCircular(8))),
                        child: Label(_open ? "Close" : "Controls", 14))))));

                return new Focus(canRequestFocus: false, skipTraversal: true, onKeyEvent: Keys,
                    child: new Stack(fit: StackFit.expand, children:
                    [
                        new IceOverlay(_ice, _scene, !_open),
                        new SafeArea(child: new Stack(fit: StackFit.expand, children: ui))
                    ]));
            });
        }

        public override void dispose()
        {
            WidgetsBinding.instance.removeObserver(this);
            HardwareKeyboard.instance.removeHandler(KeyUsed);
            GestureBinding.instance.pointerRouter.removeGlobalRoute(PointerUsed);
            _ice.SettingsChanged -= Change;
            _ice.removeListener(Rebuild);
            _ice.dispose();
            _scene.dispose();
            _controls.dispose();
            _lantern.dispose();
            base.dispose();
        }
    }
}

internal static class Typography
{
    internal static readonly Color White = new(0xfff4f7fa), Foam = new(0xffc9d7e4), Muted = new(0xff93a5b6),
        Faint = new(0xff566573), Line = new(0x33c9d7e4), Night = new(0xff05090e);

    public static Widget Label(string title, double size = 14, Color? color = null, FontWeight? weight = null,
        double spacing = 0) => new Text(title, style: new Doroti.Framework.Painting.TextStyle(fontFamily: "Roboto", fontSize: size,
            fontWeight: weight ?? FontWeight.w500, color: color ?? White, height: 1.3, letterSpacing: spacing));
}
