using System.Collections;
using Doroti.Framework.Animation;
using Doroti.Framework.Foundation;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Semantics;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;
using PlatformMenuItem = Doroti.Framework.Widgets.PlatformMenuItem;
using LinearGradient = Doroti.Framework.Painting.LinearGradient;
using RawKeyboard = Doroti.Framework.Services.RawKeyboard;
using Size = Doroti.Ui.Size;
using TextStyle = Doroti.Framework.Painting.TextStyle;

/// <summary>
/// List, set and map literals of Dart that add elements with <c>...</c>, <c>for</c>, <c>if</c> or <c>?</c>.
/// Each case looks at what such a literal feeds; without those elements the result is empty or cut short.
/// </summary>
internal static class ElementCases
{
    internal static readonly (string, Action)[] All =
    [
        ("elements: a Catmull-Rom curve goes through its points", Curve),
        ("elements: shadows between two lists", Shadows),
        ("elements: a gradient keeps its colors at another opacity", Gradients),
        ("elements: borders add up", CompoundBorders),
        ("elements: a repeated image has all its tiles", ImageTiles),
        ("elements: a border knows the colors that can be seen", BorderColors),
        ("elements: a text span spells out in its language", SpeechAttributes),
        ("elements: an overflow report names the side and the amount", OverflowReport),
        ("elements: a custom painter keeps the semantics of its child", PainterSemantics),
        ("elements: a selection offers copy and select all", SelectionButtons),
        ("elements: a list of widgets gets keys and boundaries", WrappedWidgets),
        ("elements: a platform menu sends its groups, tooltips and shortcuts", PlatformMenus),
        ("elements: a view anchor has its view", Anchor),
        ("elements: a states controller starts with its states", States),
        ("elements: registered shortcuts are in the registry", Registry),
        ("elements: a key handler added by a key keeps the others", KeyHandlers),
        ("elements: a lock key switches its lock", LockModes),
        ("elements: a raw keyboard knows every modifier", Modifiers),
        ("elements: a spell checker returns its suggestions", SpellCheck),
        ("elements: text deltas reach the client", TextDeltas),
        ("elements: the license file is split into its licenses", Licenses),
        ("elements: the asset manifest lists its assets", Assets),
        ("elements: an Android view is created with the arguments that are set", AndroidView),
        ("elements: semantics that are merged keep the nodes they control", ControlledNodes),
        ("elements: an assertive announcement says so", Announcement),
        ("elements: an icon passes its axes to the font", IconAxes),
        ("elements: a browser edits text without framework shortcuts", WebShortcuts),
        ("elements: descriptions name what is set", Descriptions),
        ("elements: the description of a tree has its branches", TreeDescriptions),
    ];

    private static readonly Color Red = new(0xffff0000), Blue = new(0xff0000ff);

    private static void Curve()
    {
        var curve = new CatmullRomCurve([new Offset(0.25, 0.6), new Offset(0.7, 0.8)]);
        Check.Near(0, curve.transform(0), "start", 0.001);
        Check.Near(0.6, curve.transform(0.25), "first point", 0.01);
        Check.Near(0.8, curve.transform(0.7), "second point", 0.01);
        Check.Near(1, curve.transform(1), "end", 0.001);
    }

    private static void Shadows()
    {
        List<BoxShadow> from = [new(blurRadius: 10), new(blurRadius: 8)], to = [new(blurRadius: 20)];
        Check.Sequence([15.0, 4.0], BoxShadow.lerpList(from, to, 0.5)!.Select(shadow => shadow.blurRadius), "blur half way");
        Check.Sequence([15.0, 4.0], BoxShadow.lerpList(to, from, 0.5)!.Select(shadow => shadow.blurRadius), "blur half way back");
    }

    private static void Gradients()
    {
        List<Color> colors = [Red, Blue];
        foreach (var gradient in new Doroti.Framework.Painting.Gradient[]
            { new LinearGradient(colors: colors), new RadialGradient(colors: colors), new SweepGradient(colors: colors) })
            Check.Sequence([0x80ff0000, 0x800000ff], gradient.withOpacity(0.5).colors.Select(color => (long)color.value), gradient.GetType().Name);
    }

