// Compiled together with the translation of flutter/lib/equality.dart.
using System;
using System.Collections.Generic;
using Doroti.Runtime;
using Doroti.Ui;

namespace CompilerEqualityFixture.Framework;

public static class EqualityChecks
{
    public static void Run(Action<bool, string> require)
    {
        var probe = new EqualityProbe();

        // The answers Dart gives.
        require(probe.enums(Shade.dark, Shade.dark) && !probe.enums(Shade.dark, Shade.light), "enums");
        require(probe.nullableEnums(null, Shade.light) && !probe.nullableEnums(null, null), "nullableEnums");
        require(probe.enhancedEnums(Level.high, Level.high) && !probe.enhancedEnums(Level.low, null), "enhancedEnums");
        require(probe.enumConstant(Shade.dark) && !probe.enumConstant(Shade.light), "enumConstant");
        require(probe.uiEnums(Clip.none, Clip.none) && !probe.uiEnums(Clip.none, null), "uiEnums");
        require(probe.uiEnumConstant(Clip.hardEdge) && !probe.uiEnumConstant(Clip.none), "uiEnumConstant");
        require(probe.ints(3, 3) && !probe.ints(0, null), "ints");
        require(probe.doubles(0.5, 0.5) && !probe.doubles(double.NaN, double.NaN), "doubles");
        require(probe.mixedNumbers(1, 1.0) && !probe.mixedNumbers(1, 1.5), "mixedNumbers");
        require(probe.strings("ab", string.Concat("a", "b")) && !probe.strings("", null), "strings");
        require(probe.offsets(new Offset(1, 2), new Offset(1, 2)) && !probe.offsets(Offset.zero, null), "offsets");
        require(probe.rects(null, Rect.zero) && !probe.rects(Rect.zero, Rect.zero), "rects");
        require(probe.weights(FontWeight.w400, FontWeight.w400) && !probe.weights(FontWeight.w400, FontWeight.w700), "weights");
        require(probe.cascade(Shade.dark, Shade.dark, true) && !probe.cascade(Shade.dark, Shade.light, true), "cascade");
        require(probe.generics(Shade.dark, Shade.dark) && !probe.generics("a", "b"), "generics");
        require(probe.generics(new Item(1), new Item(1)), "generics use the class's own ==");
        require(probe.nullableGenerics<string>(null, null) && !probe.nullableGenerics("a", null), "nullableGenerics");
        require(probe.sizes(new Size(1, 2), new Size(1, 2)) && !probe.sizes(Size.zero, null), "sizes");
        require(probe.items(new Item(1), new Item(1)) && !probe.items(new Item(1), new Item(2)), "items");
        require(probe.objects(1L, 1L) && !probe.objects(1L, "1"), "objects");
        require(probe.objectAndEnum(Shade.dark, Shade.dark) && !probe.objectAndEnum(null, Shade.light), "objectAndEnum");
        require(probe.records((1, 2), (1, 2)) && !probe.records((1, 2), (2, 1)), "records");
        require(!probe.lists(new List<long> { 1 }, new List<long> { 1 }), "lists");
        require(probe.unrelated(Offset.zero, Size.zero) && !probe.unrelated(null, null), "unrelated");
        require(probe.button(1) == "first" && probe.button(2) == "second" && probe.button(3) == "other", "button");
        require(probe.eitherButton(2) == "known" && probe.eitherButton(null) == "null" && probe.eitherButton(3) == "other", "eitherButton");
        require(probe.lifecycle(AppLifecycleState.hidden) == "away" && probe.lifecycle(null) == "null", "lifecycle");
        require(probe.weightName(FontWeight.w700) == "bold" && probe.weightName(FontWeight.w500) == "other", "weightName");
        require(probe.anyValue(1L) == "first" && probe.anyValue(Shade.dark) == "dark" && probe.anyValue(null) == "other", "anyValue");
        require(probe.pair(1, 2L) == "both" && probe.pair(1, "2") == "other", "pair");

        // Comparing values must not put them on the heap.
        Compare(probe);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            Compare(probe);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        require(allocated == 0, $"value comparisons allocated {allocated} bytes in 1000 rounds");
    }

    private static void Compare(EqualityProbe probe)
    {
        probe.enums(Shade.dark, Shade.light);
        probe.nullableEnums(Shade.dark, null);
        probe.uiEnums(Clip.none, Clip.hardEdge);
        probe.offsets(Offset.zero, Offset.zero);
        probe.rects(Rect.zero, Rect.zero);
        probe.weights(FontWeight.w400, FontWeight.w700);
        probe.generics(Shade.dark, Shade.light);
        probe.button(2);
        probe.eitherButton(2);
        probe.lifecycle(AppLifecycleState.paused);
        probe.weightName(FontWeight.w700);
    }
}
