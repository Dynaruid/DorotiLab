// Compiled together with the translation of flutter/lib/prefixed_names.dart. The answers are those
// that `dart run` prints for the same calls.
using System;
using System.Globalization;
using Doroti.Runtime;

namespace CompilerPrefixedNamesFixture.Framework;

using static Prefixed_namesLibrary;

public static class PrefixedNamesChecks
{
    public static void Run(Action<bool, string> require)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        void Equal(string name, object actual, object expected)
        {
            var wanted = expected is int number ? (long)number : expected;
            require(Equals(actual, wanted), $"{name}: {actual}, expected {wanted}");
        }

        Equal("staticField", staticField(), 3);
        Equal("staticAssigned", staticAssigned(), 7);
        Equal("staticCall", staticCall(), 8);
        Equal("staticGetter", staticGetter(), 5);
        Equal("staticOfOthers", staticOfOthers(), 10);
        Equal("staticOfGeneric", staticOfGeneric(), 19);
        Equal("staticTearOff", staticTearOff(), 4);

        Equal("topVariable", topVariable(), 101);
        Equal("topAssigned", topAssigned(), 5);
        Equal("topCall", topCall(), 3);
        Equal("topCallNamed", topCallNamed(), 12);
        Equal("topCallGeneric", topCallGeneric(), "st");
        Equal("topTearOff", topTearOff(), 5);
        Equal("topConstant", topConstant(), 2);
        Equal("topRenamed", topRenamed(), 21);
        Equal("topSameNames", topSameNames(), 115);

        Equal("enumValue", enumValue(), Plainest.big);
        Equal("enumIndex", enumIndex(), 1);
        Equal("enumName", enumName(), "big");
        Equal("enumValues", enumValues(), 2);
        Equal("enumValuesLast", enumValuesLast(), 1);
        Equal("enumLoop", enumLoop(), 3);
        Equal("enumCase", enumCase(Plainest.small), 1);
        Equal("enumCase", enumCase(Plainest.big), 2);
        Equal("enumSwitch", enumSwitch(Plainest.small), 1);
        Equal("enumSwitch", enumSwitch(Plainest.big), 2);
        Equal("enumEquals", enumEquals(Plainest.small), true);
        Equal("enumEquals", enumEquals(Plainest.big), false);
        Equal("enumFields", enumFields(), 3);

        Equal("defaultEnum", defaultEnum(), 1);
        Equal("defaultEnumStatic", defaultEnumStatic(), 1);
        Equal("defaultStatic", defaultStatic(), 3);
        Equal("defaultCreated", defaultCreated(), 12);
        Equal("defaultCreatedNamed", defaultCreatedNamed(), 13);
        Equal("defaultTop", defaultTop(), 2);
        Equal("defaultList", defaultList(), 7);
        Equal("defaultFunction", defaultFunction(), 7);
        Equal("defaultText", defaultText(), "p.kDelay1");
        Equal("defaultHidden", defaultHidden(), 4);
        Equal("defaultMembers", defaultMembers(), 19);
        Equal("defaultInherited", defaultInherited(), 7);
        Equal("defaultInheritedTwice", defaultInheritedTwice(), 7);
        Equal("defaultGiven", defaultGiven(), 2);

        Equal("typeEquals", typeEquals(new Foo()), true);
        Equal("typeEquals", typeEquals(1L), false);
        Equal("typeValue", typeValue(), typeof(Foo));
        Equal("typeOfEnum", typeOfEnum(Plainest.big), true);
        Equal("typeOfEnum", typeOfEnum(new Foo()), false);

        Equal("created", created(), 25);
        Equal("createdFactory", createdFactory(), 50);
        Equal("createdGeneric", createdGeneric(), 10);
        Equal("createdTearOff", createdTearOff(), 3);
        Equal("typeTest", typeTest(new Foo()), true);
        Equal("typeTest", typeTest(1L), false);
        Equal("typeCast", typeCast(new Foo(6)), 6);
        Equal("typeArgument", (long)typeArgument().Count, 1);
        Equal("typePattern", typePattern(new Foo(6)), 6);
        Equal("typePattern", typePattern(1L), 0);
        Equal("inherited", inherited(), 21);
        Equal("sdkPrefix", sdkPrefix(), false);
    }
}
