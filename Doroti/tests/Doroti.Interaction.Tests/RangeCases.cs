using Doroti.Framework.Foundation;
using Doroti.Framework.Widgets;
using C = Doroti.Cupertino;
using M = Doroti.Material;

/// <summary>Ranges of a list. Dart gives the end of the range, and .NET its length.</summary>
internal static class RangeCases
{
    internal static readonly (string, Action)[] All =
    [
        ("ranges: a change after an undo replaces what was undone", Undo),
        ("ranges: a tab bar loses tabs", FewerTabs),
        ("ranges: a Cupertino scaffold loses tabs", FewerCupertinoTabs),
    ];

    private static void Undo()
    {
        var text = new ValueNotifier<string>("");
        var history = new UndoHistoryController();
        using var app = App.Material(new UndoHistory<string>(value: text, controller: history, focusNode: new FocusNode(),
            onTriggered: value => text.value = value, child: new SizedBox()));
        void Type(string value)
        {
            app.Run(() => text.value = value);
            app.Wait(600); // Changes within half a second are one step.
        }
        foreach (var value in (string[])["a", "ab", "abc"]) Type(value);
        app.Run(history.undo);
        app.Run(history.undo);
        Check.Equal("a", text.value, "after two undos");
        Type("ax");
        Check.That(history.value.canUndo && !history.value.canRedo, "the undone text is gone");
        app.Run(history.undo);
        Check.Equal("a", text.value, "after the change was undone");
        app.Run(history.redo);
        Check.Equal("ax", text.value, "after a redo");
    }

    private static void FewerTabs()
    {
        var count = new ValueNotifier<int>(4);
        using var app = App.Material(new ValueListenableBuilder<int>(valueListenable: count, builder: (_, length, _) =>
            new M.DefaultTabController(length: length, child: new M.TabBar(tabs: Tabs(length)))));
        foreach (var length in (int[])[2, 3, 1])
        {
            app.Run(() => count.value = length);
            app.Settle();
            App.CheckNoErrors($"{length} tabs");
            Check.Equal(length, app.All<M.Tab>().Count(), "tabs");
        }
    }

    private static List<Widget> Tabs(int count) =>
        [.. Enumerable.Range(0, count).Select(index => new M.Tab(text: $"tab {index}"))];

    private static void FewerCupertinoTabs()
    {
        var count = new ValueNotifier<int>(4);
        using var app = new App(() => new C.CupertinoApp(home: new ValueListenableBuilder<int>(valueListenable: count, builder: (_, length, _) =>
            new C.CupertinoTabScaffold(
                tabBar: new C.CupertinoTabBar(items: [.. Enumerable.Range(0, length).Select(index =>
                    new BottomNavigationBarItem(icon: new SizedBox(), label: $"tab {index}"))]),
                tabBuilder: (_, index) => new Text($"page {index}")))));
        foreach (var length in (int[])[2, 3])
        {
            app.Run(() => count.value = length);
            app.Settle();
            app.Text("page 0");
            Check.Equal(length, app.All<Text>().Count(element => ((Text)element.widget).data?.StartsWith("tab") == true), "tabs");
        }
    }
}
