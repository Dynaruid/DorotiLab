# Skia text replay regressions

Run from the repository root:

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project Doroti/tests/Doroti.Skia.Rendering.Tests/Doroti.Skia.Rendering.Tests.csproj -c Release -m:1 -nr:false
```

The production renderer is compared pixel by pixel with its original scalar
drawing path at 1, 2.75 and 4 times scale, with fractional origin/translation and
clipping. Cases include Hangul, surrogate pairs, combining marks, fallback fonts,
letter/word spacing, negative spacing and malformed UTF-16. Repeated cached draws
must allocate no managed objects; eviction and resource retirement must dispose
native blobs. The bounded cache retains at most 32 entries and 2,048 UTF-16 code
units per font/style resource; oversized text keeps the original drawing path.

Shadow picture checks compare the production direct and retained drawing paths
pixel by pixel, including paragraph text, nested transforms, translucent fills,
opaque/transparent occluders, clips, affine transforms and DPR changes. Fractional
translations must reuse the same vector recording, while changed scale/DPR and
font registration retire old native pictures. Perspective retains direct drawing.
A picture with blurred shapes is also recorded once; its halo, which lands outside
the reported bounds, must match direct drawing under clips that only the halo reaches.

Drawing command checks walk every `CanvasOp` and `SceneOp`: each one is recorded,
frozen, played, and planned beside and around an input shield and a native view.
An operation added without a kind (`DrawingCommands.cs`) or without a sample here
does not compile; one the renderer does not play fails here. GPU effects need a
GPU surface, so only their scope and their refusal without one are checked.
Nine-slice images are compared by pixel, and the canvas and scene methods Doroti
does not implement must fail at the call. Every `BlendMode` must become the Skia
mode of the same name without allocating.

Web hosts opt in to deferring new raster cache surfaces during active scrolling
and the final quiet interval. A virtual clock checks settled resumption and the
unchanged default policy for other hosts. Empty font variation keys/normalization
must avoid query-pipeline allocations while preserving nonempty axis semantics. A
list of axes makes its key once, because every icon asks for it on each draw.

Placeholder checks lay out paragraphs with inline boxes: the six alignments, a box
without text, wrapping, a line limit, right alignment, and a literal U+FFFC that is
not a box. Build with `-p:DorotiShapedParagraphs=true` and a separate
`--artifacts-path` to run them against the shaped layout as well.

Decoration checks measure the pixels of text backgrounds, shadows and lines. The
expected place and thickness of a line come from the tables of the Roboto file, and
its ends from the boxes of its text: wrapped, justified, centered, right to left,
across a placeholder and across a fallback font. They also cover the paint order,
blur, a picture recorded before its paint changed or its image was disposed, and
what lies beyond the bounds of a retained picture. All failures are listed at once.
Run them against the shaped layout too; it adds the ellipsis.

The same checks cover the foreground paint. Text with a gradient that is red
everywhere must match red text wherever the layout puts it, and an outline is
measured on a letter that is a rectangle. Blur, color filter, blend mode and image
are checked as well, and that shadows stay filled and the size does not change.

Generated effect checks draw programs the build made from WGSL. The compiler's own
fixtures are built into the test assembly as an application's effects are: a paint
without children against its formula, a filter whose WGSL padding must not shift
Skia's floats, two children in order, and one kernel compared between its Skia
output and its standalone GPU parameter block. A corrupted program must be refused
and the next sound one must draw. The uniform and child lists are held to the
manifest at load and to Skia's own after compilation. The five framework effects
(the three blur passes, StretchEffect, InkSparkle) are checked for their float
order and behaviour, old and new descriptors both load, and the Testbed's own
assembly is read with each of its eleven manifests. Building this project therefore
builds the WGSL compiler (Rust) and the Testbed.

This uses native Skia CPU surfaces. It does not establish browser GPU appearance,
Android input latency, or physical display frame pacing.
