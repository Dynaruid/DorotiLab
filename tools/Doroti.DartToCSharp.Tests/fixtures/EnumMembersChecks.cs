// Compiled together with the translation of flutter/lib/enum_members.dart.
using System;

namespace CompilerEnumMembersFixture.Framework;

public static class EnumMembersChecks
{
    public static void Run(Action<bool, string> require)
    {
        const Level low = Level.low;
        const Level high = Level.high;
        require(high.parameter(5) == 5 && low.parameter(5) == 0, "parameter");
        require(high.arrow(5) == 5 && low.arrow(5) == 0, "arrow");
        require(high.named() == 3 && high.named(value: 4) == 4 && low.named(value: 4) == 0, "named");
        require(high.variable(5) == 6 && low.variable(5) == 0, "variable");
        require(high.closure([5]) == 5 && low.closure([5]) == 0, "closure");
        require(high.loop([1, 2]) == 3 && low.loop([1, 2]) == 0, "loop");
        require(high.pattern(5L) == 5 && low.pattern(5L) == 0 && high.pattern("a") == -1, "pattern");
        require(high.caught([]) == 1 && low.caught([]) == 0 && low.caught([5]) == 5, "caught");
        require(high.localFunctionParameter(5) == 5 && low.localFunctionParameter(5) == 0, "localFunctionParameter");
        require(high.localFunction(5) == 5 && low.localFunction(5) == 0, "localFunction");
        require(high.calls(5) == 10 && low.calls(5) == 0, "calls");

        require(high.indexGetter() == 1 && low.indexGetter() == 0, "indexGetter");
        require(high.thisIndex() == 1 && low.thisIndex() == 0, "thisIndex");
        require(high.indexMethod(3) == 13 && low.indexMethod(3) == 3, "indexMethod");
        require(high.indexInClosure([5]) == 6 && low.indexInClosure([5]) == 5, "indexInClosure");
        require(high.indexParameter(9) == 9, "indexParameter");
        require(high.indexVariable() == 8 && low.indexVariable() == 7, "indexVariable");
        require(high.nameGetter() == "high" && high.nameParameter("other") == "other", "name");

        require(low.isLow() && !high.isLow(), "isLow");
        require(low.flipped() == high && high.flipped() == low, "flipped");
        require(low.switched() == 1 && high.switched() == 2, "switched");
        require(high.matches(high) && !high.matches(low) && !low.matches(high), "matches");
        require(high.lowInClosure([low, high, low]) == 2, "lowInClosure");
        require(high.valueDefault() && !low.valueDefault() && low.valueDefault(other: low), "valueDefault");
        require(low.nullableDefault() && !high.nullableDefault() && !low.nullableDefault(null), "nullableDefault");
        require(high.valueParameter(high) && !low.valueParameter(high), "valueParameter");
        require(high.valueVariable() && !low.valueVariable(), "valueVariable");
        require(low.count() == 2, "count");

        require(high.isHigh() && !low.isHigh(), "isHigh");
        require(high.weight() == 10 && low.weight() == 1, "weight");
        require(high.getterMethod(5) == 15 && low.getterMethod(5) == -1, "getterMethod");
        require(high.getterText() == "10 11", "getterText");
        require(high.getterInClosure([5]) == 15 && low.getterInClosure([5]) == 6, "getterInClosure");
        require(high.getterCalledValue(5) == 16 && low.getterCalledValue(5) == 7, "getterCalledValue");
        require(high.getterParameter(5) == 5, "getterParameter");
        require(high.getterClosureParameter([5]) == 5, "getterClosureParameter");
        require(high.getterLocalParameter(5) == 15, "getterLocalParameter");
        require(high.getterVariable() == 13, "getterVariable");
        require(high.sameHash(), "sameHash");
        require(Enum_membersLibrary.hiddenAgain(true) && !Enum_membersLibrary.hiddenAgain(false), "again");

        require(Side.right.position() == 1 && Side.left.position() == 0, "position");
        require(Side.right.label() == "right" && Side.right.nameParameter("other") == "other", "label");
        require(Side.right.parameter(5) == 6, "parameter of an extension");
        require(Side.right.getter() == 1 && Side.left.getter() == 0, "getter of the enum in an extension");

        require(2L.plus(3) == 5, "plus");
        require(2L.closurePlus([3]) == 5, "closurePlus");
        require(2L.plusTwice(3) == 7, "plusTwice");
    }
}
