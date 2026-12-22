using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Ui;
using M = Doroti.Material;

/// <summary>
/// A popup menu of a value type. An omitted initial value must not look like a choice of 0, and
/// closing the menu must not look like choosing 0.
/// </summary>
internal static class PopupMenuCases
{
    internal static readonly (string, Action)[] All =
    [
        ("popup menu: an omitted int initial value selects nothing", () => Omitted<int>([0, 1, 2])),
        ("popup menu: an omitted enum initial value selects nothing", () => Omitted<Axis>([Axis.horizontal, Axis.vertical])),
        ("popup menu: an omitted string initial value selects nothing", () => Omitted<string>(["a", "b"])),
        ("popup menu: a given initial value is highlighted, also when it is 0", Given),
        ("popup menu: a long menu opens at its top", Position),
        ("popup menu: showMenu tells a dismissed nullable menu from a choice of 0", ShowMenu),
    ];

    private static readonly Offset Outside = new(700, 500);

    private static List<M.PopupMenuEntry<T>> Items<T>(T[] values) =>
        [.. values.Select(value => new M.PopupMenuItem<T>(value: value, child: new Text($"item {value}")))];

    private static App Open<T>(M.PopupMenuButton<T> button)
    {
        // Not at an edge of the screen, where the menu would be moved to fit.
        var app = App.Material(new Center(child: button));
        app.Tap(app.Bounds(app.One<M.PopupMenuButton<T>>()).center);
        app.Settle();
        App.CheckNoErrors("opening the menu");
        return app;
    }

    private static string[] Highlighted(App app)
    {
        var color = app.Run(() => M.Theme.of(app.One<M.Scaffold>()).highlightColor);
        return [.. app.All<ColoredBox>().Where(box => Equals(((ColoredBox)box.widget).color, color))
            .SelectMany(box => app.All<Text>(box)).Select(text => ((Text)text.widget).data!)];
    }

    private static void Omitted<T>(T[] values)
    {
        var log = new List<string>();
        M.PopupMenuButton<T> Button() => new(itemBuilder: _ => Items(values),
            onSelected: value => log.Add($"selected {value}"), onCanceled: () => log.Add("canceled"));
        using (var app = Open(Button()))
        {
            Check.Sequence([], Highlighted(app), "highlighted items");
            app.Tap(Outside);
            app.Settle();
            Check.Sequence(["canceled"], log, "callbacks after a tap outside the menu");
            App.CheckNoErrors("dismissing the menu");
        }
        log.Clear();
        using (var app = Open(Button()))
        {
            app.Tap(app.Bounds(app.Text($"item {values[0]}")).center);
            app.Settle();
            Check.Sequence([$"selected {values[0]}"], log, "callbacks after a tap on the first item");
            App.CheckNoErrors("choosing the first item");
        }
    }

    private static void Given()
    {
        foreach (var initial in new[] { 0, 2 })
        {
            var log = new List<string>();
            using var app = Open(new M.PopupMenuButton<int>(initialValue: initial, itemBuilder: _ => Items([0, 1, 2]),
                onSelected: value => log.Add($"selected {value}"), onCanceled: () => log.Add("canceled")));
            Check.Sequence([$"item {initial}"], Highlighted(app), $"highlighted items for {initial}");
            app.Tap(Outside);
            app.Settle();
            Check.Sequence(["canceled"], log, "callbacks after a tap outside the menu");
        }
    }

    private static void Position()
    {
        static double Top<T>(T[] values)
        {
            using var app = Open(new M.PopupMenuButton<T>(itemBuilder: _ => Items(values)));
            return app.Bounds(app.Text($"item {values[0]}")).top;
        }
        // Longer than the screen, so that opening it can scroll it to the initial value.
        int[] numbers = [.. Enumerable.Range(0, 30)];
        Check.Near(Top([.. numbers.Select(number => $"{number}")]), Top(numbers), "top of the first item", 0.01);
    }

    private static void ShowMenu()
    {
        var results = new List<string>();
        using var app = App.Material(new SizedBox());
        void Show() => app.Run(() => M.Popup_menuLibrary.showMenu<int?>(context: app.One<SizedBox>(app.One<M.Scaffold>()),
            position: new RelativeRect(10, 10, 10, 10), items: Items<int?>([0, 1]))
            .then(value => results.Add(value?.ToString() ?? "dismissed")));
        Show();
        app.Settle();
        app.Tap(Outside);
        app.Settle();
        Show();
        app.Settle();
        app.Tap(app.Bounds(app.Text("item 0")).center);
        app.Settle();
        Check.Sequence(["dismissed", "0"], results, "results");
        App.CheckNoErrors("showing the menu");
    }
}
