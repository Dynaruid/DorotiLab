// Compiled together with the translation of flutter/lib/end_of_body.dart.
using System;
using System.Collections.Generic;
using Doroti.Runtime;

namespace CompilerEndOfBodyFixture.Framework;

public static class EndOfBodyChecks
{
    public static void Run(Action<bool, string> require)
    {
        var bodies = new Bodies();
        require(End_of_bodyLibrary.topLevelReturn(1) == 2, "topLevelReturn");
        require(End_of_bodyLibrary.topLevelBranches(1) == 1 && End_of_bodyLibrary.topLevelBranches(0) == 2, "topLevelBranches");
        require(2L.extensionReturn(3) == 5, "extensionReturn");
        require(1L.extensionBranches() == 1 && 0L.extensionBranches() == 2, "extensionBranches");
        require(Level.high.enumReturn(3) == 3 && Level.low.enumReturn(3) == 0, "enumReturn");
        require(Level.high.enumBranches(3) == 3 && Level.low.enumBranches(3) == -1, "enumBranches");
        require(bodies.methodReturn(1) == 2, "methodReturn");
        require(bodies.methodBranches(1) == 1 && bodies.methodBranches(0) == 2, "methodBranches");
        require(bodies.switchBranches(Side.left) == 1 && bodies.switchBranches(Side.right) == 2, "switchBranches");
        require(bodies.tryBranches([5]) == 5, "tryBranches");
        require(bodies.blockReturn(5) == 5, "blockReturn");
        require(Wait(bodies.asyncReturn(5)) == 5, "asyncReturn");
        require(Wait(bodies.asyncBranches(1)) == 1 && Wait(bodies.asyncBranches(0)) == 2, "asyncBranches");
        require(bodies.localFunctions(1) == 231 && bodies.localFunctions(0) == 122, "localFunctions");
        require(Wait(bodies.asyncLocalFunctions(1)) == 2, "asyncLocalFunctions");
        require(bodies.lambdaReturn()(4) == 8, "lambdaReturn");
        require(bodies.lambdaBranches()(1) == 1 && bodies.lambdaBranches()(0) == 2, "lambdaBranches");
        require(Wait(bodies.asyncLambdaReturn()(4)) == 8, "asyncLambdaReturn");
        require(bodies.nestedLambdaReturn()(3)(4) == 12, "nestedLambdaReturn");
        require(bodies.callbackBranches(3) == 3 && bodies.callbackBranches(-3) == 3, "callbackBranches");
        var seen = new List<long>();
        require(bodies.callbackOnly(seen, 6) is null && seen is [6L], "callbackOnly");
        require(bodies.nullableReturn(1) == 1 && bodies.nullableReturn(0) is null, "nullableReturn");
        require(bodies.nullableEnd(1) == 1 && bodies.nullableEnd(0) is null, "nullableEnd");
        require(bodies.dynamicReturn(4) == 4L, "dynamicReturn");
        require(Wait(bodies.asyncNullableReturn(4)) == 4, "asyncNullableReturn");
        require(bodies.nullableLambdaReturn()(4) == 4 && bodies.nullableLambdaReturn()(0) is null, "nullableLambdaReturn");
        require(bodies.nullableLambdaEnd()(4) == 4 && bodies.nullableLambdaEnd()(0) is null, "nullableLambdaEnd");

        var getters = new Getters(3);
        require(getters.getterReturn == 4, "getterReturn");
        require(getters.getterBranches == 1 && new Getters(0).getterBranches == 2, "getterBranches");
        require(getters.getterEnd == 3 && new Getters(0).getterEnd is null, "getterEnd");
        require(getters[4] == 7 && getters.GetHashCode() == 3L.GetHashCode() && getters.Equals(new Getters(3)), "operators and hashCode");
        getters.withSetter = 5;
        require(getters.withSetter == 5, "withSetter");
        var derived = new Derived { level = 4 };
        require(derived.level == 8 && new Base().level == 1, "a getter that got a setter");
    }

    private static T Wait<T>(Future<T> future) => future.GetAwaiter().GetResult();
}