    private static void CompoundBorders()
    {
        ShapeBorder first = Border.CreateAll(color: Red, width: 1), second = Border.CreateAll(color: Blue, width: 2),
            third = new CircleBorder(side: new BorderSide(width: 3));
        var sum = first.op_Add(second).op_Add(third);
        Check.Equal(3, ((ICollection)Internal.Get(sum, "borders")!).Count, "borders");
        Check.Near(6, ((EdgeInsets)sum.dimensions.resolve(TextDirection.ltr)).left, "width of all of them");
    }

    private static void ImageTiles()
    {
        var tiles = ((IEnumerable<Rect>)Internal.Call(typeof(DecorationImage), "Decoration_imageLibrary", "_generateImageTileRects",
            Rect.fromLTWH(0, 0, 100, 50), Rect.fromLTWH(0, 0, 20, 20), ImageRepeat.repeat)!).ToArray();
        Check.Equal(15, tiles.Length, "tiles of 20 by 20 in 100 by 50");
        Check.That(tiles.Any(tile => tile.left == 80 && tile.top == 40), "the last one is in the corner");
    }

    private static void BorderColors()
    {
        BorderSide seen = new(color: Red), hidden = new(color: Blue, style: BorderStyle.none);
        foreach (var border in new object[]
        {
            new Border(top: seen, right: seen, bottom: hidden, left: seen),
            new BorderDirectional(top: seen, start: seen, end: hidden, bottom: seen),
        })
            Check.Sequence([Red], (HashSet<Color>)Internal.Invoke(border, "_distinctVisibleColors")!, border.GetType().Name);
        Check.Sequence([Red], (HashSet<Color>)Internal.Invoke(new TableBorder(top: seen, right: seen, bottom: hidden, left: seen),
            "_distinctVisibleOuterColors")!, "TableBorder");
    }

    private static void SpeechAttributes()
    {
        var information = new TextSpan(text: "Doroti", spellOut: true, locale: new Locale("ko")).getSemanticsInformation().Single();
        Check.Sequence([typeof(SpellOutStringAttribute), typeof(LocaleStringAttribute)],
            information.stringAttributes.Select(attribute => attribute.GetType()), "attributes");
        Check.That(information.stringAttributes.All(attribute => attribute.range.end == 6), "they cover the text");
    }

    private static void OverflowReport()
    {
        using var app = App.Material(new Align(alignment: Alignment.topLeft, child: new SizedBox(width: 100, height: 100,
            child: new Row(children: [new SizedBox(width: 250, height: 10)]))));
#if DEBUG
        var errors = App.TakeErrors();
        Check.That(errors.Count == 1 && errors[0].Contains("overflowed by 150 pixels on the right"), string.Join(" / ", errors));
#else
        // Only a debug build reports it, as in Flutter.
        App.CheckNoErrors("overflowing");
#endif
    }

    private static void PainterSemantics()
    {
        using var app = App.Material(new SizedBox());
        app.Run(() =>
        {
            var node = new SemanticsNode();
            var child = new SemanticsNode { rect = Rect.fromLTWH(0, 0, 10, 10) };
            new RenderCustomPaint(child: new RenderLimitedBox()).assembleSemanticsNode(node, new SemanticsConfiguration(), [child]);
            Check.Equal(1L, node.childrenCount, "children");
        });
    }

    private static void SelectionButtons()
    {
        using var app = App.Material(new SizedBox());
        app.Run(SelectionButtonsOfPlatform);
    }

    private static void SelectionButtonsOfPlatform()
    {
        var items = SelectableRegion.getSelectableButtonItems(
            new SelectionGeometry(status: SelectionStatus.collapsed, hasContent: true), onCopy: () => { }, onSelectAll: () => { }, onShare: null);
        Check.Sequence([ContextMenuButtonType.selectAll], items.Select(item => item.type), "without a selection");
        var point = new SelectionPoint(Offset.zero, 10, TextSelectionHandleType.left);
        items = SelectableRegion.getSelectableButtonItems(new SelectionGeometry(startSelectionPoint: point, endSelectionPoint: point,
            status: SelectionStatus.uncollapsed, hasContent: true), onCopy: () => { }, onSelectAll: () => { }, onShare: null);
        Check.Sequence([ContextMenuButtonType.copy, ContextMenuButtonType.selectAll], items.Select(item => item.type), "with a selection");
    }

