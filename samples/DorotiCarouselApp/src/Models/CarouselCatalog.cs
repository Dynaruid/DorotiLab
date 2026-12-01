namespace DorotiCarouselApp.Models;

internal enum DemoKind
{
    CoverSlider,
    CircularMenu,
    CardDeck,
    DigitalWallet,
    RecordBox,
}

internal sealed record DemoInfo(DemoKind Kind, string Title, string Description);

internal sealed record FoodPhoto(string Id)
{
    public string ImagePath => $"cover_slider/{Id}.jpg";
}

internal sealed record FoodSection(string Title, IReadOnlyList<FoodPhoto> Photos);

internal sealed record BurgerLayer(string Id, bool IsFixed = false, bool InitiallyAdded = false)
{
    public string Name => char.ToUpperInvariant(Id[0]) + Id[1..];
    public string ImagePath => $"circular_menu/{Id}.png";
    public string IconPath => $"circular_menu/icon-{Id}.png";
}

internal sealed record WalletAccount(string Name, string Balance, int CardSuffix, string ImagePath,
    bool HasRewardPoints = false);

internal static class CarouselCatalog
{
    public static IReadOnlyList<DemoInfo> Demos { get; } = Array.AsReadOnly<DemoInfo>(
    [
        new(DemoKind.CoverSlider, "Cover Slider", "Browse three photo strips"),
        new(DemoKind.CircularMenu, "Circular Menu", "Build a burger"),
        new(DemoKind.CardDeck, "Card Deck", "Deal and shuffle cards"),
        new(DemoKind.DigitalWallet, "Digital Wallet", "Browse saved cards"),
        new(DemoKind.RecordBox, "Record Box", "Flip through album covers"),
    ]);

    public static IReadOnlyList<FoodSection> FoodSections { get; } = Array.AsReadOnly<FoodSection>(
    [
        CreateFoodSection("For the table", "a", 6),
        CreateFoodSection("The main event", "b", 10),
        CreateFoodSection("A sweet finish", "c", 6),
    ]);

    public static IReadOnlyList<BurgerLayer> BurgerLayers { get; } = Array.AsReadOnly<BurgerLayer>(
    [
        new("bun", IsFixed: true),
        new("lettuce", InitiallyAdded: true),
        new("burger", IsFixed: true),
        new("cheese", InitiallyAdded: true),
        new("bacon"),
        new("tomatoes"),
        new("onions"),
        new("pickles"),
        new("egg"),
        new("sauce", InitiallyAdded: true),
        new("ketchup", InitiallyAdded: true),
        new("mustard"),
    ]);

    public static IReadOnlyList<BurgerLayer> Toppings { get; } =
        Array.AsReadOnly(BurgerLayers.Where(layer => !layer.IsFixed).ToArray());

    public static IReadOnlyList<string> Cards { get; } = Array.AsReadOnly(
        Enumerable.Range(0, 14).Select(index => $"card_deck/card-{index}.jpg").ToArray());

    public static IReadOnlyList<WalletAccount> WalletAccounts { get; } = Array.AsReadOnly<WalletAccount>(
    [
        new("ProviderBank", "$11,234.56", 2345, "digital_wallet/wallet-1.jpg"),
        new("WidgetOne", "$4,567.89", 3456, "digital_wallet/wallet-2.jpg"),
        new("Dart Financial", "$2,345.67", 4567, "digital_wallet/wallet-3.jpg"),
        new("Dash+", "10,678 pts", 5678, "digital_wallet/wallet-4.jpg", HasRewardPoints: true),
        new("OtherBank", "$8,912.34", 6789, "digital_wallet/wallet-5.jpg"),
    ]);

    public static IReadOnlyList<string> Albums { get; } = Array.AsReadOnly(
        Enumerable.Range(0, 15).Select(index => $"record_box/album-{index}.jpg").ToArray());

    private static FoodSection CreateFoodSection(string title, string category, int count) => new(title,
        Array.AsReadOnly(Enumerable.Range(1, count).Select(index => new FoodPhoto($"food-{category}-{index}")).ToArray()));
}
