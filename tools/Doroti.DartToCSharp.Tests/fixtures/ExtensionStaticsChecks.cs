// Compiled together with the translation of flutter/lib/extension_statics.dart and
// extension_statics_defs.dart. The answers are those that `dart run` prints for the same calls.
using System;
using System.Globalization;

namespace CompilerExtensionStaticsFixture.Framework;

using static Extension_staticsLibrary;

public static class ExtensionStaticsChecks
{
    public static void Run(Action<bool, string> require)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        void Equal(string name, object actual, object expected)
        {
            var wanted = expected is int number ? (long)number : expected;
            require(Equals(actual, wanted), $"{name}: {actual}, expected {wanted}");
        }

        Equal("constRead", constRead(), 1000);
        Equal("constText", constText(), "m1000");
        Equal("constObject", constObject(), 7);
        Equal("constEnum", constEnum(), 1);
        Equal("constOfConst", constOfConst(), 2000);
        Equal("constInList", constInList(), 2000);
        Equal("constInDefault", constInDefault(), 1007);
        Equal("constInSwitch", constInSwitch(1000) * 10 + constInSwitch(1), 10);
        Equal(
            "constInSwitchExpression",
            constInSwitchExpression(1000) * 10 + constInSwitchExpression(1),
            10
        );
        Equal("fieldAssigned", fieldAssigned(), 7);
        Equal("fieldList", fieldList(), 3);
        Equal("fieldOfLaterField", fieldOfLaterField(), 1004);
        Equal("fieldNullable", fieldNullable(), 5);
        Equal("fieldPrivate", fieldPrivate(), 10);
        Equal("getterRead", getterRead(), 6);
        Equal("setterWritten", setterWritten(), 7);
        Equal("methodCall", methodCall(), 3000);
        Equal("methodBlock", methodBlock(), 3);
        Equal("methodPrivate", methodPrivate(), 21);
        Equal("methodGeneric", methodGeneric(), "ad");
        Equal("methodDefaults", methodDefaults(), 2009);
        Equal("methodOfStatics", methodOfStatics(), 3);
        Equal("methodTearOff", methodTearOff(), 4000);
        Equal("instanceCalls", instanceCalls(), 6017);
        Equal("instanceNext", instanceNext(), 11);
        Equal("instanceStored", instanceStored(), 10);
        Equal("unnamed", unnamed(), 9);
        Equal("private", @private(), 3.0);
        Equal("onEnum", onEnum(), 11);
        Equal("imported", imported(), 11);
        Equal("importedSameName", importedSameName(), "ftmft");
        Equal("importedAssigned", importedAssigned(), 15);
        Equal("prefixed", prefixed(), 6);
        Equal("prefixedAssigned", prefixedAssigned(), 21);
        Equal("prefixedTearOff", prefixedTearOff(), 2);
        Equal("inClass", inClass(), 6001);

        // The static members stand in the class that has the extension methods.
        Equal("perKilo", MetersExtension.perKilo, 1000);
        Equal("fromKilo", MetersExtension.fromKilo(2) + 3000L.toKilo(), 2003);
        Equal("other library", FeetExtension.unit + FeetExtension.toYards(6), "ft2");
        MetersExtension.doubled = 8;
        Equal("accessors", MetersExtension.count + MetersExtension.doubled, 12);
        MetersExtension.count = 0;
    }
}
