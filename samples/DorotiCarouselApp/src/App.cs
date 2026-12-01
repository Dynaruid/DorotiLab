using Doroti.Framework;
using Doroti.Hosting;
using Doroti.Ui;
using DorotiCarouselApp.Views.Components;

namespace DorotiCarouselApp;

public static class App
{
    internal const string Title = "Doroti Custom Carousel";

    public static Func<IDorotiViewEntrypoint> Definition => () => new DorotiWidgetEntrypoint(() => new CarouselGallery());

    public static DorotiViewConfiguration ViewConfiguration { get; } = new(
        Title, new Size(560, 850), CarouselChrome.Background, CarouselChrome.Ink,
        terminateAfterLastWindowClosed: true);
}
