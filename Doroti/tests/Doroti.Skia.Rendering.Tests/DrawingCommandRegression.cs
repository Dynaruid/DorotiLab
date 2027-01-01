using System.Reflection;
using Doroti.Hosting;
using Doroti.Skia.Rendering;
using Doroti.Ui;
using SkiaSharp;
using UiImage = Doroti.Ui.Image;
using UiPath = Doroti.Ui.Path;

// CS8524 would ask for a default arm. Without one, an operation added to an enum
// and not to the samples below does not compile.
#pragma warning disable CS8524

// Every canvas and scene operation is recorded, frozen, planned and played. A
// switch statement does not report a missing case, so an operation the renderer
// or the composition planner forgets only shows up here or in a running app.
internal static class DrawingCommandRegression
{
    private const ulong View = 1;
    private const int Width = 80, Height = 60;
    private static readonly Color Red = new(0xffff0000), Blue = new(0xff0000ff);

    internal static void Run()
    {
        using var renderer = new SkiaSceneRenderer(View, new ShadowPictureRegression.Host(), null, null, "test", "test", "test");
        using var image = Decode(renderer);
        using var paragraph = new Paragraph("command", 60, 16);
        paragraph.layout(new ParagraphConstraints(60));

        EveryCanvasOperation(renderer, image, paragraph);
        NineSlice(renderer, image);
        OvalRoundedRectangles();
        EverySceneOperation(renderer, image);
        EveryScopeBesideNativeContent(renderer);
        ShaderMaskIsLocalToItsRectangle(renderer);
        UnimplementedMethodsFailAtTheCall(image);
        Console.WriteLine($"PASS: {Enum.GetValues<CanvasOp>().Length} canvas and {Enum.GetValues<SceneOp>().Length} scene operations"
            + " recorded, frozen, planned and played; nine-slice pixels; oval rounded rectangles; a shader mask drawn from the corner of its rectangle; unimplemented methods fail at the call");
    }

    private static void EveryCanvasOperation(SkiaSceneRenderer renderer, UiImage image, Paragraph paragraph)
    {
        using var blank = Play(renderer, _ => { });
        using var box = Play(renderer, DrawBox);
        foreach (var op in Enum.GetValues<CanvasOp>())
        {
            var record = Sample(op, image, paragraph);
            using (var recording = Record(record))
                Check(recording.Commands.Any(command => command.Operation == op), $"Canvas records {op}");
            using var pixels = Play(renderer, record);
            // Each sample is visible, so an operation that plays but does nothing fails too.
            switch (op.Kind())
            {
                case CanvasOpKind.Stack:
                    Check(Same(pixels, box), $"{op} brings the transform back");
                    break;
                case CanvasOpKind.Transform or CanvasOpKind.Clip or CanvasOpKind.Layer:
                    Check(!Same(pixels, box) && !Same(pixels, blank), $"{op} changes the box drawn after it");
                    break;
                default:
                    Check(!Same(pixels, blank), $"{op} draws pixels");
                    break;
            }
        }
    }

