using Doroti.Framework.Foundation;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Material;
using DorotiCarouselApp.Models;
using DorotiCarouselApp.ViewModels;
using DorotiCarouselApp.Views.Components;
using Carousel = Doroti.CustomCarousel.CustomCarousel;

namespace DorotiCarouselApp.Views.Demos;

internal sealed class CoverSliderView(CoverSliderViewModel viewModel) : StatelessWidget
{
    public override Widget build(BuildContext context)
    {
        if (viewModel.SelectedPhoto is { } photo)
            return new Stack(fit: StackFit.expand, children:
            [
                CarouselArtwork.Picture(photo.ImagePath, fit: BoxFit.cover),
                CarouselChrome.EdgeShade(),
                CarouselChrome.Floating(Alignment.bottomCenter, CarouselChrome.Capsule(
                    CarouselChrome.Button("Back to menu", viewModel.ClosePhoto, "close-detail", Icons.arrow_back))),
            ]);

        var strips = new List<Widget>();
        var sections = viewModel.Sections;
        for (var index = 0; index < sections.Count; index++)
        {
            if (index > 0) strips.Add(new SizedBox(height: 4));
            strips.Add(new Expanded(child: BuildStrip(sections[index], topEdge: index == 0, bottomEdge: index == sections.Count - 1)));
        }
        return new Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: strips);
    }

    private Widget BuildStrip(FoodSection section, bool topEdge, bool bottomEdge) => new LayoutBuilder(builder: (_, box) =>
    {
        var width = Math.Clamp(box.maxHeight * 1.06, box.maxWidth / 4, box.maxWidth * 0.66);
        var stride = width + 4;
        var after = Math.Min(section.Photos.Count - 2, (int)Math.Ceiling(box.maxWidth / stride));
        var photos = section.Photos.Select(photo => (Widget)new GestureDetector(key: new ValueKey<string>(photo.Id),
            onTap: () => viewModel.OpenPhoto(photo), child: new MouseRegion(cursor: SystemMouseCursors.click,
                child: CarouselArtwork.Photo(photo.ImagePath, width, box.maxHeight, 0)))).ToArray();

        return new Stack(fit: StackFit.expand, children:
        [
            new ClipRect(child: new Carousel(scrollDirection: Axis.horizontal, loop: true,
                itemCountBefore: 1, itemCountAfter: after, alignment: Alignment.centerLeft, tapToSelect: false,
                scrollSpeed: box.maxWidth / stride, children: photos,
                effectsBuilder: (_, ratio, child) => CarouselArtwork.Move(child, ratio * (ratio < 0 ? 1.5 : after + 0.5) * stride, 0))),
            .. (topEdge || bottomEdge ? new Widget[] { CarouselChrome.EdgeShade(topEdge, bottomEdge, 0.48) } : []),
            CarouselChrome.Floating(Alignment.bottomLeft, CarouselChrome.CapsuleLabel(section.Title, compact: true), bottomInset: bottomEdge),
        ]);
    });
}
