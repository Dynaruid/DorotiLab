// Compiled together with the translation of flutter/lib/enum_fields.dart and enum_fields_import.dart.
// The numbers are those that `dart run` prints for the same calls.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CompilerEnumFieldsFixture.Framework;

public static class EnumFieldsChecks
{
    public static void Run(Action<bool, string> require)
    {
        // First of all, so that a value creates everything else.
        require(Themed.strong.style().size == 8 && Themed.strong.style().bold, "field that needs a constant");
        require(ThemedMembers.sizes == 11, "static field that reads a value");
        require(Enum_fieldsLibrary.sameStyle(), "a constant is one object");

        const Size small = Size.small;
        const Size large = Size.large;
        const Size huge = Size.huge;
        Same(small, [1, 4, null, 2, 9, 5, 6, 5, 3, 5, "none 1", 5, 1, "normal"]);
        Same(large, [2, 5, null, 4, 9, 7, 8, 6, 4, 6, "none 2", 6, 2, "big"]);
        Same(huge, [3, 0, "h", 7, 9, 3, 10, 7, 5, 7, "h 3", 7, 3, "big"]);
        void Same(Size size, object?[] expected)
        {
            object?[] actual =
            [
                size.factor(),
                size.extra(),
                size.label(),
                size.twice(),
                size.@fixed(),
                size.total(),
                size.scaled(2),
                size.thisFactor(),
                size.other(large),
                size.useStatics(),
                size.text(),
                Enum_fieldsLibrary.read(size),
                Enum_fieldsLibrary.readNull(size),
                Enum_fieldsLibrary.named(size),
            ];
            Equal(actual, expected, size.ToString());
        }

        void Equal(object?[] actual, object?[] expected, string name)
        {
            var wanted = expected.Select(item => item is int number ? (long)number : item);
            require(actual.SequenceEqual(wanted), $"{name}: {string.Join(", ", actual)}");
        }

        Equal(
            [
                Enum_fieldsLibrary.readNull(null),
                Enum_fieldsLibrary.readPromoted(null),
                Enum_fieldsLibrary.readPromoted(large),
            ],
            [null, -1, 2],
            "null"
        );
        Equal(
            [
                SizeMembers.find(2),
                SizeMembers.find(3),
                SizeMembers.CreateOf(9),
                SizeMembers.CreateOf(4),
                SizeMembers.biggest,
                SizeMembers.count,
                SizeMembers.style.size,
                SizeMembers.style.bold,
            ],
            [large, null, huge, small, huge, 3, 3, true],
            "static members"
        );
        Equal([Enum_fieldsLibrary.assigned(), SizeMembers.counter], [9, 9], "assigned");
        require(Enum_fieldsLibrary.factors().SequenceEqual([1, 2, 3]), "factors");
        Equal(
            [
                Enum_fieldsLibrary.withDefaults(),
                Enum_fieldsLibrary.withDefaults(x: 1, s: huge),
                Enum_fieldsLibrary.withMinus(),
                Enum_fieldsLibrary.withMinus(x: 5),
            ],
            [5, 4, -1, 5],
            "defaults"
        );
        Equal(
            [
                Enum_fieldsLibrary.staticTearOff()(large, huge),
                Enum_fieldsLibrary.factoryTearOff()(6),
                Enum_fieldsLibrary.factoryTearOff()(7),
                RedirectMembers.CreateFirst(),
                Redirect.x.n(),
                Redirect.y.n(),
            ],
            [5, Redirect.y, Redirect.x, Redirect.x, 2, 6],
            "factories and tear-offs"
        );

        SameMode(Mode.on, "1", [1, 2], [1, 103, 40, 43, 1, 6, "first 1", "1", 2]);
        SameMode(Mode.off, "0", [], [1, 101, 40, 43, 1, 6, "off 0", "0", 0]);
        SameMode(Mode.auto, "auto", [7], [40, 141, 40, 43, 40, 45, "auto 40", "auto", 1]);
        void SameMode(Mode mode, string tag, long[] steps, object?[] expected)
        {
            require(mode.tag() == tag && mode.steps().SequenceEqual(steps), $"{mode}: tag and steps");
            Equal(
                [
                    mode.value(),
                    mode.stepsPlus(100),
                    mode.arrowDefaults(),
                    mode.arrowDefaults(by: 1, back: 2, to: Mode.auto),
                    mode.blockDefaults(),
                    mode.blockDefaults(back: 5, more: []),
                    mode.describe(),
                    Enum_fields_importLibrary.tagOf(mode),
                    Enum_fields_importLibrary.steps(mode),
                ],
                expected,
                mode.ToString()
            );
        }

        require(ModeMembers.all.SequenceEqual([Mode.on, Mode.off]), "all");
        Equal(
            [
                ModeMembers.first,
                ModeMembers.alias,
                ModeMembers.sum,
                ModeMembers.stepCount,
                ModeMembers.ratio,
                ModeMembers.none,
                ModeMembers.current,
                ModeMembers.hits,
            ],
            [Mode.on, Mode.on, 42, 2, 0.5, null, Mode.off, 0],
            "static fields that name later ones"
        );
        Equal(
            [
                Enum_fieldsLibrary.change(null),
                ModeMembers.hits,
                Enum_fieldsLibrary.change(Mode.auto),
                ModeMembers.current,
                ModeMembers.reset(),
                ModeMembers.hits,
                ModeMembers.current,
            ],
            [Mode.on, 3, Mode.auto, Mode.auto, 4, 4, Mode.off],
            "change"
        );
        require(
            ModeMembers.pick(mode => mode.value() == 1).SequenceEqual([Mode.on, Mode.off]),
            "pick"
        );
        Equal(
            [
                Level.low.weight(),
                Level.high.plus(4),
                LevelMembers.max(Level.low, Level.high),
                ((Weighted<long>)new LevelInterfaceAdapter(Level.high)).weight,
            ],
            [1, 7, Level.high, 3],
            "field of an interface"
        );
        Equal(
            [
                PlainMembers.main,
                PlainMembers.flip(Plain.a),
                PlainMembers.flip(Plain.b),
                PlainMembers.calls,
            ],
            [Plain.b, Plain.b, Plain.a, 4],
            "only static members"
        );
        Equal(
            [
                Enum_fieldsLibrary.run(Op.add),
                Enum_fieldsLibrary.run(Op.sub),
                Enum_fieldsLibrary.runLater(Op.add),
                Enum_fieldsLibrary.runLater(Op.sub),
            ],
            [8, 2, 8, 4],
            "field that holds a function"
        );
        Equal(
            [Enum_fieldsLibrary.hiddenAbove(1), Enum_fieldsLibrary.hiddenAbove(2)],
            [1.5, 2.5],
            "private enum"
        );
        Equal(
            [
                Enum_fieldsLibrary.numbered(40),
                Enum_fieldsLibrary.numbered(-1),
                Enum_fieldsLibrary.numbered(0),
            ],
            ["big", "minus", "other"],
            "numbered"
        );
        var keys = Enum_fieldsLibrary.asKeys();
        require(
            Enum_fieldsLibrary.top == Mode.on
                && keys.Count == 2
                && keys[Mode.on] == 1
                && keys[Mode.off] == 40,
            "keys"
        );

        Equal(
            [
                Enum_fields_importLibrary.prefixed(),
                Enum_fields_importLibrary.prefixedAssigned(),
                Enum_fields_importLibrary.prefixedFactory(9),
                Enum_fields_importLibrary.prefixedDefault(),
                Enum_fields_importLibrary.tagOf(null),
                Enum_fields_importLibrary.steps("a"),
                Enum_fields_importLibrary.plain(),
            ],
            [8, 5, huge, 2, null, -1, Plain.a],
            "enum of another library"
        );
        SamePair(Pair.one, [small, 0, 1, 1]);
        SamePair(Pair.two, [small, 5, 40, 1]);
        void SamePair(Pair pair, object?[] expected) =>
            Equal(
                [pair.size(), pair.more(), pair.lookup(Mode.on), pair.lookup(Mode.off)],
                expected,
                pair.ToString()
            );
    }
}
