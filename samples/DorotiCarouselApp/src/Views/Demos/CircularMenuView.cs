using Doroti.CustomCarousel;
using Doroti.Framework.Foundation;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using DorotiCarouselApp.ViewModels;
using DorotiCarouselApp.Views.Components;
using Carousel = Doroti.CustomCarousel.CustomCarousel;

namespace DorotiCarouselApp.Views.Demos;

internal sealed class CircularMenuView(CircularMenuViewModel viewModel) : StatelessWidget
{
    public override Widget build(BuildContext context) => new CarouselDemoView(viewModel, BuildArtwork);

    private Widget BuildArtwork(CustomCarouselScrollController controller, double viewportWidth, double height)
    {
        var width = Math.Min(viewportWidth, height * 1.22);
        var iconSize = Math.Min(width * 0.31, height * 0.20);
        var burgerSize = Math.Min(width * 0.75, height * 0.58);
        var items = viewModel.Toppings.Select(topping => (Widget)new GestureDetector(
            key: new ValueKey<string>($"topping-{topping.Id}"), onTap: () => viewModel.ToggleTopping(topping),
            child: new SizedBox(width: iconSize, height: iconSize, child: CarouselArtwork.Picture(topping.IconPath)))).ToArray();

        var carousel = new Carousel(children: items, controller: controller, scrollDirection: Axis.horizontal,
            itemCountBefore: 3, itemCountAfter: 3, alignment: CarouselArtwork.Center, loop: true,
            depthOrder: DepthOrder.selectedInFront, onSelectedItemChanged: viewModel.Select,
            effectsBuilder: (_, ratio, child) =>
            {
                var angle = (-ratio + 0.5) * Math.PI;
                var scale = (Math.Sin(angle) + 2) / 3;
                return CarouselArtwork.Move(CarouselArtwork.Blur(
                        new Opacity(opacity: Math.Clamp(scale, 0, 1), child: child), 16 * (1 - scale)),
                    width * 0.40 * Math.Cos(angle), Math.Min(height * 0.26, width * 0.45) * Math.Sin(angle), scale);
            });

        return new Stack(fit: StackFit.expand, children:
        [
            carousel,
            new IgnorePointer(child: new Align(alignment: CarouselArtwork.Center,
                child: CarouselArtwork.Burger(viewModel.VisibleLayers, burgerSize))),
        ]);
    }
}
