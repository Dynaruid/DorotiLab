using Doroti.Framework.Animation;
using Doroti.Framework.Foundation;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;
using M = Doroti.Material;

/// <summary>Tweens of types that have no null in C#, with an end point left out.</summary>
internal static class TweenCases
{
    internal static readonly (string, Action)[] All =
    [
        ("tweens: a builder without a start stands at its end", EndOnly),
        ("tweens: a builder starts at a start of zero", ZeroStart),
        ("tweens: a builder without a start moves to a new end", NewEnd),
        ("tweens: a builder of offsets and integers without a start", OtherTypes),
        ("tweens: an implicit animation rests when nothing changes", Resting),
        ("tweens: an implicit animation moves to a new value", Moving),
        ("tweens: a tween names the end point that is missing", Description),
        ("tweens: an arc can start at the origin", ArcFromOrigin),
    ];

    private static readonly Duration Short = Duration.Create(milliseconds: 200);

    /// <summary>Shows one tween after another, and returns the values built for the last one and how
    /// often an animation ended.</summary>
    private static (List<T> Values, int Ends) Build<T>(params Tween<T>[] tweens)
    {
        var values = new List<T>();
        var ends = 0;
        var at = new ValueNotifier<int>(0);
        using var app = App.Material(new ValueListenableBuilder<int>(valueListenable: at, builder: (_, index, _) =>
            new TweenAnimationBuilder<T>(tween: tweens[index], duration: Short, onEnd: () => ends++, builder: (_, value, _) =>
            {
                values.Add(value);
                return new SizedBox();
            })));
        for (var i = 1; i < tweens.Length; i++)
        {
            values.Clear();
            var next = i;
            app.Run(() => at.value = next);
            app.Settle();
        }
        return (values, ends);
    }

    private static void EndOnly()
    {
        var (values, ends) = Build(new Tween<double>(end: 5));
        Check.Sequence([5.0], values.Distinct(), "values");
        Check.Equal(0, ends, "animations that ended");
    }

    private static void ZeroStart()
    {
        var (values, ends) = Build(new Tween<double>(begin: 0, end: 5));
        Check.Equal(0.0, values[0], "first value");
        Check.Equal(5.0, values[^1], "last value");
        Check.That(values.Any(value => value is > 1 and < 4), "values between them");
        Check.Equal(1, ends, "animations that ended");
    }

    private static void NewEnd()
    {
        var (values, ends) = Build(new Tween<double>(end: 5), new Tween<double>(end: 10));
        Check.That(values.All(value => value is >= 5 and <= 10), $"values from the old end to the new one, got {values.Min()}");
        Check.Equal(10.0, values[^1], "last value");
        Check.Equal(1, ends, "animations that ended");
    }

    private static void OtherTypes()
    {
        Check.Sequence([new Offset(3, 4)], Build(new Tween<Offset>(end: new Offset(3, 4))).Values.Distinct(), "offsets");
        Check.Sequence([7L], Build<long>(new IntTween(end: 7)).Values.Distinct(), "integers");
        Check.Sequence([7L], Build<long>(new StepTween(end: 7)).Values.Distinct(), "steps");
        Check.Sequence([5.0], Build(new Tween<double?>(end: 5)).Values.Distinct().Select(value => value!.Value), "nullable numbers");
    }

    private static (int Ends, List<double> Values) Opacity(double from, double to)
    {
        var ends = 0;
        var opacity = new ValueNotifier<(double, int)>((from, 0));
        using var app = App.Material(new ValueListenableBuilder<(double Opacity, int Build)>(valueListenable: opacity, builder: (_, value, _) =>
            new AnimatedOpacity(opacity: value.Opacity, duration: Short, onEnd: () => ends++, child: new SizedBox())));
        app.Run(() => opacity.value = (to, 1));
        var values = new List<double>();
        for (var i = 0; i < 20; i++)
        {
            app.Pump();
            values.Add(((FadeTransition)app.One<FadeTransition>(app.One<AnimatedOpacity>()).widget).opacity.value);
        }
        app.Settle();
        return (ends, values);
    }

    private static void Resting()
    {
        var (ends, values) = Opacity(1, 1);
        Check.Sequence([1.0], values.Distinct(), "opacity");
        Check.Equal(0, ends, "animations that ended");
    }

    private static void Moving()
    {
        var (ends, values) = Opacity(1, 0.5);
        Check.That(values.All(value => value is >= 0.5 and <= 1) && values.Any(value => value is > 0.6 and < 0.9), "opacity between the values");
        Check.Equal(0.5, values[^1], "last opacity");
        Check.Equal(1, ends, "animations that ended");
    }

    private static void Description()
    {
        Check.That(new Tween<double>(end: 5).ToString().Contains("(null → 5)"), new Tween<double>(end: 5).ToString());
        Check.That(new Tween<double>(begin: 0, end: 5).ToString().Contains("(0 → 5)"), new Tween<double>(begin: 0, end: 5).ToString());
        Check.That(new ReverseTween<double>(new Tween<double>(end: 5)).ToString().Contains("(5 → null)"), "reversed");
    }

    private static void ArcFromOrigin()
    {
        var arc = new M.MaterialPointArcTween(begin: Offset.zero, end: new Offset(100, 100));
        Check.Equal(Offset.zero, arc.transform(0), "start");
        Check.Equal(new Offset(100, 100), arc.transform(1), "end");
        Check.Sequence([Offset.zero], Build<Offset>(new M.MaterialPointArcTween(end: Offset.zero)).Values.Distinct(), "a builder at the origin");
    }
}
