using Doroti.CustomCarousel;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Runtime;
using Doroti.Ui;
using DorotiCarouselApp.ViewModels;
using DorotiCarouselApp.Views.Components;
using Carousel = Doroti.CustomCarousel.CustomCarousel;

namespace DorotiCarouselApp.Views.Demos;

internal sealed class CardDeckView(CardDeckViewModel viewModel) : StatelessWidget
{
    public override Widget build(BuildContext context) => new CarouselDemoView(viewModel, BuildArtwork, buildExtraAction: ShuffleControl);

    private Widget BuildArtwork(CustomCarouselScrollController controller, double width, double height)
    {
        var cardHeight = Math.Min(height * 0.79, width * 1.14);
        var cardWidth = cardHeight * 2 / 3;
        return new Stack(fit: StackFit.expand, children:
        [
            CarouselArtwork.Picture("card_deck/background.jpg", fit: BoxFit.cover),
            new DecoratedBox(decoration: new BoxDecoration(gradient: new LinearGradient(begin: Alignment.topCenter,
                end: Alignment.bottomCenter, colors: [new Color(0xe8221729), new Color(0xa6281d31), new Color(0xef17121f)]))),
            new Carousel(children: viewModel.Cards.Select(card => CarouselArtwork.Photo(card, cardWidth, cardHeight, 24,
                    imageScale: CarouselArtwork.PerspectiveImageScale(cardWidth))).ToArray(),
                effectsBuilder: (_, ratio, child) => CarouselArtwork.Move(
                    CarouselArtwork.Flip(new Opacity(opacity: Math.Clamp(1 - Math.Max(0, ratio), 0, 1), child: child),
                        -Math.Max(0, ratio) * 0.3 * Math.PI),
                    ratio <= 0 ? ratio * 14 : ratio * cardWidth * 3,
                    ratio <= 0 ? ratio * 10 : 0, rotate: ratio <= 0 ? -ratio * 0.12 : 0),
                controller: controller, scrollDirection: Axis.horizontal, alignment: CarouselArtwork.Center,
                itemCountBefore: 3, itemCountAfter: 0, scrollSpeed: 0.5, depthOrder: DepthOrder.forward, tapToSelect: false,
                physics: new CustomCarouselScrollPhysics(sticky: true), onSelectedItemChanged: viewModel.Select),
        ]);
    }

    private Widget ShuffleControl(CustomCarouselScrollController controller, bool showLabel)
    {
        void Shuffle()
        {
            viewModel.Shuffle();
            _ = controller.animateToItem(viewModel.ItemCount - 1, Duration.Create(milliseconds: 700));
        }

        return showLabel ? CarouselChrome.Button("Shuffle", Shuffle, "shuffle", Icons.shuffle)
            : CarouselChrome.IconAction("Shuffle", Icons.shuffle, Shuffle, "shuffle");
    }
}
