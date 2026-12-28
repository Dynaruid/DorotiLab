// Compiled together with the translation of flutter/lib/extension_shapes.dart. The answers are
// those that `dart run` prints for the same calls.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace CompilerExtensionShapesFixture.Framework;

using static Extension_shapesLibrary;

public static class ExtensionShapesChecks
{
    public static void Run(Action<bool, string> require)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        void Equal(string name, object actual, object expected)
        {
            var wanted = expected is int number ? (long)number : expected;
            require(Equals(actual, wanted), $"{name}: {actual}, expected {wanted}");
        }

        Equal("unnamed", unnamed(), 17);
        Equal("unnamedStatic", unnamedStatic(), 3);
        Equal("unnamedText", unnamedText(), "AB..c");
        Equal("extended", extended(), 58);
        Equal("extendedChild", extendedChild(), 13);
        Equal("memberGenerics", memberGenerics(), 19);
        Equal("extensionGenerics", extensionGenerics(), 20);
        Equal("pairs", pairs(), 7);
        Equal("enumGenerics", enumGenerics(), 5);
        Equal("enumExtension", enumExtension(), 18);
        Equal("explicitFirst", explicitFirst(), "1z");
        Equal("explicitList", explicitList(), 7);
        Equal("explicitMap", explicitMap(), 1);
        Equal("explicitNullable null", explicitNullable(null), -1);
        Equal("explicitNullable", explicitNullable(new List<object> { "a", 1L, "b" }), 2);
        Equal("explicitBound", explicitBound(new List<object> { 1L, "a", 2L }), 2);
        Equal("explicitSubtype", explicitSubtype(), 35);

        // The members of an extension are written as C# extension methods of the same names.
        var point = new Point(1, 2);
        point.shift(1);
        Equal("called from C#", point.both() + 3L.pick("a", "b").Length + 2L.twice(), 10);
    }
}
