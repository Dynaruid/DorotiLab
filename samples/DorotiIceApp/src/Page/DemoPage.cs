using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Ui;
using static DorotiIceApp.Typography;

namespace DorotiIceApp;

internal sealed class DemoPage : StatefulWidget
{
    public override IState createState() => new PageState();

    private sealed class PageState : State<DemoPage>
    {
        private readonly Pip _pip = new();
        private bool _stream;
        private int _taps;
        private static readonly string[] Notes =
        [
            "Investigated a suspicious bubble.",
            "Lost a staring contest with a pebble.",
            "Tried to look bigger than the pond.",
            "Filed a complaint about the temperature.",
            "Mistook a snowflake for lunch.",
            "Found a quiet corner. Finally.",
            "Practised looking intimidating.",
            "Asked for a smaller ocean.",
            "Counted every spike twice.",
            "Made peace with the pebble."
        ];

        private void Tap()
        {
            _pip.Startle();
            setState(() => _taps++);
        }

        public override Widget build(BuildContext context)
        {
            bool reduced = MediaQuery.disableAnimationsOf(context);
            _pip.Configure(_stream, reduced);
            return new ColoredBox(color: Deep, child: new LayoutBuilder(builder: (_, box) =>
            {
                double w = box.maxWidth, h = Math.Max(305, box.maxHeight);
                double inset = Math.Min(52, w * .08);
                return new ListView(primary: false, padding: EdgeInsets.zero, children:
                [
                    new SizedBox(height: h, child: new Listener(
                        behavior: HitTestBehavior.opaque,
                        onPointerHover: e => _pip.Watch(e.localPosition, w, h),
                        onPointerMove: e => _pip.Watch(e.localPosition, w, h),
                        onPointerDown: e => _pip.Watch(e.localPosition, w, h),
                        child: new GestureDetector(onTap: Tap, behavior: HitTestBehavior.opaque,
                            child: new CustomPaint(painter: new PondPainter(_pip), child: new Column(children:
                            [
                                new SizedBox(height: h * .10),
                                Label("Do not tap.", Math.Clamp(Math.Min(w * .11, h * .093), 27, 74),
                                    White, FontWeight.w700, -1.9),
                                Label("Pip is a little dramatic.", h < 440 ? 14 : 18, Foam, FontWeight.w400),
                                new Spacer(),
                                new FilledButton(onPressed: Tap,
                                    style: FilledButton.styleFrom(backgroundColor: Gold,
                                        padding: EdgeInsets.CreateSymmetric(horizontal: 26, vertical: 12)),
                                    child: Label(_taps == 0 ? "Tap anyway" : $"Again?   × {_taps}", 15, Deep, FontWeight.w700)),
                                new SizedBox(height: h * .12)
                            ]))))),
                    new Padding(padding: EdgeInsets.CreateAll(inset), child: new Column(
                        crossAxisAlignment: CrossAxisAlignment.stretch, mainAxisSize: MainAxisSize.min, children:
                        [
                            Label("BELOW THE SURFACE", 11, Mint, FontWeight.w700, 1.7),
                            new SizedBox(height: 8),
                            Label("Pip’s pond", 32, White, FontWeight.w700, -1),
                            new SizedBox(height: 8),
                            Label("Pip likes peace, quiet and the occasional bubble. So far, two out of three.",
                                16, Foam, FontWeight.w400),
                            new SizedBox(height: 24),
                            new Row(spacing: 10, children: [
                                Stat("DISTURBANCES", _taps.ToString("00"), 0xff124053),
                                Stat("PATIENCE", $"{Math.Max(0, 100 - _taps * 10)}%", 0xff204163)
                            ]),
                            new SizedBox(height: 18),
                            new Row(children: [
                                new Expanded(child: Label("Bubble stream", 17)),
                                new Semantics(label: "Bubble stream", child: new Switch(value: _stream && !reduced,
                                    activeTrackColor: Mint, activeThumbColor: Deep,
                                    onChanged: reduced ? null : v => setState(() => _stream = v)))
                            ]),
                            new LinearProgressIndicator(value: _stream && !reduced ? null : .18, color: Mint,
                                backgroundColor: Track),
                            new SizedBox(height: 36),
                            Label("Pond log", 23, White, FontWeight.w700, -.5)
                        ])),
                    ..Notes.Select((note, i) => new Padding(
                        padding: EdgeInsets.CreateSymmetric(horizontal: inset, vertical: 16),
                        child: new Row(spacing: 18, children:
                        [
                            Label($"{8 + i:00} h", 13, Mint),
                            new Expanded(child: Label(note, 16, Foam, FontWeight.w400))
                        ]))),
                    new SizedBox(height: 64)
                ]);
            }));
        }

        private static Widget Stat(string title, string value, uint color) => new Expanded(child: new DecoratedBox(
            decoration: new BoxDecoration(color: new Color(color), borderRadius: BorderRadius.CreateCircular(18)),
            child: new Padding(padding: EdgeInsets.CreateAll(16), child: new Column(
                crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children:
                [Label(title, 10, Foam, FontWeight.w500, .6), new SizedBox(height: 6), Label(value, 27, White, FontWeight.w700)]))));

        public override void dispose()
        {
            _pip.dispose();
            base.dispose();
        }
    }
}
