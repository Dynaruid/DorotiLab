// #if (isMaterial)
using Doroti.Framework;
using Doroti.Generated;
using Doroti.Framework.Foundation;
using Doroti.Framework.Painting;
using Doroti.Framework.Widgets;
using Doroti.Hosting;
using Doroti.Ui;
using Locale = Doroti.Ui.Locale;
using Material = Doroti.Material;
using Size = Doroti.Ui.Size;
using UiColor = Doroti.Ui.Color;

namespace DorotiTemplateApp;

public static class App
{
    public static Func<IDorotiViewEntrypoint> Definition =>
        () => new DorotiWidgetEntrypoint(CreateRootWidget);

    public static DorotiViewConfiguration ViewConfiguration { get; } =
        new(
            "Doroti C# App",
            new Size(720, 640),
            new UiColor(0xfffffbfeL),
            new UiColor(0xff141218L)
        );

    private static Widget CreateRootWidget()
    {
        return new Material.MaterialApp(
            title: "Doroti C# App",
            color: new UiColor(0xff6750a4L),
            theme: AppTheme.Light,
            darkTheme: AppTheme.Dark,
            themeMode: Material.ThemeMode.system,
            locale: new Locale("en", "US"),
            debugShowCheckedModeBanner: false,
// #if (withFilePicker)
            home: new FilePickerPage()
// #else
            home: new CounterPage()
// #endif
        );
    }
}

public static class AppTheme
{
    private static readonly UiColor Seed = new(0xff6750a4L);

    public static Material.ThemeData Light { get; } = Create(Brightness.light);
    public static Material.ThemeData Dark { get; } = Create(Brightness.dark);

    private static Material.ThemeData Create(Brightness brightness)
    {
        var isDark = brightness == Brightness.dark;
        var palette = Material.ColorScheme.CreateFromSeed(
            seedColor: Seed,
            brightness: brightness,
            surface: new UiColor(isDark ? 0xff141218L : 0xfffffbfeL),
            surfaceContainer: new UiColor(isDark ? 0xff211f26L : 0xfff3edf7L),
            surfaceContainerHigh: new UiColor(isDark ? 0xff2b2930L : 0xffece6f0L),
            outline: new UiColor(isDark ? 0xff938f99L : 0xff79747eL)
        );
        return Material.ThemeData.Create(
            colorScheme: palette,
            scaffoldBackgroundColor: palette.surface
        );
    }
}

public sealed class CounterPage : StatefulWidget
{
    public override IState createState() => new CounterPageState();
}

public sealed class CounterPageState : State<CounterPage>
{
    private int _count;

    // assets/shaders/aurora.wgsl is the source. The build makes the Skia program and
    // the AuroraShader binding from it; nothing else names the shader.
    private FragmentShader? _aurora;
    private string? _auroraError;

    public override void initState()
    {
        base.initState();
        _ = LoadAurora();
    }

    private async Task LoadAurora()
    {
        try
        {
            var program = await AuroraShader.Load();
            if (!mounted) return;
            setState(() => _aurora = program.fragmentShader());
        }
        catch (Exception error)
        {
            if (mounted) setState(() => _auroraError = error.Message);
        }
    }

    public override void dispose()
    {
        _aurora?.dispose();
        _aurora = null;
        base.dispose();
    }

    public override Widget build(BuildContext context)
    {
        var palette = Material.Theme.of(context).colorScheme;
        var count = new Text($"WGSL shader count: {_count}");
        var children = new List<Widget>
        {
            new Text("Package asset: assets/doroti-mark.txt"),
            new Text("Localized resource: locales/en-US.json"),
            // Plain until the program is loaded, then drawn through it.
            _aurora is { } aurora
                ? new ShaderMask(
                    shaderCallback: bounds =>
                    {
                        AuroraShader.SetUSize(aurora, bounds.width, bounds.height);
                        AuroraShader.SetUPhase(aurora, _count * 0.4);
                        return aurora;
                    },
                    child: count
                )
                : count,
        };
        if (_auroraError is { } error)
            children.Add(new Text($"Shader unavailable: {error}"));
        children.Add(
            new Material.ElevatedButton(
                onPressed: () => setState(() => _count++),
                child: new Text("Increment")
            )
        );
        return new Material.Scaffold(
            appBar: new Material.AppBar(
                title: new Text("Doroti C# single-project app"),
                backgroundColor: palette.primaryContainer,
                foregroundColor: palette.onPrimaryContainer
            ),
            body: new Center(
                child: new Column(
                    mainAxisAlignment: Doroti.Framework.Rendering.MainAxisAlignment.center,
                    spacing: 16,
                    children: children
                )
            )
        );
    }
}

// #else
using Doroti.Framework;
using Doroti.Framework.Painting;
using Doroti.Framework.Widgets;
using Doroti.Hosting;
using Doroti.Ui;
// #if (isCupertino)
using Doroti.Cupertino;
// #endif

namespace DorotiTemplateApp;
public static class App
{
    public static Func<IDorotiViewEntrypoint> Definition => () => new DorotiWidgetEntrypoint(CreateRootWidget);
    public static DorotiViewConfiguration ViewConfiguration { get; } = new("Doroti C# App", new Size(720, 640));
    private static Widget CreateRootWidget() =>
// #if (isCupertino)
        new CupertinoApp(home: new CupertinoPageScaffold(child: new CounterPage()));
// #else
        new WidgetsApp(color: new Color(0xff245b78), textStyle: new Doroti.Framework.Painting.TextStyle(fontSize: 20, color: new Color(0xff182b38)),
            builder: (_, _) => new ColoredBox(color: new Color(0xfff3f7fa), child: new CounterPage()));
// #endif
}
public sealed class CounterPage : StatefulWidget
{
    public override IState createState() => new CounterState();
    private sealed class CounterState : State<CounterPage>
    {
        private int count;
        public override Widget build(BuildContext context) => new Center(child: new Column(
            mainAxisAlignment: Doroti.Framework.Rendering.MainAxisAlignment.center, spacing: 20,
            children: [new Text($"Count: {count}"),
// #if (isCupertino)
                new CupertinoButton(child: new Text("Increment"), onPressed: () => setState(() => count++))
// #else
                new Semantics(button: true, label: "Increment", child: new GestureDetector(
                    onTap: () => setState(() => count++), child: new Padding(padding: EdgeInsets.CreateAll(20), child: new Text("Increment"))))
// #endif
            ]));
    }
}

// #endif
