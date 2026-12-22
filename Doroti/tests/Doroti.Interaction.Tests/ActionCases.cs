using Doroti.Framework.Foundation;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;
using C = Doroti.Cupertino;
using M = Doroti.Material;

/// <summary>Actions and callbacks that did their work and then always threw.</summary>
internal static class ActionCases
{
    internal static readonly (string, Action)[] All =
    [
        ("actions: DoNothingAction does nothing", DoNothing),
        ("actions: the dismiss intent closes the drawer", Drawer),
        ("actions: a scroll intent scrolls", Scroll),
        ("actions: select all, copy and extend the selection", Selection),
        ("actions: arrow keys, Home and End move the focus in a Cupertino menu", CupertinoMenu),
        ("callbacks: a closed expansion tile, snack bar and banner report no error", Closing),
        ("callbacks: pull to refresh reports no error", Refresh),
        ("callbacks: animated list items come and go without an error", AnimatedItems),
        ("callbacks: a router applies parsed route information", Routing),
        ("callbacks: debug service extensions answer (Debug only)", ServiceExtensions),
    ];

    private static void DoNothing() =>
        Check.That(new DoNothingAction().invoke(new DoNothingIntent()) is null, "the action returns nothing");

    private static void Drawer()
    {
        foreach (var end in new[] { false, true })
        {
            var scaffold = GlobalKey<M.ScaffoldState>.Create();
            var content = new M.Drawer(child: new Text("content"));
            using var app = new App(() => new M.MaterialApp(home: new M.Scaffold(key: scaffold,
                drawer: end ? null : content, endDrawer: end ? content : null, body: new SizedBox())));
            var state = app.State(scaffold);
            app.Run(() => { if (end) state.openEndDrawer(); else state.openDrawer(); });
            app.Settle();
            Check.That(end ? state.isEndDrawerOpen : state.isDrawerOpen, "the drawer opens");
            app.Run(() => Actions.invoke(app.Text("content"), new DismissIntent()));
            app.Settle();
            Check.That(!state.isDrawerOpen && !state.isEndDrawerOpen, "the drawer closes");
            App.CheckNoErrors("dismissing the drawer");
        }
    }

    private static void Scroll()
    {
        var controller = new ScrollController();
        using var app = App.Material(new ListView(controller: controller,
            children: [.. Enumerable.Range(0, 50).Select(i => new SizedBox(height: 50, child: new Text($"row {i}")))]));
        app.Run(() => Actions.invoke(app.Text("row 0"), new ScrollIntent(AxisDirection.down)));
        app.Settle();
        Check.Near(50, controller.offset, "offset after one line");
        App.CheckNoErrors("scrolling");
    }

    private static void Selection()
    {
        string? selected = null;
        using var app = App.Material(new M.SelectionArea(onSelectionChanged: content => selected = content?.plainText,
            child: new Text("hello world")));
        var text = app.Text("hello world");
        void Invoke<T>(T intent) where T : Intent
        {
            app.Run(() => Actions.invoke(text, intent));
            app.Settle();
            App.CheckNoErrors(typeof(T).Name);
        }
        Invoke(new SelectAllTextIntent(SelectionChangedCause.keyboard));
        Check.Equal("hello world", selected, "text after select all");
        Invoke(CopySelectionTextIntent.copy);
        Check.Equal("hello world", app.Host.Clipboard, "copied text");
        // The first step moves the edge that would extend the selection, here the start, which is at
        // the limit. The steps after it move the same edge.
        Invoke(new ExtendSelectionByCharacterIntent(forward: false, collapseSelection: false));
        Check.Equal("hello world", selected, "text after moving the start back at the limit");
        Invoke(new ExtendSelectionByCharacterIntent(forward: true, collapseSelection: false));
        Check.Equal("ello world", selected, "text after moving the start on by a character");
        Invoke(new ExtendSelectionToNextWordBoundaryIntent(forward: true, collapseSelection: false));
        Check.Equal(" world", selected, "text after moving the start on by a word");
        Invoke(new ExtendSelectionVerticallyToAdjacentLineIntent(forward: false, collapseSelection: false));
        Check.Equal("hello world", selected, "text after moving the start up");
    }

    private static void CupertinoMenu()
    {
        var controller = new MenuController();
        string? focused = null;
        Widget Item(string name) => new Focus(onFocusChange: value => { if (value) focused = name; },
            child: new SizedBox(height: 40));
        using var app = App.Material(new Center(child: new C.CupertinoMenuAnchor(controller: controller,
            menuChildren: [Item("first"), Item("second"), Item("last")], child: new SizedBox(width: 40, height: 40))));
        app.Run(() => controller.open());
        app.Settle();
        void Key(PhysicalKeyboardKey physical, LogicalKeyboardKey logical, string expected)
        {
            app.Key(physical, logical);
            app.Settle();
            App.CheckNoErrors($"moving to {expected}");
            Check.Equal(expected, focused, "focused item");
        }
        Key(PhysicalKeyboardKey.arrowDown, LogicalKeyboardKey.arrowDown, "first");
        Key(PhysicalKeyboardKey.arrowDown, LogicalKeyboardKey.arrowDown, "second");
        Key(PhysicalKeyboardKey.end, LogicalKeyboardKey.end, "last");
        Key(PhysicalKeyboardKey.arrowUp, LogicalKeyboardKey.arrowUp, "second");
        Key(PhysicalKeyboardKey.home, LogicalKeyboardKey.home, "first");
        // The ends wrap around.
        Key(PhysicalKeyboardKey.arrowUp, LogicalKeyboardKey.arrowUp, "last");
        Key(PhysicalKeyboardKey.arrowDown, LogicalKeyboardKey.arrowDown, "first");
    }