    private static void WrappedWidgets()
    {
        List<Widget> widgets = [new SizedBox(), new SizedBox(key: new ValueKey<string>("own")), new SizedBox()];
        var keyed = KeyedSubtree.ensureUniqueKeysForList(widgets);
        Check.Sequence(widgets, keyed.Select(widget => ((KeyedSubtree)widget).child), "keyed widgets");
        Check.Equal(3, keyed.Select(widget => widget.key).Distinct().Count(), "different keys");
        Check.Sequence(widgets, RepaintBoundary.wrapAll(widgets).Select(widget => widget.child), "widgets in boundaries");
    }

    private static void PlatformMenus()
    {
        var next = 0L;
        var menu = new PlatformMenu(label: "File", tooltip: "Files", menus:
        [
            new PlatformMenuItem(label: "Open", tooltip: "Opens a file", shortcut: new SingleActivator(LogicalKeyboardKey.keyO, control: true)),
            new PlatformMenuItemGroup(members: [new PlatformMenuItem(label: "Cut"), new PlatformMenuItem(label: "Copy")]),
        ]);
        var sent = PlatformMenu.serialize(menu, new DefaultPlatformMenuDelegate(), _ => ++next);
        Check.Equal("Files", sent.GetValueOrDefault("tooltip"), "tooltip of the menu");
        var children = ((IEnumerable)sent["children"]!).Cast<DartMap<string, object?>>().ToArray();
        Check.Sequence(["Open", "Cut", "Copy"], children.Where(child => child.ContainsKey("label")).Select(child => child["label"]), "items");
        Check.Equal("Opens a file", children[0].GetValueOrDefault("tooltip"), "tooltip of the item");
        Check.Equal(LogicalKeyboardKey.keyO.keyId, children[0].GetValueOrDefault("shortcutTrigger"), "key of the shortcut");
        Check.Sequence(["Open", ""], menu.descendants.Select(item => item.label), "descendants");
    }

    private static void Anchor()
    {
        SizedBox view = new(), child = new();
        var built = new ViewAnchor(view: view, child: child).build(null!);
        var boundary = (LookupBoundary)((IEnumerable)Internal.Get(built, "_views")!).Cast<Widget>().Single();
        Check.That(ReferenceEquals(view, boundary.child), "the view is not the one of the anchor");
    }

    private static void States() =>
        Check.Sequence([WidgetState.selected], new WidgetStatesController([WidgetState.selected]).value, "states");

    private static void Registry()
    {
        using var app = App.Material(new SizedBox());
        app.Run(() =>
        {
            var registry = new ShortcutRegistry();
            var entry = registry.addAll(new() { [new SingleActivator(LogicalKeyboardKey.keyA)] = new DoNothingIntent() });
            registry.addAll(new() { [new SingleActivator(LogicalKeyboardKey.keyB)] = new DoNothingIntent() });
            Check.Equal(2, registry.shortcuts.Count, "shortcuts of two entries");
            entry.dispose();
            Check.Equal(1, registry.shortcuts.Count, "shortcuts once an entry is gone");
        });
        app.Settle();
    }

    private static void KeyHandlers()
    {
        using var app = App.Material(new SizedBox());
        int first = 0, second = 0;
        bool Second(KeyEvent _) { second++; return false; }
        bool First(KeyEvent _)
        {
            if (first++ == 0) HardwareKeyboard.instance.addHandler(Second);
            return false;
        }
        app.Run(() => HardwareKeyboard.instance.addHandler(First));
        app.Key(PhysicalKeyboardKey.keyA, LogicalKeyboardKey.keyA);
        app.Key(PhysicalKeyboardKey.keyA, LogicalKeyboardKey.keyA);
        Check.Equal(4, first, "events of the first handler");
        Check.Equal(3, second, "events of the handler it added");
    }

