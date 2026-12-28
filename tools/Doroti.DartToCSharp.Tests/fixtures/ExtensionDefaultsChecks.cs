// Compiled together with the translation of flutter/lib/extension_defaults.dart. The answers are
// those that `dart run` prints for the same calls.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Doroti.Runtime;

namespace CompilerExtensionDefaultsFixture.Framework;

public static class ExtensionDefaultsChecks
{
    public static void Run(Action<bool, string> require)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        void Equal(string name, object actual, object expected)
        {
            var wanted = expected is int number ? (long)number : expected;
            require(Equals(actual, wanted), $"{name}: {actual}, expected {wanted}");
        }

        const long one = 1;
        Equal("waitBlock", one.waitBlock(), 2);
        Equal("waitArrow", one.waitArrow(), 2);
        Equal("waitTopBlock", one.waitTopBlock(), 4);
        Equal("waitTopArrow", one.waitTopArrow(), 4);
        Equal("staticBlock", one.staticBlock(), 41);
        Equal("staticArrow", one.staticArrow(), 41);
        Equal("createdBlock", one.createdBlock(), 3);
        Equal("createdArrow", one.createdArrow(), 3);
        Equal("listBlock", one.listBlock(), 3);
        Equal("listArrow", one.listArrow(), 3);
        Equal("typedListArrow", one.typedListArrow(), 4);
        Equal("mapBlock", one.mapBlock(), 1);
        Equal("mapArrow", one.mapArrow(), 1);
        Equal("nameBlock", one.nameBlock(), "1n");
        Equal("nameArrow", one.nameArrow(), "1n");
        Equal("nullableBlock", one.nullableBlock(), 2);
        Equal("nullableArrow", one.nullableArrow(), 2);
        Equal("literal", one.literal(), "1z21.51");
        Equal("absent", one.absent(), -1);
        Equal("assigned", one.assigned(), 3);
        Equal("callbackBlock", one.callbackBlock(), 7);
        Equal("callbackArrow", one.callbackArrow(), 5);
        Equal("callbackHidden", one.callbackHidden(), 10);
        Equal("replaced", one.replaced(), 3);
        Equal("Side.callbackHidden", Side.right.callbackHidden(), 10);
        Equal("Side.replaced", Side.right.replaced(), 3);
        Equal("several", one.several(100), 147);
        Equal("useUnnamed", Extension_defaultsLibrary.useUnnamed(), 40);

        // An argument is used as it is.
        Duration nine = Duration.Create(seconds: 9);
        var pt = new Pt(30);
        var map = new DartMap<string, long> { ["a"] = 1 };
        object[] given =
        [
            one.waitBlock(d: nine),
            one.waitArrow(d: nine),
            one.waitTopBlock(nine),
            one.waitTopArrow(nine),
            one.staticBlock(p: pt),
            one.staticArrow(p: pt),
            one.createdBlock(p: pt),
            one.createdArrow(p: pt),
            one.listBlock([1]),
            one.listArrow([1]),
            one.typedListArrow([1]),
            one.mapBlock(m: map),
            one.mapArrow(m: map),
            one.nameBlock(name: "g"),
            one.nameArrow(name: "g"),
            one.nullableBlock(p: pt),
            one.nullableArrow(p: pt),
            one.absent(p: pt),
            one.assigned(p: pt),
            one.callbackBlock(p: pt),
            one.callbackArrow(p: pt),
            one.callbackHidden(p: pt),
            one.several(100, p: pt, value: pt, k: 2),
        ];
        require(
            string.Join(", ", given)
                == "10, 10, 10, 10, 31, 31, 31, 31, 2, 2, 2, 2, 2, 1g, 1g, 30, 30, 30, 31, 63, 33, 38, 163",
            "given arguments: " + string.Join(", ", given)
        );
    }
}
