// Compiled together with the translation of flutter/lib/same_names_use.dart. The answers are those
// that `dart run` prints for the same calls.
using System;
using System.Globalization;

namespace CompilerSameNamesFixture.Framework;

using static Same_names_defsLibrary;
using static Same_names_useLibrary;

// The library that is imported but not selected.
public static class Selection_same_names_externalLibrary
{
    public static long shared = 80;
}

public static class SameNamesChecks
{
    public static void Run(Action<bool, string> require)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        void Equal(string name, object actual, object expected)
        {
            var wanted = expected is int number ? (long)number : expected;
            require(Equals(actual, wanted), $"{name}: {actual}, expected {wanted}");
        }

        Equal("defsSum", defsSum(), 45);
        Equal("ownRead", ownRead(), 10);
        Equal("ownInOthers", ownInOthers(), 20);
        Equal("ownInList", ownInList(), 30);
        Equal("ownInText", ownInText(), "10 11");
        Equal("ownInClosure", ownInClosure(), 20);
        Equal("ownDefault", ownDefault(), 10);
        Equal("ownFunction", ownFunction(), 80);
        Equal("ownAssigned", ownAssigned(), 34);
        Equal("ownAccessors", ownAccessors(), 53);
        Equal("inPart", inPart(), 70);
        Equal("unselected", unselected(), 80);
        Equal("staticRead", staticRead(), 300);
        Equal("staticInitialized", staticInitialized(), 201);
        Equal("staticInClosure", staticInClosure(), 200);
        Equal("staticDefault", staticDefault(), 100);
        Equal("staticOfStatic", staticOfStatic(), 100);
        Equal("staticAssigned", staticAssigned(), 16);
        Equal("fieldAssigned", fieldAssigned(), 7);
        Equal("fieldsAssigned", fieldsAssigned(), 1216);
        Equal("fieldInClosure", fieldInClosure(), 2);
        Equal("mixedRead", mixedRead(), 1100);
        Equal("mixedLocal", mixedLocal(), 45);
        Equal("mixedDefault", mixedDefault(), 1);
        Equal("writtenOverInherited", writtenOverInherited(), 71);
        Equal("writtenDefaults", writtenDefaults(), 1700);
        Equal("inheritedDefaults", inheritedDefaults(), 73);
        Equal("inheritedDefaultsTwice", inheritedDefaultsTwice(), 8073);
        Equal("factoryDefaults", factoryDefaults(), 181);
        Equal("redirectedDefault", redirectedDefault(), 92);
        Equal("enumDefault", enumDefault(), 95);
        Equal("extensionDefault", extensionDefault(), 14);

        mixedAssign();
        Equal("defsBorder", defsBorder(), 23);
        Equal("defsSum", defsSum(), 65);
    }
}
