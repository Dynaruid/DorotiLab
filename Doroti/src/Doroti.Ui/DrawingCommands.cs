namespace Doroti.Ui;

// The vocabulary between Doroti.Ui (which records) and a renderer or platform
// host (which plays back). Canvas records CanvasCommands into a Picture;
// SceneBuilder records SceneCommands into a Scene. Every operation is named
// after the method that records it.
//
// Questions about an operation ("does it open a scope?") are answered only in
// CanvasOps and SceneOps below. Their switch expressions have no default arm, so
// an operation added without a kind does not compile. Playback in the
// renderer cannot be checked that way: DrawingCommandRegression in
// Doroti.Skia.Rendering.Tests records and plays every value instead.

/// <summary>An operation recorded by <see cref="Canvas"/>.</summary>
public enum CanvasOp : byte
{
    save,
    saveLayer,
    restore,
    translate,
    scale,
    rotate,
    skew,
    transform,
    clipRect,
    clipRRect,
    clipRSuperellipse,
    clipPath,
    drawColor,
    drawPaint,
    drawRect,
    drawRRect,
    drawDRRect,
    drawRSuperellipse,
    drawOval,
    drawCircle,
    drawArc,
    drawLine,
    drawPath,
    drawPoints,
    drawRawPoints,
    drawImage,
    drawImageRect,
    drawImageNine,
    drawParagraph,
    drawShadow,
}

/// <summary>An operation recorded by <see cref="SceneBuilder"/>.</summary>
public enum SceneOp : byte
{
    offset,
    transform,
    clipRect,
    clipRRect,
    clipRSuperellipse,
    clipPath,
    opacity,
    colorFilter,
    imageFilter,
    shaderMask,
    backdropFilter,
    gpuEffect,
    pop,
    picture,
    texture,
    retained,
    platformView,
    inputShield,
}

/// <summary>One recorded canvas operation. It is immutable, and only a
/// <see cref="Canvas"/> creates it, so a renderer always gets the payload the
/// operation needs.</summary>
public sealed class CanvasCommand
{
    // Operations without a payload are the same command every time.
    internal static readonly CanvasCommand Save = new(CanvasOp.save, null);
    internal static readonly CanvasCommand Restore = new(CanvasOp.restore, null);

    internal CanvasCommand(CanvasOp operation, object? hostPayload)
    {
        Operation = operation;
        HostPayload = hostPayload;
    }

    public CanvasOp Operation { get; }
    internal object? HostPayload { get; }

    public override string ToString() => $"CanvasCommand({Operation})";
}

/// <summary>One recorded scene operation. It is immutable, and only a
/// <see cref="SceneBuilder"/>, a composition planner or a renderer creates it.</summary>
public sealed class SceneCommand
{
    // A pop carries nothing, so all pops share one.
    internal static readonly SceneCommand Pop = new(SceneOp.pop, null);

    internal SceneCommand(SceneOp operation, object? hostPayload)
    {
        Operation = operation;
        HostPayload = hostPayload;
    }

    public SceneOp Operation { get; }
    internal object? HostPayload { get; }

    /// <summary>Typed retained scene traversal for provider composition. The submission owns the resource lease.</summary>
    public IReadOnlyList<SceneCommand>? RetainedCommands => (HostPayload as SceneRetainedPayload)?.Commands;
    public PlatformViewHandle? PlatformView => (HostPayload as ScenePlatformViewPayload)?.Handle;

    public override string ToString() => $"SceneCommand({Operation})";
}

// CS8524 asks for an arm for values outside the enum. Adding one would silence
// CS8509, the error for a named value without an arm, which these rely on.
#pragma warning disable CS8524

internal enum CanvasOpKind : byte
{
    /// <summary>Saves or restores the transform and clip.</summary>
    Stack,
    Transform,
    Clip,
    /// <summary>Saves, and collects what follows into a layer that the restore blends.</summary>
    Layer,
    /// <summary>Paints everything inside the clip, however large it is.</summary>
    Fill,
    /// <summary>Paints a shape, text or an image.</summary>
    Shape,
}

