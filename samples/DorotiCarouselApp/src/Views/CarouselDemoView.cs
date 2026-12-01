using Doroti.CustomCarousel;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Ui;
using DorotiCarouselApp.ViewModels;
using DorotiCarouselApp.Views.Components;

namespace DorotiCarouselApp.Views;

internal sealed class CarouselDemoView(
    CarouselSelectionViewModel viewModel,
    Func<CustomCarouselScrollController, double, double, Widget> buildArtwork,
    Axis direction = Axis.horizontal,
    Func<CustomCarouselScrollController, bool, Widget>? buildExtraAction = null) : StatefulWidget
{
    private CarouselSelectionViewModel ViewModel { get; } = viewModel;
    private Func<CustomCarouselScrollController, double, double, Widget> BuildArtwork { get; } = buildArtwork;
    private Axis Direction { get; } = direction;
    private Func<CustomCarouselScrollController, bool, Widget>? BuildExtraAction { get; } = buildExtraAction;

    public override IState createState() => new DemoState();

    private sealed class DemoState : State<CarouselDemoView>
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

        public override Widget build(BuildContext context) => new LayoutBuilder(builder: (_, box) => new Stack(
            fit: StackFit.expand, children:
            [
                new DecoratedBox(decoration: CarouselArtwork.Stage(widget.ViewModel.Demo.Kind)),
                new ClipRect(child: widget.BuildArtwork(_controller, box.maxWidth, box.maxHeight)),
                CarouselChrome.Dock(new LayoutBuilder(builder: (_, dock) => Controls(dock.maxWidth >= 380))),
            ]));

        private Widget Controls(bool showLabels)
        {
            var status = widget.ViewModel.Status;
            var statusLabel = status.Detail is { } detail
                ? CarouselChrome.Status(status.Title, detail, 17)
                : CarouselChrome.Label(status.Title, 17, FontWeight.w600, maxLines: 1);
            var extra = widget.BuildExtraAction?.Invoke(_controller, showLabels);
            var vertical = widget.Direction == Axis.vertical;

            return new Padding(padding: EdgeInsets.CreateOnly(left: 16, top: 8, right: 8, bottom: 8),
                child: new Row(children:
                [
                    new Expanded(child: statusLabel),
                    CarouselChrome.IconAction("Previous", vertical ? Icons.arrow_upward : Icons.arrow_back,
                        () => { _ = _controller.previousItem(); }, "previous"),
                    .. (extra is null ? Array.Empty<Widget>() : [extra]),
                    CarouselChrome.IconAction("Next", vertical ? Icons.arrow_downward : Icons.arrow_forward,
                        () => { _ = _controller.nextItem(); }, "next"),
                ]));
        }
    }
}
