using DorotiCarouselApp.Models;

namespace DorotiCarouselApp.ViewModels;

internal abstract class DemoViewModel(DemoInfo demo) : ViewModel
{
    public DemoInfo Demo { get; } = demo;
}

internal sealed record CarouselStatus(string Title, string? Detail = null);

internal abstract class CarouselSelectionViewModel(DemoInfo demo, int itemCount, int initialIndex = 0) : DemoViewModel(demo)
{
    public int ItemCount { get; } = itemCount;
    public int SelectedIndex { get; private set; } = initialIndex;
    public abstract CarouselStatus Status { get; }

    public void Select(int index)
    {
        if ((uint)index >= (uint)ItemCount || SelectedIndex == index) return;

        SelectedIndex = index;
        NotifyChanged();
    }
}

internal sealed class CoverSliderViewModel(DemoInfo demo) : DemoViewModel(demo)
{
    public IReadOnlyList<FoodSection> Sections => CarouselCatalog.FoodSections;
    public FoodPhoto? SelectedPhoto { get; private set; }

    public void OpenPhoto(FoodPhoto photo)
    {
        if (SelectedPhoto == photo) return;

        SelectedPhoto = photo;
        NotifyChanged();
    }

    public void ClosePhoto()
    {
        if (SelectedPhoto is null) return;

        SelectedPhoto = null;
        NotifyChanged();
    }
}

internal sealed class CircularMenuViewModel(DemoInfo demo) :
    CarouselSelectionViewModel(demo, CarouselCatalog.Toppings.Count)
{
    private readonly HashSet<BurgerLayer> _added = CarouselCatalog.Toppings.Where(topping => topping.InitiallyAdded).ToHashSet();

    public IReadOnlyList<BurgerLayer> Toppings => CarouselCatalog.Toppings;
    public IEnumerable<BurgerLayer> VisibleLayers => CarouselCatalog.BurgerLayers.Where(layer => layer.IsFixed || _added.Contains(layer));

    public override CarouselStatus Status
    {
        get
        {
            var topping = Toppings[SelectedIndex];
            var action = _added.Contains(topping) ? "Tap to remove" : "Tap to add";
            return new CarouselStatus(topping.Name, $"{_added.Count} toppings · {action}");
        }
    }

    public void ToggleTopping(BurgerLayer topping)
    {
        if (!Toppings.Contains(topping)) return;

        if (!_added.Add(topping)) _added.Remove(topping);
        NotifyChanged();
    }
}

internal sealed class CardDeckViewModel : CarouselSelectionViewModel
{
    private readonly string[] _cardOrder = [.. CarouselCatalog.Cards];

    public CardDeckViewModel(DemoInfo demo) : base(demo, CarouselCatalog.Cards.Count, CarouselCatalog.Cards.Count - 1)
    {
        Cards = Array.AsReadOnly(_cardOrder);
    }

    public IReadOnlyList<string> Cards { get; }
    public override CarouselStatus Status => new($"Card {SelectedIndex + 1:00} / {ItemCount}");

    public void Shuffle()
    {
        Random.Shared.Shuffle(_cardOrder.AsSpan(1));
        NotifyChanged();
    }
}

internal sealed class DigitalWalletViewModel(DemoInfo demo) :
    CarouselSelectionViewModel(demo, CarouselCatalog.WalletAccounts.Count)
{
    public IReadOnlyList<WalletAccount> Accounts => CarouselCatalog.WalletAccounts;

    public override CarouselStatus Status
    {
        get
        {
            var account = Accounts[SelectedIndex];
            return new CarouselStatus(account.Name, account.Balance);
        }
    }
}

internal sealed class RecordBoxViewModel(DemoInfo demo) : CarouselSelectionViewModel(demo, CarouselCatalog.Albums.Count)
{
    public IReadOnlyList<string> Albums => CarouselCatalog.Albums;
    public override CarouselStatus Status => new($"Record {SelectedIndex + 1:00} / {ItemCount}");
}
