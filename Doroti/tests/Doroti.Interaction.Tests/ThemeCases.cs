using Doroti.Ui;
using M = Doroti.Material;

/// <summary>Theme extensions and adaptations of an application, which are generic classes of its own types.</summary>
internal static class ThemeCases
{
    internal static readonly (string, Action)[] All =
    [
        ("themes: an extension is found and changes with the theme", Extension),
        ("themes: an adaptation is found by its type", Adaptation),
    ];

    private sealed class Brand(double radius) : M.ThemeExtension<Brand>
    {
        internal double Radius { get; } = radius;
        public override M.ThemeExtension<Brand> copyWith() => new Brand(Radius);
        public override M.ThemeExtension<Brand> lerp(M.ThemeExtension<Brand>? other, double t) =>
            other is Brand brand ? new Brand(Radius + (brand.Radius - Radius) * t) : this;
    }

    private sealed class SwitchStyle : M.Adaptation<M.SwitchThemeData>
    {
        public override M.SwitchThemeData adapt(M.ThemeData theme, M.SwitchThemeData defaultValue) => new(splashRadius: 7);
    }

    private static M.ThemeData Theme(double radius) => M.ThemeData.Create(platform: M.ThemeData.Create().platform, extensions: [new Brand(radius)]);

    private static void Extension()
    {
        using var app = App.Material(new Doroti.Framework.Widgets.SizedBox());
        app.Run(() =>
        {
            Check.Equal(4, Theme(4).extension<Brand>()?.Radius, "radius");
            Check.Equal(6, M.ThemeData.lerp(Theme(4), Theme(8), 0.5).extension<Brand>()?.Radius, "radius between two themes");
            Check.Equal(4, Theme(4).copyWith(brightness: Brightness.dark).extension<Brand>()?.Radius, "radius of a copy");
        });
    }

    private static void Adaptation()
    {
        using var app = App.Material(new Doroti.Framework.Widgets.SizedBox());
        app.Run(() =>
        {
            var theme = M.ThemeData.Create(adaptations: [new SwitchStyle()]);
            Check.Equal(7, theme.getAdaptation<M.SwitchThemeData>()?.adapt(theme, new M.SwitchThemeData()).splashRadius, "adapted radius");
        });
    }
}
