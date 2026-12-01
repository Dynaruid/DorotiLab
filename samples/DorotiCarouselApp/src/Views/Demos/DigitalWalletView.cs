using Doroti.CustomCarousel;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using DorotiCarouselApp.ViewModels;
using DorotiCarouselApp.Views.Components;
using Carousel = Doroti.CustomCarousel.CustomCarousel;

namespace DorotiCarouselApp.Views.Demos;

internal sealed class DigitalWalletView(DigitalWalletViewModel viewModel) : StatelessWidget
{
    public override Widget build(BuildContext context) => new CarouselDemoView(viewModel, BuildArtwork);

    private Widget BuildArtwork(CustomCarouselScrollController controller, double width, double height)
    {
        const int before = 1;
        const int after = 3;
        var cardWidth = Math.Min(width * 0.86, height * 0.94);
        var cardHeight = cardWidth * 0.625;
        var cards = viewModel.Accounts.Select((account, index) => CarouselArtwork.Photo(
            account.ImagePath, cardWidth, cardHeight, 20, CarouselArtwork.WalletFace(account, index))).ToArray();

        return new Carousel(children: cards, controller: controller, scrollDirection: Axis.horizontal,
            itemCountBefore: before, itemCountAfter: after, loop: true, scrollSpeed: width / cardWidth,
            depthOrder: DepthOrder.reverse, alignment: new Alignment(0, 0.17), onSelectedItemChanged: viewModel.Select,
            effectsBuilder: (_, ratio, child) =>
            {
                // Convert the normalized ratio back to item distance for continuous motion across selection changes.
                var distance = ratio * ((ratio < 0 ? before : after) + 0.5);
                var stacked = Math.Max(0, distance);
                var outgoing = Math.Min(0, distance);
                var opacity = Math.Clamp(1 + outgoing - stacked * 0.24, 0, 1);
                return new IgnorePointer(ignoring: opacity == 0, child: CarouselArtwork.Move(
                    CarouselArtwork.Blur(new Opacity(opacity: opacity, child: child), stacked * 2.3),
                    cardWidth * (outgoing + stacked * 0.19), -stacked * cardHeight * 0.21,
                    scale: 1 - stacked * 0.06));
            });
    }
}
