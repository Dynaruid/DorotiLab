using Doroti.Riverpod;
using DorotiCarouselApp.ViewModels;

namespace DorotiCarouselApp;

internal static class CarouselProviders
{
    public static readonly ChangeNotifierProvider<HomeCarouselViewModel> Home = new(_ => new HomeCarouselViewModel());
    public static readonly ChangeNotifierProvider<GalleryViewModel> Gallery = new(reference => new GalleryViewModel(reference.Read(Home)));
    public static readonly Provider<DemoViewModel?> Route = new(reference => reference.Watch(Gallery).ActiveDemo);
    public static readonly ChangeNotifierProvider<DemoViewModel> CurrentDemo = new(_ =>
        throw new InvalidOperationException("A demo view needs its route scope."));
}
