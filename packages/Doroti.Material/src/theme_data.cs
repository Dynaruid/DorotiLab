// <doroti-reviewed-product-source milestone="G6-3" />
// Doroti typed semantic compiler 3.0.0; source: ../../../reference/flutter-master/packages/flutter/lib/src/material/theme_data.dart

using Doroti.Runtime;
using Doroti.Ui;

namespace Doroti.Material;

/// <summary>
/// The common base of every <see cref="Adaptation{T}"/>. Dart keeps them as
/// <c>Adaptation&lt;Object&gt;</c>; a C# class cannot be converted that way.
/// </summary>
public abstract class Adaptation
{
    private protected Adaptation() { }

    public abstract Type type { get; }
}

public class Adaptation<T> : Adaptation
{
    public Adaptation() { }

    public override Type type => typeof(T);

    public virtual T adapt(ThemeData theme, T defaultValue) => defaultValue;
}

/// <summary>
/// The common base of every <see cref="ThemeExtension{T}"/>. Dart keeps them as
/// <c>ThemeExtension&lt;dynamic&gt;</c>; a C# class cannot be converted that way.
/// </summary>
public abstract class ThemeExtension
{
    private protected ThemeExtension() { }

    public abstract object type { get; }

    internal abstract ThemeExtension _lerp(ThemeExtension? other, double t);
}

public abstract class ThemeExtension<T> : ThemeExtension
{
    protected ThemeExtension() { }

    public override object type => typeof(T);
    public abstract ThemeExtension<T> copyWith();
    public abstract ThemeExtension<T> lerp(ThemeExtension<T>? other, double t);

    internal override ThemeExtension _lerp(ThemeExtension? other, double t) =>
        lerp((ThemeExtension<T>?)other, t);
}

public enum MaterialTapTargetSize
{
    padded,
    shrinkWrap,
}

public class ThemeData : Diagnosticable
{
    public virtual bool applyElevationOverlayColor { get; private set; } = default!;
    public virtual NoDefaultCupertinoThemeData? cupertinoOverrideTheme { get; private set; }
    public virtual DartMap<object, ThemeExtension> extensions { get; private set; } =
        default!;
    public virtual DartMap<Type, Adaptation> adaptationMap { get; private set; } = default!;
    public virtual InputDecorationThemeData inputDecorationTheme { get; private set; } = default!;
    public virtual MaterialTapTargetSize materialTapTargetSize { get; private set; } = default!;
    public virtual PageTransitionsTheme pageTransitionsTheme { get; private set; } = default!;
    public virtual TargetPlatform platform { get; private set; } = default!;
    public virtual ScrollbarThemeData scrollbarTheme { get; private set; } = default!;
    public virtual InteractiveInkFeatureFactory splashFactory { get; private set; } = default!;
    public virtual VisualDensity visualDensity { get; private set; } = default!;
    public virtual Color canvasColor { get; private set; } = default!;
    public virtual Color cardColor { get; private set; } = default!;
    public virtual ColorScheme colorScheme { get; private set; } = default!;
    public virtual Color disabledColor { get; private set; } = default!;
    public virtual Color dividerColor { get; private set; } = default!;
    public virtual Color focusColor { get; private set; } = default!;
    public virtual Color highlightColor { get; private set; } = default!;
    public virtual Color hintColor { get; private set; } = default!;
    public virtual Color hoverColor { get; private set; } = default!;
    public virtual Color primaryColor { get; private set; } = default!;
    public virtual Color primaryColorDark { get; private set; } = default!;
    public virtual Color primaryColorLight { get; private set; } = default!;
    public virtual Color scaffoldBackgroundColor { get; private set; } = default!;
    public virtual Color secondaryHeaderColor { get; private set; } = default!;
    public virtual Color shadowColor { get; private set; } = default!;
    public virtual Color splashColor { get; private set; } = default!;
    public virtual Color unselectedWidgetColor { get; private set; } = default!;
    public virtual IconThemeData iconTheme { get; private set; } = default!;
    public virtual IconThemeData primaryIconTheme { get; private set; } = default!;
    public virtual TextTheme primaryTextTheme { get; private set; } = default!;
    public virtual TextTheme textTheme { get; private set; } = default!;
    public virtual Typography typography { get; private set; } = default!;
    public virtual ActionIconThemeData? actionIconTheme { get; private set; }
    public virtual AppBarThemeData appBarTheme { get; private set; } = default!;
    public virtual BadgeThemeData badgeTheme { get; private set; } = default!;
    public virtual MaterialBannerThemeData bannerTheme { get; private set; } = default!;
    public virtual BottomAppBarThemeData bottomAppBarTheme { get; private set; } = default!;
    public virtual BottomNavigationBarThemeData bottomNavigationBarTheme { get; private set; } =
        default!;
    public virtual BottomSheetThemeData bottomSheetTheme { get; private set; } = default!;
    public virtual ButtonThemeData buttonTheme { get; private set; } = default!;
    public virtual CardThemeData cardTheme { get; private set; } = default!;
    public virtual CarouselViewThemeData carouselViewTheme { get; private set; } = default!;
    public virtual CheckboxThemeData checkboxTheme { get; private set; } = default!;
    public virtual ChipThemeData chipTheme { get; private set; } = default!;
    public virtual DataTableThemeData dataTableTheme { get; private set; } = default!;
    public virtual DatePickerThemeData datePickerTheme { get; private set; } = default!;
    public virtual DialogThemeData dialogTheme { get; private set; } = default!;
    public virtual DividerThemeData dividerTheme { get; private set; } = default!;
    public virtual DrawerThemeData drawerTheme { get; private set; } = default!;
    public virtual DropdownMenuThemeData dropdownMenuTheme { get; private set; } = default!;
    public virtual ElevatedButtonThemeData elevatedButtonTheme { get; private set; } = default!;
    public virtual ExpansionTileThemeData expansionTileTheme { get; private set; } = default!;
    public virtual FilledButtonThemeData filledButtonTheme { get; private set; } = default!;
    public virtual FloatingActionButtonThemeData floatingActionButtonTheme { get; private set; } =
        default!;
    public virtual IconButtonThemeData iconButtonTheme { get; private set; } = default!;
    public virtual ListTileThemeData listTileTheme { get; private set; } = default!;
    public virtual MenuBarThemeData menuBarTheme { get; private set; } = default!;
    public virtual MenuButtonThemeData menuButtonTheme { get; private set; } = default!;
    public virtual MenuThemeData menuTheme { get; private set; } = default!;
    public virtual NavigationBarThemeData navigationBarTheme { get; private set; } = default!;
    public virtual NavigationDrawerThemeData navigationDrawerTheme { get; private set; } = default!;
    public virtual NavigationRailThemeData navigationRailTheme { get; private set; } = default!;
    public virtual OutlinedButtonThemeData outlinedButtonTheme { get; private set; } = default!;
    public virtual PopupMenuThemeData popupMenuTheme { get; private set; } = default!;
    public virtual ProgressIndicatorThemeData progressIndicatorTheme { get; private set; } =
        default!;
    public virtual RadioThemeData radioTheme { get; private set; } = default!;
    public virtual SearchBarThemeData searchBarTheme { get; private set; } = default!;
    public virtual SearchViewThemeData searchViewTheme { get; private set; } = default!;
    public virtual SegmentedButtonThemeData segmentedButtonTheme { get; private set; } = default!;
    public virtual SliderThemeData sliderTheme { get; private set; } = default!;
    public virtual SnackBarThemeData snackBarTheme { get; private set; } = default!;
    public virtual SwitchThemeData switchTheme { get; private set; } = default!;
    public virtual TabBarThemeData tabBarTheme { get; private set; } = default!;
    public virtual TextButtonThemeData textButtonTheme { get; private set; } = default!;
    public virtual TextSelectionThemeData textSelectionTheme { get; private set; } = default!;
    public virtual TimePickerThemeData timePickerTheme { get; private set; } = default!;
    public virtual ToggleButtonsThemeData toggleButtonsTheme { get; private set; } = default!;
    public virtual TooltipThemeData tooltipTheme { get; private set; } = default!;
    internal virtual ButtonBarThemeData? _buttonBarTheme { get; private set; }
    public virtual Color dialogBackgroundColor { get; private set; } = default!;
    public virtual Color indicatorColor { get; private set; } = default!;
    internal const long _localizedThemeDataCacheSize = 5L;
    internal static _FifoCache__theme_data<
        _IdentityThemeDataCacheKey__theme_data,
        ThemeData
    > _localizedThemeDataCache = new _FifoCache__theme_data<
        _IdentityThemeDataCacheKey__theme_data,
        ThemeData
    >(_localizedThemeDataCacheSize);

