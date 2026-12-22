// Compiled together with the translation of flutter/lib/control_flow.dart.
using System;
using System.Collections.Generic;
using Doroti.Ui;

namespace CompilerControlFlowFixture.Framework;

public static class ControlFlowChecks
{
    public static void Run(Action<bool, string> require)
    {
        var probe = new ControlFlowProbe();
        var node = new Node(3, new Node(7)) { items = [1, 2], change = value => value + 1 };

        require(probe.member(node) == 3 && Throws(() => probe.member(null)), "member");
        require(probe.call(node) == 6 && Throws(() => probe.call(null)), "call");
        require(probe.chain(node) == 7 && Throws(() => probe.chain(new Node(1))), "chain");
        require(probe.index(node) == 2 && Throws(() => probe.index(new Node(1))), "index");
        require(probe.invoke(node) == 4 && Throws(() => probe.invoke(new Node(1))), "invoke");
        require(probe.structMember(new Offset(1, 2)) == 1 && Throws(() => probe.structMember(null)), "structMember");
        require(probe.countedOnce() == 1 && probe.reads == 1, "the operand is read once");
        require(probe.cascade(new Node(1)) == 2, "cascade");
        require(probe.text(node) == "value 3", "text");

        require(probe.integers(1) == "one" && probe.integers(2) == "few" && probe.integers(3) == "few", "integers");
        require(probe.integers(4) == "after", "integers, no match");
        require(probe.strings("a") == "A" && probe.strings(null) == "null" && probe.strings("b") == "after", "strings");
        require(probe.breaks(1) == 10 && probe.breaks(2) == 20 && probe.breaks(3) == 0, "breaks");
        require(probe.loop([1, 0, 2, 9, 5]) == 3, "loop");
        require(probe.types(1L) == "int" && probe.types("a") == "String" && probe.types(true) == "after", "types");
        require(probe.enums(Side.left) == "left" && probe.enums(Side.right) == "right", "enums");
        require(Throws(() => probe.enums((Side)9)), "an unnamed enum value is an error");
        require(probe.nullableEnums(null) == "null" && probe.nullableEnums(Side.right) == "right", "nullableEnums");
        require(probe.wildcard(1) == "one" && probe.wildcard(2) == "other", "wildcard");
        require(probe.guardedWildcard(1, false) == "one" && probe.guardedWildcard(2, true) == "guarded", "guardedWildcard");
        require(probe.guardedWildcard(2, false) == "after", "guardedWildcard, condition not met");
    }

    private static bool Throws(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (Exception exception) when (exception is NullReferenceException or InvalidOperationException)
        {
            return true;
        }
    }
}
