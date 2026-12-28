// Compiled together with the translation of flutter/lib/exposed_types.dart and
// exposed_types_use.dart. The answers are those that `dart run` prints for the same calls.
using System;
using System.Globalization;

namespace CompilerExposedTypesFixture.Framework;

using static Exposed_types_useLibrary;
using static Exposed_typesLibrary;

public static class ExposedTypesChecks
{
    public static void Run(Action<bool, string> require)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        void Equal(string name, object actual, object expected)
        {
            var wanted = expected is int number ? (long)number : expected;
            require(Equals(actual, wanted), $"{name}: {actual}, expected {wanted}");
        }

        Equal("inside", inside(), 352);
        Equal("sets", sets(), 25);
        Equal("renamedSetters", renamedSetters(), 14);
        Equal("awaits", awaits().GetAwaiter().GetResult(), 27);
        Equal("outside", outside(), 165);
        Equal("prefixed", prefixed(), 19);
        Equal("passes", passes(), 4);

        // A declaration that Dart shows to other libraries is public here too.
        foreach (
            var name in new[]
            {
                "takes",
                "gives",
                "variable",
                "listed",
                "getter",
                "setter",
                "calls",
                "callsAlias",
                "takesNullable",
                "later",
                "takesNamed",
                "bounded",
                "outer",
                "pair",
            }
        )
        {
            var members = typeof(Exposed_typesLibrary).GetMember(name);
            require(members.Length == 1, $"{name}: {members.Length} public members");
        }
        require(typeof(PublicOp).IsPublic, "PublicOp is not public");
        require(typeof(OnPrivateExtension).GetMethod("doubled") is not null, "doubled is hidden");
    }
}
