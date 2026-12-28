// Compiled together with the translation of flutter/lib/hash_codes.dart.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace CompilerHashCodesFixture.Framework;

public static class HashCodesChecks
{
    public static void Run(Action<bool, string> require)
    {
        const long big = 5_000_000_001;

        // A number that fits is the hash code; a larger one gives one too instead of an exception.
        foreach (var count in new[] { 0, 5, -5, int.MaxValue, int.MinValue })
        {
            require(new Arrow(count).GetHashCode() == count, $"arrow {count}");
            require(new Block(count).GetHashCode() == count, $"block {count}");
            require(new Inherited(count).GetHashCode() == count, $"inherited {count}");
        }
        foreach (var count in new[] { big, -big, long.MaxValue, long.MinValue })
        {
            require(new HashSet<object> { new Arrow(count) }.Contains(new Arrow(count)), $"arrow {count}");
            require(new HashSet<object> { new Block(count) }.Contains(new Block(count)), $"block {count}");
            require(new HashSet<object> { new Inherited(count) }.Contains(new Inherited(count)), $"inherited {count}");
        }
        require(new Arithmetic(2, 3).GetHashCode() == 65, "arithmetic");
        require(new Arithmetic(big, 3).GetHashCode() == new Arithmetic(big, 3).GetHashCode(), "large arithmetic");

        int Form(long form, long count = 0, long? maybe = null, object? untyped = null) =>
            new Forms(form, count, maybe, untyped!).GetHashCode();
        require(Form(0) == 7, "literal");
        require(Form(1, 5) == 6, "local");
        require(Form(2, 5) == 5 && Form(2, 5, 6) == 6, "null fallback");
        require(Form(3, 5, 6) == 6, "null assertion");
        require(Form(4, 5, 6) == 6, "promoted local");
        require(Form(5, 5) == 5 && Form(5, -5) == 5, "conditional");
        require(Form(6, 1) == 2 && Form(6, 5) == 5, "switch");
        require(Form(7, big) == 5_000_000, "local function");
        require(Form(8, big) == 5_000_000, "closure");
        require(Form(9, untyped: 5L) == 5 && Form(9, untyped: 5) == 5, "dynamic");
        require(Form(9, untyped: big) == Form(9, untyped: big), "large dynamic");
        require(Form(10, 5) == 5L.GetHashCode(), "hash code of a value");
        require(Form(11, 5) == (5L.GetHashCode() ^ 11L.GetHashCode()), "combined hash codes");
        require(Form(12, 5) == Form(12, 5) && Form(12, 5) != Form(12, 6), "Object.hash");
        require(Form(13, 5) == Form(13, 5) && Form(13, 5) != Form(13, 6), "Object.hashAll");
        var forms = new Forms(14, 0, null, null!);
        require(forms.GetHashCode() == RuntimeHelpers.GetHashCode(forms), "identityHashCode");
    }
}
