// Compiled together with the translation of flutter/lib/core_calls.dart.
using System;
using System.Collections.Generic;
using System.Linq;
using Doroti.Runtime;

namespace CompilerCoreCallsFixture.Framework;

public static class CoreCallsChecks
{
    public static void Run(Action<bool, string> require)
    {
        var probe = new CoreCallsProbe();

        require(probe.replace([1, 2, 3, 4], 1, 3, [8, 9, 10]).SequenceEqual([1, 8, 9, 4]), "replace");
        require(probe.replace([1, 2], 1, 1, []).SequenceEqual([1, 2]), "an empty range");
        require(probe.skip([1, 2, 3, 4], 1, 3, [8, 9, 10], 1).SequenceEqual([1, 9, 10, 4]), "skip");
        require(probe.shiftRight([1, 2, 3, 4]).SequenceEqual([1, 1, 2, 3]), "shiftRight");
        require(probe.shiftLeft([1, 2, 3, 4]).SequenceEqual([2, 3, 4, 4]), "shiftLeft");
        require(probe.bytes([7, 8, 9]) == 778, "bytes");
        require(probe.nullAwareRange(null, [1]) is null, "nullAwareRange without a list");
        require(probe.nullAwareRange([5, 6], [1])!.SequenceEqual([1, 6]), "nullAwareRange");
        require(Throws<InvalidOperationException>(() => probe.replace([1, 2], 0, 2, [9])), "a short source");
        require(Throws<InvalidOperationException>(() => probe.skip([1, 2], 0, 1, [9], 5)), "a long skip");
        require(Throws<ArgumentOutOfRangeException>(() => probe.replace([1, 2], 1, 3, [9, 9])), "end past the list");
        require(Throws<ArgumentOutOfRangeException>(() => probe.replace([1, 2], 2, 1, [9, 9])), "end before start");
        require(Throws<ArgumentOutOfRangeException>(() => probe.replace([1, 2], -1, 1, [9, 9])), "a negative start");
        require(Throws<ArgumentOutOfRangeException>(() => probe.skip([1, 2], 0, 1, [9, 9], -1)), "a negative skip");

        probe.listen(null);
        probe.start(null);
        require(probe.mapped(null) is null, "mapped without a future");
        require(probe.mapped(Future<long>.value(3))!.asTask().GetAwaiter().GetResult() == 4, "mapped");
        var completer = new Completer<long>();
        probe.listen(completer.future);
        completer.complete(3);
        require(System.Threading.SpinWait.SpinUntil(() => probe.log.Count == 1, 5000) && probe.log[0] == "value 3", "listen");

        var render = new Render { owner = new Owner() };
        render.owner.items.Add(render);
        require(probe.removes(render) && !probe.removes(render), "removes");
        render.owner.items.Add(render);
        probe.discards(render);
        require(render.owner.items.Count == 0, "discards");
    }

    private static bool Throws<T>(Action action)
        where T : Exception
    {
        try
        {
            action();
            return false;
        }
        catch (T)
        {
            return true;
        }
    }
}
