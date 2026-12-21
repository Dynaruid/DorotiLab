using Doroti.Framework.Painting;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;
using Image = Doroti.Framework.Widgets.Image;

namespace DorotiGemApp;

internal static class Tabletop
{
    private static readonly MemoryImage Oak = LoadOak();

    private static MemoryImage LoadOak()
    {
        using var stream = typeof(App).Assembly.GetManifestResourceStream("Gem.oak.jpg")!;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return new MemoryImage(new Uint8List(bytes));
    }

    public static Widget Wood(BookView v, bool studio)
    {
        var table = v.Table;
        var plane = v.Level(-BookView.Thick);
        plane.translate(table.left, table.top);
        return new Positioned(left: 0, top: 0, width: table.width, height: table.height,
            child: new Transform(transform: plane, child: new Image(image: Oak, fit: BoxFit.cover,
                color: studio ? Studio.Filter : null, colorBlendMode: BlendMode.modulate,
                excludeFromSemantics: true)));
    }

    // Project the same window onto the oak and both leaves. The vertical bars
    // run along the beam. The crossbar lands farther away on the lower plane.
    public static void Daylight(Canvas c, BookView v, Offset beam, Rect area, Offset origin, bool paper, double lift = 0)
    {
        double span = Math.Max(v.Width, v.Height);
        var center = new Offset(v.W / 2, v.H / 2) - origin;
        if (!paper) center += beam * BookView.Thick;
        var across = new Offset(beam.dy, -beam.dx);
        var down = beam - across * .48;
        down /= down.distance;
        // Let the frame dissolve as a leaf lifts out of the plane of the book.
        uint opacity = paper ? (uint)(39 * (1 - lift)) : 94;
        const uint tint = 0x263248;
        Color clear = new(tint), shade = new(opacity << 24 | tint), soft = new(opacity / 3 << 24 | tint);
        c.drawRect(area, new Paint { shader = Doroti.Ui.Gradient.linear(center - across * span, center + across * span,
            [shade, clear, clear, soft, shade, shade, soft, clear, clear, soft, shade, shade, soft, clear, clear, shade],
            [.17, .21, .354, .363, .371, .380, .388, .397, .618, .627, .635, .644, .652, .661, .79, .84]) });
        c.drawRect(area, new Paint { shader = Doroti.Ui.Gradient.linear(center - down * span, center + down * span,
            [shade, clear, clear, soft, shade, shade, soft, clear, clear, soft, shade],
            [.14, .19, .343, .355, .365, .378, .388, .40, .636, .656, .682]) });
    }
}