    private static Action<Canvas> Sample(CanvasOp op, UiImage image, Paragraph paragraph)
    {
        var bounds = Rect.fromLTWH(10, 10, 30, 20);
        var rounded = RRect.fromRectAndRadius(bounds, Radius.circular(6));
        var smooth = RSuperellipse.fromRectAndRadius(bounds, Radius.circular(8));
        var path = new UiPath();
        path.moveTo(10, 10);
        path.lineTo(40, 15);
        path.lineTo(20, 40);
        path.close();
        var paint = new Paint { color = Red, strokeWidth = 3 };
        return op switch
        {
            CanvasOp.save or CanvasOp.restore => c => { c.save(); c.translate(20, 10); c.restore(); DrawBox(c); },
            CanvasOp.saveLayer => c => { c.saveLayer(null, new Paint { color = new Color(0x80000000) }); DrawBox(c); c.restore(); },
            CanvasOp.translate => c => { c.translate(20, 10); DrawBox(c); },
            CanvasOp.scale => c => { c.scale(1.5, 1.25); DrawBox(c); },
            CanvasOp.rotate => c => { c.rotate(.3); DrawBox(c); },
            CanvasOp.skew => c => { c.skew(.5, 0); DrawBox(c); },
            CanvasOp.transform => c => { c.transform([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 20, 10, 0, 1]); DrawBox(c); },
            CanvasOp.clipRect => c => { c.clipRect(Rect.fromLTWH(15, 15, 10, 10)); DrawBox(c); },
            CanvasOp.clipRRect => c => { c.clipRRect(rounded); DrawBox(c); },
            CanvasOp.clipRSuperellipse => c => { c.clipRSuperellipse(smooth); DrawBox(c); },
            CanvasOp.clipPath => c => { c.clipPath(path); DrawBox(c); },
            CanvasOp.drawColor => c => c.drawColor(Red, BlendMode.srcOver),
            CanvasOp.drawPaint => c => c.drawPaint(paint),
            CanvasOp.drawRect => c => c.drawRect(bounds, paint),
            CanvasOp.drawRRect => c => c.drawRRect(rounded, paint),
            CanvasOp.drawDRRect => c => c.drawDRRect(rounded, RRect.fromRectAndRadius(bounds.deflate(4), Radius.circular(2)), paint),
            CanvasOp.drawRSuperellipse => c => c.drawRSuperellipse(smooth, paint),
            CanvasOp.drawOval => c => c.drawOval(bounds, paint),
            CanvasOp.drawCircle => c => c.drawCircle(new Offset(30, 30), 12, paint),
            CanvasOp.drawArc => c => c.drawArc(bounds, 0, 2, true, paint),
            CanvasOp.drawLine => c => c.drawLine(new Offset(5, 5), new Offset(50, 40), paint),
            CanvasOp.drawPath => c => c.drawPath(path, paint),
            CanvasOp.drawPoints => c => c.drawPoints(PointMode.points, [new Offset(10, 10), new Offset(20, 20)], paint),
            CanvasOp.drawRawPoints => c => c.drawRawPoints(PointMode.lines, [10, 10, 40, 30], paint),
            CanvasOp.drawImage => c => c.drawImage(image, new Offset(10, 10), new Paint()),
            CanvasOp.drawImageRect => c => c.drawImageRect(image, Rect.fromLTWH(0, 0, 12, 12), bounds, new Paint()),
            CanvasOp.drawImageNine => c => c.drawImageNine(image, Rect.fromLTWH(4, 4, 4, 4), bounds, new Paint()),
            CanvasOp.drawParagraph => c => c.drawParagraph(paragraph, new Offset(5, 5)),
            CanvasOp.drawShadow => c => c.drawShadow(path, new Color(0xff000000), 6, false),
        };
    }

    // The corners of a nine-slice image keep their size, and its middle stretches.
    private static void NineSlice(SkiaSceneRenderer renderer, UiImage image)
    {
        var sharp = new Paint { filterQuality = FilterQuality.none };
        using (var pixels = Play(renderer, c => c.drawImageNine(image, Rect.fromLTWH(4, 4, 4, 4), Rect.fromLTWH(0, 0, 60, 40), sharp)))
        {
            foreach (var (x, y) in new[] { (0, 0), (3, 3), (56, 0), (59, 39), (3, 36) })
                Check(pixels.GetPixel(x, y) == SKColors.Red, $"nine-slice corner at {x},{y} keeps its size");
            foreach (var (x, y) in new[] { (4, 0), (55, 39), (0, 4), (59, 35) })
                Check(pixels.GetPixel(x, y) == SKColors.Lime, $"nine-slice edge at {x},{y} stretches along its side");
            foreach (var (x, y) in new[] { (4, 4), (30, 20), (55, 35) })
                Check(pixels.GetPixel(x, y) == SKColors.Blue, $"nine-slice center at {x},{y} stretches");
        }
        using var whole = Play(renderer, c => c.drawImageNine(image, Rect.fromLTWH(8, 8, 9, 9), Rect.fromLTWH(0, 0, 60, 40), sharp));
        Check(whole.GetPixel(19, 12) == SKColors.Red && whole.GetPixel(30, 20) == SKColors.Blue,
            "a center outside the image stretches all of it instead of failing the frame");
    }

