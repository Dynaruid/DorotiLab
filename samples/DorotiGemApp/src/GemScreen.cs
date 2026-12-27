using Doroti.Framework.Gestures;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Scheduler;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Generated;
using Doroti.Material;
using Doroti.Runtime;
using Doroti.Ui;
using KeyCode = Doroti.Framework.Services.LogicalKeyboardKey;

namespace DorotiGemApp;

internal sealed class GemScreen : StatefulWidget
{
    public override IState createState() => new Screen();

    private sealed class Screen : State<GemScreen>, WidgetsBindingObserver
    {
        private readonly FocusNode scene = new(debugLabel: "Stone"), controls = new(debugLabel: "Controls"),
            first = new(debugLabel: "Stone selection"), editor = new(debugLabel: "Margin note");
        private readonly TextEditingController note = new("turn slowly");
        private Stone stone = null!;
        private GraphicsFeatureSupport? features;
        private bool focusFirst, active = true, preparing, effectReady;
        private int attempts;
        private Widget? book;
        private (BookView, int, int, double, double, bool, double, Fidelity)? painted;
        private readonly Dictionary<string, (object Key, Widget Widget)> kept = new();

        public override void initState()
        {
            base.initState();
            stone = new Stone(Refresh);
            WidgetsBinding.instance.addObserver(this);
        }

        public override void didChangeDependencies()
        {
            base.didChangeDependencies();
            // The browser already knows its backend before the first scene.
            // Some native hosts only attach the GPU during the first paint.
            features = ReadFeatures();
            PrepareEffect();
            if (features?.Wgsl != true && attempts == 0) Probe();
        }

        private GraphicsFeatureSupport? ReadFeatures() =>
            View.of(context).GetCapabilityOrDefault<ISceneHostCapability>(DorotiCapabilityIds.GraphicsScene)?.Features;

        private void Refresh() { if (mounted) setState(() => { }); }

        // Every pointer move builds the screen again. A part whose inputs are the
        // same keeps its widget, so the framework passes over it and all beneath it.
        private Widget Keep(string part, object key, Func<Widget> make)
        {
            if (kept.TryGetValue(part, out var held) && held.Key.Equals(key)) return held.Widget;
            var made = make();
            kept[part] = (key, made);
            return made;
        }

        private void Probe() => SchedulerBinding.instance.addPostFrameCallback(_ =>
        {
            if (!mounted || !active) return;
            setState(() => features = ReadFeatures());
            PrepareEffect();
            if (features?.Wgsl != true && ++attempts < 6) Probe();
        });

        // A browser can build the stone's shader in the background, which takes
        // seconds on a first visit. Until then the stone is drawn as an outline,
        // so the book does not wait for it.
        private void PrepareEffect()
        {
            if (preparing || features?.Wgsl != true) return;
            var scene = View.of(context).GetCapabilityOrDefault<ISceneHostCapability>(DorotiCapabilityIds.GraphicsScene);
            if (scene == null) return;
            var prepared = scene.PrepareGpuEffectAsync(Effects.Gem);
            preparing = true;
            effectReady = prepared.IsCompleted;
            Future.fromTask(prepared).whenComplete(() =>
            {
                if (mounted && !effectReady) setState(() => effectReady = true);
            });
        }

        public override void didChangeAppLifecycleState(AppLifecycleState state)
        {
            active = state == AppLifecycleState.resumed;
            if (active)
            {
                attempts = 0;
                Probe();
                SchedulerBinding.instance.scheduleFrame();
            }
            else
            {
                stone.Cancel();
                if (editor.hasFocus) editor.unfocus();
                Refresh();
            }
        }

        private void SetControls(bool show)
        {
            setState(() =>
            {
                focusFirst = show;
                stone.ShowControls(show);
            });
            controls.requestFocus();
        }

        private void ShowGraphics() => GraphicsDialog.Show(context,stone,features,Refresh);

        private KeyEventResult Keys(FocusNode node, KeyEvent e)
        {
            var k = e.logicalKey;
            if (stone.Controls && k == KeyCode.escape)
            {
                if (e is KeyDownEvent) SetControls(false);
                return KeyEventResult.handled;
            }
            if (stone.Controls || stone.Riffling || !(scene.hasPrimaryFocus || controls.hasPrimaryFocus) || e is KeyUpEvent) return KeyEventResult.ignored;
            double step = HardwareKeyboard.instance.isShiftPressed ? 32 : 8;
            if (k == KeyCode.arrowLeft) stone.Nudge(new(-step,0),0);
            else if (k == KeyCode.arrowRight) stone.Nudge(new(step,0),0);
            else if (k == KeyCode.arrowUp) stone.Nudge(new(0,-step),0);
            else if (k == KeyCode.arrowDown) stone.Nudge(new(0,step),0);
            else if (k == KeyCode.bracketLeft) stone.Nudge(Offset.zero,-Stone.StepAngle);
            else if (k == KeyCode.bracketRight) stone.Nudge(Offset.zero,Stone.StepAngle);
            else if (k == KeyCode.pageDown) stone.Page(1);
            else if (k == KeyCode.pageUp) stone.Page(-1);
            else if (k == KeyCode.home) stone.Reset();
            else return KeyEventResult.ignored;
            Refresh();
            return KeyEventResult.handled;
        }

