// Compiled together with the translation of flutter/lib/lost_values.dart and of the small
// theme_data.dart and page_storage.dart. The expected values are what `dart run` prints.
using System;
using System.Collections.Generic;
using System.Linq;
using CompilerLostValuesFixture.Material;
using CompilerLostValuesFixture.Widgets;
using Doroti.Runtime;

namespace CompilerLostValuesFixture.Framework;

public static class LostValuesChecks
{
    public static void Run(Action<bool, string> require)
    {
        Divide(require);
        FallThroughTheEnd(require);
        KeepNull(require);
        TakeRanges(require);
        KeepTextAndDefaults(require);
        Construct(require);
        Inherit(require);
        KeepErasedGenerics(require);
    }

    private static void Divide(Action<bool, string> require)
    {
        var division = new Division();
        double[] actual =
        [
            Division.half, Division.third, Division.slope, division.divide(1, 4), division.middle(2, 3),
            division.divideNum(3, 2), division.divideDouble(3, 2), division.chained(1000), division.nested(1),
            division.share([1, 2]), division.shrink(5, 2), division.seconds(Duration.Create(milliseconds: 1800)),
        ];
        double[] expected = [0.5, 1 / 3d, -0.311, 0.25, 2.5, 1.5, 1.5, 0.6665, 2.5, 0.5, 2.5, 1.8];
        require(actual.SequenceEqual(expected), "`/` on ints is a fraction: " + string.Join(", ", actual));
        require(division.weeks(15) == 3 && division.whole(-7, 2) == -3, "ceil of a fraction, and `~/`");
    }

    private static void FallThroughTheEnd(Action<bool, string> require)
    {
        var probe = new FallThrough();
        require(probe.text(0) is null && probe.text(1) == "positive", "the end of a String? function");
        require(probe.number(0) is null && probe.number(1) == 1, "the end of an int? function");
        require(probe.anything(0) is null && probe.anything(1) == 1L, "the end of a dynamic function");
        require(Wait(probe.later(0)) is null && Wait(probe.later(1)) == 1, "the end of an async function");
        require(probe.closure()(0) is null && probe.closure()(1) == 1, "the end of a closure");
        require(probe.local(0) is null && probe.local(1) == 1, "the end of a local function");
        require(probe.required(Side.up) == 3, "a switch over every value");
        var log = new List<long>();
        Wait(probe.chain(Future<long>.value(0), log));
        Wait(probe.chain(Future<long>.value(4), log));
        Wait(probe.typedChain(Future<long>.value(5), log));
        require(log.SequenceEqual([4L, 5L]), "a callback of then");
    }

    private static void KeepNull(Action<bool, string> require)
    {
        var nothing = new Nothing();
        require(nothing.decide(Side.left) is null && nothing.decide(Side.right) == false, "a null arm of a bool? switch");
        require(nothing.offset is null && nothing.count() is null, "null as a double? and an int?");
        require(nothing.choose(true, 3) is null && nothing.choose(false, 3) == 3, "null in a conditional");
        require(nothing.widen(null) is null && nothing.widen(2) == 2, "a null-aware call");
        var sides = new DartMap<string, Side> { ["a"] = Side.up };
        require(nothing.pick(sides, "b") is null && nothing.pick(sides, "a") == Side.up, "a missing map entry");
        var json = new DartMap<string, object> { ["a"] = null!, ["b"] = 1L };
        var counts = new DartMap<string, long?> { ["a"] = null, ["b"] = 1 };
        var sizes = new DartMap<string, long> { ["a"] = 0, ["b"] = 1 };
        require(
            nothing.absent("a", json, counts, sizes).SequenceEqual([true, true, false, false])
                && nothing.absent("b", json, counts, sizes).SequenceEqual([false, false, false, true])
                && nothing.absent("c", json, counts, sizes).SequenceEqual([true, true, true, false]),
            "a map entry that is there with null"
        );
        require(nothing.size(1, 1) is null && nothing.size(null, 1) is null && nothing.size(2, 1) == 2, "a null default arm");
        require(nothing.describe(null) == "nothing", "comparison with null");
        require(nothing.firstOf([]) is null && nothing.firstOf([3, 4]) == 3, "firstOrNull of a value type");
        require(nothing.lastOf([]) is null && nothing.lastOf([3, 4]) == 4, "lastOrNull of a value type");
        require(nothing.length([1, 2, 3]) == 3 && nothing.length([1, 2, 3], end: 2) == 2, "`??=` on an int?");
    }