    private static void LockModes()
    {
        (KeyboardLockMode Mode, LogicalKeyboardKey Key)[] locks =
        [
            (KeyboardLockMode.numLock, LogicalKeyboardKey.numLock),
            (KeyboardLockMode.scrollLock, LogicalKeyboardKey.scrollLock),
            (KeyboardLockMode.capsLock, LogicalKeyboardKey.capsLock),
        ];
        foreach (var (mode, key) in locks)
        {
            Check.Equal(key, mode.logicalKey(), $"key of {mode}");
            // A key is found by its id, not by its object.
            Check.Equal(mode, KeyboardLockModeMembers.findLockByLogicalKey(new LogicalKeyboardKey(key.keyId)), $"lock of {mode}");
        }
        Check.Equal(null, KeyboardLockModeMembers.findLockByLogicalKey(LogicalKeyboardKey.keyA), "lock of another key");
        Check.Equal(SelectionChangedCause.stylusHandwriting, SelectionChangedCauseMembers.scribble, "the former name");

        using var app = App.Material(new SizedBox());
        KeyboardLockMode[] Enabled() => app.Run(() => HardwareKeyboard.instance.lockModesEnabled.ToArray());
        Check.Sequence([], Enabled(), "locks at first");
        app.Key(PhysicalKeyboardKey.keyA, LogicalKeyboardKey.keyA);
        Check.Sequence([], Enabled(), "locks after another key");
        app.Key(PhysicalKeyboardKey.capsLock, LogicalKeyboardKey.capsLock);
        Check.Sequence([KeyboardLockMode.capsLock], Enabled(), "locks after Caps Lock");
        app.Key(PhysicalKeyboardKey.capsLock, LogicalKeyboardKey.capsLock);
        Check.Sequence([], Enabled(), "locks after Caps Lock again");
    }

    private static void Modifiers()
    {
        var modifiers = (DartMap<PhysicalKeyboardKey, LogicalKeyboardKey>)Internal.Static(typeof(RawKeyboard), "RawKeyboard", "_allModifiers")!;
        Check.Equal(LogicalKeyboardKey.shiftLeft, modifiers.GetValueOrDefault(PhysicalKeyboardKey.shiftLeft), "left shift");
        Check.Equal(LogicalKeyboardKey.fn, modifiers.GetValueOrDefault(PhysicalKeyboardKey.fn), "function");
    }

    private static void SpellCheck()
    {
        using var app = App.Material(new SizedBox());
        app.Host.Reply = channel => channel != SystemChannels.spellCheck.name ? null : new StandardMethodCodec().encodeSuccessEnvelope(
            new List<object?> { new DartMap<string, object?> { ["startIndex"] = 0L, ["endIndex"] = 3L, ["suggestions"] = new List<object?> { "the", "tea" } } }).asMemory();
        List<SuggestionSpan>? spans = null;
        app.Run(() => DartRuntimePrimitives.Ignore(Load()));
        app.Settle();
        App.CheckNoErrors("asking");
        Check.Sequence(["the", "tea"], spans!.Single().suggestions, "suggestions");
        Check.Sequence([0L, 3L], [spans![0].range.start, spans[0].range.end], "range");

        async Future Load() => spans = await new DefaultSpellCheckService().fetchSpellCheckSuggestions(new Locale("en"), "teh");
    }

    private sealed class DeltaClient : DeltaTextInputClient
    {
        internal List<TextEditingDelta> Deltas { get; } = [];
        public TextEditingValue? currentTextEditingValue => new(text: "ab");
        public AutofillScope? currentAutofillScope => null;
        public void updateEditingValue(TextEditingValue value) { }
        public void updateEditingValueWithDeltas(List<TextEditingDelta> textEditingDeltas) => Deltas.AddRange(textEditingDeltas);
        public void performAction(TextInputAction action) { }
        public void performPrivateCommand(string action, DartMap<string, object?> data) { }
        public void updateFloatingCursor(RawFloatingCursorPoint point) { }
        public void showAutocorrectionPromptRect(long start, long end) { }
        public void connectionClosed() { }
    }

