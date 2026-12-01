using DorotiCarouselApp.Models;

namespace DorotiCarouselApp.ViewModels;

internal sealed class GalleryViewModel(HomeCarouselViewModel home) : ViewModel
{
    public HomeCarouselViewModel Home { get; } = home;
    public DemoViewModel? ActiveDemo { get; private set; }

    public void OpenDemo(int index)
    {
        if (ActiveDemo is not null || Home.SettledIndex != index) return;

        var demo = Home.Demos[index];
        ActiveDemo = demo.Kind switch
        {
            DemoKind.CoverSlider => new CoverSliderViewModel(demo),
            DemoKind.CircularMenu => new CircularMenuViewModel(demo),
            DemoKind.CardDeck => new CardDeckViewModel(demo),
            DemoKind.DigitalWallet => new DigitalWalletViewModel(demo),
            DemoKind.RecordBox => new RecordBoxViewModel(demo),
            _ => throw new ArgumentOutOfRangeException(nameof(index)),
        };
        NotifyChanged();
    }

    public void ReturnToGallery()
    {
        if (ActiveDemo is null) return;

        ActiveDemo = null;
        NotifyChanged();
    }
}

internal sealed class HomeCarouselViewModel : ViewModel
{
    public IReadOnlyList<DemoInfo> Demos => CarouselCatalog.Demos;
    public int SelectedIndex { get; private set; }
    public int? SettledIndex { get; private set; } = 0;
    public DemoInfo SelectedDemo => Demos[SelectedIndex];

    public void Select(int index)
    {
        if ((uint)index >= (uint)Demos.Count || SelectedIndex == index) return;

        SelectedIndex = index;
        NotifyChanged();
    }

    public void Settle(int? index)
    {
        if (index is { } settled)
        {
            if ((uint)settled >= (uint)Demos.Count) return;
            if (SettledIndex == settled && SelectedIndex == settled) return;
            SelectedIndex = settled;
        }
        else if (SettledIndex is null)
        {
            return;
        }

        SettledIndex = index;
        NotifyChanged();
    }
}