    public static ThemeData Create(
        IEnumerable<Adaptation>? adaptations = null,
        bool? applyElevationOverlayColor = null,
        NoDefaultCupertinoThemeData? cupertinoOverrideTheme = null,
        IEnumerable<ThemeExtension>? extensions = null,
        object? inputDecorationTheme = null,
        MaterialTapTargetSize? materialTapTargetSize = null,
        PageTransitionsTheme? pageTransitionsTheme = null,
        TargetPlatform? platform = null,
        ScrollbarThemeData? scrollbarTheme = null,
        InteractiveInkFeatureFactory? splashFactory = null,
        bool? useSystemColors = null,
        VisualDensity? visualDensity = null,
        ColorScheme? colorScheme = null,
        Brightness? brightness = null,
        Color? colorSchemeSeed = null,
        Color? canvasColor = null,
        Color? cardColor = null,
        Color? disabledColor = null,
        Color? dividerColor = null,
        Color? focusColor = null,
        Color? highlightColor = null,
        Color? hintColor = null,
        Color? hoverColor = null,
        Color? primaryColor = null,
        Color? primaryColorDark = null,
        Color? primaryColorLight = null,
        MaterialColor? primarySwatch = null,
        Color? scaffoldBackgroundColor = null,
        Color? secondaryHeaderColor = null,
        Color? shadowColor = null,
        Color? splashColor = null,
        Color? unselectedWidgetColor = null,
        string? fontFamily = null,
        List<string>? fontFamilyFallback = null,
        string? package = null,
        IconThemeData? iconTheme = null,
        IconThemeData? primaryIconTheme = null,
        TextTheme? primaryTextTheme = null,
        TextTheme? textTheme = null,
        Typography? typography = null,
        ActionIconThemeData? actionIconTheme = null,
        object? appBarTheme = null,
        BadgeThemeData? badgeTheme = null,
        MaterialBannerThemeData? bannerTheme = null,
        BottomAppBarThemeData? bottomAppBarTheme = null,
        BottomNavigationBarThemeData? bottomNavigationBarTheme = null,
        BottomSheetThemeData? bottomSheetTheme = null,
        ButtonThemeData? buttonTheme = null,
        CardThemeData? cardTheme = null,
        CarouselViewThemeData? carouselViewTheme = null,
        CheckboxThemeData? checkboxTheme = null,
        ChipThemeData? chipTheme = null,
        DataTableThemeData? dataTableTheme = null,
        DatePickerThemeData? datePickerTheme = null,
        DialogThemeData? dialogTheme = null,
        DividerThemeData? dividerTheme = null,
        DrawerThemeData? drawerTheme = null,
        DropdownMenuThemeData? dropdownMenuTheme = null,
        ElevatedButtonThemeData? elevatedButtonTheme = null,
        ExpansionTileThemeData? expansionTileTheme = null,
        FilledButtonThemeData? filledButtonTheme = null,
        FloatingActionButtonThemeData? floatingActionButtonTheme = null,
        IconButtonThemeData? iconButtonTheme = null,
        ListTileThemeData? listTileTheme = null,
        MenuBarThemeData? menuBarTheme = null,
        MenuButtonThemeData? menuButtonTheme = null,
        MenuThemeData? menuTheme = null,
        NavigationBarThemeData? navigationBarTheme = null,
        NavigationDrawerThemeData? navigationDrawerTheme = null,
        NavigationRailThemeData? navigationRailTheme = null,
        OutlinedButtonThemeData? outlinedButtonTheme = null,
        PopupMenuThemeData? popupMenuTheme = null,
        ProgressIndicatorThemeData? progressIndicatorTheme = null,
        RadioThemeData? radioTheme = null,
        SearchBarThemeData? searchBarTheme = null,
        SearchViewThemeData? searchViewTheme = null,
        SegmentedButtonThemeData? segmentedButtonTheme = null,
        SliderThemeData? sliderTheme = null,
        SnackBarThemeData? snackBarTheme = null,
        SwitchThemeData? switchTheme = null,
        TabBarThemeData? tabBarTheme = null,
        TextButtonThemeData? textButtonTheme = null,
        TextSelectionThemeData? textSelectionTheme = null,
        TimePickerThemeData? timePickerTheme = null,
        ToggleButtonsThemeData? toggleButtonsTheme = null,
        TooltipThemeData? tooltipTheme = null,
        ButtonBarThemeData? buttonBarTheme = null,
        Color? dialogBackgroundColor = null,
        Color? indicatorColor = null
    )
    {
        cupertinoOverrideTheme = cupertinoOverrideTheme?.noDefault();
        extensions ??= new List<ThemeExtension>();
        adaptations ??= new List<Adaptation>();
        if (inputDecorationTheme is not null)
        {
            if (inputDecorationTheme is InputDecorationTheme)
            {
                inputDecorationTheme = ((InputDecorationTheme)inputDecorationTheme).data;
            }
            else
            {
                if (inputDecorationTheme is not InputDecorationThemeData)
                {
                    throw DartRuntimePrimitives.AsException(
                        new DartArgumentError(
                            "inputDecorationTheme must be either a InputDecorationThemeData or a InputDecorationTheme"
                        )
                    );
                }
            }
        }
        inputDecorationTheme ??= new InputDecorationThemeData();
        platform ??= PlatformLibrary.defaultTargetPlatform;
        switch (
            (
                platform
                ?? throw new global::System.NullReferenceException("A required value was null.")
            )
        )
        {
            case TargetPlatform.android:
            case TargetPlatform.fuchsia:
            case TargetPlatform.iOS:
            {
                materialTapTargetSize ??= MaterialTapTargetSize.padded;
                break;
            }
            case TargetPlatform.linux:
            case TargetPlatform.macOS:
            case TargetPlatform.windows:
            {
                materialTapTargetSize ??= MaterialTapTargetSize.shrinkWrap;
                break;
            }
        }
        pageTransitionsTheme ??= new PageTransitionsTheme();
        scrollbarTheme ??= new ScrollbarThemeData();
        visualDensity ??= VisualDensity.defaultDensityForPlatform(
            (
                (
                    platform
                    ?? throw new global::System.NullReferenceException("A required value was null.")
                )
            )
        );
        useSystemColors ??= false;
        bool useInkSparkle =
            (
                platform
                ?? throw new global::System.NullReferenceException("A required value was null.")
            ) == TargetPlatform.android
            && !Foundation.ConstantsLibrary.kIsWeb;
        splashFactory ??= (useInkSparkle ? InkSparkle.splashFactory : InkRipple.splashFactory);
        DartRuntimePrimitives.Assert(
            () =>
                (colorScheme?.brightness is null)
                || (brightness is null)
                || colorScheme!.brightness
                    == (
                        brightness
                        ?? throw new global::System.NullReferenceException(
                            "A required value was null."
                        )
                    ),
            () =>
                (object?)"ThemeData.brightness does not match ColorScheme.brightness. "
                + "Either override ColorScheme.brightness or ThemeData.brightness to "
                + "match the other."
        );
        DartRuntimePrimitives.Assert(() => (colorSchemeSeed is null) || (colorScheme is null));
        DartRuntimePrimitives.Assert(() => (colorSchemeSeed is null) || (primarySwatch is null));
        DartRuntimePrimitives.Assert(() => (colorSchemeSeed is null) || (primaryColor is null));
        Brightness effectiveBrightness =
            (brightness ?? colorScheme?.brightness) ?? Brightness.light;
        var isDark = effectiveBrightness == Brightness.dark;
        {
            if (colorSchemeSeed is not null)
            {
                colorScheme = ColorScheme.CreateFromSeed(
                    seedColor: colorSchemeSeed,
                    brightness: effectiveBrightness
                );
            }
            colorScheme ??= (
                isDark
                    ? Theme_dataLibrary._colorSchemeDarkM3
                    : Theme_dataLibrary._colorSchemeLightM3
            );
            Color primarySurfaceColor = isDark ? colorScheme.surface : colorScheme.primary;
            Color onPrimarySurfaceColor = isDark ? colorScheme.onSurface : colorScheme.onPrimary;
            primaryColor ??= primarySurfaceColor;
            canvasColor ??= colorScheme.surface;
            scaffoldBackgroundColor ??= colorScheme.surface;
            cardColor ??= colorScheme.surface;
            dividerColor ??= colorScheme.outline;
            dialogBackgroundColor ??= colorScheme.surface;
            indicatorColor ??= onPrimarySurfaceColor;
            applyElevationOverlayColor ??= (brightness == Brightness.dark);
        }
        applyElevationOverlayColor ??= false;
        primarySwatch ??= Colors.blue;
        primaryColor ??= (isDark ? Colors.grey[900L]! : primarySwatch);
        Brightness estimatedPrimaryColorBrightness = estimateBrightnessForColor(primaryColor);
        primaryColorLight ??= (isDark ? Colors.grey[500L]! : primarySwatch[100L]!);
        primaryColorDark ??= (isDark ? Colors.black : primarySwatch[700L]!);
        var primaryIsDark = estimatedPrimaryColorBrightness == Brightness.dark;
        focusColor ??= (isDark ? Colors.white.withOpacity(0.12) : Colors.black.withOpacity(0.12));
        hoverColor ??= (isDark ? Colors.white.withOpacity(0.04) : Colors.black.withOpacity(0.04));
        shadowColor ??= Colors.black;
        canvasColor ??= (isDark ? Colors.grey[850L]! : Colors.grey[50L]!);
        scaffoldBackgroundColor ??= canvasColor;
        cardColor ??= (isDark ? Colors.grey[800L]! : Colors.white);
        dividerColor ??= (isDark ? new Color(536870911L) : new Color(520093696L));
        colorScheme ??= ColorScheme.CreateFromSwatch(
            primarySwatch: primarySwatch,
            accentColor: isDark ? Colors.tealAccent[200L]! : primarySwatch[500L]!,
            cardColor: cardColor,
            backgroundColor: isDark ? Colors.grey[700L]! : primarySwatch[200L]!,
            errorColor: Colors.red[700L],
            brightness: effectiveBrightness
        );
        unselectedWidgetColor ??= (isDark ? Colors.white70 : Colors.black54);
        secondaryHeaderColor ??= (isDark ? Colors.grey[700L]! : primarySwatch[50L]!);
        hintColor ??= (isDark ? Colors.white60 : Colors.black.withOpacity(0.6));
        buttonTheme ??= new ButtonThemeData(
            colorScheme: colorScheme,
            buttonColor: isDark ? primarySwatch[600L]! : Colors.grey[300L]!,
            disabledColor: disabledColor,
            focusColor: focusColor,
            hoverColor: hoverColor,
            highlightColor: highlightColor,
            splashColor: splashColor,
            materialTapTargetSize: (
                materialTapTargetSize
                ?? throw new global::System.NullReferenceException("A required value was null.")
            )
        );
        disabledColor ??= (isDark ? Colors.white38 : Colors.black38);
        highlightColor ??= (isDark ? new Color(1087163596L) : new Color(1723645116L));
        splashColor ??= (isDark ? new Color(1087163596L) : new Color(1724434632L));
        typography ??= (
            Typography.CreateMaterial2021(
                platform: (
                    platform
                    ?? throw new global::System.NullReferenceException("A required value was null.")
                ),
                colorScheme: colorScheme
            )
        );
        TextTheme defaultTextTheme = isDark ? typography.white : typography.black;
        TextTheme defaultPrimaryTextTheme = primaryIsDark ? typography.white : typography.black;
        if (fontFamily is not null)
        {
            defaultTextTheme = defaultTextTheme.apply(fontFamily: fontFamily);
            defaultPrimaryTextTheme = defaultPrimaryTextTheme.apply(fontFamily: fontFamily);
        }
        if (fontFamilyFallback is not null)
        {
            defaultTextTheme = defaultTextTheme.apply(fontFamilyFallback: fontFamilyFallback);
            defaultPrimaryTextTheme = defaultPrimaryTextTheme.apply(
                fontFamilyFallback: fontFamilyFallback
            );
        }
        if (package is not null)
        {
            defaultTextTheme = defaultTextTheme.apply(package: package);
            defaultPrimaryTextTheme = defaultPrimaryTextTheme.apply(package: package);
        }
        textTheme = defaultTextTheme.merge(textTheme);
        primaryTextTheme = defaultPrimaryTextTheme.merge(primaryTextTheme);
        iconTheme ??= (
            isDark
                ? new IconThemeData(color: ConstantsLibrary.kDefaultIconLightColor)
                : new IconThemeData(color: ConstantsLibrary.kDefaultIconDarkColor)
        );
        primaryIconTheme ??= (
            primaryIsDark
                ? new IconThemeData(color: Colors.white)
                : new IconThemeData(color: Colors.black)
        );
        if (appBarTheme is not null)
        {
            if (appBarTheme is AppBarTheme)
            {
                appBarTheme = ((AppBarTheme)appBarTheme).data;
            }
            else
            {
                if (appBarTheme is not AppBarThemeData)
                {
                    throw DartRuntimePrimitives.AsException(
                        new DartArgumentError(
                            "appBarTheme must be either a AppBarThemeData or a AppBarTheme"
                        )
                    );
                }
            }
        }
        badgeTheme ??= new BadgeThemeData();
        bannerTheme ??= new MaterialBannerThemeData();
        bottomAppBarTheme ??= new BottomAppBarThemeData();
        bottomNavigationBarTheme ??= new BottomNavigationBarThemeData();
        bottomSheetTheme ??= new BottomSheetThemeData();
        cardTheme ??= new CardThemeData();
        carouselViewTheme ??= new CarouselViewThemeData();
        checkboxTheme ??= new CheckboxThemeData();
        chipTheme ??= new ChipThemeData();
        dataTableTheme ??= new DataTableThemeData();
        datePickerTheme ??= new DatePickerThemeData();
        dialogTheme ??= new DialogThemeData();
        dividerTheme ??= new DividerThemeData();
        drawerTheme ??= new DrawerThemeData();
        dropdownMenuTheme ??= new DropdownMenuThemeData();
        elevatedButtonTheme ??= new ElevatedButtonThemeData();
        expansionTileTheme ??= new ExpansionTileThemeData();
        filledButtonTheme ??= new FilledButtonThemeData();
        floatingActionButtonTheme ??= new FloatingActionButtonThemeData();
        iconButtonTheme ??= new IconButtonThemeData();
        listTileTheme ??= new ListTileThemeData();
        menuBarTheme ??= new MenuBarThemeData();
        menuButtonTheme ??= new MenuButtonThemeData();
        menuTheme ??= new MenuThemeData();
        navigationBarTheme ??= new NavigationBarThemeData();
        navigationDrawerTheme ??= new NavigationDrawerThemeData();
        navigationRailTheme ??= new NavigationRailThemeData();
        outlinedButtonTheme ??= new OutlinedButtonThemeData();
        popupMenuTheme ??= new PopupMenuThemeData();
        progressIndicatorTheme ??= new ProgressIndicatorThemeData();
        radioTheme ??= new RadioThemeData();
        searchBarTheme ??= new SearchBarThemeData();
        searchViewTheme ??= new SearchViewThemeData();
        segmentedButtonTheme ??= new SegmentedButtonThemeData();
        sliderTheme ??= new SliderThemeData();
        snackBarTheme ??= new SnackBarThemeData();
        switchTheme ??= new SwitchThemeData();
        tabBarTheme ??= new TabBarThemeData();
        textButtonTheme ??= new TextButtonThemeData();
        textSelectionTheme ??= new TextSelectionThemeData();
        timePickerTheme ??= new TimePickerThemeData();
        toggleButtonsTheme ??= new ToggleButtonsThemeData();
        tooltipTheme ??= new TooltipThemeData();
        buttonBarTheme ??= new ButtonBarThemeData();
        dialogBackgroundColor ??= (isDark ? Colors.grey[800L]! : Colors.white);
        indicatorColor ??= (
            Equals(colorScheme.secondary, primaryColor) ? Colors.white : colorScheme.secondary
        );
        var theme = new ThemeData(
            adaptationMap: _createAdaptationMap(adaptations),
            applyElevationOverlayColor: (
                (
                    applyElevationOverlayColor
                    ?? throw new global::System.NullReferenceException("A required value was null.")
                )
            ),
            cupertinoOverrideTheme: cupertinoOverrideTheme,
            extensions: _themeExtensionIterableToMap(extensions),
            inputDecorationTheme: ((InputDecorationThemeData?)inputDecorationTheme)!,
            materialTapTargetSize: (
                (
                    materialTapTargetSize
                    ?? throw new global::System.NullReferenceException("A required value was null.")
                )
            ),
            pageTransitionsTheme: pageTransitionsTheme,
            platform: (
                (
                    platform
                    ?? throw new global::System.NullReferenceException("A required value was null.")
                )
            ),
            scrollbarTheme: scrollbarTheme,
            splashFactory: splashFactory,
            visualDensity: visualDensity,
            canvasColor: canvasColor,
            cardColor: cardColor,
            colorScheme: colorScheme,
            disabledColor: disabledColor,
            dividerColor: dividerColor,
            focusColor: focusColor,
            highlightColor: highlightColor,
            hintColor: hintColor,
            hoverColor: hoverColor,
            primaryColor: primaryColor,
            primaryColorDark: primaryColorDark,
            primaryColorLight: primaryColorLight,
            scaffoldBackgroundColor: scaffoldBackgroundColor,
            secondaryHeaderColor: secondaryHeaderColor,
            shadowColor: shadowColor,
            splashColor: splashColor,
            unselectedWidgetColor: unselectedWidgetColor,
            iconTheme: iconTheme,
            primaryTextTheme: primaryTextTheme,
            textTheme: textTheme,
            typography: typography,
            primaryIconTheme: primaryIconTheme,
            actionIconTheme: actionIconTheme,
            appBarTheme: ((AppBarThemeData?)appBarTheme)! ?? new AppBarThemeData(),
            badgeTheme: badgeTheme,
            bannerTheme: bannerTheme,
            bottomAppBarTheme: bottomAppBarTheme,
            bottomNavigationBarTheme: bottomNavigationBarTheme,
            bottomSheetTheme: bottomSheetTheme,
            buttonTheme: buttonTheme,
            cardTheme: cardTheme,
            carouselViewTheme: carouselViewTheme,
            checkboxTheme: checkboxTheme,
            chipTheme: chipTheme,
            dataTableTheme: dataTableTheme,
            datePickerTheme: datePickerTheme,
            dialogTheme: dialogTheme,
            dividerTheme: dividerTheme,
            drawerTheme: drawerTheme,
            dropdownMenuTheme: dropdownMenuTheme,
            elevatedButtonTheme: elevatedButtonTheme,
            expansionTileTheme: expansionTileTheme,
            filledButtonTheme: filledButtonTheme,
            floatingActionButtonTheme: floatingActionButtonTheme,
            iconButtonTheme: iconButtonTheme,
            listTileTheme: listTileTheme,
            menuBarTheme: menuBarTheme,
            menuButtonTheme: menuButtonTheme,
            menuTheme: menuTheme,
            navigationBarTheme: navigationBarTheme,
            navigationDrawerTheme: navigationDrawerTheme,
            navigationRailTheme: navigationRailTheme,
            outlinedButtonTheme: outlinedButtonTheme,
            popupMenuTheme: popupMenuTheme,
            progressIndicatorTheme: progressIndicatorTheme,
            radioTheme: radioTheme,
            searchBarTheme: searchBarTheme,
            searchViewTheme: searchViewTheme,
            segmentedButtonTheme: segmentedButtonTheme,
            sliderTheme: sliderTheme,
            snackBarTheme: snackBarTheme,
            switchTheme: switchTheme,
            tabBarTheme: tabBarTheme,
            textButtonTheme: textButtonTheme,
            textSelectionTheme: textSelectionTheme,
            timePickerTheme: timePickerTheme,
            toggleButtonsTheme: toggleButtonsTheme,
            tooltipTheme: tooltipTheme,
            buttonBarTheme: buttonBarTheme,
            dialogBackgroundColor: dialogBackgroundColor,
            indicatorColor: indicatorColor
        );
        if (
            (
                useSystemColors
                ?? throw new global::System.NullReferenceException("A required value was null.")
            )
        )
        {
            theme = theme._overrideWithSystemColors();
        }
        return theme;
    }

