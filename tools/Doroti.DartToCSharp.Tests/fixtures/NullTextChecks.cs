// Compiled together with the translation of flutter/lib/null_text.dart. The texts are those that
// `dart run` prints for the same calls.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Doroti.Runtime;
using static CompilerNullTextFixture.Framework.Null_textLibrary;

namespace CompilerNullTextFixture.Framework;

public static class NullTextChecks
{
    public static void Run(Action<bool, string> require)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        void Equal(object? actual, object? expected, string name) =>
            require(
                Equals(actual, expected),
                $"{name}: {actual ?? "<null>"}, expected {expected ?? "<null>"}"
            );

        // With null, then with a value.
        void Texts(string name, Func<string?, string> call, string withNull, string withX)
        {
            Equal(call(null), withNull, name + "(null)");
            Equal(call("x"), withX, name + "(x)");
        }
        void Numbers(string name, Func<long?, object?> call, object? withNull, object? with5)
        {
            Equal(call(null), withNull, name + "(null)");
            Equal(call(5), with5, name + "(5)");
        }

        Texts("ofString", ofString, "anull!", "ax!");
        Texts("ofAlias", ofAlias, "anull!", "ax!");
        Texts("ofGeneric", ofGeneric<string?>, "anull!", "ax!");
        Texts("ofNullableGeneric", ofNullableGeneric<string>, "anull!", "ax!");
        Texts("ofObject", ofObject, "anull!", "ax!");
        Texts("ofDynamic", v => ofDynamic(v!), "anull!", "ax!");
        Texts("ofFutureOr", v => ofFutureOr(v!), "anull!", "ax!");
        Texts("ofMember", v => ofMember(new Named(v)), "anull!", "ax!");
        Texts("ofChain", v => ofChain(new Named("q", new Named(v))), "anull!", "ax!");
        Equal(ofChain(null) + ofChain(new Named("q")), "anull!anull!", "ofChain without a next");
        Texts("ofCall", v => ofCall(() => v), "anull!", "ax!");
        Texts(
            "ofConditional",
            v => ofConditional(v, true) + ofConditional(v, false),
            "anull!anull!",
            "ax!anull!"
        );
        Texts("ofCast", ofCast, "anull!", "ax!");
        Texts("ofBoth", v => ofBoth(null, v) + ofBoth(v, "w"), "anull!aw!", "ax!ax!");
        Texts("ofNested", ofNested, "abnull!", "abx!");
        Texts("ofAdjacent", ofAdjacent, "anullbnull", "axbx");
        Texts("ofBraces", ofBraces, "{null}", "{x}");
        Texts("ofLines", v => ofLines(v, null), "null:\n\"null\"", "x:\n\"null\"");
        Texts("ofAssignment", ofAssignment, "anull!null", "ax!x");
        Texts("ofClosure", v => ofClosure([v]), "<null>", "<x>");
        Texts(
            "ofTop",
            v =>
            {
                topLabel = v;
                return ofTop();
            },
            "anull!",
            "ax!"
        );
        Numbers("ofInt", ofInt, "anull!", "a5!");
        Numbers("ofGeneric<int?>", ofGeneric, "anull!", "a5!");
        Numbers(
            "ofAwait",
            v => ofAwait(Future<long?>.value(v)).GetAwaiter().GetResult(),
            "anull!",
            "a5!"
        );
        Equal(ofDouble(null) + ofDouble(2.5), "anull!a2.5!", "ofDouble");
        Equal(ofBool(null), "anull!", "ofBool");
        Equal(ofEnum(null), "anull!", "ofEnum");
        Equal(ofList(null), "anull!", "ofList");
        Equal(ofDuration(null), "anull!", "ofDuration");
        Equal(ofLookup(new() { ["a"] = 1 }, "a") + ofLookup(new(), "a"), "a1!anull!", "ofLookup");
        Equal(ofLiteral(), "anull!", "ofLiteral");
        Equal(ofSwitch(1) + ofSwitch(2), "aone!anull!", "ofSwitch");

        Texts("Named.toString", v => new Named(v).ToString(), "Named(null)", "Named(x)");
        Texts("Named.own", v => new Named(v).own(), "null null null null", "x x X null");
        Texts("Holder.text", v => new Holder<string?>(v).text(), "anull null!", "ax null!");
        Texts("Holder.called", v => new Holder<string?>(v).called(), "null", "x");
        Equal(new Holder<string>("x").calledOther(), "null", "Holder.calledOther");
        Numbers("Holder<int?>.text", v => new Holder<long?>(v).text(), "anull null!", "a5 null!");
        Numbers(
            "Kept.numberText",
            v => new Kept<string, long?>("k", v).numberText(),
            "anull!null",
            "a5!5"
        );

        Texts("calledObject", calledObject, "null", "x");
        Texts("calledString", calledString, "null", "x");
        Texts("calledDynamic", v => calledDynamic(v!), "null", "x");
        Texts("calledGeneric", calledGeneric<string?>, "null", "x");
        Numbers("calledInt", calledInt, "null", "5");
        Numbers("calledGeneric<int?>", calledGeneric, "null", "5");
        Numbers("calledLength", v => calledLength(v), 4L, 1L);
        Numbers("calledAware", calledAware, null, "5");
        Numbers("calledAwareText", calledAwareText, "anull!", "a5!");
        Equal(
            calledMember(new Named("a")) + calledMember(new Named("a", new Named("b"))),
            "nullNamed(b)",
            "calledMember"
        );

        Texts("buffered", buffered, "<null-null\n\n1x\n", "<x-x\n\n1x\n");

        Texts("joinedStrings", v => joinedStrings([v, "a", null]), "null,a,null", "x,a,null");
        Texts("joinedGeneric", v => joinedGeneric<string?>([v, "a"]), "null-a", "x-a");
        Texts("joinedDynamic", v => joinedDynamic([v!, 1L, null!]), "null-1-null", "x-1-null");
        Texts("joinedMapped", v => joinedMapped([new Named(v), new Named("b")]), "null|b", "x|b");
        Numbers("joinedInts", v => joinedInts([v, 1]), "null, 1", "5, 1");

        Texts("plainPromoted", plainPromoted, "none", "ax!");
        Texts("plainPromotedGeneric", plainPromotedGeneric<string?>, "none", "ax!");
        Texts("plainCoalesced", plainCoalesced, "ax!", "ax!");
        Numbers("plainCalledPromoted", plainCalledPromoted, "none", "5");
        var kept = new Kept<string, long?>("k", 1);
        Equal(
            string.Join(
                " ",
                plainString("s"),
                plainInt(1),
                plainAsserted("s"),
                plainCalled("s"),
                plainJoined(["a", "b"]),
                plainJoinedInts([1, 2]),
                kept.plainText(),
                kept.plainCalled()
            ),
            "as! a1! as! s a,b 1,2 ak! k",
            "values that cannot be null"
        );
    }
}
