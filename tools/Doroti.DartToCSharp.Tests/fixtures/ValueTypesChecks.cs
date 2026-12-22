// Compiled together with the translation of flutter/lib/value_types.dart.
using System;
using System.Linq;
using Doroti.Ui;

namespace CompilerValueTypesFixture.Framework;

// Stands for the enum of a library that is not selected.
public enum Shade
{
    light,
    dark,
}

public static class ValueTypesChecks
{
    public static void Run(Action<bool, string> require)
    {
        var probe = new ValueTypesProbe();

        require(probe.area() == 6 && probe.area(new Size(1, 4)) == 4, "a class default");
        require(probe.widthOr(null, 5) == 5 && probe.widthOr(new Size(1, 4), 5) == 1, "a nullable class");
        require(probe.weight() == 4 && probe.weight(FontWeight.w100) == 0, "the index of a struct");
        require(probe.weightOrNull(null) is null && probe.weightOrNull(FontWeight.w300) == 2, "the index of a nullable struct");
        require(probe.cap() == "round" && probe.cap(StrokeCap.butt) == "butt" && probe.capIndex(StrokeCap.square) == 2, "a Doroti.Ui enum");
        require(probe.shade() == "dark" && probe.shade(Shade.light) == "light" && probe.shadeIndex(Shade.dark) == 1, "an enum that is not selected");
        require(probe.sameShade(Shade.dark, Shade.dark) && !probe.sameShade(Shade.light, null), "its comparison");
        // A constant default needs no nullable parameter.
        require(ParameterType("cap") == typeof(StrokeCap) && ParameterType("shade") == typeof(Shade), "an enum parameter stays an enum");

        require(probe.position(new Box(new Offset(3, 4), null)) == 3, "position");
        require(probe.position(new Box(null, null)) == -1, "position, null");
        require(probe.position("other") == -2, "position, another type");
        require(probe.checkedPosition(new Box(new Offset(3, 4), null)) == 3, "checkedPosition");
        require(probe.checkedPosition(new Box(null, null)) == -2, "checkedPosition, null");
        require(probe.checkedLabel(new Box(null, "a")) == "a" && probe.checkedLabel(new Box(null, null)) == "none", "checkedLabel");

        var offset = new Offset(1, 2);
        probe.echo(offset);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 1000; index++)
        {
            offset = probe.echo(offset);
        }
        require(GC.GetAllocatedBytesForCurrentThread() - before < 1000, "returning a struct does not box it");
    }

    private static Type ParameterType(string method) =>
        typeof(ValueTypesProbe).GetMethod(method)!.GetParameters().Single().ParameterType;
}
