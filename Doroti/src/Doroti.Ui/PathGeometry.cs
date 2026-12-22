namespace Doroti.Ui;

/// <summary>
/// The path operations that depend on the shape of curves. Flutter's engine leaves them to Skia,
/// and so does Doroti: the renderer that every host creates implements this.
/// </summary>
internal interface IPathGeometry
{
    Rect Bounds(Path path);

    bool Contains(Path path, Offset point);

    Path Transform(Path path, IReadOnlyList<double> matrix4);

    /// <summary>Null when Skia cannot combine the paths, for example because of a NaN.</summary>
    Path? Combine(PathOperation operation, Path path1, Path path2);
}

internal static class PathGeometry
{
    private static IPathGeometry? _current;

    internal static IPathGeometry Current =>
        Volatile.Read(ref _current)
        ?? throw new InvalidOperationException(
            "Path.getBounds, contains, transform and combine need Skia. "
                + "Create the host or a SkiaSceneRenderer before calling them."
        );

    internal static void Register(IPathGeometry geometry) => Volatile.Write(ref _current, geometry);
}
