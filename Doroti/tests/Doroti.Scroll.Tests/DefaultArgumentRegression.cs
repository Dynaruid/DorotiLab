using System.Reflection;
using Doroti.Framework.Animation;
using Doroti.Framework.Foundation;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Runtime;
using Doroti.Ui;

/// <summary>
/// Dart defaults that are not C# constants arrive as null (or as the first enum value) unless the
/// method restores them. Each case here crashed or gave another result when the argument was left out.
/// </summary>
internal static class DefaultArgumentRegression
{
    internal static async Task RunAsync()
    {
        var side = new BorderSide(width: 3);

        var box = BoxBorder.CreateAll();
        Check(box.top is { width: 1.0, style: BorderStyle.solid, strokeAlign: BorderSide.strokeAlignInside },
            "BoxBorder.all draws a solid border of width 1 inside the box");
        var symmetric = Border.CreateSymmetric(vertical: side);
        Check(symmetric.left == side && symmetric.top == BorderSide.none && !symmetric.isUniform,
            "Border.symmetric leaves the other sides without a border");
        var table = TableBorder.CreateSymmetric(inside: side);
        Check(table.horizontalInside == side && table.top == BorderSide.none && table.borderRadius == BorderRadius.zero,
            "TableBorder.symmetric leaves the outside without a border");
        var canvas = new Canvas(new PictureRecorder());
        BordersLibrary.paintBorder(canvas, Rect.fromLTWH(0, 0, 10, 10), top: side);
        BoxBorder.paintNonUniformBorder(canvas, Rect.fromLTWH(0, 0, 10, 10), null, TextDirection.ltr,
            left: side, color: new Color(0xFF000000));

        RenderBox Item() => new RenderConstrainedBox(additionalConstraints: BoxConstraints.CreateTight(new Size(30, 10)));
        var wrap = new RenderWrap(textDirection: TextDirection.ltr);
        wrap.addAll([Item(), Item(), Item()]);
        Check(wrap.getDryLayout(new BoxConstraints(maxWidth: 70)) == new Size(60, 20),
            "a wrap computes its dry layout with the dry layouts of its children");

        var parent = new RecordingParent { child = new RenderConstrainedBox(additionalConstraints: new BoxConstraints()) };
        parent.child.showOnScreen(duration: Duration.Create(milliseconds: 100));
        Check(ReferenceEquals(parent.Curve, Curves.ease), "showOnScreen eases when no curve is given");

        var input = new TextInputConfiguration();
        Check(input.inputType == TextInputType.text && input.allowedMimeTypes.Count == 0
            && ReferenceEquals(input.autofillConfiguration, AutofillConfiguration.disabled) && input.toJson().Count > 0,
            "a text input configuration without arguments can be sent to the platform");
        Check(new EventChannel("events").codec is StandardMethodCodec, "an event channel uses the standard codec");

        foreach (var (method, reason) in new[]
        {
            (nameof(ScaffoldMessengerState.hideCurrentMaterialBanner), MaterialBannerClosedReason.hide),
            (nameof(ScaffoldMessengerState.removeCurrentMaterialBanner), MaterialBannerClosedReason.remove),
        })
        {
            var actual = typeof(ScaffoldMessengerState).GetMethod(method)!.GetParameters()[0].DefaultValue;
            Check(Equals(actual is MaterialBannerClosedReason value ? value : (MaterialBannerClosedReason)Convert.ToInt32(actual), reason),
                $"{method} reports the reason {reason}");
        }

        // The picker needs an app to open. Reaching the context, which a locale requires, shows that
        // the dates were prepared with the default calendar.
        try
        {
            await Date_pickerLibrary.showDateRangePicker(DispatchProxy.Create<BuildContext, ContextProxy>(),
                firstDate: new DateTime(2026, 1, 1), lastDate: new DateTime(2026, 12, 31), locale: new Locale("en"));
            Check(false, "the range picker needs a context");
        }
        catch (Exception error)
        {
            Check(error.GetBaseException() is ContextReached, $"the range picker has a default calendar: {error.GetBaseException()}");
        }

        Console.WriteLine("PASS: omitted arguments take Dart's defaults in borders, wraps, reveal animations, platform channels and pickers");
    }

    private sealed class RecordingParent : RenderProxyBox
    {
        internal Curve? Curve;
        public override void showOnScreen(RenderObject? descendant = null, Rect? rect = null, Duration duration = default,
            Curve curve = default!) => Curve = curve;
    }

    private sealed class ContextReached : Exception;

    public class ContextProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args) => throw new ContextReached();
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
