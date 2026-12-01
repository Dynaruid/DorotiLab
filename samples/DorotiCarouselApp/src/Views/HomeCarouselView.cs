using Doroti.CustomCarousel;
using Doroti.Framework.Animation;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Riverpod;
using Doroti.Runtime;
using DorotiCarouselApp.ViewModels;
using DorotiCarouselApp.Views.Components;
using Carousel = Doroti.CustomCarousel.CustomCarousel;

namespace DorotiCarouselApp.Views;

internal sealed class HomeCarouselView(HomeCarouselViewModel viewModel, Action<int> open) : StatefulWidget
{
    private HomeCarouselViewModel ViewModel { get; } = viewModel;
    private Action<int> Open { get; } = open;

    public override IState createState() => new HomeState();

    private sealed class HomeState : State<HomeCarouselView>
    {
        private CustomCarouselScrollController _controller = null!;

        public override void initState()
        {
            base.initState();
            _controller = new CustomCarouselScrollController(widget.ViewModel.SelectedIndex);
        }

        public override void dispose()
        {
            _controller.dispose();
            base.dispose();
        }

        public override Widget build(BuildContext context) => new LayoutBuilder(builder: (_, viewport) =>
        {
            var model = widget.ViewModel;
            var width = Math.Min(viewport.maxWidth * 0.98, viewport.maxHeight * 1.16);
            var height = Math.Min(width * 0.86, viewport.maxHeight * 0.78);
            return new Stack(fit: StackFit.expand, children:
            [
                new Consumer((_, reference) => new AnimatedContainer(duration: Duration.Create(milliseconds: 320),
                    curve: Curves.easeOut, decoration: CarouselArtwork.Stage(reference.Watch(CarouselProviders.Home).SelectedDemo.Kind))),
                new ClipRect(child: new Carousel(controller: _controller, loop: true,
                    alignment: CarouselArtwork.Center, itemCountBefore: 2, itemCountAfter: 2, scrollSpeed: 1.8,
                    depthOrder: DepthOrder.selectedInFront,
                    onSelectedItemChanged: model.Select, onSettledItemChanged: model.Settle,
                    effectsBuilder: (_, ratio, child) =>
                    {
                        var opacity = Math.Clamp((0.4 - Math.Abs(ratio)) / 0.25, 0, 1);
                        return new IgnorePointer(ignoring: opacity == 0, child: CarouselArtwork.Move(
                            new Opacity(opacity: opacity, child: CarouselArtwork.Flip(child, ratio * 0.25)),
                            0, ratio * viewport.maxHeight * 1.48, Math.Max(0.8, 1 - Math.Abs(ratio) * 0.15)));
                    },
                    children: model.Demos.Select((demo, index) => (Widget)new MouseRegion(cursor: SystemMouseCursors.click,
                        child: new GestureDetector(behavior: HitTestBehavior.opaque, onTap: () => widget.Open(index),
                            child: new SizedBox(width: width, height: height, child: CarouselArtwork.Preview(demo.Kind))))).ToArray())),
                CarouselChrome.Dock(new LayoutBuilder(builder: (_, dock) => new Consumer((_, reference) =>
                    Controls(reference.Watch(CarouselProviders.Home), dock.maxWidth >= 516)))),
            ]);
        });

        private Widget Controls(HomeCarouselViewModel model, bool wide)
        {
            var selected = model.SelectedDemo;
            var info = new Expanded(child: CarouselChrome.Status(selected.Title, selected.Description, wide ? 22 : 23));
            var open = CarouselChrome.Button("Open", model.SettledIndex is { } index ? () => widget.Open(index) : null,
                "open-demo", Icons.arrow_forward, primary: true);
            var navigation = new Row(children:
            [
                CarouselChrome.IconAction("Previous demo", Icons.arrow_upward, () => { _ = _controller.previousItem(); }),
                new Expanded(child: CarouselChrome.Dots(model.Demos, model.SelectedIndex, i => { _ = _controller.animateToItem(i); })),
                CarouselChrome.IconAction("Next demo", Icons.arrow_downward, () => { _ = _controller.nextItem(); }, "home-next"),
            ]);

            if (wide)
                return new Padding(padding: EdgeInsets.CreateOnly(left: 16, top: 10, right: 10, bottom: 10),
                    child: new Row(children: [info, new SizedBox(width: 8), new SizedBox(width: 244, child: navigation),
                        new SizedBox(width: 12), open]));

            return new Padding(padding: EdgeInsets.CreateOnly(left: 10, top: 10, right: 10, bottom: 4),
                child: new Column(mainAxisSize: MainAxisSize.min, children:
                [
                    new Padding(padding: EdgeInsets.CreateOnly(left: 6), child: new Row(children:
                        [info, new SizedBox(width: 10), open])),
                    new SizedBox(height: 4),
                    new ConstrainedBox(constraints: new BoxConstraints(maxWidth: 288), child: navigation),
                ]));
        }
    }
}
