// Compiled together with the translation of flutter/lib/interop.dart.
using System;
using Doroti.Runtime;

namespace CompilerInteropFixture.Framework;

public static class InteropChecks
{
    public static void Run(Action<bool, string> require)
    {
        var probe = new RuntimeInteropProbe();

        require(Math.Abs(probe.curve(1) - 3.98306363839769) < 1e-14, "curve");
        // The sequence of a seed is not Dart's, only its repetition.
        require(probe.seeded(5) == probe.seeded(5) && probe.seeded(5) is >= 0 and < 1, "seeded");
        require(probe.delay() == Duration.Create(milliseconds: 3), "delay");
        require(probe.filePath("a/b") == "a/b", "filePath");
    }
}