    public ThemeData(
        DartMap<Type, Adaptation> adaptationMap,
        bool applyElevationOverlayColor,
        NoDefaultCupertinoThemeData? cupertinoOverrideTheme,
        DartMap<object, ThemeExtension> extensions,
        InputDecorationThemeData inputDecorationTheme,
        MaterialTapTargetSize materialTapTargetSize,
        PageTransitionsTheme pageTransitionsTheme,
        TargetPlatform platform,
        ScrollbarThemeData scrollbarTheme,
        InteractiveInkFeatureFactory splashFactory,
        VisualDensity visualDensity,
        ColorScheme colorScheme,
        Color canvasColor,
        Color cardColor,
        Color disabledColor,
        Color dividerColor,
        Color focusColor,
        Color highlightColor,
        Color hintColor,
        Color hoverColor,
        Color primaryColor,
        Color primaryColorDark,
        Color primaryColorLight,
        Color scaffoldBackgroundColor,
        Color secondaryHeaderColor,
        Color shadowColor,
        Color splashColor,
        Color unselectedWidgetColor,
        IconThemeData iconTheme,
        IconThemeData primaryIconTheme,
        TextTheme primaryTextTheme,
        TextTheme textTheme,
        Typography typography,
        ActionIconThemeData? actionIconTheme,
        AppBarThemeData appBarTheme,
        BadgeThemeData badgeTheme,
        MaterialBannerThemeData bannerTheme,
        BottomAppBarThemeData bottomAppBarTheme,
        BottomNavigationBarThemeData bottomNavigationBarTheme,
        BottomSheetThemeData bottomSheetTheme,
        ButtonThemeData buttonTheme,
        CardThemeData cardTheme,
        CarouselViewThemeData carouselViewTheme,
        CheckboxThemeData checkboxTheme,
        ChipThemeData chipTheme,
        DataTableThemeData dataTableTheme,
        DatePickerThemeData datePickerTheme,
        DialogThemeData dialogTheme,
        DividerThemeData dividerTheme,
        DrawerThemeData drawerTheme,
        DropdownMenuThemeData dropdownMenuTheme,
        ElevatedButtonThemeData elevatedButtonTheme,
        ExpansionTileThemeData expansionTileTheme,
        FilledButtonThemeData filledButtonTheme,
        FloatingActionButtonThemeData floatingActionButtonTheme,
        IconButtonThemeData iconButtonTheme,
        ListTileThemeData listTileTheme,
        MenuBarThemeData menuBarTheme,
        MenuButtonThemeData menuButtonTheme,
        MenuThemeData menuTheme,
        NavigationBarThemeData navigationBarTheme,
        NavigationDrawerThemeData navigationDrawerTheme,
        NavigationRailThemeData navigationRailTheme,
        OutlinedButtonThemeData outlinedButtonTheme,
        PopupMenuThemeData popupMenuTheme,
        ProgressIndicatorThemeData progressIndicatorTheme,
        RadioThemeData radioTheme,
        SearchBarThemeData searchBarTheme,
        SearchViewThemeData searchViewTheme,
        SegmentedButtonThemeData segmentedButtonTheme,
        SliderThemeData sliderTheme,
        SnackBarThemeData snackBarTheme,
        SwitchThemeData switchTheme,
        TabBarThemeData tabBarTheme,
        TextButtonThemeData textButtonTheme,
        TextSelectionThemeData textSelectionTheme,
        TimePickerThemeData timePickerTheme,
        ToggleButtonsThemeData toggleButtonsTheme,
        TooltipThemeData tooltipTheme,
        ButtonBarThemeData? buttonBarTheme = null,
        Color dialogBackgroundColor = default!,
        Color indicatorColor = default!
    )
    {
        this.adaptationMap = adaptationMap;
        this.applyElevationOverlayColor = applyElevationOverlayColor;
        this.cupertinoOverrideTheme = cupertinoOverrideTheme;
        this.extensions = extensions;
        this.inputDecorationTheme = inputDecorationTheme;
        this.materialTapTargetSize = materialTapTargetSize;
        this.pageTransitionsTheme = pageTransitionsTheme;
        this.platform = platform;
        this.scrollbarTheme = scrollbarTheme;
        this.splashFactory = splashFactory;
        this.visualDensity = visualDensity;
        this.colorScheme = colorScheme;
        this.canvasColor = canvasColor;
        this.cardColor = cardColor;
        this.disabledColor = disabledColor;
        this.dividerColor = dividerColor;
        this.focusColor = focusColor;
        this.highlightColor = highlightColor;
        this.hintColor = hintColor;
        this.hoverColor = hoverColor;
        this.primaryColor = primaryColor;
        this.primaryColorDark = primaryColorDark;
        this.primaryColorLight = primaryColorLight;
        this.scaffoldBackgroundColor = scaffoldBackgroundColor;
        this.secondaryHeaderColor = secondaryHeaderColor;
        this.shadowColor = shadowColor;
        this.splashColor = splashColor;
        this.unselectedWidgetColor = unselectedWidgetColor;
        this.iconTheme = iconTheme;
        this.primaryIconTheme = primaryIconTheme;
        this.primaryTextTheme = primaryTextTheme;
        this.textTheme = textTheme;
        this.typography = typography;
        this.actionIconTheme = actionIconTheme;
        this.appBarTheme = appBarTheme;
        this.badgeTheme = badgeTheme;
        this.bannerTheme = bannerTheme;
        this.bottomAppBarTheme = bottomAppBarTheme;
        this.bottomNavigationBarTheme = bottomNavigationBarTheme;
        this.bottomSheetTheme = bottomSheetTheme;
        this.buttonTheme = buttonTheme;
        this.cardTheme = cardTheme;
        this.carouselViewTheme = carouselViewTheme;
        this.checkboxTheme = checkboxTheme;
        this.chipTheme = chipTheme;
        this.dataTableTheme = dataTableTheme;
        this.datePickerTheme = datePickerTheme;
        this.dialogTheme = dialogTheme;
        this.dividerTheme = dividerTheme;
        this.drawerTheme = drawerTheme;
        this.dropdownMenuTheme = dropdownMenuTheme;
        this.elevatedButtonTheme = elevatedButtonTheme;
        this.expansionTileTheme = expansionTileTheme;
        this.filledButtonTheme = filledButtonTheme;
        this.floatingActionButtonTheme = floatingActionButtonTheme;
        this.iconButtonTheme = iconButtonTheme;
        this.listTileTheme = listTileTheme;
        this.menuBarTheme = menuBarTheme;
        this.menuButtonTheme = menuButtonTheme;
        this.menuTheme = menuTheme;
        this.navigationBarTheme = navigationBarTheme;
        this.navigationDrawerTheme = navigationDrawerTheme;
        this.navigationRailTheme = navigationRailTheme;
        this.outlinedButtonTheme = outlinedButtonTheme;
        this.popupMenuTheme = popupMenuTheme;
        this.progressIndicatorTheme = progressIndicatorTheme;
        this.radioTheme = radioTheme;
        this.searchBarTheme = searchBarTheme;
        this.searchViewTheme = searchViewTheme;
        this.segmentedButtonTheme = segmentedButtonTheme;
        this.sliderTheme = sliderTheme;
        this.snackBarTheme = snackBarTheme;
        this.switchTheme = switchTheme;
        this.tabBarTheme = tabBarTheme;
        this.textButtonTheme = textButtonTheme;
        this.textSelectionTheme = textSelectionTheme;
        this.timePickerTheme = timePickerTheme;
        this.toggleButtonsTheme = toggleButtonsTheme;
        this.tooltipTheme = tooltipTheme;
        this.dialogBackgroundColor = dialogBackgroundColor;
        this.indicatorColor = indicatorColor;
        _buttonBarTheme = buttonBarTheme;
        System.Diagnostics.Debug.Assert(buttonBarTheme is not null);
    }

    public static ThemeData CreateFrom(ColorScheme colorScheme, TextTheme? textTheme = null)
    {
        var isDark = colorScheme.brightness == Brightness.dark;
        Color primarySurfaceColor = isDark ? colorScheme.surface : colorScheme.primary;
        Color onPrimarySurfaceColor = isDark ? colorScheme.onSurface : colorScheme.onPrimary;
        return Create(
            colorScheme: colorScheme,
            brightness: colorScheme.brightness,
            primaryColor: primarySurfaceColor,
            canvasColor: colorScheme.surface,
            scaffoldBackgroundColor: colorScheme.surface,
            cardColor: colorScheme.surface,
            dividerColor: colorScheme.onSurface.withOpacity(0.12),
            dialogBackgroundColor: colorScheme.surface,
            indicatorColor: onPrimarySurfaceColor,
            textTheme: textTheme,
            applyElevationOverlayColor: isDark
        );
    }

    public static ThemeData CreateLight() => Create(brightness: Brightness.light);

    public static ThemeData CreateDark() => Create(brightness: Brightness.dark);

    public static ThemeData CreateFallback() => CreateLight();

    public virtual Adaptation<T>? getAdaptation<T>() =>
        ((Adaptation<T>?)(object?)adaptationMap.GetValueOrDefault(typeof(T)))!;