    private static void TextDeltas()
    {
        using var app = App.Material(new SizedBox());
        var client = new DeltaClient();
        app.Run(() =>
        {
            var connection = TextInput.attach(client, new TextInputConfiguration(enableDeltaModel: true));
            var delta = new DartMap<string, object?>
            {
                ["oldText"] = "ab", ["deltaText"] = "c", ["deltaStart"] = 2L, ["deltaEnd"] = 2L, ["selectionBase"] = 3L, ["selectionExtent"] = 3L,
                ["selectionAffinity"] = "TextAffinity.downstream", ["selectionIsDirectional"] = false, ["composingBase"] = -1L, ["composingExtent"] = -1L,
            };
            var call = new MethodCall("TextInputClient.updateEditingStateWithDeltas",
                new List<object> { Internal.Get(connection, "_id")!, new DartMap<string, object?> { ["deltas"] = new List<object?> { delta } } });
            DartRuntimePrimitives.Ignore((Future<object>)Internal.Invoke(Internal.Static(typeof(TextInput), "TextInput", "_instance")!,
                "_handleTextInputInvocation", call)!);
            Check.Equal("c", ((TextEditingDeltaInsertion)client.Deltas.Single()).textInserted, "inserted text");
            connection.close();
        });
        app.Settle();
    }

    private static void Licenses()
    {
        var text = "one\ntwo\n\nFirst license\n" + new string('-', 80) + "\nthree\n\nSecond license";
        var licenses = (List<LicenseEntry>)Internal.Call(typeof(ServicesBinding), "ServicesBinding", "_parseLicenses", text)!;
        Check.Sequence(["one", "two", "three"], licenses.SelectMany(license => license.packages), "packages");
        Check.Sequence(["First license", "Second license"], licenses.SelectMany(license => license.paragraphs).Select(paragraph => paragraph.text), "texts");
    }

    private static void Assets()
    {
        var manifest = (AssetManifest)Internal.New(typeof(AssetManifest), "_AssetManifestBin", new DartMap<object?, object?>
            { ["a.png"] = new List<object?>(), ["b.png"] = new List<object?>() });
        Check.Sequence(["a.png", "b.png"], manifest.listAssets().Order(), "assets");
        manifest.getAssetVariants("a.png");
        Check.Sequence(["a.png", "b.png"], manifest.listAssets().Order(), "assets once one was read");
    }

    private static void AndroidView()
    {
        using var app = App.Material(new SizedBox());
        app.Host.Messages.Clear();
        app.Host.Reply = _ => new StandardMethodCodec().encodeSuccessEnvelope(7L).asMemory();
        app.Run(() =>
        {
            DartRuntimePrimitives.Ignore((Future<object?>)Create(true, null, null)!);
            DartRuntimePrimitives.Ignore((Future<object?>)Create(false, new Size(30, 40), new Offset(5, 6))!);
        });
        app.Settle();
        var sent = app.Host.Messages.Where(message => message.Channel == SystemChannels.platform_views.name).Select(message =>
        {
            var arguments = (IDictionary)new StandardMethodCodec().decodeMethodCall((ReadOnlyMemory<byte>)message.Data).arguments!;
            return arguments.Keys.Cast<string>().Order().ToArray();
        }).ToArray();
        Check.Sequence(["direction", "hybrid", "id", "viewType"], sent[0], "arguments of a hybrid view");
        Check.Sequence(["direction", "height", "id", "left", "top", "viewType", "width"], sent[1], "arguments of a view with a size and a place");

        object? Create(bool hybrid, Size? size, Offset? position) => Internal.Call(typeof(PlatformViewsService), "_AndroidViewControllerInternals",
            "sendCreateMessage", Internal.Static(typeof(PlatformViewsService), "PlatformViewsService", "_instance"), 7L, "map", TextDirection.ltr, hybrid, false, false, null, size, position);
    }

    private static void ControlledNodes()
    {
        SemanticsConfiguration parent = new(), child = new() { controlsNodes = ["panel"], isSemanticBoundary = false, label = "tab" };
        parent.controlsNodes = ["other"];
        parent.absorb(child);
        Check.Sequence(["other", "panel"], parent.controlsNodes!.Order(), "controlled nodes");
    }

    private static void Announcement()
    {
        Check.That(!new AnnounceSemanticsEvent("saved", TextDirection.ltr, 1).getDataMap().ContainsKey("assertiveness"), "a polite one does not");
        Check.Equal<object?>((long)Assertiveness.assertive, Convert.ToInt64(new AnnounceSemanticsEvent("failed", TextDirection.ltr, 1,
            Assertiveness.assertive).getDataMap().GetValueOrDefault("assertiveness")), "assertiveness");
    }