    private static void EverySceneOperation(SkiaSceneRenderer renderer, UiImage image)
    {
        using var picture = Record(DrawBox);
        using var blank = new SKBitmap(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        foreach (var op in Enum.GetValues<SceneOp>())
        {
            var builder = new SceneBuilder(View);
            Emit(builder, op, picture);
            using var scene = builder.build();
            Check(scene.Commands.Any(command => command.Operation == op), $"SceneBuilder records {op}");
            Check(scene.Commands.Count(command => command.Operation.OpensScope())
                == scene.Commands.Count(command => command.Operation == SceneOp.pop), $"{op} counts as a scope exactly when a pop closes it");
            using var submission = new DorotiSceneSubmission(scene, null);
            var frozen = submission.Scene.Commands;
            Check(frozen.Select(command => command.Operation).SequenceEqual(scene.Commands.Select(command => command.Operation)),
                $"freezing keeps {op}");
            switch (op)
            {
                case SceneOp.platformView or SceneOp.inputShield:
                    Check(op.IsNative() && Throws<DorotiCapabilityException>(() => Play(renderer, frozen)),
                        $"the renderer refuses {op}, which needs a composition plan");
                    break;
                case SceneOp.gpuEffect:
                    // The effect itself needs a GPU; reaching that check means the scope is known.
                    Check(Throws<NotSupportedException>(() => Play(renderer, frozen), "GPU surface"), "gpuEffect asks for a GPU surface");
                    break;
                default:
                    using (var pixels = Play(renderer, frozen))
                        Check(op == SceneOp.texture || !Same(pixels, blank), $"{op} plays its content");
                    break;
            }
        }
    }

    // Scopes hold a picture; operations that open none stand alone.
    private static void Emit(SceneBuilder builder, SceneOp op, Picture picture)
    {
        if (Open(builder, op))
        {
            builder.addPicture(Offset.zero, picture);
            builder.pop();
            return;
        }
        switch (op)
        {
            case SceneOp.pop:
                Emit(builder, SceneOp.offset, picture);
                break;
            case SceneOp.picture:
                builder.addPicture(Offset.zero, picture);
                break;
            case SceneOp.texture:
                builder.addTexture(42, width: 10, height: 10);
                break;
            case SceneOp.retained:
                var earlier = new SceneBuilder(View);
                var layer = earlier.pushOffset(1, 1);
                earlier.addPicture(Offset.zero, picture);
                earlier.pop();
                builder.addRetained(layer);
                break;
            case SceneOp.platformView:
                builder.addPlatformView(Native, width: 10, height: 10);
                break;
            case SceneOp.inputShield:
                builder.addInputShield(Rect.fromLTWH(0, 0, 10, 10));
                break;
            default:
                throw new InvalidOperationException($"No sample for {op}");
        }
    }

    private static bool Open(SceneBuilder builder, SceneOp op, bool backdropEffect = false)
    {
        var bounds = Rect.fromLTWH(0, 0, Width, Height);
        EngineLayer? layer = op switch
        {
            SceneOp.offset => builder.pushOffset(3, 2),
            SceneOp.transform => builder.pushTransform([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 3, 2, 0, 1]),
            SceneOp.clipRect => builder.pushClipRect(bounds),
            SceneOp.clipRRect => builder.pushClipRRect(RRect.fromRectAndRadius(bounds, Radius.circular(4))),
            SceneOp.clipRSuperellipse => builder.pushClipRSuperellipse(RSuperellipse.fromRectAndRadius(bounds, Radius.circular(4))),
            SceneOp.clipPath => builder.pushClipPath(RectPath(bounds)),
            SceneOp.opacity => builder.pushOpacity(128),
            SceneOp.colorFilter => builder.pushColorFilter(ColorFilter.mode(Blue, BlendMode.srcIn)),
            SceneOp.imageFilter => builder.pushImageFilter(new ImageFilter(sigmaX: 1, sigmaY: 1)),
            SceneOp.shaderMask => builder.pushShaderMask(
                Gradient.linear(Offset.zero, new Offset(Width, 0), [Red, Blue]), bounds, BlendMode.srcIn),
            SceneOp.backdropFilter => builder.pushBackdropFilter(new ImageFilter(sigmaX: 1, sigmaY: 1)),
            SceneOp.gpuEffect => builder.pushGpuEffect(new GpuEffectProgram("test", "test", "main", [1], [1]),
                GpuEffectParameters.Empty, bounds, isBackdrop: backdropEffect),
            SceneOp.pop or SceneOp.picture or SceneOp.texture or SceneOp.retained
                or SceneOp.platformView or SceneOp.inputShield => null,
        };
        Check(op.OpensScope() == layer is not null, $"{op} opens a scope exactly when SceneBuilder pushes a layer for it");
        return layer is not null;
    }

    private static readonly PlatformViewHandle Native = new(View, 5, 1);

    // The planner splits a scene at native content. Every raster part must close
    // the scopes it opens, whichever scopes are open around, before or after it.
    private static void EveryScopeBesideNativeContent(SkiaSceneRenderer renderer)
    {
        using var picture = Record(DrawBox);
        foreach (var op in Enum.GetValues<SceneOp>().Where(op => op.OpensScope()))
        {
            foreach (var shield in new[] { false, true })
            {
                void AddNative(SceneBuilder b)
                {
                    if (shield) b.addInputShield(Rect.fromLTWH(0, 0, 10, 10));
                    else b.addPlatformView(Native, width: 10, height: 10);
                }
                var what = shield ? "an input shield" : "a native view";
                var besides = Scene(b =>
                {
                    b.pushOffset(5, 5);
                    Emit(b, op, picture);
                    AddNative(b);
                    Emit(b, op, picture);
                    b.pop();
                });
                if (op == SceneOp.backdropFilter && !shield)
                    Check(Rejected(besides, "backdrop sampling"), "a backdrop filter beside a native view is refused with its reason");
                else
                    CheckPlan(besides, $"{op} beside {what}");

                var around = Scene(b => { Open(b, op); AddNative(b); b.addPicture(Offset.zero, picture); b.pop(); });
                var carries = op is SceneOp.offset or SceneOp.transform or SceneOp.clipRect
                    // Modal fades put shields inside an opacity layer.
                    || shield && op == SceneOp.opacity;
                if (carries) CheckPlan(around, $"{op} around {what}", open: op);
                else Check(Rejected(around, "unsupported"), $"{op} around {what} is refused with its reason");
            }
        }
        var backdrop = Scene(b =>
        {
            b.addPlatformView(Native, width: 10, height: 10);
            Open(b, SceneOp.gpuEffect, backdropEffect: true);
            b.addPicture(Offset.zero, picture);
            b.pop();
        });
        Check(Rejected(backdrop, "samples its backdrop"), "a backdrop GPU effect with a native view is refused with its reason");

        void CheckPlan(IReadOnlyList<SceneCommand> commands, string what, SceneOp? open = null)
        {
            using var plan = Analyze(commands);
            Check(plan.Parts.Count == 3 && plan.Parts[1] is PlatformNativeSegment or PlatformShieldSegment, $"{what}: raster, native, raster");
            foreach (var raster in plan.Parts.OfType<PlatformRasterSegment>())
            {
                var depth = 0;
                foreach (var command in raster.Commands)
                {
                    if (command.Operation.OpensScope()) depth++;
                    else if (command.Operation == SceneOp.pop) depth--;
                    Check(depth >= 0, $"{what}: a raster part closes only what it opened");
                }
                Check(depth == 0, $"{what}: a raster part closes every scope");
                if (raster.Commands.All(command => command.Operation != SceneOp.gpuEffect))
                    Play(renderer, raster.Commands).Dispose();
            }
            Check(open is null || plan.Parts.OfType<PlatformRasterSegment>().Last().Commands[0].Operation == open,
                $"{what}: the scope is opened again after the native content");
        }
    }

    // RenderShaderMask makes its shader for Offset.zero & size and gives the layer
    // offset & size. The shader therefore starts at the rectangle's corner, wherever
    // the rectangle is and whatever is pushed around it.
    private static void ShaderMaskIsLocalToItsRectangle(SkiaSceneRenderer renderer)
    {
        var white = new Paint { color = new Color(0xffffffff) };
        foreach (var (name, dx, dy) in new[] { ("at the origin", 0d, 0d), ("away from the origin", 40d, 20d), ("under an offset layer", 40d, 20d) })
        {
            var underOffset = name == "under an offset layer";
            var box = underOffset ? Rect.fromLTWH(10, 5, 20, 20) : Rect.fromLTWH(dx, dy, 20, 20);
            using var child = Record(canvas => canvas.drawRect(box, white));
            var builder = new SceneBuilder(View);
            if (underOffset) builder.pushOffset(dx - 10, dy - 5);
            builder.pushShaderMask(Gradient.linear(Offset.zero, new Offset(20, 0), [Red, Blue]), box, BlendMode.srcIn);
            builder.addPicture(Offset.zero, child);
            builder.pop();
            if (underOffset) builder.pop();
            using var scene = builder.build();
            using var submission = new DorotiSceneSubmission(scene, null);
            using var pixels = Play(renderer, submission.Scene.Commands);
            var left = pixels.GetPixel((int)dx + 1, (int)dy + 10);
            var right = pixels.GetPixel((int)dx + 18, (int)dy + 10);
            Check(left.Red > 200 && left.Blue < 60 && right.Blue > 200 && right.Red < 60,
                $"a shader mask {name} runs red to blue across its rectangle, not {left} to {right}");
        }
    }

    private static void UnimplementedMethodsFailAtTheCall(UiImage image)
    {
        var recorder = new PictureRecorder();
        var canvas = new Canvas(recorder);
        Check(Throws<NotSupportedException>(() => canvas.drawVertices(new Vertices(), BlendMode.srcOver, new Paint()), "drawVertices"), "drawVertices");
        Check(Throws<NotSupportedException>(() => canvas.drawAtlas(image, [], [], null, null, null, new Paint()), "drawAtlas"), "drawAtlas");
        Check(Throws<NotSupportedException>(() => canvas.drawRawAtlas(image, [], [], null, null, null, new Paint()), "drawRawAtlas"), "drawRawAtlas");
        using var picture = recorder.endRecording();
        Check(picture.Commands.Count == 0, "a method that is not implemented records nothing");
        Check(Throws<NotSupportedException>(() => new SceneBuilder(View).addPerformanceOverlay(15, Rect.zero), "addPerformanceOverlay"), "addPerformanceOverlay");
    }

    private static void DrawBox(Canvas canvas) => canvas.drawRect(Rect.fromLTWH(10, 10, 30, 20), new Paint { color = Red });

    private static UiPath RectPath(Rect rect)
    {
        var path = new UiPath();
        path.addRect(rect);
        return path;
    }

    // 12 x 12: red 4 x 4 corners, green edges and a blue center.
    private static UiImage Decode(SkiaSceneRenderer renderer)
    {
        using var bitmap = new SKBitmap(12, 12);
        for (var y = 0; y < 12; y++)
            for (var x = 0; x < 12; x++)
            {
                bool middleX = x is >= 4 and < 8, middleY = y is >= 4 and < 8;
                bitmap.SetPixel(x, y, middleX && middleY ? SKColors.Blue : middleX || middleY ? SKColors.Lime : SKColors.Red);
            }
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return renderer.DecodeAsync(encoded.ToArray(), DorotiUiInvocation.Managed("command-test")).AsTask().GetAwaiter().GetResult();
    }

    private static Picture Record(Action<Canvas> draw)
    {
        var recorder = new PictureRecorder();
        draw(new Canvas(recorder));
        return recorder.endRecording();
    }

    private static IReadOnlyList<SceneCommand> Scene(Action<SceneBuilder> build)
    {
        var builder = new SceneBuilder(View);
        build(builder);
        return builder.build().Commands;
    }

    private static SKBitmap Play(SkiaSceneRenderer renderer, Action<Canvas> draw)
    {
        using var picture = Record(draw);
        var builder = new SceneBuilder(View);
        builder.addPicture(Offset.zero, picture);
        using var scene = builder.build();
        using var submission = new DorotiSceneSubmission(scene, null);
        return Play(renderer, submission.Scene.Commands);
    }

    private static SKBitmap Play(SkiaSceneRenderer renderer, IReadOnlyList<SceneCommand> commands)
    {
        var bitmap = new SKBitmap(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        try
        {
            bitmap.Erase(SKColors.Transparent);
            using var canvas = new SKCanvas(bitmap);
            renderer.DrawPlatformRasterSegment(canvas, commands, Width, Height);
            Check(canvas.SaveCount == 1, "playback restores every save");
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    private static bool Same(SKBitmap a, SKBitmap b) => a.GetPixelSpan().SequenceEqual(b.GetPixelSpan());

    private static PlatformCompositionPlan Analyze(IReadOnlyList<SceneCommand> commands)
    {
        var support = Enumerable.Range(0, 16).Select(value => (PlatformViewEffects)value).ToDictionary(
            effects => effects,
            effects => new PlatformViewSupport("test", "test", "test", true, PlatformViewComposition.InterleavedComposition, effects));
        var snapshot = (PlatformViewSnapshot)Activator.CreateInstance(
            typeof(PlatformViewSnapshot), BindingFlags.Instance | BindingFlags.NonPublic, null,
            [
                View, PlatformViewComposition.InterleavedComposition,
                new Dictionary<PlatformViewHandle, IReadOnlyDictionary<PlatformViewEffects, PlatformViewSupport>> { [Native] = support },
            ], null)!;
        return PlatformCompositionPlanner.Analyze(commands, new(View, 0, 0, 0), snapshot);
    }

    private static bool Rejected(IReadOnlyList<SceneCommand> commands, string reason) =>
        Throws<DorotiCapabilityException>(() => Analyze(commands), reason);

    private static bool Throws<T>(Action action, string message = "") where T : Exception
    {
        try { action(); }
        catch (T error) { return error.Message.Contains(message, StringComparison.Ordinal); }
        return false;
    }

    // A rounded rectangle is drawn as an oval exactly when its corners cover it, give or take
    // the rounding of the numbers that describe it. Only an oval gets its blur without
    // offscreen passes on a GPU, which pixels drawn on the CPU cannot show.
    private static void OvalRoundedRectangles()
    {
        var isOval = typeof(SkiaSceneRenderer).GetMethod("IsOval", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<Func<RRect, bool>>();
        // The thumb of a slider: a square whose sides differ in the last bits.
        var thumb = Rect.fromLTWH(100.3, 7.7, 28, 28);
        Check(thumb.width != thumb.height, "the thumb sample is square only up to rounding");
        var circle = RRect.fromRectAndRadius(thumb, Radius.circular(thumb.shortestSide / 2));
        Check(isOval(circle), "a thumb is an oval");
        Check(isOval(circle.shift(new Offset(0, 3))) && isOval(circle.inflate(.5)), "a moved or inflated thumb is an oval");
        var box = Rect.fromLTWH(10, 20, 51, 31);
        Check(isOval(RRect.fromRectXY(box, 25.5, 15.5)), "half the sides as radii is an oval");
        Check(isOval(RRect.fromRectAndRadius(Rect.fromLTWH(0, 0, 40, 40), Radius.circular(1000))), "radii too large for a square leave a circle");
        Check(!isOval(RRect.fromRectAndRadius(box, Radius.circular(1000))), "radii too large for a rectangle leave a pill");
        Check(!isOval(RRect.fromRectAndRadius(box, Radius.circular(15.5))), "a pill is not an oval");
        Check(!isOval(RRect.fromRectAndRadius(Rect.fromLTWH(0, 0, 28, 28), Radius.circular(13.99))), "a visibly smaller radius is not an oval");
        Check(!isOval(RRect.fromRectAndCorners(box, topLeft: new Radius(25.5, 15.5), topRight: new Radius(25.5, 15.5))), "two round corners are not an oval");
        Check(!isOval(RRect.fromRectAndRadius(Rect.fromLTWH(5, 5, 0, 10), Radius.circular(5))), "an empty rectangle is not an oval");
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