    internal static DartMap<Type, Adaptation> _createAdaptationMap(
        IEnumerable<Adaptation> adaptations
    )
    {
        var adaptationMap = new DartMap<Type, Adaptation>();
        foreach (Adaptation adaptation in adaptations)
        {
            adaptationMap[adaptation.type] = adaptation;
        }
        return adaptationMap;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual Brightness brightness =>
        DartRuntimePrimitives.ConvertValue<Brightness>(colorScheme.brightness);

    public virtual T? extension<T>() => ((T?)(object?)extensions.GetValueOrDefault(typeof(T)))!;

    public virtual ButtonBarThemeData buttonBarTheme =>
        DartRuntimePrimitives.ConvertValue<ButtonBarThemeData>(_buttonBarTheme!);

    public virtual ThemeData copyWith(
        IEnumerable<Adaptation>? adaptations = null,
        bool? applyElevationOverlayColor = null,
        NoDefaultCupertinoThemeData? cupertinoOverrideTheme = null,
        IEnumerable<ThemeExtension>? extensions = null,
        object? inputDecorationTheme = null,
        MaterialTapTargetSize? materialTapTargetSize = null,
        PageTransitionsTheme? pageTransitionsTheme = null,
        TargetPlatform? platform = null,
        ScrollbarThemeData? scrollbarTheme = null,
        InteractiveInkFeatureFactory? splashFactory = null,
        VisualDensity? visualDensity = null,
        ColorScheme? colorScheme = null,
        Brightness? brightness = null,
        Color? canvasColor = null,
        Color? cardColor = null,
        Color? disabledColor = null,
        Color? dividerColor = null,
        Color? focusColor = null,
        Color? highlightColor = null,
        Color? hintColor = null,
        Color? hoverColor = null,
        Color? primaryColor = null,
        Color? primaryColorDark = null,
        Color? primaryColorLight = null,
        Color? scaffoldBackgroundColor = null,
        Color? secondaryHeaderColor = null,
        Color? shadowColor = null,
        Color? splashColor = null,
        Color? unselectedWidgetColor = null,
        IconThemeData? iconTheme = null,
        IconThemeData? primaryIconTheme = null,
        TextTheme? primaryTextTheme = null,
        TextTheme? textTheme = null,
        Typography? typography = null,
        ActionIconThemeData? actionIconTheme = null,
        object? appBarTheme = null,
        BadgeThemeData? badgeTheme = null,
        MaterialBannerThemeData? bannerTheme = null,
        BottomAppBarThemeData? bottomAppBarTheme = null,
        BottomNavigationBarThemeData? bottomNavigationBarTheme = null,
        BottomSheetThemeData? bottomSheetTheme = null,
        ButtonThemeData? buttonTheme = null,
        CardThemeData? cardTheme = null,
        CarouselViewThemeData? carouselViewTheme = null,
        CheckboxThemeData? checkboxTheme = null,
        ChipThemeData? chipTheme = null,
        DataTableThemeData? dataTableTheme = null,
        DatePickerThemeData? datePickerTheme = null,
        DialogThemeData? dialogTheme = null,
        DividerThemeData? dividerTheme = null,
        DrawerThemeData? drawerTheme = null,
        DropdownMenuThemeData? dropdownMenuTheme = null,
        ElevatedButtonThemeData? elevatedButtonTheme = null,
        ExpansionTileThemeData? expansionTileTheme = null,
        FilledButtonThemeData? filledButtonTheme = null,
        FloatingActionButtonThemeData? floatingActionButtonTheme = null,
        IconButtonThemeData? iconButtonTheme = null,
        ListTileThemeData? listTileTheme = null,
        MenuBarThemeData? menuBarTheme = null,
        MenuButtonThemeData? menuButtonTheme = null,
        MenuThemeData? menuTheme = null,
        NavigationBarThemeData? navigationBarTheme = null,
        NavigationDrawerThemeData? navigationDrawerTheme = null,
        NavigationRailThemeData? navigationRailTheme = null,
        OutlinedButtonThemeData? outlinedButtonTheme = null,
        PopupMenuThemeData? popupMenuTheme = null,
        ProgressIndicatorThemeData? progressIndicatorTheme = null,
        RadioThemeData? radioTheme = null,
        SearchBarThemeData? searchBarTheme = null,
        SearchViewThemeData? searchViewTheme = null,
        SegmentedButtonThemeData? segmentedButtonTheme = null,
        SliderThemeData? sliderTheme = null,
        SnackBarThemeData? snackBarTheme = null,
        SwitchThemeData? switchTheme = null,
        TabBarThemeData? tabBarTheme = null,
        TextButtonThemeData? textButtonTheme = null,
        TextSelectionThemeData? textSelectionTheme = null,
        TimePickerThemeData? timePickerTheme = null,
        ToggleButtonsThemeData? toggleButtonsTheme = null,
        TooltipThemeData? tooltipTheme = null,
        ButtonBarThemeData? buttonBarTheme = null,
        Color? dialogBackgroundColor = null,
        Color? indicatorColor = null
    )
    {
        cupertinoOverrideTheme = cupertinoOverrideTheme?.noDefault();
        if (inputDecorationTheme is not null)
        {
            if (inputDecorationTheme is InputDecorationTheme)
            {
                inputDecorationTheme = ((InputDecorationTheme)inputDecorationTheme).data;
            }
            else
            {
                if (inputDecorationTheme is not InputDecorationThemeData)
                {
                    throw DartRuntimePrimitives.AsException(
                        new DartArgumentError(
                            "inputDecorationTheme must be either a InputDecorationThemeData or a InputDecorationTheme"
                        )
                    );
                }
            }
        }
        return new ThemeData(
            adaptationMap: (adaptations is not null)
                ? _createAdaptationMap(adaptations)
                : adaptationMap,
            applyElevationOverlayColor: applyElevationOverlayColor
                ?? this.applyElevationOverlayColor,
            cupertinoOverrideTheme: cupertinoOverrideTheme ?? this.cupertinoOverrideTheme,
            extensions: (extensions is not null)
                ? _themeExtensionIterableToMap(extensions)
                : this.extensions,
            inputDecorationTheme: ((InputDecorationThemeData?)inputDecorationTheme)!
                ?? this.inputDecorationTheme,
            materialTapTargetSize: materialTapTargetSize ?? this.materialTapTargetSize,
            pageTransitionsTheme: pageTransitionsTheme ?? this.pageTransitionsTheme,
            platform: platform ?? this.platform,
            scrollbarTheme: scrollbarTheme ?? this.scrollbarTheme,
            splashFactory: splashFactory ?? this.splashFactory,
            visualDensity: visualDensity ?? this.visualDensity,
            canvasColor: canvasColor ?? this.canvasColor,
            cardColor: cardColor ?? this.cardColor,
            colorScheme: (colorScheme ?? this.colorScheme).copyWith(brightness: brightness),
            disabledColor: disabledColor ?? this.disabledColor,
            dividerColor: dividerColor ?? this.dividerColor,
            focusColor: focusColor ?? this.focusColor,
            highlightColor: highlightColor ?? this.highlightColor,
            hintColor: hintColor ?? this.hintColor,
            hoverColor: hoverColor ?? this.hoverColor,
            primaryColor: primaryColor ?? this.primaryColor,
            primaryColorDark: primaryColorDark ?? this.primaryColorDark,
            primaryColorLight: primaryColorLight ?? this.primaryColorLight,
            scaffoldBackgroundColor: scaffoldBackgroundColor ?? this.scaffoldBackgroundColor,
            secondaryHeaderColor: secondaryHeaderColor ?? this.secondaryHeaderColor,
            shadowColor: shadowColor ?? this.shadowColor,
            splashColor: splashColor ?? this.splashColor,
            unselectedWidgetColor: unselectedWidgetColor ?? this.unselectedWidgetColor,
            iconTheme: iconTheme ?? this.iconTheme,
            primaryIconTheme: primaryIconTheme ?? this.primaryIconTheme,
            primaryTextTheme: primaryTextTheme ?? this.primaryTextTheme,
            textTheme: textTheme ?? this.textTheme,
            typography: typography ?? this.typography,
            actionIconTheme: actionIconTheme ?? this.actionIconTheme,
            appBarTheme: (
                (Func<AppBarThemeData>)(
                    () =>
                    {
                        if (appBarTheme is not null)
                        {
                            if (appBarTheme is AppBarTheme)
                            {
                                AppBarTheme appBarTheme__as70567 = (AppBarTheme)appBarTheme;
                                return appBarTheme__as70567.data;
                            }
                            else
                            {
                                if (appBarTheme is not AppBarThemeData)
                                {
                                    throw DartRuntimePrimitives.AsException(
                                        new DartArgumentError(
                                            "appBarTheme must be either a AppBarThemeData or a AppBarTheme"
                                        )
                                    );
                                }
                            }
                        }
                        return ((AppBarThemeData?)appBarTheme)! ?? this.appBarTheme;
                        throw new InvalidOperationException(
                            "Callback completed without returning a value."
                        );
                    }
                )
            )(),
            badgeTheme: badgeTheme ?? this.badgeTheme,
            bannerTheme: bannerTheme ?? this.bannerTheme,
            bottomAppBarTheme: bottomAppBarTheme ?? this.bottomAppBarTheme,
            bottomNavigationBarTheme: bottomNavigationBarTheme ?? this.bottomNavigationBarTheme,
            bottomSheetTheme: bottomSheetTheme ?? this.bottomSheetTheme,
            buttonTheme: buttonTheme ?? this.buttonTheme,
            cardTheme: cardTheme ?? this.cardTheme,
            carouselViewTheme: carouselViewTheme ?? this.carouselViewTheme,
            checkboxTheme: checkboxTheme ?? this.checkboxTheme,
            chipTheme: chipTheme ?? this.chipTheme,
            dataTableTheme: dataTableTheme ?? this.dataTableTheme,
            datePickerTheme: datePickerTheme ?? this.datePickerTheme,
            dialogTheme: dialogTheme ?? this.dialogTheme,
            dividerTheme: dividerTheme ?? this.dividerTheme,
            drawerTheme: drawerTheme ?? this.drawerTheme,
            dropdownMenuTheme: dropdownMenuTheme ?? this.dropdownMenuTheme,
            elevatedButtonTheme: elevatedButtonTheme ?? this.elevatedButtonTheme,
            expansionTileTheme: expansionTileTheme ?? this.expansionTileTheme,
            filledButtonTheme: filledButtonTheme ?? this.filledButtonTheme,
            floatingActionButtonTheme: floatingActionButtonTheme ?? this.floatingActionButtonTheme,
            iconButtonTheme: iconButtonTheme ?? this.iconButtonTheme,
            listTileTheme: listTileTheme ?? this.listTileTheme,
            menuBarTheme: menuBarTheme ?? this.menuBarTheme,
            menuButtonTheme: menuButtonTheme ?? this.menuButtonTheme,
            menuTheme: menuTheme ?? this.menuTheme,
            navigationBarTheme: navigationBarTheme ?? this.navigationBarTheme,
            navigationDrawerTheme: navigationDrawerTheme ?? this.navigationDrawerTheme,
            navigationRailTheme: navigationRailTheme ?? this.navigationRailTheme,
            outlinedButtonTheme: outlinedButtonTheme ?? this.outlinedButtonTheme,
            popupMenuTheme: popupMenuTheme ?? this.popupMenuTheme,
            progressIndicatorTheme: progressIndicatorTheme ?? this.progressIndicatorTheme,
            radioTheme: radioTheme ?? this.radioTheme,
            searchBarTheme: searchBarTheme ?? this.searchBarTheme,
            searchViewTheme: searchViewTheme ?? this.searchViewTheme,
            segmentedButtonTheme: segmentedButtonTheme ?? this.segmentedButtonTheme,
            sliderTheme: sliderTheme ?? this.sliderTheme,
            snackBarTheme: snackBarTheme ?? this.snackBarTheme,
            switchTheme: switchTheme ?? this.switchTheme,
            tabBarTheme: tabBarTheme ?? this.tabBarTheme,
            textButtonTheme: textButtonTheme ?? this.textButtonTheme,
            textSelectionTheme: textSelectionTheme ?? this.textSelectionTheme,
            timePickerTheme: timePickerTheme ?? this.timePickerTheme,
            toggleButtonsTheme: toggleButtonsTheme ?? this.toggleButtonsTheme,
            tooltipTheme: tooltipTheme ?? this.tooltipTheme,
            buttonBarTheme: buttonBarTheme ?? _buttonBarTheme,
            dialogBackgroundColor: dialogBackgroundColor ?? this.dialogBackgroundColor,
            indicatorColor: indicatorColor ?? this.indicatorColor
        );
    }

    public static ThemeData localize(ThemeData baseTheme, TextTheme localTextGeometry)
    {
        return _localizedThemeDataCache.putIfAbsent(
            new _IdentityThemeDataCacheKey__theme_data(baseTheme, localTextGeometry),
            () =>
            {
                return baseTheme.copyWith(
                    primaryTextTheme: localTextGeometry.merge(baseTheme.primaryTextTheme),
                    textTheme: localTextGeometry.merge(baseTheme.textTheme)
                );
                throw new InvalidOperationException(
                    "Callback completed without returning a value."
                );
            }
        );
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public static Brightness estimateBrightnessForColor(Color color)
    {
        double relativeLuminance = color.computeLuminance();
        var kThreshold = 0.15;
        if (((relativeLuminance + 0.05) * (relativeLuminance + 0.05)) > kThreshold)
        {
            return Brightness.light;
        }
        return Brightness.dark;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    internal static DartMap<object, ThemeExtension> _lerpThemeExtensions(
        ThemeData a,
        ThemeData b,
        double t
    )
    {
        DartMap<object, ThemeExtension> newExtensions = a.extensions.map(
            (id, extensionA) =>
            {
                ThemeExtension? extensionB = b.extensions.GetValueOrDefault(id);
                return new MapEntry<object, ThemeExtension>(
                    id,
                    extensionA._lerp(extensionB, t)
                );
                throw new InvalidOperationException(
                    "Callback completed without returning a value."
                );
            }
        );
        newExtensions.addEntries(
            b.extensions.entries.where((entry) => !a.extensions.ContainsKey(entry.key))
                .Cast<MapEntry<object, ThemeExtension>>()
        );
        return newExtensions;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    internal static DartMap<object, ThemeExtension> _themeExtensionIterableToMap(
        IEnumerable<ThemeExtension> extensionsIterable
    )
    {
        var extensions = new DartMap<object, ThemeExtension>();
        foreach (ThemeExtension extension in extensionsIterable)
        {
            extensions[extension.type] = extension;
        }
        return extensions;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    internal virtual ThemeData _overrideWithSystemColors()
    {
        if (!SystemColor.platformProvidesSystemColors)
        {
            return this;
        }
        SystemColorPalette systemColors =
            brightness == Brightness.dark ? SystemColor.dark : SystemColor.light;
        var theme = this;
        theme = theme.copyWith(
            colorScheme: colorScheme.copyWith(
                secondary: systemColors.accentColor.value,
                onSecondary: systemColors.accentColorText.value,
                surface: systemColors.canvas.value,
                onSurface: systemColors.canvasText.value
            ),
            textTheme: textTheme.apply(
                displayColor: systemColors.canvasText.value,
                bodyColor: systemColors.canvasText.value
            )
        );
        bool overrideButtons =
            (systemColors.buttonFace.value is not null)
            || (systemColors.buttonBorder.value is not null)
            || (systemColors.buttonText.value is not null);
        if (overrideButtons)
        {
            theme = theme.copyWith(
                elevatedButtonTheme: new ElevatedButtonThemeData(
                    style: ElevatedButton.styleFrom(
                        foregroundColor: systemColors.buttonText.value,
                        backgroundColor: systemColors.buttonFace.value,
                        side: (systemColors.buttonBorder.value is null)
                            ? null
                            : new BorderSide(color: systemColors.buttonBorder.value!)
                    )
                ),
                textButtonTheme: new TextButtonThemeData(
                    style: TextButton.styleFrom(
                        foregroundColor: systemColors.buttonText.value,
                        backgroundColor: systemColors.buttonFace.value,
                        side: (systemColors.buttonBorder.value is null)
                            ? null
                            : new BorderSide(color: systemColors.buttonBorder.value!)
                    )
                ),
                outlinedButtonTheme: new OutlinedButtonThemeData(
                    style: OutlinedButton.styleFrom(
                        foregroundColor: systemColors.buttonText.value,
                        backgroundColor: systemColors.buttonFace.value,
                        side: (systemColors.buttonBorder.value is null)
                            ? null
                            : new BorderSide(color: systemColors.buttonBorder.value!)
                    )
                ),
                filledButtonTheme: new FilledButtonThemeData(
                    style: FilledButton.styleFrom(
                        foregroundColor: systemColors.buttonText.value,
                        backgroundColor: systemColors.buttonFace.value,
                        side: (systemColors.buttonBorder.value is null)
                            ? null
                            : new BorderSide(color: systemColors.buttonBorder.value!)
                    )
                ),
                floatingActionButtonTheme: new FloatingActionButtonThemeData(
                    backgroundColor: systemColors.buttonFace.value,
                    foregroundColor: systemColors.buttonText.value
                )
            );
        }
        bool overrideInputDecoration =
            (systemColors.field.value is not null) || (systemColors.fieldText.value is not null);
        if (overrideInputDecoration)
        {
            theme = theme.copyWith(
                inputDecorationTheme: inputDecorationTheme.copyWith(
                    fillColor: systemColors.field.value,
                    labelStyle: inputDecorationTheme.labelStyle?.copyWith(
                        color: systemColors.fieldText.value
                    ) ?? new TextStyle(color: systemColors.fieldText.value),
                    hintStyle: inputDecorationTheme.hintStyle?.copyWith(
                        color: systemColors.fieldText.value
                    ) ?? new TextStyle(color: systemColors.fieldText.value),
                    helperStyle: inputDecorationTheme.helperStyle?.copyWith(
                        color: systemColors.fieldText.value
                    ) ?? new TextStyle(color: systemColors.fieldText.value),
                    prefixStyle: inputDecorationTheme.prefixStyle?.copyWith(
                        color: systemColors.fieldText.value
                    ) ?? new TextStyle(color: systemColors.fieldText.value),
                    suffixStyle: inputDecorationTheme.suffixStyle?.copyWith(
                        color: systemColors.fieldText.value
                    ) ?? new TextStyle(color: systemColors.fieldText.value),
                    counterStyle: inputDecorationTheme.counterStyle?.copyWith(
                        color: systemColors.fieldText.value
                    ) ?? new TextStyle(color: systemColors.fieldText.value)
                )
            );
        }
        return theme;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public static ThemeData lerp(ThemeData a, ThemeData b, double t)
    {
        if (DartRuntimePrimitives.Identical(a, b))
        {
            return a;
        }
        return new ThemeData(
            adaptationMap: (t < 0.5) ? a.adaptationMap : b.adaptationMap,
            applyElevationOverlayColor: (t < 0.5)
                ? a.applyElevationOverlayColor
                : b.applyElevationOverlayColor,
            cupertinoOverrideTheme: (t < 0.5) ? a.cupertinoOverrideTheme : b.cupertinoOverrideTheme,
            extensions: _lerpThemeExtensions(a, b, t),
            inputDecorationTheme: (t < 0.5) ? a.inputDecorationTheme : b.inputDecorationTheme,
            materialTapTargetSize: (t < 0.5) ? a.materialTapTargetSize : b.materialTapTargetSize,
            pageTransitionsTheme: (t < 0.5) ? a.pageTransitionsTheme : b.pageTransitionsTheme,
            platform: (t < 0.5) ? a.platform : b.platform,
            scrollbarTheme: ScrollbarThemeData.lerp(a.scrollbarTheme, b.scrollbarTheme, t),
            splashFactory: (t < 0.5) ? a.splashFactory : b.splashFactory,
            visualDensity: VisualDensity.lerp(a.visualDensity, b.visualDensity, t),
            canvasColor: DorotiUiLibrary.Color.lerp(a.canvasColor, b.canvasColor, t)!,
            cardColor: DorotiUiLibrary.Color.lerp(a.cardColor, b.cardColor, t)!,
            colorScheme: ColorScheme.lerp(a.colorScheme, b.colorScheme, t),
            disabledColor: DorotiUiLibrary.Color.lerp(a.disabledColor, b.disabledColor, t)!,
            dividerColor: DorotiUiLibrary.Color.lerp(a.dividerColor, b.dividerColor, t)!,
            focusColor: DorotiUiLibrary.Color.lerp(a.focusColor, b.focusColor, t)!,
            highlightColor: DorotiUiLibrary.Color.lerp(a.highlightColor, b.highlightColor, t)!,
            hintColor: DorotiUiLibrary.Color.lerp(a.hintColor, b.hintColor, t)!,
            hoverColor: DorotiUiLibrary.Color.lerp(a.hoverColor, b.hoverColor, t)!,
            primaryColor: DorotiUiLibrary.Color.lerp(a.primaryColor, b.primaryColor, t)!,
            primaryColorDark: DorotiUiLibrary.Color.lerp(a.primaryColorDark, b.primaryColorDark, t)!,
            primaryColorLight: DorotiUiLibrary.Color.lerp(
                a.primaryColorLight,
                b.primaryColorLight,
                t
            )!,
            scaffoldBackgroundColor: DorotiUiLibrary.Color.lerp(
                a.scaffoldBackgroundColor,
                b.scaffoldBackgroundColor,
                t
            )!,
            secondaryHeaderColor: DorotiUiLibrary.Color.lerp(
                a.secondaryHeaderColor,
                b.secondaryHeaderColor,
                t
            )!,
            shadowColor: DorotiUiLibrary.Color.lerp(a.shadowColor, b.shadowColor, t)!,
            splashColor: DorotiUiLibrary.Color.lerp(a.splashColor, b.splashColor, t)!,
            unselectedWidgetColor: DorotiUiLibrary.Color.lerp(
                a.unselectedWidgetColor,
                b.unselectedWidgetColor,
                t
            )!,
            iconTheme: IconThemeData.lerp(a.iconTheme, b.iconTheme, t),
            primaryIconTheme: IconThemeData.lerp(a.primaryIconTheme, b.primaryIconTheme, t),
            primaryTextTheme: TextTheme.lerp(a.primaryTextTheme, b.primaryTextTheme, t),
            textTheme: TextTheme.lerp(a.textTheme, b.textTheme, t),
            typography: Typography.lerp(a.typography, b.typography, t),
            actionIconTheme: ActionIconThemeData.lerp(a.actionIconTheme, b.actionIconTheme, t),
            appBarTheme: AppBarThemeData.lerp(a.appBarTheme, b.appBarTheme, t),
            badgeTheme: BadgeThemeData.lerp(a.badgeTheme, b.badgeTheme, t),
            bannerTheme: MaterialBannerThemeData.lerp(a.bannerTheme, b.bannerTheme, t),
            bottomAppBarTheme: BottomAppBarThemeData.lerp(
                a.bottomAppBarTheme,
                b.bottomAppBarTheme,
                t
            ),
            bottomNavigationBarTheme: BottomNavigationBarThemeData.lerp(
                a.bottomNavigationBarTheme,
                b.bottomNavigationBarTheme,
                t
            ),
            bottomSheetTheme: BottomSheetThemeData.lerp(a.bottomSheetTheme, b.bottomSheetTheme, t)!,
            buttonTheme: (t < 0.5) ? a.buttonTheme : b.buttonTheme,
            cardTheme: CardThemeData.lerp(a.cardTheme, b.cardTheme, t),
            carouselViewTheme: CarouselViewThemeData.lerp(
                a.carouselViewTheme,
                b.carouselViewTheme,
                t
            ),
            checkboxTheme: CheckboxThemeData.lerp(a.checkboxTheme, b.checkboxTheme, t),
            chipTheme: ChipThemeData.lerp(a.chipTheme, b.chipTheme, t)!,
            dataTableTheme: DataTableThemeData.lerp(a.dataTableTheme, b.dataTableTheme, t),
            datePickerTheme: DatePickerThemeData.lerp(a.datePickerTheme, b.datePickerTheme, t),
            dialogTheme: DialogThemeData.lerp(a.dialogTheme, b.dialogTheme, t),
            dividerTheme: DividerThemeData.lerp(a.dividerTheme, b.dividerTheme, t),
            drawerTheme: DrawerThemeData.lerp(a.drawerTheme, b.drawerTheme, t)!,
            dropdownMenuTheme: DropdownMenuThemeData.lerp(
                a.dropdownMenuTheme,
                b.dropdownMenuTheme,
                t
            ),
            elevatedButtonTheme: ElevatedButtonThemeData.lerp(
                a.elevatedButtonTheme,
                b.elevatedButtonTheme,
                t
            )!,
            expansionTileTheme: ExpansionTileThemeData.lerp(
                a.expansionTileTheme,
                b.expansionTileTheme,
                t
            )!,
            filledButtonTheme: FilledButtonThemeData.lerp(
                a.filledButtonTheme,
                b.filledButtonTheme,
                t
            )!,
            floatingActionButtonTheme: FloatingActionButtonThemeData.lerp(
                a.floatingActionButtonTheme,
                b.floatingActionButtonTheme,
                t
            )!,
            iconButtonTheme: IconButtonThemeData.lerp(a.iconButtonTheme, b.iconButtonTheme, t)!,
            listTileTheme: ListTileThemeData.lerp(a.listTileTheme, b.listTileTheme, t)!,
            menuBarTheme: MenuBarThemeData.lerp(a.menuBarTheme, b.menuBarTheme, t)!,
            menuButtonTheme: MenuButtonThemeData.lerp(a.menuButtonTheme, b.menuButtonTheme, t)!,
            menuTheme: MenuThemeData.lerp(a.menuTheme, b.menuTheme, t)!,
            navigationBarTheme: NavigationBarThemeData.lerp(
                a.navigationBarTheme,
                b.navigationBarTheme,
                t
            )!,
            navigationDrawerTheme: NavigationDrawerThemeData.lerp(
                a.navigationDrawerTheme,
                b.navigationDrawerTheme,
                t
            )!,
            navigationRailTheme: NavigationRailThemeData.lerp(
                a.navigationRailTheme,
                b.navigationRailTheme,
                t
            )!,
            outlinedButtonTheme: OutlinedButtonThemeData.lerp(
                a.outlinedButtonTheme,
                b.outlinedButtonTheme,
                t
            )!,
            popupMenuTheme: PopupMenuThemeData.lerp(a.popupMenuTheme, b.popupMenuTheme, t)!,
            progressIndicatorTheme: ProgressIndicatorThemeData.lerp(
                a.progressIndicatorTheme,
                b.progressIndicatorTheme,
                t
            )!,
            radioTheme: RadioThemeData.lerp(a.radioTheme, b.radioTheme, t),
            searchBarTheme: SearchBarThemeData.lerp(a.searchBarTheme, b.searchBarTheme, t)!,
            searchViewTheme: SearchViewThemeData.lerp(a.searchViewTheme, b.searchViewTheme, t)!,
            segmentedButtonTheme: SegmentedButtonThemeData.lerp(
                a.segmentedButtonTheme,
                b.segmentedButtonTheme,
                t
            ),
            sliderTheme: SliderThemeData.lerp(a.sliderTheme, b.sliderTheme, t),
            snackBarTheme: SnackBarThemeData.lerp(a.snackBarTheme, b.snackBarTheme, t),
            switchTheme: SwitchThemeData.lerp(a.switchTheme, b.switchTheme, t),
            tabBarTheme: TabBarThemeData.lerp(a.tabBarTheme, b.tabBarTheme, t),
            textButtonTheme: TextButtonThemeData.lerp(a.textButtonTheme, b.textButtonTheme, t)!,
            textSelectionTheme: TextSelectionThemeData.lerp(
                a.textSelectionTheme,
                b.textSelectionTheme,
                t
            )!,
            timePickerTheme: TimePickerThemeData.lerp(a.timePickerTheme, b.timePickerTheme, t),
            toggleButtonsTheme: ToggleButtonsThemeData.lerp(
                a.toggleButtonsTheme,
                b.toggleButtonsTheme,
                t
            )!,
            tooltipTheme: TooltipThemeData.lerp(a.tooltipTheme, b.tooltipTheme, t)!,
            buttonBarTheme: ButtonBarThemeData.lerp(a.buttonBarTheme, b.buttonBarTheme, t),
            dialogBackgroundColor: DorotiUiLibrary.Color.lerp(
                a.dialogBackgroundColor,
                b.dialogBackgroundColor,
                t
            )!,
            indicatorColor: DorotiUiLibrary.Color.lerp(a.indicatorColor, b.indicatorColor, t)!
        );
    }

    public override bool Equals(object? other)
    {
        var __other = other as ThemeData;
        if (__other is null)
        {
            return false;
        }

        if (!Equals(DartRuntimePrimitives.RuntimeType(__other), GetType()))
        {
            return false;
        }
        return (__other is ThemeData)
            && CollectionsLibrary.mapEquals(__other.adaptationMap, adaptationMap)
            && (__other.applyElevationOverlayColor == applyElevationOverlayColor)
            && Equals(__other.cupertinoOverrideTheme, cupertinoOverrideTheme)
            && CollectionsLibrary.mapEquals(__other.extensions, extensions)
            && Equals(__other.inputDecorationTheme, inputDecorationTheme)
            && __other.materialTapTargetSize == materialTapTargetSize
            && Equals(__other.pageTransitionsTheme, pageTransitionsTheme)
            && __other.platform == platform
            && Equals(__other.scrollbarTheme, scrollbarTheme)
            && Equals(__other.splashFactory, splashFactory)
            && Equals(__other.visualDensity, visualDensity)
            && Equals(__other.canvasColor, canvasColor)
            && Equals(__other.cardColor, cardColor)
            && Equals(__other.colorScheme, colorScheme)
            && Equals(__other.disabledColor, disabledColor)
            && Equals(__other.dividerColor, dividerColor)
            && Equals(__other.focusColor, focusColor)
            && Equals(__other.highlightColor, highlightColor)
            && Equals(__other.hintColor, hintColor)
            && Equals(__other.hoverColor, hoverColor)
            && Equals(__other.primaryColor, primaryColor)
            && Equals(__other.primaryColorDark, primaryColorDark)
            && Equals(__other.primaryColorLight, primaryColorLight)
            && Equals(__other.scaffoldBackgroundColor, scaffoldBackgroundColor)
            && Equals(__other.secondaryHeaderColor, secondaryHeaderColor)
            && Equals(__other.shadowColor, shadowColor)
            && Equals(__other.splashColor, splashColor)
            && Equals(__other.unselectedWidgetColor, unselectedWidgetColor)
            && Equals(__other.iconTheme, iconTheme)
            && Equals(__other.primaryIconTheme, primaryIconTheme)
            && Equals(__other.primaryTextTheme, primaryTextTheme)
            && Equals(__other.textTheme, textTheme)
            && Equals(__other.typography, typography)
            && Equals(__other.actionIconTheme, actionIconTheme)
            && Equals(__other.appBarTheme, appBarTheme)
            && Equals(__other.badgeTheme, badgeTheme)
            && Equals(__other.bannerTheme, bannerTheme)
            && Equals(__other.bottomAppBarTheme, bottomAppBarTheme)
            && Equals(__other.bottomNavigationBarTheme, bottomNavigationBarTheme)
            && Equals(__other.bottomSheetTheme, bottomSheetTheme)
            && Equals(__other.buttonTheme, buttonTheme)
            && Equals(__other.cardTheme, cardTheme)
            && Equals(__other.carouselViewTheme, carouselViewTheme)
            && Equals(__other.checkboxTheme, checkboxTheme)
            && Equals(__other.chipTheme, chipTheme)
            && Equals(__other.dataTableTheme, dataTableTheme)
            && Equals(__other.datePickerTheme, datePickerTheme)
            && Equals(__other.dialogTheme, dialogTheme)
            && Equals(__other.dividerTheme, dividerTheme)
            && Equals(__other.drawerTheme, drawerTheme)
            && Equals(__other.dropdownMenuTheme, dropdownMenuTheme)
            && Equals(__other.elevatedButtonTheme, elevatedButtonTheme)
            && Equals(__other.expansionTileTheme, expansionTileTheme)
            && Equals(__other.filledButtonTheme, filledButtonTheme)
            && Equals(__other.floatingActionButtonTheme, floatingActionButtonTheme)
            && Equals(__other.iconButtonTheme, iconButtonTheme)
            && Equals(__other.listTileTheme, listTileTheme)
            && Equals(__other.menuBarTheme, menuBarTheme)
            && Equals(__other.menuButtonTheme, menuButtonTheme)
            && Equals(__other.menuTheme, menuTheme)
            && Equals(__other.navigationBarTheme, navigationBarTheme)
            && Equals(__other.navigationDrawerTheme, navigationDrawerTheme)
            && Equals(__other.navigationRailTheme, navigationRailTheme)
            && Equals(__other.outlinedButtonTheme, outlinedButtonTheme)
            && Equals(__other.popupMenuTheme, popupMenuTheme)
            && Equals(__other.progressIndicatorTheme, progressIndicatorTheme)
            && Equals(__other.radioTheme, radioTheme)
            && Equals(__other.searchBarTheme, searchBarTheme)
            && Equals(__other.searchViewTheme, searchViewTheme)
            && Equals(__other.segmentedButtonTheme, segmentedButtonTheme)
            && Equals(__other.sliderTheme, sliderTheme)
            && Equals(__other.snackBarTheme, snackBarTheme)
            && Equals(__other.switchTheme, switchTheme)
            && Equals(__other.tabBarTheme, tabBarTheme)
            && Equals(__other.textButtonTheme, textButtonTheme)
            && Equals(__other.textSelectionTheme, textSelectionTheme)
            && Equals(__other.timePickerTheme, timePickerTheme)
            && Equals(__other.toggleButtonsTheme, toggleButtonsTheme)
            && Equals(__other.tooltipTheme, tooltipTheme)
            && Equals(__other.buttonBarTheme, buttonBarTheme)
            && Equals(__other.dialogBackgroundColor, dialogBackgroundColor)
            && Equals(__other.indicatorColor, indicatorColor);
    }

    public override int GetHashCode()
    {
        var values = (
            (Func<List<object?>>)(
                () =>
                {
                    var __collection95592 = new List<object?>();
                    __collection95592.AddRange(adaptationMap.Keys);
                    __collection95592.AddRange(adaptationMap.Values);
                    __collection95592.Add(applyElevationOverlayColor);
                    __collection95592.Add(cupertinoOverrideTheme);
                    __collection95592.AddRange(extensions.Keys);
                    __collection95592.AddRange(extensions.Values);
                    __collection95592.Add(inputDecorationTheme);
                    __collection95592.Add(materialTapTargetSize);
                    __collection95592.Add(pageTransitionsTheme);
                    __collection95592.Add(platform);
                    __collection95592.Add(scrollbarTheme);
                    __collection95592.Add(splashFactory);
                    __collection95592.Add(visualDensity);
                    __collection95592.Add(canvasColor);
                    __collection95592.Add(cardColor);
                    __collection95592.Add(colorScheme);
                    __collection95592.Add(disabledColor);
                    __collection95592.Add(dividerColor);
                    __collection95592.Add(focusColor);
                    __collection95592.Add(highlightColor);
                    __collection95592.Add(hintColor);
                    __collection95592.Add(hoverColor);
                    __collection95592.Add(primaryColor);
                    __collection95592.Add(primaryColorDark);
                    __collection95592.Add(primaryColorLight);
                    __collection95592.Add(scaffoldBackgroundColor);
                    __collection95592.Add(secondaryHeaderColor);
                    __collection95592.Add(shadowColor);
                    __collection95592.Add(splashColor);
                    __collection95592.Add(unselectedWidgetColor);
                    __collection95592.Add(iconTheme);
                    __collection95592.Add(primaryIconTheme);
                    __collection95592.Add(primaryTextTheme);
                    __collection95592.Add(textTheme);
                    __collection95592.Add(typography);
                    __collection95592.Add(actionIconTheme);
                    __collection95592.Add(appBarTheme);
                    __collection95592.Add(badgeTheme);
                    __collection95592.Add(bannerTheme);
                    __collection95592.Add(bottomAppBarTheme);
                    __collection95592.Add(bottomNavigationBarTheme);
                    __collection95592.Add(bottomSheetTheme);
                    __collection95592.Add(buttonTheme);
                    __collection95592.Add(cardTheme);
                    __collection95592.Add(carouselViewTheme);
                    __collection95592.Add(checkboxTheme);
                    __collection95592.Add(chipTheme);
                    __collection95592.Add(dataTableTheme);
                    __collection95592.Add(datePickerTheme);
                    __collection95592.Add(dialogTheme);
                    __collection95592.Add(dividerTheme);
                    __collection95592.Add(drawerTheme);
                    __collection95592.Add(dropdownMenuTheme);
                    __collection95592.Add(elevatedButtonTheme);
                    __collection95592.Add(expansionTileTheme);
                    __collection95592.Add(filledButtonTheme);
                    __collection95592.Add(floatingActionButtonTheme);
                    __collection95592.Add(iconButtonTheme);
                    __collection95592.Add(listTileTheme);
                    __collection95592.Add(menuBarTheme);
                    __collection95592.Add(menuButtonTheme);
                    __collection95592.Add(menuTheme);
                    __collection95592.Add(navigationBarTheme);
                    __collection95592.Add(navigationDrawerTheme);
                    __collection95592.Add(navigationRailTheme);
                    __collection95592.Add(outlinedButtonTheme);
                    __collection95592.Add(popupMenuTheme);
                    __collection95592.Add(progressIndicatorTheme);
                    __collection95592.Add(radioTheme);
                    __collection95592.Add(searchBarTheme);
                    __collection95592.Add(searchViewTheme);
                    __collection95592.Add(segmentedButtonTheme);
                    __collection95592.Add(sliderTheme);
                    __collection95592.Add(snackBarTheme);
                    __collection95592.Add(switchTheme);
                    __collection95592.Add(tabBarTheme);
                    __collection95592.Add(textButtonTheme);
                    __collection95592.Add(textSelectionTheme);
                    __collection95592.Add(timePickerTheme);
                    __collection95592.Add(toggleButtonsTheme);
                    __collection95592.Add(tooltipTheme);
                    __collection95592.Add(buttonBarTheme);
                    __collection95592.Add(dialogBackgroundColor);
                    __collection95592.Add(indicatorColor);
                    return __collection95592;
                }
            )
        )();
        return FoundationRuntimePorts.ObjectHashAll(values);
    }

    public virtual void debugFillProperties(DiagnosticPropertiesBuilder properties)
    {
        var defaultData = CreateFallback();
        properties.add(
            new IterableProperty<Adaptation>(
                "adaptations",
                adaptationMap.Values,
                defaultValue: defaultData.adaptationMap.Values,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<bool>(
                "applyElevationOverlayColor",
                applyElevationOverlayColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<NoDefaultCupertinoThemeData>(
                "cupertinoOverrideTheme",
                cupertinoOverrideTheme,
                defaultValue: defaultData.cupertinoOverrideTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new IterableProperty<ThemeExtension>(
                "extensions",
                extensions.Values,
                defaultValue: defaultData.extensions.Values,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<InputDecorationThemeData>(
                "inputDecorationTheme",
                inputDecorationTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<MaterialTapTargetSize>(
                "materialTapTargetSize",
                materialTapTargetSize,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<PageTransitionsTheme>(
                "pageTransitionsTheme",
                pageTransitionsTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new EnumProperty<TargetPlatform>(
                "platform",
                platform,
                defaultValue: PlatformLibrary.defaultTargetPlatform,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<ScrollbarThemeData>(
                "scrollbarTheme",
                scrollbarTheme,
                defaultValue: defaultData.scrollbarTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<InteractiveInkFeatureFactory>(
                "splashFactory",
                splashFactory,
                defaultValue: defaultData.splashFactory,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<VisualDensity>(
                "visualDensity",
                visualDensity,
                defaultValue: defaultData.visualDensity,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "canvasColor",
                canvasColor,
                defaultValue: defaultData.canvasColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "cardColor",
                cardColor,
                defaultValue: defaultData.cardColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<ColorScheme>(
                "colorScheme",
                colorScheme,
                defaultValue: defaultData.colorScheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "disabledColor",
                disabledColor,
                defaultValue: defaultData.disabledColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "dividerColor",
                dividerColor,
                defaultValue: defaultData.dividerColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "focusColor",
                focusColor,
                defaultValue: defaultData.focusColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "highlightColor",
                highlightColor,
                defaultValue: defaultData.highlightColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "hintColor",
                hintColor,
                defaultValue: defaultData.hintColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "hoverColor",
                hoverColor,
                defaultValue: defaultData.hoverColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "primaryColorDark",
                primaryColorDark,
                defaultValue: defaultData.primaryColorDark,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "primaryColorLight",
                primaryColorLight,
                defaultValue: defaultData.primaryColorLight,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "primaryColor",
                primaryColor,
                defaultValue: defaultData.primaryColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "scaffoldBackgroundColor",
                scaffoldBackgroundColor,
                defaultValue: defaultData.scaffoldBackgroundColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "secondaryHeaderColor",
                secondaryHeaderColor,
                defaultValue: defaultData.secondaryHeaderColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "shadowColor",
                shadowColor,
                defaultValue: defaultData.shadowColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "splashColor",
                splashColor,
                defaultValue: defaultData.splashColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "unselectedWidgetColor",
                unselectedWidgetColor,
                defaultValue: defaultData.unselectedWidgetColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<IconThemeData>(
                "iconTheme",
                iconTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<IconThemeData>(
                "primaryIconTheme",
                primaryIconTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<TextTheme>(
                "primaryTextTheme",
                primaryTextTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<TextTheme>("textTheme", textTheme, level: DiagnosticLevel.debug)
        );
        properties.add(
            new DiagnosticsProperty<Typography>(
                "typography",
                typography,
                defaultValue: defaultData.typography,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<ActionIconThemeData>(
                "actionIconTheme",
                actionIconTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<AppBarThemeData>(
                "appBarTheme",
                appBarTheme,
                defaultValue: defaultData.appBarTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<BadgeThemeData>(
                "badgeTheme",
                badgeTheme,
                defaultValue: defaultData.badgeTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<MaterialBannerThemeData>(
                "bannerTheme",
                bannerTheme,
                defaultValue: defaultData.bannerTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<BottomAppBarThemeData>(
                "bottomAppBarTheme",
                bottomAppBarTheme,
                defaultValue: defaultData.bottomAppBarTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<BottomNavigationBarThemeData>(
                "bottomNavigationBarTheme",
                bottomNavigationBarTheme,
                defaultValue: defaultData.bottomNavigationBarTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<BottomSheetThemeData>(
                "bottomSheetTheme",
                bottomSheetTheme,
                defaultValue: defaultData.bottomSheetTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<ButtonThemeData>(
                "buttonTheme",
                buttonTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<CardThemeData>(
                "cardTheme",
                cardTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<CarouselViewThemeData>(
                "carouselViewTheme",
                carouselViewTheme,
                defaultValue: defaultData.carouselViewTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<CheckboxThemeData>(
                "checkboxTheme",
                checkboxTheme,
                defaultValue: defaultData.checkboxTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<ChipThemeData>(
                "chipTheme",
                chipTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<DataTableThemeData>(
                "dataTableTheme",
                dataTableTheme,
                defaultValue: defaultData.dataTableTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<DatePickerThemeData>(
                "datePickerTheme",
                datePickerTheme,
                defaultValue: defaultData.datePickerTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<DialogThemeData>(
                "dialogTheme",
                dialogTheme,
                defaultValue: defaultData.dialogTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<DividerThemeData>(
                "dividerTheme",
                dividerTheme,
                defaultValue: defaultData.dividerTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<DrawerThemeData>(
                "drawerTheme",
                drawerTheme,
                defaultValue: defaultData.drawerTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<DropdownMenuThemeData>(
                "dropdownMenuTheme",
                dropdownMenuTheme,
                defaultValue: defaultData.dropdownMenuTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<ElevatedButtonThemeData>(
                "elevatedButtonTheme",
                elevatedButtonTheme,
                defaultValue: defaultData.elevatedButtonTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<ExpansionTileThemeData>(
                "expansionTileTheme",
                expansionTileTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<FilledButtonThemeData>(
                "filledButtonTheme",
                filledButtonTheme,
                defaultValue: defaultData.filledButtonTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<FloatingActionButtonThemeData>(
                "floatingActionButtonTheme",
                floatingActionButtonTheme,
                defaultValue: defaultData.floatingActionButtonTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<IconButtonThemeData>(
                "iconButtonTheme",
                iconButtonTheme,
                defaultValue: defaultData.iconButtonTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<ListTileThemeData>(
                "listTileTheme",
                listTileTheme,
                defaultValue: defaultData.listTileTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<MenuBarThemeData>(
                "menuBarTheme",
                menuBarTheme,
                defaultValue: defaultData.menuBarTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<MenuButtonThemeData>(
                "menuButtonTheme",
                menuButtonTheme,
                defaultValue: defaultData.menuButtonTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<MenuThemeData>(
                "menuTheme",
                menuTheme,
                defaultValue: defaultData.menuTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<NavigationBarThemeData>(
                "navigationBarTheme",
                navigationBarTheme,
                defaultValue: defaultData.navigationBarTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<NavigationDrawerThemeData>(
                "navigationDrawerTheme",
                navigationDrawerTheme,
                defaultValue: defaultData.navigationDrawerTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<NavigationRailThemeData>(
                "navigationRailTheme",
                navigationRailTheme,
                defaultValue: defaultData.navigationRailTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<OutlinedButtonThemeData>(
                "outlinedButtonTheme",
                outlinedButtonTheme,
                defaultValue: defaultData.outlinedButtonTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<PopupMenuThemeData>(
                "popupMenuTheme",
                popupMenuTheme,
                defaultValue: defaultData.popupMenuTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<ProgressIndicatorThemeData>(
                "progressIndicatorTheme",
                progressIndicatorTheme,
                defaultValue: defaultData.progressIndicatorTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<RadioThemeData>(
                "radioTheme",
                radioTheme,
                defaultValue: defaultData.radioTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<SearchBarThemeData>(
                "searchBarTheme",
                searchBarTheme,
                defaultValue: defaultData.searchBarTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<SearchViewThemeData>(
                "searchViewTheme",
                searchViewTheme,
                defaultValue: defaultData.searchViewTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<SegmentedButtonThemeData>(
                "segmentedButtonTheme",
                segmentedButtonTheme,
                defaultValue: defaultData.segmentedButtonTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<SliderThemeData>(
                "sliderTheme",
                sliderTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<SnackBarThemeData>(
                "snackBarTheme",
                snackBarTheme,
                defaultValue: defaultData.snackBarTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<SwitchThemeData>(
                "switchTheme",
                switchTheme,
                defaultValue: defaultData.switchTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<TabBarThemeData>(
                "tabBarTheme",
                tabBarTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<TextButtonThemeData>(
                "textButtonTheme",
                textButtonTheme,
                defaultValue: defaultData.textButtonTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<TextSelectionThemeData>(
                "textSelectionTheme",
                textSelectionTheme,
                defaultValue: defaultData.textSelectionTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<TimePickerThemeData>(
                "timePickerTheme",
                timePickerTheme,
                defaultValue: defaultData.timePickerTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<ToggleButtonsThemeData>(
                "toggleButtonsTheme",
                toggleButtonsTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<TooltipThemeData>(
                "tooltipTheme",
                tooltipTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new DiagnosticsProperty<ButtonBarThemeData>(
                "buttonBarTheme",
                buttonBarTheme,
                defaultValue: defaultData.buttonBarTheme,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "dialogBackgroundColor",
                dialogBackgroundColor,
                defaultValue: defaultData.dialogBackgroundColor,
                level: DiagnosticLevel.debug
            )
        );
        properties.add(
            new ColorProperty(
                "indicatorColor",
                indicatorColor,
                defaultValue: defaultData.indicatorColor,
                level: DiagnosticLevel.debug
            )
        );
    }

    public virtual string toStringShort() => DiagnosticsLibrary.describeIdentity(this);

    public override string ToString() => ToString(DiagnosticLevel.info);

    public virtual string ToString(DiagnosticLevel minLevel = DiagnosticLevel.info)
    {
        string? fullString = default!;
        DartRuntimePrimitives.Assert(() =>
        {
            fullString = toDiagnosticsNode(style: DiagnosticsTreeStyle.singleLine)
                .toDiagnosticsNode()
                .toStringDeep(minLevel: minLevel);
            return true;
        });
        return fullString ?? toStringShort();
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual DiagnosticsNode toDiagnosticsNode(
        string? name = null,
        DiagnosticsTreeStyle? style = null
    )
    {
        return new DiagnosticableNode<Diagnosticable>(name: name, value: this, style: style);
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }
}

public class MaterialBasedCupertinoThemeData : CupertinoThemeData
{
    internal virtual ThemeData _materialTheme { get; private set; } = default!;
    internal virtual NoDefaultCupertinoThemeData _cupertinoOverrideTheme { get; private set; } =
        default!;

    public MaterialBasedCupertinoThemeData(ThemeData materialTheme)
        : this(
            materialTheme,
            (materialTheme.cupertinoOverrideTheme ?? new CupertinoThemeData()).noDefault()
        ) { }

    public MaterialBasedCupertinoThemeData(
        ThemeData _materialTheme,
        NoDefaultCupertinoThemeData _cupertinoOverrideTheme
    )
        : base(
            _cupertinoOverrideTheme.brightness,
            _cupertinoOverrideTheme.primaryColor,
            _cupertinoOverrideTheme.primaryContrastingColor,
            _cupertinoOverrideTheme.textTheme,
            _cupertinoOverrideTheme.barBackgroundColor,
            _cupertinoOverrideTheme.scaffoldBackgroundColor,
            _cupertinoOverrideTheme.selectionHandleColor
                ?? _materialTheme.textSelectionTheme.selectionHandleColor,
            _cupertinoOverrideTheme.applyThemeToAll
        )
    {
        this._materialTheme = _materialTheme;
        this._cupertinoOverrideTheme = _cupertinoOverrideTheme;
    }

    public override Brightness? brightness =>
        DartRuntimePrimitives.ConvertValue<Brightness>(
            _cupertinoOverrideTheme.brightness ?? _materialTheme.brightness
        );
    public override Color primaryColor =>
        DartRuntimePrimitives.ConvertValue<Color>(
            _cupertinoOverrideTheme.primaryColor ?? _materialTheme.colorScheme.primary
        );
    public override Color primaryContrastingColor =>
        DartRuntimePrimitives.ConvertValue<Color>(
            _cupertinoOverrideTheme.primaryContrastingColor ?? _materialTheme.colorScheme.onPrimary
        );
    public override Color scaffoldBackgroundColor =>
        DartRuntimePrimitives.ConvertValue<Color>(
            _cupertinoOverrideTheme.scaffoldBackgroundColor
                ?? _materialTheme.scaffoldBackgroundColor
        );

    public override MaterialBasedCupertinoThemeData copyWith(
        Brightness? brightness = null,
        Color? primaryColor = null,
        Color? primaryContrastingColor = null,
        CupertinoTextThemeData? textTheme = null,
        Color? barBackgroundColor = null,
        Color? scaffoldBackgroundColor = null,
        Color? selectionHandleColor = null,
        bool? applyThemeToAll = null
    )
    {
        return new MaterialBasedCupertinoThemeData(
            _materialTheme,
            _cupertinoOverrideTheme.copyWith(
                brightness: brightness,
                primaryColor: primaryColor,
                primaryContrastingColor: primaryContrastingColor,
                textTheme: textTheme,
                barBackgroundColor: barBackgroundColor,
                scaffoldBackgroundColor: scaffoldBackgroundColor,
                selectionHandleColor: selectionHandleColor,
                applyThemeToAll: applyThemeToAll
            )
        );
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public override CupertinoThemeData resolveFrom(BuildContext context)
    {
        NoDefaultCupertinoThemeData cupertinoOverrideThemeWithTextTheme =
            _cupertinoOverrideTheme.copyWith(textTheme: textTheme);
        return new MaterialBasedCupertinoThemeData(
            _materialTheme,
            cupertinoOverrideThemeWithTextTheme.resolveFrom(context)
        );
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }
}

public class CupertinoBasedMaterialThemeData
{
    public virtual ThemeData materialTheme { get; private set; } = default!;

    public CupertinoBasedMaterialThemeData(CupertinoThemeData themeData)
    {
        materialTheme = ThemeData.Create(
            colorScheme: ColorScheme.CreateFromSeed(
                seedColor: themeData.primaryColor,
                brightness: themeData.brightness ?? Brightness.light,
                primary: themeData.primaryColor,
                onPrimary: themeData.primaryContrastingColor
            )
        );
    }
}

internal class _IdentityThemeDataCacheKey__theme_data
{
    public virtual ThemeData baseTheme { get; private set; } = default!;
    public virtual TextTheme localTextGeometry { get; private set; } = default!;

    internal _IdentityThemeDataCacheKey__theme_data(
        ThemeData baseTheme,
        TextTheme localTextGeometry
    )
    {
        this.baseTheme = baseTheme;
        this.localTextGeometry = localTextGeometry;
    }

    public override int GetHashCode() =>
        DartRuntimePrimitives.ConvertValue<int>(
            Dart_coreLibrary.identityHashCode(baseTheme)
                ^ Dart_coreLibrary.identityHashCode(localTextGeometry)
        );

    public override bool Equals(object? other)
    {
        var __other = other as _IdentityThemeDataCacheKey__theme_data;
        if (__other is null)
        {
            return false;
        }

        return (__other is _IdentityThemeDataCacheKey__theme_data)
            && DartRuntimePrimitives.Identical(__other.baseTheme, baseTheme)
            && DartRuntimePrimitives.Identical(__other.localTextGeometry, localTextGeometry);
    }
}

internal class _FifoCache__theme_data<K, V>
    where K : notnull
{
    internal virtual DartMap<K, V> _cache { get; private set; } = new DartMap<K, V>();
    internal virtual long _maximumSize { get; private set; } = default!;

    internal _FifoCache__theme_data(long _maximumSize)
    {
        this._maximumSize = _maximumSize;
        System.Diagnostics.Debug.Assert(_maximumSize > 0L);
    }

    public virtual V putIfAbsent(K key, Func<V> loader)
    {
        DartRuntimePrimitives.Assert(() => key is not null);
        V? result = _cache.GetValueOrDefault(key);
        if (result is not null)
        {
            return result;
        }
        if (checked(_cache.Count) == _maximumSize)
        {
            _cache.remove(_cache.Keys.First());
        }
        return _cache[key] = loader();
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }
}

public class VisualDensity : Diagnosticable
{
    public static double minimumDensity = -4.0;
    public const double maximumDensity = 4.0;
    public static VisualDensity standard = new VisualDensity();
    public static VisualDensity comfortable = new VisualDensity(horizontal: -1.0, vertical: -1.0);
    public static VisualDensity compact = new VisualDensity(horizontal: -2.0, vertical: -2.0);
    public virtual double horizontal { get; private set; } = default!;
    public virtual double vertical { get; private set; } = default!;

    public VisualDensity(double horizontal = 0.0, double vertical = 0.0)
    {
        this.horizontal = horizontal;
        this.vertical = vertical;
        System.Diagnostics.Debug.Assert(vertical <= maximumDensity);
        System.Diagnostics.Debug.Assert(vertical >= minimumDensity);
        System.Diagnostics.Debug.Assert(horizontal <= maximumDensity);
        System.Diagnostics.Debug.Assert(horizontal >= minimumDensity);
    }

    public static VisualDensity adaptivePlatformDensity =>
        defaultDensityForPlatform(PlatformLibrary.defaultTargetPlatform);

    public static VisualDensity defaultDensityForPlatform(TargetPlatform platform)
    {
        return platform switch
        {
            TargetPlatform.android or TargetPlatform.iOS => standard,
            TargetPlatform.fuchsia => standard,
            TargetPlatform.linux or TargetPlatform.macOS => compact,
            TargetPlatform.windows => compact,
            _ when DartRuntimePrimitives.NonExhaustiveSwitchGuard =>
                throw new InvalidOperationException(
                    "Switch expression did not handle the supplied value."
                ),
        };
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual VisualDensity copyWith(double? horizontal = null, double? vertical = null)
    {
        return new VisualDensity(
            horizontal: horizontal ?? this.horizontal,
            vertical: vertical ?? this.vertical
        );
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual Offset baseSizeAdjustment
    {
        get
        {
            var interval = 4.0;
            return new Offset(horizontal, vertical) * interval;
        }
    }

    public static VisualDensity lerp(VisualDensity a, VisualDensity b, double t)
    {
        if (DartRuntimePrimitives.Identical(a, b))
        {
            return a;
        }
        return new VisualDensity(
            horizontal: (
                DorotiUiLibrary.lerpDouble(a.horizontal, b.horizontal, t)
                ?? throw new global::System.NullReferenceException("A required value was null.")
            ),
            vertical: (
                DorotiUiLibrary.lerpDouble(a.vertical, b.vertical, t)
                ?? throw new global::System.NullReferenceException("A required value was null.")
            )
        );
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual BoxConstraints effectiveConstraints(BoxConstraints constraints)
    {
        DartRuntimePrimitives.Assert(() => constraints.debugAssertIsValid());
        return constraints.copyWith(
            minWidth: DorotiUiLibrary.clampDouble(
                constraints.minWidth + baseSizeAdjustment.dx,
                0.0,
                constraints.maxWidth
            ),
            minHeight: DorotiUiLibrary.clampDouble(
                constraints.minHeight + baseSizeAdjustment.dy,
                0.0,
                constraints.maxHeight
            )
        );
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public override bool Equals(object? other)
    {
        var __other = other as VisualDensity;
        if (__other is null)
        {
            return false;
        }

        if (!Equals(DartRuntimePrimitives.RuntimeType(__other), GetType()))
        {
            return false;
        }
        return (__other is VisualDensity)
            && (__other.horizontal == horizontal)
            && (__other.vertical == vertical);
    }

    public override int GetHashCode() =>
        DartRuntimePrimitives.ConvertValue<int>(
            FoundationRuntimePorts.ObjectHash(horizontal, vertical)
        );

    public virtual void debugFillProperties(DiagnosticPropertiesBuilder properties)
    {
        properties.add(new DoubleProperty("horizontal", horizontal, defaultValue: 0.0));
        properties.add(new DoubleProperty("vertical", vertical, defaultValue: 0.0));
    }

    public virtual string toStringShort()
    {
        return $"{DiagnosticsLibrary.describeIdentity(this)}(h: {Foundation.DebugLibrary.debugFormatDouble(horizontal)}, v: {Foundation.DebugLibrary.debugFormatDouble(vertical)})";
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public override string ToString() => ToString(DiagnosticLevel.info);

    public virtual string ToString(DiagnosticLevel minLevel = DiagnosticLevel.info)
    {
        string? fullString = default!;
        DartRuntimePrimitives.Assert(() =>
        {
            fullString = toDiagnosticsNode(style: DiagnosticsTreeStyle.singleLine)
                .toDiagnosticsNode()
                .toStringDeep(minLevel: minLevel);
            return true;
        });
        return fullString ?? toStringShort();
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual DiagnosticsNode toDiagnosticsNode(
        string? name = null,
        DiagnosticsTreeStyle? style = null
    )
    {
        return new DiagnosticableNode<Diagnosticable>(name: name, value: this, style: style);
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }
}

public static partial class Theme_dataLibrary
{
    internal static ColorScheme _colorSchemeLightM3 = new ColorScheme(
        brightness: Brightness.light,
        primary: new Color(4284960932L),
        onPrimary: new Color(4294967295L),
        primaryContainer: new Color(4293582335L),
        onPrimaryContainer: new Color(4283381643L),
        primaryFixed: new Color(4293582335L),
        primaryFixedDim: new Color(4291869951L),
        onPrimaryFixed: new Color(4280352861L),
        onPrimaryFixedVariant: new Color(4283381643L),
        secondary: new Color(4284636017L),
        onSecondary: new Color(4294967295L),
        secondaryContainer: new Color(4293451512L),
        onSecondaryContainer: new Color(4283057240L),
        secondaryFixed: new Color(4293451512L),
        secondaryFixedDim: new Color(4291609308L),
        onSecondaryFixed: new Color(4280097067L),
        onSecondaryFixedVariant: new Color(4283057240L),
        tertiary: new Color(4286403168L),
        onTertiary: new Color(4294967295L),
        tertiaryContainer: new Color(4294957284L),
        onTertiaryContainer: new Color(4284693320L),
        tertiaryFixed: new Color(4294957284L),
        tertiaryFixedDim: new Color(4293900488L),
        onTertiaryFixed: new Color(4281405725L),
        onTertiaryFixedVariant: new Color(4284693320L),
        error: new Color(4289930782L),
        onError: new Color(4294967295L),
        errorContainer: new Color(4294565596L),
        onErrorContainer: new Color(4287372568L),
        background: new Color(4294899711L),
        onBackground: new Color(4280097568L),
        surface: new Color(4294899711L),
        surfaceBright: new Color(4294899711L),
        surfaceContainerLowest: new Color(4294967295L),
        surfaceContainerLow: new Color(4294439674L),
        surfaceContainer: new Color(4294176247L),
        surfaceContainerHigh: new Color(4293715696L),
        surfaceContainerHighest: new Color(4293320937L),
        surfaceDim: new Color(4292794593L),
        onSurface: new Color(4280097568L),
        surfaceVariant: new Color(4293386476L),
        onSurfaceVariant: new Color(4282991951L),
        outline: new Color(4286149758L),
        outlineVariant: new Color(4291478736L),
        shadow: new Color(4278190080L),
        scrim: new Color(4278190080L),
        inverseSurface: new Color(4281478965L),
        onInverseSurface: new Color(4294307831L),
        inversePrimary: new Color(4291869951L),
        surfaceTint: new Color(4284960932L)
    );
}

public static partial class Theme_dataLibrary
{
    internal static ColorScheme _colorSchemeDarkM3 = new ColorScheme(
        brightness: Brightness.dark,
        primary: new Color(4291869951L),
        onPrimary: new Color(4281867890L),
        primaryContainer: new Color(4283381643L),
        onPrimaryContainer: new Color(4293582335L),
        primaryFixed: new Color(4293582335L),
        primaryFixedDim: new Color(4291869951L),
        onPrimaryFixed: new Color(4280352861L),
        onPrimaryFixedVariant: new Color(4283381643L),
        secondary: new Color(4291609308L),
        onSecondary: new Color(4281544001L),
        secondaryContainer: new Color(4283057240L),
        onSecondaryContainer: new Color(4293451512L),
        secondaryFixed: new Color(4293451512L),
        secondaryFixedDim: new Color(4291609308L),
        onSecondaryFixed: new Color(4280097067L),
        onSecondaryFixedVariant: new Color(4283057240L),
        tertiary: new Color(4293900488L),
        onTertiary: new Color(4282983730L),
        tertiaryContainer: new Color(4284693320L),
        onTertiaryContainer: new Color(4294957284L),
        tertiaryFixed: new Color(4294957284L),
        tertiaryFixedDim: new Color(4293900488L),
        onTertiaryFixed: new Color(4281405725L),
        onTertiaryFixedVariant: new Color(4284693320L),
        error: new Color(4294097077L),
        onError: new Color(4284486672L),
        errorContainer: new Color(4287372568L),
        onErrorContainer: new Color(4294565596L),
        background: new Color(4279505432L),
        onBackground: new Color(4293320937L),
        surface: new Color(4279505432L),
        surfaceBright: new Color(4282071102L),
        surfaceContainerLowest: new Color(4279176467L),
        surfaceContainerLow: new Color(4280097568L),
        surfaceContainer: new Color(4280360742L),
        surfaceContainerHigh: new Color(4281018672L),
        surfaceContainerHighest: new Color(4281742395L),
        surfaceDim: new Color(4279505432L),
        onSurface: new Color(4293320937L),
        surfaceVariant: new Color(4282991951L),
        onSurfaceVariant: new Color(4291478736L),
        outline: new Color(4287860633L),
        outlineVariant: new Color(4282991951L),
        shadow: new Color(4278190080L),
        scrim: new Color(4278190080L),
        inverseSurface: new Color(4293320937L),
        onInverseSurface: new Color(4281478965L),
        inversePrimary: new Color(4284960932L),
        surfaceTint: new Color(4291869951L)
    );
}