        private Widget Surface(Widget child, bool gem) => new Listener(
            behavior: gem ? HitTestBehavior.deferToChild : HitTestBehavior.opaque,
            onPointerDown: e =>
            {
                if (!active || !stone.Begin(e.pointer,e.kind,e.localPosition,e.timeStamp,gem)) return;
                scene.requestFocus();
                Refresh();
            },
            onPointerMove: e =>
            {
                if (e.pointer != stone.Pointer) return;
                stone.Move(e.pointer,e.localPosition,e.timeStamp);
                Refresh();
            },
            onPointerUp: e =>
            {
                if (e.pointer != stone.Pointer) return;
                stone.Release(e.pointer,e.localPosition,e.timeStamp);
                Refresh();
            },
            onPointerCancel: e =>
            {
                if (e.pointer != stone.Pointer) return;
                stone.Cancel();
                Refresh();
            },
            onPointerSignal: e =>
            {
                if (!gem || e is not Doroti.Framework.Gestures.PointerScrollEvent scroll || scroll.scrollDelta.dy == 0) return;
                stone.Nudge(Offset.zero, Math.Sign(scroll.scrollDelta.dy)*Stone.StepAngle);
                Refresh();
            }, child: child);

        public override Widget build(BuildContext context)
        {
            double dpr = MediaQuery.devicePixelRatioOf(context);
            bool reduced = MediaQuery.disableAnimationsOf(context);
            return new SafeArea(child: new LayoutBuilder(builder: (_, box) =>
            {
                stone.Configure(Math.Max(1,box.maxWidth), Math.Max(1,box.maxHeight), reduced);
                var v = stone.View;
                bool open = stone.Controls;
                bool reading = !open && !stone.Riffling;
                if (focusFirst && !stone.Riffling)
                {
                    focusFirst = false;
                    SchedulerBinding.instance.addPostFrameCallback(_ =>
                    {
                        if (mounted && stone.Controls && !stone.Riffling) first.requestFocus();
                    });
                }
                var fidelity = stone.Fidelity(dpr);
                bool gpu = features?.Wgsl == true, traced = gpu && fidelity.Traced && effectReady;
                // Bending the pages needs two textures the size of the book.
                double scale = fidelity.PageScale/Fidelity.DefaultPageScale(dpr);
                double cost = v.Width*v.Height*dpr*dpr*4*2.6*scale*scale;
                bool curved = gpu && fidelity.Curved && (features!.EffectBudgetBytes <= 0 || cost < features.EffectBudgetBytes*.8);
                var key = (v,stone.Spread,stone.Turn,stone.Progress,stone.Light,curved,dpr,fidelity);
                if (!reading || book == null || key != painted)
                {
                    // The pages keep their picture while only the stone moves.
                    var page = reading ? null : new ControlsPage(stone,features,first,ShowGraphics,Refresh);
                    book = new RepaintBoundary(child: new Book(stone,note,editor,curved,dpr,page));
                    painted = reading ? key : null;
                }
                bool riffling = stone.Riffling, held = stone.Pointer != null;
                var pages = book;
                List<Widget> layers =
                [
                    Keep("pages", (pages,v,reading,riffling,held,open), () =>
                        new Focus(focusNode: scene, autofocus: true, canRequestFocus: reading,
                            descendantsAreFocusable: !riffling,
                            child: new AbsorbPointer(absorbing: held || riffling,
                                child: new GestureDetector(onTapUp: open ? e =>
                                {
                                    var p = v.Paper(e.localPosition);
                                    if (!v.Inside(p) || v.Axis(p) < v.Leaf) SetControls(false);
                                } : null, excludeFromSemantics: true, child: Surface(pages,false)))))
                ];
                if (traced) layers.Add(GemLayer.Effect(stone,dpr));
                string name = $"{stone.Mineral}, {stone.Make} on {stone.Location}";
                Widget Outline() => new Semantics(container: true, label: name,
                    hint: reading ? "Arrow keys move. Shift moves farther. Brackets rotate. Page Up or Down turns a page. Home resets."
                        : "Stone preview. Drag to move it. Escape returns to the book.",
                    child: new IgnorePointer(ignoring: riffling, child: Surface(new CustomPaint(painter: new GemOutline(stone,!traced)),true)));
                // Without the shader the outline is the stone itself, drawn again wherever it goes.
                layers.Add(traced ? Keep("outline", (name,reading,riffling), Outline) : Outline());
                bool compact = v.Width < 28 * MediaQuery.textScalerOf(context).scale(11.5);
                string action = open ? (compact ? "CLOSE" : "C L O S E") : (compact ? "CONTROLS" : "C O N T R O L S");
                layers.Add(Keep("title", compact, () => new Positioned(top: 15,left: compact ? 14 : 28,child: new IgnorePointer(child:
                    new Text(compact ? "LAPIDARY" : "L A P I D A R Y",style: Tone.Caps(Tone.DeskInk,11.5))))));
                if (reading && !stone.Turned)
                {
                    string prompt = stone.Moved ? "Turn the page" : "Drag the stone";
                    layers.Add(Keep("prompt", prompt, () => new Positioned(left: 0,right: 0,bottom: 18,child: new IgnorePointer(child:
                        new Text(prompt,textAlign: TextAlign.center,
                            style: Type.Face(15.5,Tone.DeskInk,italic:true,bold:true,spacing:.3))))));
                }
                layers.Add(Keep("button", (action,compact), () => new Positioned(top: 4,right: compact ? 4 : 14,child: new TextButton(focusNode: controls,
                    onPressed: () => SetControls(!stone.Controls), style: TextButton.styleFrom(minimumSize:new Size(96,44),
                        foregroundColor:new Color(Tone.DeskInk)),
                    child: new Text(action,style: Tone.Caps(Tone.DeskInk,11.5))))));
                return new Focus(skipTraversal: true,canRequestFocus: false,onKeyEvent: Keys,
                    child: new Stack(fit: StackFit.expand,children: layers));
            }));
        }

        public override void dispose()
        {
            WidgetsBinding.instance.removeObserver(this);
            stone.Dispose();
            note.dispose();
            editor.dispose();
            scene.dispose();
            controls.dispose();
            first.dispose();
            base.dispose();
        }
    }
}