    private static void TakeRanges(Action<bool, string> require)
    {
        var ranges = new Ranges();
        List<long> values = [0, 1, 2, 3, 4, 5];
        require(ranges.range(values, 2, 4).SequenceEqual([2L, 3L]), "getRange takes an end");
        require(ranges.part(values, 2, 4).SequenceEqual([2L, 3L]), "sublist takes an end");
        require(ranges.tail(values, 4).SequenceEqual([4L, 5L]), "sublist without an end");
        require(ranges.total(values, 2, 5) == 9, "a loop over getRange");
        require(ranges.without(values, 1, 3).SequenceEqual([0L, 3L, 4L, 5L]), "removeRange takes an end");
    }

    private static void KeepTextAndDefaults(Action<bool, string> require)
    {
        require(
            new Texts().names(new Item("a"), new Item("b")).SequenceEqual(["child 1 a", "child 2 a", "child b, child"]),
            "a renamed local must not change the text around it"
        );
        var choice = new Choice();
        require(
            choice.pick("x", true) == "x" && choice.pick("x", false) == "x, text" && choice.pick(1L, true) == "outer",
            "a renamed local in a conditional"
        );
        require(
            new Channel("x").codec.name == "standard" && Channel.CreateNamed("x").codec.name == "named"
                && new EventSource("x").codec.name == "event",
            "default objects"
        );
        var border = (Border)Frame.CreateAll();
        require(
            border is { width: 1.5, side: Side.up, codec.name: "border", total: 3 },
            "a redirecting factory takes the defaults of its target"
        );
        require(
            new ChildHost(values: [1, 2]).total == 2 && new ChildHost().total == 0,
            "a constructor body with a condition"
        );
    }

    private static void Construct(Action<bool, string> require)
    {
        Step.built.Clear();
        require(new Step("one").tags.SequenceEqual(["plain"]), "the unnamed constructor");
        require(Step.CreateMarked("two").tags.SequenceEqual(["first", "marked"]), "a default used in an initializer");
        require(Step.CreateMarked("").name == "", "the assert of the unnamed constructor must not run");
        require(new BigStep("three").tags.SequenceEqual(["plain"]), "super(...)");
        require(BigStep.CreateMarked("four").tags.SequenceEqual(["first", "marked"]), "super.marked()");
        var sized = BigStep.CreateSized(5);
        require(sized.name == "size 5" && sized.tags.SequenceEqual(["b", "a"]), "super.marked(...)");
        require(
            Step.built.SequenceEqual(["step one", "marked two", "marked ", "step three", "marked four", "marked size 5"]),
            "each constructor runs its own body once: " + string.Join(" | ", Step.built)
        );
    }

    private static void Inherit(Action<bool, string> require)
    {
        require(new NamedClient().twice() == "again client", "a body from a superclass that became an interface");
        require(new PlainEntry().isCurrent, "a contract that the superclass fulfils");
        require(new Loops().numbered(["a", "b"]).SequenceEqual(["0 a", "1 b"]), "a pattern in a collection for");
    }

    private static void KeepErasedGenerics(Action<bool, string> require)
    {
        var theme = new ThemeData(adaptations: [new Wide()], extensions: [new Metrics(2)]);
        require(theme.extension<Metrics>()?.size == 2, "a theme extension");
        require(theme.getAdaptation<string>() is Wide && theme.getAdaptation<long>() is null, "an adaptation");
        require(ThemeData.lerp(new Metrics(2), new Metrics(4), 0.5) is Metrics { size: 3 }, "lerp of theme extensions");
        List<object> keys = [new ValueKey<long>(1), new PageStorageKey<long>(2), new PageStorageKey<string>("a")];
        require(new PageStorageBucket()._allKeys(keys).SequenceEqual(keys.Skip(1)), "`is PageStorageKey` of any type");
    }

    private static T Wait<T>(Future<T> future) => future.GetAwaiter().GetResult();

    private static void Wait(Future future) => future.GetAwaiter().GetResult();

    private sealed class Wide : Adaptation<string>;

    private sealed class Metrics(double size) : ThemeExtension<Metrics>
    {
        public double size { get; } = size;

        public override ThemeExtension<Metrics> copyWith() => this;

        public override ThemeExtension<Metrics> lerp(ThemeExtension<Metrics>? other, double t) =>
            new Metrics(size + ((((Metrics?)other)?.size ?? size) - size) * t);
    }
}