internal static class CanvasOps
{
    internal static CanvasOpKind Kind(this CanvasOp op) => op switch
    {
        CanvasOp.save or CanvasOp.restore => CanvasOpKind.Stack,
        CanvasOp.translate or CanvasOp.scale or CanvasOp.rotate or CanvasOp.skew or CanvasOp.transform =>
            CanvasOpKind.Transform,
        CanvasOp.clipRect or CanvasOp.clipRRect or CanvasOp.clipRSuperellipse or CanvasOp.clipPath => CanvasOpKind.Clip,
        CanvasOp.saveLayer => CanvasOpKind.Layer,
        CanvasOp.drawColor or CanvasOp.drawPaint => CanvasOpKind.Fill,
        CanvasOp.drawRect or CanvasOp.drawRRect or CanvasOp.drawDRRect or CanvasOp.drawRSuperellipse
            or CanvasOp.drawOval or CanvasOp.drawCircle or CanvasOp.drawArc or CanvasOp.drawLine or CanvasOp.drawPath
            or CanvasOp.drawPoints or CanvasOp.drawRawPoints
            or CanvasOp.drawImage or CanvasOp.drawImageRect or CanvasOp.drawImageNine
            or CanvasOp.drawParagraph or CanvasOp.drawShadow => CanvasOpKind.Shape,
    };

    /// <summary>Whether the operation can change pixels. A picture without one is
    /// empty, whatever its transforms and clips. A layer counts: how it blends can
    /// affect the destination.</summary>
    internal static bool Draws(this CanvasOp op) =>
        op.Kind() is CanvasOpKind.Layer or CanvasOpKind.Fill or CanvasOpKind.Shape;
}

internal enum SceneOpKind : byte
{
    /// <summary>Opens a scope that only moves its content.</summary>
    Transform,
    /// <summary>Opens a scope that only clips its content.</summary>
    Clip,
    /// <summary>Opens a scope that composites its content as a group.</summary>
    Effect,
    /// <summary>Closes the last open scope.</summary>
    Pop,
    /// <summary>Content the renderer draws.</summary>
    Content,
    /// <summary>Another layer's commands.</summary>
    Retained,
    /// <summary>Needs a host composition plan; the renderer cannot draw it.</summary>
    Native,
}

internal static class SceneOps
{
    internal static SceneOpKind Kind(this SceneOp op) => op switch
    {
        SceneOp.offset or SceneOp.transform => SceneOpKind.Transform,
        SceneOp.clipRect or SceneOp.clipRRect or SceneOp.clipRSuperellipse or SceneOp.clipPath => SceneOpKind.Clip,
        SceneOp.opacity or SceneOp.colorFilter or SceneOp.imageFilter or SceneOp.shaderMask
            or SceneOp.backdropFilter or SceneOp.gpuEffect => SceneOpKind.Effect,
        SceneOp.pop => SceneOpKind.Pop,
        SceneOp.picture or SceneOp.texture => SceneOpKind.Content,
        SceneOp.retained => SceneOpKind.Retained,
        SceneOp.platformView or SceneOp.inputShield => SceneOpKind.Native,
    };

    /// <summary>Whether a later pop closes the operation.</summary>
    internal static bool OpensScope(this SceneOp op) =>
        op.Kind() is SceneOpKind.Transform or SceneOpKind.Clip or SceneOpKind.Effect;

    /// <summary>Whether the operation opens a scope that moves or clips its content
    /// and changes nothing else about it.</summary>
    internal static bool OnlyPlaces(this SceneOp op) => op.Kind() is SceneOpKind.Transform or SceneOpKind.Clip;

    internal static bool IsNative(this SceneOp op) => op.Kind() == SceneOpKind.Native;
}
#pragma warning restore CS8524