    private static void IconAxes()
    {
        using var app = App.Material(new Icon(new IconData(0xe000), fill: 1, weight: 700, grade: 25, opticalSize: 24));
        var text = (RichText)app.All<RichText>(app.One<Icon>()).Single().widget;
        Check.Sequence(["FILL 1", "wght 700", "GRAD 25", "opsz 24"],
            text.text.style!.fontVariations!.Select(variation => $"{variation.axis} {variation.value}"), "axes");
    }

    private static void WebShortcuts()
    {
        using var app = App.Material(new SizedBox());
        app.Run(() => new DefaultTextEditingShortcuts(child: new SizedBox()));
        foreach (var (map, key) in new[] { ("_webDisablingTextShortcuts", LogicalKeyboardKey.backspace), ("_macDisablingTextShortcuts", LogicalKeyboardKey.arrowLeft) })
        {
            var shortcuts = (DartMap<ShortcutActivator, Intent>)Internal.Static(typeof(DefaultTextEditingShortcuts), "DefaultTextEditingShortcuts", map)!;
            Check.That(shortcuts.Any(entry => entry.Key is SingleActivator activator && Equals(activator.trigger, key)
                && entry.Value is DoNothingAndStopPropagationTextIntent), $"{map} has no {key.keyLabel}");
        }
    }

    private static void TreeDescriptions()
    {
        using var app = App.Material(new Center(child: new Text("text")));
        app.Run(() =>
        {
            // A release build has no names of types, so the lines are counted.
            var elements = app.One<Center>().toStringDeep();
            Check.That(elements.Split('\n').Length >= app.Elements(app.One<Center>()).Count(), elements);
            var span = ((DiagnosticableTree)new TextSpan(text: "outer", children: [new TextSpan(text: "inner")])).toDiagnosticsNode();
            Check.That(span.getChildren().Single().getProperties().Any(property => property.toDescription().Contains("inner")), "a span has its part");
            Check.That(app.One<Center>().widget.toStringDeep().StartsWith(app.One<Center>().widget.toStringShort()), "a widget describes itself");
            Check.That(app.One<Center>().widget.toStringShallow().StartsWith(app.One<Center>().widget.toStringShort()), "a widget describes itself on one line");
        });
    }

    private static void Descriptions()
    {
        Has(new StackParentData { left = 1, width = 20 }, "left=1");
        Has(new StackParentData { left = 1, width = 20 }, "width=20");
        Has(new LinearGradient(colors: [Red, Blue], stops: [0, 1]), "stops: [");
        Has(new RadialGradient(colors: [Red, Blue], focal: Alignment.topLeft), "focal: ");
        Has(new SweepGradient(colors: [Red, Blue], transform: new GradientRotation(1)), "transform: ");
        Has(new Border(top: new BorderSide(color: Red)), "top: ");
        Has(new DecorationImage(image: new AssetImage("a.png"), fit: BoxFit.cover, repeat: ImageRepeat.repeat), "cover");
        Has(new DecorationImage(image: new AssetImage("a.png"), fit: BoxFit.cover, repeat: ImageRepeat.repeat), "repeat");
        Has(new TextInputConfiguration(viewId: 3, actionLabel: "Go"), "actionLabel: Go");

        static void Has(object value, string part) => Check.That(value.ToString()!.Contains(part), $"no \"{part}\" in {value}");
#if DEBUG
        Check.Equal("Control + Shift + Key A", new SingleActivator(LogicalKeyboardKey.keyA, control: true, shift: true).debugDescribeKeys(), "keys");
        Check.Equal("Alt + 'a'", new CharacterActivator("a", alt: true).debugDescribeKeys(), "character");
        Has(new Listener(onPointerDown: _ => { }, onPointerHover: _ => { }).toStringShallow(), "down, hover");
        try
        {
            new BoxConstraints(minWidth: double.NaN, maxHeight: double.NaN).debugAssertIsValid();
            throw new InvalidOperationException("NaN constraints are not valid");
        }
        catch (FlutterError error)
        {
            Has(error.Message, "minWidth and maxHeight");
        }
#endif
    }
}
