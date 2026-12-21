using System.Runtime.CompilerServices;
using Doroti.Ui;

// A popped layer keeps a run of its builder's command store instead of a copy.
// A layer that outlives its frame must stop referring to that store, or the
// whole frame (every picture in it) stays alive with the layer.
internal static class RetainedLayerStoreRegression
{
    internal static void Run()
    {
        var (earlierStore, root, reused, offstage, disposed, reusedRun) = FirstFrame();
        Check(earlierStore.IsAlive, "the first frame's store is alive while its layers keep runs of it");

        // Second frame: the root is built again and one child is reused. The
        // offstage child is neither, as with a covered route or an offstage subtree.
        disposed.Dispose();
        var second = new SceneBuilder(1);
        Check(ReferenceEquals(second.pushOffset(0, 0, oldLayer: root), root), "the root layer is updated in place");
        second.addRetained(reused);
        Check(reused.Store is null && reused.OwnCommands is { } own && own.SequenceEqual(reusedRun),
            "a reused layer owns a copy of exactly its run");
        Check(offstage.Store is not null, "an untouched layer keeps its run until the frame is built");
        second.pop();
        using var secondScene = second.build();
        Check(ReferenceEquals(root.Store, secondScene.Commands), "a rebuilt layer refers to the new frame's store");
        Check(offstage.Store is null && offstage.OwnCommands is { Length: 4 },
            "a layer neither rebuilt nor reused is copied out when the next frame is built");
        Check(disposed.Store is null && disposed.OwnCommands is null, "a disposed layer is dropped without a copy");
        var retainedPayload = typeof(SceneCommand).GetProperty("HostPayload",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(secondScene.Commands[1])!;
        Check(ReferenceEquals(retainedPayload.GetType().GetProperty("Commands")!.GetValue(retainedPayload), reused.OwnCommands),
            "the next frame's retained node refers to the layer's own commands");

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Check(!earlierStore.IsAlive, "no live layer holds the first frame's store after the second is built");

        // Third frame: reusing the layer again copies nothing, and so does pop.
        var ownBefore = reused.OwnCommands;
        var third = new SceneBuilder(1);
        third.pushOffset(0, 0, oldLayer: root);
        third.addRetained(reused);
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        third.pop();
        Check(GC.GetAllocatedBytesForCurrentThread() == bytes, "pop allocates nothing");
        Check(ReferenceEquals(reused.OwnCommands, ownBefore), "a layer reused again keeps the copy it already has");
        using var thirdScene = third.build();

        // A builder written to after build leaves the built scene as it was.
        var count = thirdScene.Commands.Count;
        third.addTexture(7, width: 1, height: 1);
        using var fourthScene = third.build();
        Check(thirdScene.Commands.Count == count && fourthScene.Commands.Count == count + 1,
            "writing after build does not change the scene already built");
        Console.WriteLine("PASS: retained layer runs, copy on reuse or survival, release of earlier frames");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Store, OffsetEngineLayer Root, OffsetEngineLayer Reused, OffsetEngineLayer Offstage,
        OffsetEngineLayer Disposed, SceneCommand[] ReusedRun) FirstFrame()
    {
        var recorder = new PictureRecorder();
        new Canvas(recorder).translate(1, 2);
        using var picture = recorder.endRecording();
        var builder = new SceneBuilder(1);
        var root = builder.pushOffset(0, 0);
        var reused = builder.pushOffset(1, 1);
        builder.addPicture(Offset.zero, picture);
        builder.pop();
        var offstage = builder.pushOffset(2, 2);
        builder.addPicture(Offset.zero, picture);
        builder.addPicture(Offset.zero, picture);
        builder.pop();
        var disposed = builder.pushOffset(3, 3);
        builder.pop();
        builder.pop();
        var scene = builder.build();
        var store = scene.Commands;
        Check(ReferenceEquals(reused.Store, store) && ReferenceEquals(offstage.Store, store) && ReferenceEquals(root.Store, store),
            "popping a layer keeps a run of the builder's commands");
        Check(reused.OwnCommands is null && root.StoreCount == store.Count, "popping copies nothing");
        var run = store.Skip(reused.StoreStart).Take(reused.StoreCount).ToArray();
        Check(run.Length == 3 && run[0].Operation == SceneOp.offset && run[2].Operation == SceneOp.pop, "a run spans push to pop");
        scene.Dispose();
        return (new WeakReference(store), root, reused, offstage, disposed, run);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
