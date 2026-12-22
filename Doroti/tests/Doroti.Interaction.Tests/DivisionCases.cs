using Doroti.Framework.Animation;
using Doroti.Framework.Physics;
using Doroti.Framework.Widgets;
using Doroti.Runtime;

/// <summary>Divisions of two integers, which are fractions in Dart and whole numbers in C#.</summary>
internal static class DivisionCases
{
    internal static readonly (string, Action)[] All =
    [
        ("divisions: a spring shorter than a second moves", Spring),
        ("divisions: a repeating animation keeps a period that is not whole seconds", Repeat),
    ];

    private static void Spring()
    {
        var spring = SpringDescription.CreateWithDurationAndBounce(Duration.Create(milliseconds: 500));
        Check.Near(4 * Math.PI * Math.PI / 0.25, spring.stiffness, "stiffness for half a second", 0.001);
        Check.Equal(500L, spring.duration.inMilliseconds, "duration");
        var position = new SpringSimulation(spring, 0, 1, 0).x(0.1);
        Check.That(position is > 0 and < 1, $"it is on its way after 100 ms, at {position}");
    }

    private static void Repeat()
    {
        foreach (var milliseconds in new[] { 500, 1800 })
        {
            using var app = App.Material(new SizedBox());
            var controller = app.Run(() => new AnimationController(vsync: new ConstructorCases.Vsync()));
            app.Run(() => DartRuntimePrimitives.Ignore(controller.repeat(min: 0, max: 1, period: Duration.Create(milliseconds: milliseconds))));
            // The first frame starts the ticker, and each one after it takes a sixtieth of a second.
            app.Pump(16);
            Check.Near(250.0 / milliseconds, controller.value, $"value after 250 of {milliseconds} ms", 0.001);
            app.Run(controller.dispose);
            App.CheckNoErrors("repeating");
        }
    }
}
