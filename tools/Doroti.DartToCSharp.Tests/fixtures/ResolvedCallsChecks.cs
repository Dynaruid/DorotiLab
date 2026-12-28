// Compiled together with resolved_calls.dart and the two x.dart libraries.
using System;
using Doroti.Runtime;

namespace CompilerResolvedCallsFixture.Framework;

using static Resolved_callsLibrary;

public static class ResolvedCallsChecks
{
    public static void Run(Action<bool, string> require)
    {
        require(classKey() == "abc", "class callback");
        require(extensionKey() == "abcd", "extension callback");
        require(inferredKey() == "xy", "inferred extension callback");
        require(namedCallback() == 3 && inferredCallback() == 4, "named callbacks");
        require(inferredBox() && namedBox() && !widerBox(), "reified constructor arguments");
        require(writes() == 129, "assignment result, compound update, receiver evaluated once");
        require(implicitWrite() == 11, "implicit extension receiver");
        require(genericWrite() == "after", "generic extension property");
        require(libraries() == 11102, "two independent libraries with private state and types");
        require(direct(1L) == 1 && direct(2.5) == 2.5, "as num");
        require(nullable(null) == null && nullable(4L) == 4, "as num?");
        require(genericNumber(3L) == 3 && genericNumber(2.5) == 2.5, "generic as num");
        require(inferredNumber(6L) == 6 && forwardedNumber(7L) == 7, "inferred and forwarded num");
        require(nullableGeneric(null) == null && nullableGeneric(8L) == 8, "generic as num?");
        require(classNumber(5L) == 5 && extensionNumber() == 1, "method as num");
        require(boxNumber(1L) == 1 && listNumber(2L) == 2, "receiver type argument num");
        require(inferredFirst() == 1, "inferred extension type arguments");
        require(mixedNumbers() is [1, 2.5], "as num in collection");
        Reject(() => direct("2"), "String as num");
        Reject(() => genericNumber(true), "bool as num");
        Reject(() => strictInt(2.5), "double as int");
        Reject(() => strictDouble(1L), "int as double");
        Reject(() => forwardedDouble(1L), "forwarded int as double");

        void Reject(Action action, string message)
        {
            try
            {
                action();
            }
            catch (Exception error) when (error is TypeError or InvalidCastException)
            {
                return;
            }
            require(false, message);
        }
    }
}
