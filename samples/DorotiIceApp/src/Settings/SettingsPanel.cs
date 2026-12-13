using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Runtime;
using Doroti.Ui;
using static DorotiIceApp.Typography;

namespace DorotiIceApp;

/// <summary>Controls laid over the shaded side of the window. While a slider is dragged only its
/// row stays, and the shade lifts everywhere else so the change shows on the glass.</summary>
internal sealed class SettingsPanel(IceController ice, GraphicsFeatureSupport? features, Action<IceSettings> change,
    bool wide, bool compact, bool expanded, Action<bool> expand, string? dragging, Action<string?> drag,
    FocusNode first) : StatelessWidget
{
    private const double Touch = 44;
    private bool Supported => features?.Wgsl == true;
    // The glass pass can run: WGSL is there and the window fits the effect memory.
    private bool Glass => ice.Supported && ice.IceFits;
    private IceSettings Current => ice.Settings;
    private Duration Fade => Duration.Create(milliseconds: ice.Reduced ? 0 : 140);

    public override Widget build(BuildContext context)
    {
        bool sliders = Glass && Current.Enabled;
        List<Widget> rows =
        [
            Toggle("Lantern", Current.Lit, v => change(Current with { Lit = v }), focusNode: first),
            Toggle("Flame motion", Current.FlameMotion, v => change(Current with { FlameMotion = v }),
                reason: ice.Reduced ? "Off while reduced motion is on" : null),
            Rule(),
            Toggle("Ice", Current.Enabled && Glass, v => change(Current with { Enabled = v }),
                reason: Glass ? null : ice.Unavailable),
            Level("Thickness", Current.Thickness, v => change(Current with { Thickness = v }), sliders),
            Level("Frost", Current.Frost, v => change(Current with { Frost = v }), sliders),
            Level("Refreeze", Current.Refreeze, v => change(Current with { Refreeze = v }), sliders),
            Dim(null, new Padding(padding: EdgeInsets.CreateOnly(top: 6, bottom: 4), child: new Row(children:
            [
                new Expanded(child: Act("Melt all", ice.MeltAll, ice.IceActive)),
                new SizedBox(width: 8),
                new Expanded(child: Act("Refreeze all", ice.RefreezeAll, ice.IceActive))
            ]))),
            Rule(),
            Dim(null, Disclosure()),
            Dim(null, expanded ? Rendering() : Guide())
        ];
        var content = new SingleChildScrollView(primary: false,
            padding: EdgeInsets.CreateOnly(left: 12, right: 12, bottom: 16),
            child: new Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: rows));
        // The shade fades out past the controls, towards the lantern.
        Color dark = new(0xf005090e), clear = new(0x0005090e);
        var shade = new DecoratedBox(decoration: new BoxDecoration(gradient: wide
            ? new LinearGradient(begin: Alignment.centerLeft, end: Alignment.centerRight, colors: [dark, new Color(0xd805090e), clear], stops: [0, .78, 1])
            : new LinearGradient(begin: Alignment.bottomCenter, end: Alignment.topCenter, colors: [dark, new Color(0xe005090e), clear], stops: [0, .84, 1])));
        return new Stack(children:
        [
            Positioned.CreateFill(child: new IgnorePointer(child: new AnimatedOpacity(
                opacity: dragging is null ? 1 : 0, duration: Fade, child: shade))),
            new Padding(padding: wide ? EdgeInsets.CreateOnly(top: 56, right: 56) : EdgeInsets.CreateOnly(top: 44),
                child: new Semantics(container: true, explicitChildNodes: true, label: "Controls", child: content))
        ]);
    }

    private static Widget Rule() => new Padding(padding: EdgeInsets.CreateSymmetric(vertical: 6, horizontal: 8),
        child: new SizedBox(height: 1, child: new ColoredBox(color: Line)));

    // Rows keep their place while another one is dragged; they only fade.
    private Widget Dim(string? title, Widget child)
    {
        bool mine = title is not null && dragging == title;
        return new AnimatedOpacity(opacity: dragging is null || mine ? 1 : .06, duration: Fade,
            child: new DecoratedBox(decoration: new BoxDecoration(color: mine ? new Color(0xc005090e) : new Color(0x0005090e),
                borderRadius: BorderRadius.CreateCircular(8)), child: child));
    }

    private static ButtonStyle Plain(BorderSide? side = null) => TextButton.styleFrom(
        foregroundColor: White, disabledForegroundColor: Faint, overlayColor: White,
        padding: EdgeInsets.CreateSymmetric(horizontal: 8, vertical: 4), minimumSize: new Size(0, Touch),
        tapTargetSize: MaterialTapTargetSize.shrinkWrap, side: side,
        shape: new RoundedRectangleBorder(borderRadius: BorderRadius.CreateCircular(6)));

    private Widget Toggle(string title, bool value, Action<bool> changed, string? reason = null, FocusNode? focusNode = null)
    {
        bool enabled = reason is null;
        Widget Choice(string text, bool selected) => Label(text, 14, !enabled ? Faint : selected ? White : Muted,
            selected ? FontWeight.w700 : FontWeight.w400);
        Widget button = new TextButton(focusNode: focusNode, style: Plain(), onPressed: enabled ? () => changed(!value) : null,
            child: new Row(children:
            [
                new Expanded(child: Label(title, 14, enabled ? White : Faint)),
                Choice("On", value), new SizedBox(width: 14), Choice("Off", !value)
            ]));
        return Dim(null, new Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children:
        [
            new Semantics(container: true, excludeSemantics: true, button: true, enabled: enabled, focusable: enabled,
                label: title, toggled: value, hint: reason, onTap: enabled ? () => changed(!value) : null, child: button),
            reason is null ? new SizedBox() : new Padding(padding: EdgeInsets.CreateOnly(left: 8, right: 8, bottom: 8),
                child: Label(reason, 12, Muted, FontWeight.w400))
        ]));
    }

    private Widget Level(string title, double value, Action<double> changed, bool enabled)
    {
        var name = Label(title, 14, enabled ? White : Faint);
        var amount = Label($"{value * 100:0}%", 14, enabled ? White : Faint, FontWeight.w700);
        Widget slider = new Semantics(label: title, child: new Slider(value: value, onChanged: enabled ? changed : null,
            onChangeStart: _ => drag(title), onChangeEnd: _ => drag(null),
            activeColor: Foam, inactiveColor: Line, thumbColor: White,
            semanticFormatterCallback: v => $"{v * 100:0} percent",
            padding: EdgeInsets.CreateSymmetric(horizontal: 10, vertical: 14)));
        // Narrow panels and large text put the slider under its label and value.
        return Dim(title, compact
            ? new Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children:
            [
                new Padding(padding: EdgeInsets.CreateOnly(left: 8, right: 8, top: 8),
                    child: new Row(children: [new Expanded(child: name), amount])),
                new ConstrainedBox(constraints: new BoxConstraints(minHeight: Touch), child: slider)
            ])
            : new ConstrainedBox(constraints: new BoxConstraints(minHeight: Touch), child: new Row(children:
            [
                new Padding(padding: EdgeInsets.CreateOnly(left: 8), child: new SizedBox(width: 78, child: name)),
                new Expanded(child: slider),
                new Padding(padding: EdgeInsets.CreateOnly(right: 8), child: new SizedBox(width: 42,
                    child: new Align(alignment: Alignment.centerRight, child: amount)))
            ])));
    }

    private static Widget Act(string title, Action action, bool enabled) => new TextButton(
        style: Plain(new BorderSide(color: Line, width: 1)), onPressed: enabled ? action : null,
        child: Label(title, 14, enabled ? White : Faint));

    private Widget Disclosure() => new Semantics(container: true, excludeSemantics: true, button: true, focusable: true,
        label: "Rendering", value: Current.Quality.ToString(), expanded: expanded, onTap: () => expand(!expanded),
        child: new TextButton(style: Plain(), onPressed: () => expand(!expanded), child: new Row(children:
        [
            new Expanded(child: Label("Rendering")),
            Label(expanded ? "Hide" : Current.Quality.ToString(), 14, Muted, FontWeight.w400)
        ])));

    private Widget Rendering() => new Column(mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.stretch, children:
        [
            new Row(children: Enum.GetValues<IceQuality>().Select(Widget (q) => new Expanded(child: new Semantics(
                container: true, excludeSemantics: true, button: true, enabled: ice.Supported, focusable: ice.Supported,
                inMutuallyExclusiveGroup: true, selected: Current.Quality == q, label: q + " quality",
                onTap: ice.Supported ? () => change(Current with { Quality = q }) : null,
                child: new TextButton(style: Plain(), onPressed: ice.Supported ? () => change(Current with { Quality = q }) : null,
                    child: Label(q.ToString(), 14, !ice.Supported ? Faint : Current.Quality == q ? White : Muted,
                        Current.Quality == q ? FontWeight.w700 : FontWeight.w400))))).ToList()),
            Note(features?.Backend ?? "Waiting for the renderer"),
            Note(Supported ? "WGSL supported" : "WGSL unavailable. " + (features?.Reason ?? "No reason reported.")),
            Supported && ice.Unavailable is string limit ? Note(limit) : new SizedBox()
        ]);

    // The gestures the hints taught, with the reason next to any that cannot be used now.
    private Widget Guide() => new Column(mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.stretch, children:
        [
            Note("Drag to clear the frost", ice.IceActive ? null : !Supported ? "needs WGSL"
                : !Glass ? "window too large" : "Ice is off"),
            Note("Hold, then move to look around", ice.Reduced ? "off with reduced motion" : null),
            Note("Tap the lantern to turn it off or on"),
            Note("Keys: arrows look around, Enter or Space lights the lantern, Esc closes")
        ]);

    private static Widget Note(string text, string? unavailable = null) => new Padding(
        padding: EdgeInsets.CreateSymmetric(horizontal: 8, vertical: 3),
        child: Label(unavailable is null ? text : $"{text} ({unavailable})", 12, unavailable is null ? Muted : Faint,
            FontWeight.w400));
}
