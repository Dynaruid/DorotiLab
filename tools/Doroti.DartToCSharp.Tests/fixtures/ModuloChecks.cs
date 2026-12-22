// Compiled together with the translation of flutter/lib/modulo.dart. The floating-point answers
// and those of indexed, property and the custom operators were printed by the Dart SDK.
using System;
using System.Numerics;
using Doroti.Runtime;

namespace CompilerModuloFixture.Framework;

public static class ModuloChecks
{
    public static void Run(Action<bool, string> require)
    {
        var probe = new ModuloProbe();

        foreach (
            var (a, b) in new (long, long)[]
            {
                (-5, 3),
                (-5, -3),
                (5, -3),
                (5, 3),
                (-6, 3),
                (0, -3),
                (long.MinValue, -1),
                (long.MinValue, 3),
                (long.MinValue, long.MinValue),
                (-1, long.MinValue),
                (long.MaxValue, long.MinValue),
                (long.MaxValue, 97),
            }
        )
        {
            var remainder = (BigInteger)a % b;
            var expected = (long)(remainder < 0 ? remainder + BigInteger.Abs(b) : remainder);
            require(probe.integer(a, b) == expected, $"{a} % {b}");
            require(probe.compound(a, b) == expected, $"{a} %= {b}");
        }
        require(DartNumeric.Modulo(int.MinValue, -1) == 0, "the smallest 32-bit integer");
        try
        {
            probe.integer(1, 0);
            require(false, "a zero divisor is an error");
        }
        catch (DivideByZeroException) { }

        foreach (
            var (a, b, expected) in new (double, double, double)[]
            {
                (-5, 3, 1),
                (-5, -3, 1),
                (5, -3, 2),
                (-6, 3, 0),
                (-0.0, 3, 0),
                (5.5, 3, 2.5),
                (-5.5, 3, 0.5),
                (-5.5, -3, 0.5),
                (5, 0, double.NaN),
                (5, -0.0, double.NaN),
                (double.PositiveInfinity, 3, double.NaN),
                (double.NegativeInfinity, 3, double.NaN),
                (5, double.PositiveInfinity, 5),
                (-5, double.PositiveInfinity, double.PositiveInfinity),
                (-5, double.NegativeInfinity, double.PositiveInfinity),
                (double.NaN, 3, double.NaN),
                (3, double.NaN, double.NaN),
                (-double.Epsilon, 3, 3),
            }
        )
        {
            var actual = probe.floating(a, b);
            require(
                double.IsNaN(expected)
                    ? double.IsNaN(actual)
                    // A negative zero is a different answer.
                    : BitConverter.DoubleToInt64Bits(actual) == BitConverter.DoubleToInt64Bits(expected),
                $"{a} % {b}: {actual}, expected {expected}"
            );
        }

        require(probe.constant() == 1 && probe.mixed(-5, 3) == 1 && probe.number(-5, 3) == 1, "constant, mixed, number");
        require((object)probe.dynamicNumber(-5L, 3L) is 1L, "a dynamic modulo of integers is an integer");
        require((object)probe.dynamicNumber(-5.5, 3L) is 0.5, "a dynamic modulo of mixed numbers");
        require((object)DartNumeric.Modulo((object)-5L, (object)3L) is 1L, "a boxed modulo of integers is an integer");
        require(probe.compoundValue(-5, 3) == 11, "the value of an assignment is the stored one");
        require(probe.nested(-5, 8, 3) == 1, "nested");
        require(probe.staticCompound() == 1, "staticCompound");
        require(probe.cascade() == 1 && probe.cascadeIndex() == 1, "cascades");
        require(probe.nullableProperty(null) is null, "a null receiver skips the assignment");
        require(probe.nullableProperty(new ModuloCell()) == 1, "nullableProperty");
        require(probe.asyncCompound().asTask().GetAwaiter().GetResult() == 1, "asyncCompound");
        // The digits count the evaluations of the target, index, getter, setter and divisor.
        require(probe.indexed() == 11111, "indexed");
        require(probe.property() == 1111, "property");
        require(probe.custom() == 101 && probe.customCompound() == 101, "a custom operator");
        require(probe.dynamicCustom() == 101 && probe.dynamicCustomCompound() == 101, "a dynamic custom operator");
    }
}
