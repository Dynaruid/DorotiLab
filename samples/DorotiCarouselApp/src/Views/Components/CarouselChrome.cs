using Doroti.Framework.Foundation;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Ui;
using DorotiCarouselApp.Models;
using TextStyle = Doroti.Framework.Painting.TextStyle;

namespace DorotiCarouselApp.Views.Components;

internal static class CarouselChrome
{
    private const double ControlHeight = 44;
    public static readonly Color Background = new(0xff111318);
    public static readonly Color Ink = new(0xfff7f6f3);
    public static readonly Color Muted = new(0xffd8d6d2);
    private static readonly Color Accent = new(0xfff0e8db);
    private static readonly Color AccentInk = new(0xff201e1a);

    public static Widget Label(string text, double size = 16, FontWeight? weight = null, Color? color = null,
        double? spacing = null, long? maxLines = null) =>
        new Text(text, maxLines: maxLines, overflow: maxLines is null ? TextOverflow.clip : TextOverflow.ellipsis,
            style: new TextStyle(fontSize: size, height: 1.2, letterSpacing: spacing, fontWeight: weight, color: color ?? Ink));

    public static Widget Floating(Alignment alignment, Widget child, bool bottomInset = true) => new SafeArea(
        top: alignment.y < 0, bottom: alignment.y > 0 && bottomInset, child: new Padding(
            padding: EdgeInsets.CreateAll(16), child: new Align(alignment: alignment, child: child)));

    public static Widget Capsule(Widget child) => Panel(child, radius: 100);

    public static Widget CapsuleLabel(string text, bool compact = false, IconData? icon = null)
    {
        var label = Label(text, 13, FontWeight.w500, maxLines: 1);
        var content = icon is null ? label : new Row(mainAxisSize: MainAxisSize.min, children:
            [new Icon(icon, size: 16, color: Muted), new SizedBox(width: 8), new Flexible(child: label)]);
        return new IgnorePointer(child: Capsule(new ConstrainedBox(
            constraints: new BoxConstraints(minHeight: compact ? 32 : ControlHeight), child: new Padding(
                padding: EdgeInsets.CreateSymmetric(horizontal: compact ? 12 : 16, vertical: 7),
                child: new Align(alignment: Alignment.center, widthFactor: 1, heightFactor: 1, child: content)))));
    }

    private static Widget Panel(Widget child, double radius)
    {
        var corners = BorderRadius.CreateCircular(radius);
        return new DecoratedBox(decoration: new BoxDecoration(borderRadius: corners,
            boxShadow: [new BoxShadow(color: new Color(0x24000000), offset: new Offset(0, 6), blurRadius: 22)]),
            child: new ClipRRect(borderRadius: corners, clipBehavior: Clip.antiAlias, child: new BackdropFilter(
                filter: new ImageFilter(sigmaX: 20, sigmaY: 20),
                child: new DecoratedBox(decoration: new BoxDecoration(
                    gradient: new LinearGradient(begin: Alignment.topCenter, end: Alignment.bottomCenter,
                        colors: [new Color(0x861c1d22), new Color(0xa01a1b20), new Color(0xb214161c)],
                        stops: [0, 0.42, 1]),
                    borderRadius: corners, border: Border.CreateAll(color: new Color(0x46fffaf0), width: 0.65)),
                    child: child))));
    }

    public static Widget Dock(Widget child) => Floating(Alignment.bottomCenter, new ConstrainedBox(
        constraints: new BoxConstraints(maxWidth: 680), child: Panel(child, radius: 22)));

    public static Widget Status(string title, string detail, double size) => new Column(
        mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.start, children:
        [Label(title, size, FontWeight.w500, spacing: -0.4, maxLines: 1), new SizedBox(height: 4),
            Label(detail, 12, color: Muted, maxLines: 1)]);

    public static Widget Button(string text, Action? onTap, string key, IconData icon, bool primary = false)
    {
        var color = onTap is null ? Muted : primary ? AccentInk : Ink;
        var glyph = new Icon(icon, size: 16, color: color);
        var label = new Flexible(child: Label(text, 13, primary ? FontWeight.w600 : FontWeight.w500, color, maxLines: 1));
        return new TextButton(key: new ValueKey<string>(key), onPressed: onTap,
            style: TextButton.styleFrom(foregroundColor: color, backgroundColor: primary ? Accent : null,
                disabledBackgroundColor: new Color(0x24ffffff), minimumSize: new Size(ControlHeight, ControlHeight),
                tapTargetSize: MaterialTapTargetSize.shrinkWrap, visualDensity: VisualDensity.standard,
                padding: EdgeInsets.CreateSymmetric(horizontal: 16, vertical: 8),
                shape: new RoundedRectangleBorder(borderRadius: BorderRadius.CreateCircular(24))),
            child: new Row(mainAxisSize: MainAxisSize.min, children:
                [primary ? label : glyph, new SizedBox(width: 8), primary ? glyph : label]));
    }

    public static Widget IconAction(string tooltip, IconData icon, Action onTap, string? key = null) => new IconButton(
        key: key is null ? null : new ValueKey<string>(key), tooltip: tooltip, onPressed: onTap,
        style: IconButton.styleFrom(foregroundColor: Ink, minimumSize: new Size(ControlHeight, ControlHeight),
            tapTargetSize: MaterialTapTargetSize.shrinkWrap, visualDensity: VisualDensity.standard),
        icon: new Icon(icon, size: 18));

    public static Widget Dots(IReadOnlyList<DemoInfo> demos, int selected, Action<int> select) => new Row(children:
        demos.Select((demo, index) =>
        {
            var active = index == selected;
            var indicator = new Container(width: active ? 15 : 4, height: 4, decoration: new BoxDecoration(
                color: active ? Accent : new Color(0x68f7f6f3), borderRadius: BorderRadius.CreateCircular(4)));
            return (Widget)new Expanded(child: new Semantics(selected: active, label: $"Show {demo.Title}",
                child: new Tooltip(message: demo.Title, excludeFromSemantics: true, child: new TextButton(
                    onPressed: () => select(index), style: TextButton.styleFrom(minimumSize: new Size(0, ControlHeight),
                        padding: EdgeInsets.zero, tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                        visualDensity: VisualDensity.standard, foregroundColor: Ink), child: indicator))));
        }).ToList());

    public static Widget EdgeShade(bool top = true, bool bottom = true, double extent = 0.19) => new IgnorePointer(
        child: new DecoratedBox(decoration: new BoxDecoration(
            gradient: new LinearGradient(begin: Alignment.topCenter, end: Alignment.bottomCenter,
                colors: [Background.withOpacity(top ? 0.68 : 0), Background.withOpacity(0),
                    Background.withOpacity(0), Background.withOpacity(bottom ? 0.60 : 0)],
                stops: [0, extent, 1 - extent, 1]))));
}
