// Compiled together with the translation of flutter/lib/parts.dart, its two parts, parts_defs.dart
// and parts_use.dart. The answers are those that `dart run` prints for the same calls.
using System;
using System.Globalization;

namespace CompilerPartsFixture.Framework;

// What the parts declare at their top level stands in the class of their library.
using static Parts_useLibrary;
using static PartsLibrary;

public static class PartsChecks
{
    public static void Run(Action<bool, string> require)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        void Equal(string name, object actual, object expected)
        {
            var wanted = expected is int number ? (long)number : expected;
            require(Equals(actual, wanted), $"{name}: {actual}, expected {wanted}");
        }

        Equal("callsA", callsA(), 223);
        Equal("readsA", readsA(), 41);
        Equal("writesA", writesA(), 7);
        Equal("accessorsA", accessorsA(), 7);
        Equal("tearOffA", tearOffA(), 223);
        Equal("defaultsA", defaultsA(), 32);
        Equal("genericA", genericA(), 5);
        Equal("inClosureA", inClosureA(), 44);
        Equal("inTextA", inTextA(), "20 21");
        Equal("typesA", typesA(), 16);
        Equal("enumsA", enumsA(), 3);
        Equal("aliasesA", aliasesA(), 21);
        Equal("extensionsA", extensionsA(), 8);
        Equal("inheritsA", inheritsA(), 28);
        Equal("isA", isA(makeA()) && !isA(1L), true);
        Equal("castA", castA(makeA()), 11);
        Equal("privateMemberA", privateMemberA(), 12);
        Equal("splitAccessor", splitAccessor(), 21);
        Equal("usesNested", usesNested(), 152);
        Equal("nestedBoxes", nestedBoxes(), 9);
        Equal("chained", chained(), 309);
        Equal("prefixedInPart", prefixedInPart(), 238);
        Equal("sameNameInPart", sameNameInPart(), 97);
        Equal("aUsesMain", aUsesMain(), 15);
        Equal("aWritesMain", aWritesMain(), 5);
        Equal("aTypesMain", aTypesMain(), 113);
        Equal("aDefault", aDefault(), 46);
        Equal("aChild", aChild(), 132);
        Equal("aChildOuter", aChildOuter(), 80);
        Equal("aUsesB", aUsesB(), 63);
        Equal("bUsesA", bUsesA(), 246);
        Equal("bWritesA", bWritesA(), 16);
        Equal("bUser", bUser(), 26);
        Equal("bPrefixed", bPrefixed(), 173);
        Equal("bPrefixedDefault", bPrefixedDefault(), 65);
        Equal("bSameName", bSameName(), 27);
        Equal("usesFunctions", usesFunctions(), 416);
        Equal("usesConstants", usesConstants(), 63);
        Equal("usesTypes", usesTypes(), 16);
        Equal("usesTearOff", usesTearOff(), 403);

        // The other library keeps its own private names.
        Equal("outsideAdd", Parts_defsLibrary.outsideAdd(1), 3);
        Equal("public names", aConst + new AShape(3).sides + 2L.aDoubled(), 28);
    }
}
