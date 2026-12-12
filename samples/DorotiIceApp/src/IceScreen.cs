using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Scheduler;
using Doroti.Framework.Widgets;
using Doroti.Ui;

namespace DorotiIceApp;

internal sealed class IceScreen : StatefulWidget
{
    public override IState createState() => new ScreenState();

    private sealed class ScreenState : State<IceScreen>, WidgetsBindingObserver
    {
        private readonly IceController _ice = new();
        private readonly DemoPage _page = new();
        private IceSettings _settings = IceSettings.Default;
        private GraphicsFeatureSupport? _features;
        private int _attempt;

        public override void initState()
        {
            base.initState();
            WidgetsBinding.instance.addObserver(this);
            Probe();
        }

        // The renderer attaches its effect backend while recording the first scene.
        private void Probe() => SchedulerBinding.instance.addPostFrameCallback(_ =>
        {
            if (!mounted) return;
            var scene = View.of(context).GetCapabilityOrDefault<ISceneHostCapability>(DorotiCapabilityIds.GraphicsScene);
            setState(() => _features = scene?.Features);
            if (_features?.Wgsl != true && ++_attempt < 6) Probe();
        });

        public override void didChangeAppLifecycleState(AppLifecycleState state)
        {
            if (state == AppLifecycleState.resumed)
            {
                _attempt = 0;
                Probe();
                SchedulerBinding.instance.scheduleFrame();
            }
            else _ice.CancelContacts();
        }

        public override Widget build(BuildContext context)
        {
            bool reduced = MediaQuery.disableAnimationsOf(context);
            return new LayoutBuilder(builder: (_, box) =>
            {
                bool wide = box.maxWidth >= 730;
                double panel = wide ? 324 : Math.Min(box.maxHeight * .42, 320);
                _ice.Configure(_settings, _features?.Wgsl == true, reduced,
                    box.maxWidth - (wide ? panel : 0), box.maxHeight - (wide ? 0 : panel));
                return new Flex(direction: wide ? Axis.horizontal : Axis.vertical,
                    crossAxisAlignment: CrossAxisAlignment.stretch, children:
                    [
                        new Expanded(child: new Stack(fit: StackFit.expand, children: [_page, new IceOverlay(_ice)])),
                        new SizedBox(width: wide ? panel : null, height: wide ? null : panel,
                            child: new SettingsPanel(_ice, _features, s => setState(() => _settings = s)))
                    ]);
            });
        }

        public override void dispose()
        {
            WidgetsBinding.instance.removeObserver(this);
            _ice.Dispose();
            base.dispose();
        }
    }
}

internal static class Typography
{
    internal static readonly Color Deep = new(0xff061b28), Mint = new(0xff84efdc),
        Foam = new(0xffc2e3ed), Gold = new(0xffffd361), Track = new(0xff264256),
        Muted = new(0xff91aeba), White = new(0xffffffff);

    public static Widget Label(string title, double size = 14, Color? color = null, FontWeight? weight = null,
        double spacing = 0) => new Text(title, style: new Doroti.Framework.Painting.TextStyle(fontFamily: "Roboto", fontSize: size,
            fontWeight: weight ?? FontWeight.w500, color: color ?? White, height: 1.24, letterSpacing: spacing));
}