    private static void Closing()
    {
        var tile = new ExpansibleController();
        using var app = App.Material(new M.ExpansionTile(title: new Text("tile"), controller: tile, children: [new Text("inside")]));
        app.Run(tile.expand);
        app.Settle();
        app.Run(tile.collapse);
        app.Settle();
        App.CheckNoErrors("collapsing the tile");
        var reasons = new List<string>();
        app.Run(() =>
        {
            var messenger = M.ScaffoldMessenger.of(app.Text("tile"));
            messenger.showSnackBar(new M.SnackBar(content: new Text("snack"))).closed.then(reason => reasons.Add($"{reason}"));
            messenger.showMaterialBanner(new M.MaterialBanner(content: new Text("banner"), actions: [new SizedBox()]))
                .closed.then(reason => reasons.Add($"{reason}"));
        });
        app.Settle();
        app.Run(() =>
        {
            var messenger = M.ScaffoldMessenger.of(app.Text("tile"));
            messenger.hideCurrentSnackBar();
            messenger.hideCurrentMaterialBanner();
        });
        app.Settle();
        Check.Sequence(["hide", "hide"], reasons, "reasons");
        App.CheckNoErrors("hiding the snack bar and the banner");
    }

    private static void Refresh()
    {
        var refreshed = 0;
        using var app = App.Material(new M.RefreshIndicator(
            onRefresh: () => { refreshed++; return Future<object?>.value(null); },
            child: new ListView(physics: new AlwaysScrollableScrollPhysics(), children: [new SizedBox(height: 50)])));
        app.Drag(new Offset(400, 100), new Offset(0, 400), hold: 10);
        app.Settle();
        Check.Equal(1, refreshed, "refreshes");
        App.CheckNoErrors("refreshing");
    }

    private static void AnimatedItems()
    {
        var list = GlobalKey<AnimatedListState>.Create();
        using var app = App.Material(new AnimatedList(key: list, initialItemCount: 2,
            itemBuilder: (_, index, animation) => new SizeTransition(sizeFactor: animation, child: new Text($"item {index}"))));
        App.CheckNoErrors("building the list");
        app.Run(() => list.currentState!.insertItem(2));
        app.Settle();
        Check.Equal(3, app.All<Text>().Count(), "items after inserting one");
        app.Run(() => list.currentState!.removeItem(0, (_, animation) => new SizeTransition(sizeFactor: animation,
            child: new Text("removed")), duration: Duration.Create(milliseconds: 100)));
        app.Settle();
        Check.Equal(2, app.All<Text>().Count(), "items after removing one");
        App.CheckNoErrors("animating the items");
    }

    private static void Routing()
    {
        var information = new PlainRouteInformationProvider();
        var routes = new Routes();
        using var app = new App(() => new Router<string>(routeInformationProvider: information,
            routeInformationParser: new RouteParser(), routerDelegate: routes));
        app.Run(() => information.Report("/next"));
        app.Settle();
        Check.Sequence(["/", "/next"], routes.Paths, "routes");
        App.CheckNoErrors("applying the route");
    }

    private static void ServiceExtensions()
    {
        if (Doroti.Framework.Foundation.ConstantsLibrary.kReleaseMode) return;
        using var app = App.Material(new SizedBox());
        List<RenderingServiceExtensions> names =
            [RenderingServiceExtensions.profileRenderObjectPaints, RenderingServiceExtensions.profileRenderObjectLayouts];
#if DEBUG
        names.AddRange([RenderingServiceExtensions.invertOversizedImages, RenderingServiceExtensions.debugPaint,
            RenderingServiceExtensions.debugPaintBaselinesEnabled, RenderingServiceExtensions.repaintRainbow,
            RenderingServiceExtensions.debugDisableClipLayers, RenderingServiceExtensions.debugDisablePhysicalShapeLayers,
            RenderingServiceExtensions.debugDisableOpacityLayers]);
#endif
        foreach (var name in names)
        foreach (var value in new[] { "true", "false" })
        {
            var call = app.Run(() => ((BindingBase)WidgetsBinding.instance).invokeServiceExtension(name.ToString(),
                new Dictionary<string, string> { ["enabled"] = value }));
            for (var i = 0; i < 20 && !call.IsCompleted; i++) app.Pump();
            Check.That(call.IsCompleted, $"{name} answers");
            Check.Equal(value, call.GetAwaiter().GetResult()["enabled"]?.ToString(), name.ToString());
        }
        app.Settle();
        App.CheckNoErrors("switching the extensions");
    }

    private sealed class PlainRouteInformationProvider : RouteInformationProvider
    {
        private RouteInformation _value = new(uri: DartUri.parse("/"));
        public override RouteInformation value => _value;
        internal void Report(string path)
        {
            _value = new RouteInformation(uri: DartUri.parse(path));
            notifyListeners();
        }
    }

    private sealed class RouteParser : RouteInformationParser<string>
    {
        public override Future<string> parseRouteInformation(RouteInformation routeInformation) =>
            Future<string>.value(routeInformation.uri.path);
    }

    private sealed class Routes : RouterDelegate<string>
    {
        internal List<string> Paths { get; } = [];
        public override Widget build(BuildContext context) => new SizedBox();
        public override Future setNewRoutePath(string configuration)
        {
            Paths.Add(configuration);
            return Future<object?>.value(null);
        }
        public override Future<bool> popRoute() => Future<bool>.value(false);
        public override void addListener(Action listener) { }
        public override void removeListener(Action listener) { }
    }
}
