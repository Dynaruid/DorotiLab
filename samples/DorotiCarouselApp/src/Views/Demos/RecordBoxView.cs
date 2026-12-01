using Doroti.CustomCarousel;
using Doroti.Framework.Painting;
using Doroti.Framework.Widgets;
using DorotiCarouselApp.ViewModels;
using DorotiCarouselApp.Views.Components;
using Carousel = Doroti.CustomCarousel.CustomCarousel;

namespace DorotiCarouselApp.Views.Demos;

internal sealed class RecordBoxView(RecordBoxViewModel viewModel) : StatelessWidget
{
    public override Widget build(BuildContext context) => new CarouselDemoView(viewModel, BuildArtwork,
        direction: Axis.vertical, artworkDependsOnModel: false);

    private Widget BuildArtwork(CustomCarouselScrollController controller, double width, double height)
    {
        var size = Math.Min(width * 0.83, height * 0.70);
        return new CarouselImageWarmup(viewModel.Albums, size * CarouselArtwork.PerspectiveImageScale(size), child:
            new Carousel(children: viewModel.Albums.Select(path => CarouselArtwork.RecordSleeve(path, size)).ToArray(),
                effectsBuilder: (_, ratio, child) => CarouselArtwork.RecordLayer(child, ratio, size, height),
                controller: controller, scrollDirection: Axis.vertical, alignment: CarouselArtwork.Center,
                itemCountBefore: 4, itemCountAfter: 4, loop: true, scrollSpeed: 5, depthOrder: DepthOrder.forward,
                onSelectedItemChanged: viewModel.Select));
    }
}
