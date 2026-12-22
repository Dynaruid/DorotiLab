// Compiled together with the translation of flutter/lib/null_semantics.dart.
using System;

namespace CompilerNullSemanticsFixture.Framework;

public static class NullSemanticsChecks
{
    public static void Run(Action<bool, string> require)
    {
        var probe = new NullSemanticsProbe();

        require(probe.requiredInt(0) == 0 && Throws(() => probe.requiredInt(null)), "requiredInt");
        require(!probe.requiredBool(false) && Throws(() => probe.requiredBool(null)), "requiredBool");
        require(probe.requiredString("present") == "present" && Throws(() => probe.requiredString(null)), "requiredString");
        require(probe.requiredGeneric("generic") == "generic", "requiredGeneric");
        require(Throws(() => probe.requiredGeneric<string>(null)), "requiredGeneric, null");
        require((string)probe.requiredDynamic("dynamic") == "dynamic", "requiredDynamic");
        require(Throws(() => probe.requiredDynamic(null!)), "requiredDynamic, null");
        require(probe.defaulted() == 7 && probe.defaulted(8) == 8, "defaulted");
        require(probe.defaultBuilder()() == 7, "a closure captures the default of its parameter");
        var delayed = probe.delayed(null);
        require(Throws(() => delayed()), "an assertion in a closure waits for its call");
    }

    private static bool Throws(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (NullReferenceException exception) when (exception.Message == "A required value was null.")
        {
            return true;
        }
    }
}
