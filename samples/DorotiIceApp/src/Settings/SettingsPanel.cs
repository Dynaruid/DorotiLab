using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Ui;
using static DorotiIceApp.Typography;

namespace DorotiIceApp;

internal sealed class SettingsPanel(IceController ice, GraphicsFeatureSupport? features,
    Action<IceSettings> change) : StatelessWidget
{
    private bool Supported => features?.Wgsl == true;
    private IceSettings Current => ice.Settings;

    public override Widget build(BuildContext context) => new ColoredBox(color: Deep, child: new ListView(
        primary: false, padding: EdgeInsets.CreateAll(24), children:
        [
            new Row(children: [
                new CustomPaint(size: new Size(28, 28), painter: new Snowflake()),
                new SizedBox(width: 11),
                new Expanded(child: Label("Thin ice", 26, weight: FontWeight.w700, spacing: -.8)),
                new Semantics(label: "Ice", child: new Switch(value: Current.Enabled && Supported, activeTrackColor: Mint, activeThumbColor: Deep,
                    onChanged: Supported ? v => change(Current with { Enabled = v }) : null))
            ]),
            new SizedBox(height: 10),
            Label(Supported ? "Wipe to thaw. Hold to crack." : "Ice unavailable", 15, Foam, FontWeight.w400),
            Section("ICE"),
            Control("Thickness", Current.Thickness, v => change(Current with { Thickness = v })),
            Control("Frost", Current.Frost, v => change(Current with { Frost = v })),
            Control("Refreeze", Current.Refreeze, v => change(Current with { Refreeze = v })),
            Section("RENDERING"),
            new Row(spacing: 4, children: Enum.GetValues<IceQuality>().Select(q => Button(q.ToString(),
                () => change(Current with { Quality = q }), Current.Quality == q, Supported)).ToList()),
            Section("ACTIONS"),
            new Row(spacing: 6, children: [Button("Melt all", ice.MeltAll), Button("Refreeze all", ice.RefreezeAll)]),
            new SizedBox(height: 6),
            new Row(spacing: 6, children: [Button("Crack center", ice.CrackCenter), Button("Clear cracks", ice.ClearCracks)]),
            new SizedBox(height: 20),
            new Divider(color: Track),
            new SizedBox(height: 8),
            Label(Supported ? "●   WGSL active" : "WGSL unavailable", 13, Supported ? Mint : Muted),
            new SizedBox(height: 5),
            Label(features?.Backend ?? "Waiting for renderer", 12, Muted),
            !Supported && features?.Reason is string reason ? Label(reason, 12, Muted) : new SizedBox()
        ]));

    private sealed class Snowflake : CustomPainter
    {
        public override void paint(Canvas canvas, Size size)
        {
            var paint = new Paint { color = Mint, strokeWidth = 2.3, strokeCap = StrokeCap.round };
            canvas.save();
            canvas.translate(14, 14);
            for (int i = 0; i < 6; i++)
            {
                canvas.drawLine(Offset.zero, new Offset(0, -13), paint);
                canvas.drawLine(new Offset(-3.5, -10), new Offset(0, -6.5), paint);
                canvas.drawLine(new Offset(3.5, -10), new Offset(0, -6.5), paint);
                canvas.rotate(Math.PI / 3);
            }
            canvas.restore();
        }

        public override bool shouldRepaint(CustomPainter oldDelegate) => false;
    }

    private static Widget Section(string name) => new Padding(padding: EdgeInsets.CreateOnly(top: 28, bottom: 14),
        child: Label(name, 11, Muted, FontWeight.w700, 1.8));

    private Widget Control(string title, double value, Action<double> changed) =>
        new Column(mainAxisSize: MainAxisSize.min, children:
        [
            new Row(children: [new Expanded(child: Label(title)), Label($"{value * 100:0}%", 14, Mint)]),
            new Semantics(label: title, child: new Slider(value: value, onChanged: Supported ? changed : null, activeColor: Mint,
                inactiveColor: new Color(0xff264256), padding: EdgeInsets.CreateSymmetric(horizontal: 10, vertical: 14)))
        ]);

    private Widget Button(string title, Action action, bool selected = false, bool? enabled = null) =>
        new Expanded(child: new TextButton(onPressed: (enabled ?? ice.Active) ? action : null,
            style: TextButton.styleFrom(backgroundColor: selected && Supported ? Mint : new Color(0xff133346),
                padding: EdgeInsets.CreateSymmetric(horizontal: 4, vertical: 13),
                shape: new RoundedRectangleBorder(borderRadius: BorderRadius.CreateCircular(16))),
            child: Label(title, 13, !(enabled ?? ice.Active) ? Muted : selected ? Deep : Foam)));
}
