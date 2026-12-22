// <doroti-reviewed-framework-source />
// Flutter 56b8e1a8: packages/flutter/lib/src/animation/tween.dart
using Doroti.Runtime;
using Doroti.Ui;

namespace Doroti.Framework.Animation;

public delegate T AnimatableCallback<T>(double value);

public abstract class Animatable<T>
{
    protected Animatable() { }

    public static Animatable<T> CreateFromCallback(Func<double, T> callback) =>
        new _CallbackAnimatable__tween<T>(callback);

    public abstract T transform(double t);

    public virtual T evaluate(Animation<double> animation) => transform(animation.value);

    public virtual Animation<T> animate(Animation<double> parent)
    {
        return new _AnimatedEvaluation__tween<T>(parent, this);
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual Animatable<T> chain(Animatable<double> parent)
    {
        return new _ChainedEvaluation__tween<T>(parent, this);
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }
}

internal class _CallbackAnimatable__tween<T> : Animatable<T>
{
    internal virtual Func<double, T> _callback { get; private set; } = default!;

    internal _CallbackAnimatable__tween(Func<double, T> _callback)
    {
        this._callback = _callback;
    }

    public override T transform(double t)
    {
        return _callback(t);
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }
}

internal class _AnimatedEvaluation__tween<T> : Animation<T>, AnimationWithParentMixin<double>
{
    public virtual Animation<double> parent { get; private set; } = default!;
    internal virtual Animatable<T> _evaluatable { get; private set; } = default!;

    internal _AnimatedEvaluation__tween(Animation<double> parent, Animatable<T> _evaluatable)
    {
        this.parent = parent;
        this._evaluatable = _evaluatable;
    }

    public override T value => _evaluatable.evaluate(parent);

    public override string ToString()
    {
        return $"{parent}➩{_evaluatable}➩{value}";
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public override string toStringDetails()
    {
        return $"{base.toStringDetails()} {_evaluatable}";
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public override void addListener(Action listener) => parent.addListener(listener);

    public override void removeListener(Action listener) => parent.removeListener(listener);

    public override void addStatusListener(AnimationStatusListener listener) =>
        parent.addStatusListener(listener);

    public override void removeStatusListener(AnimationStatusListener listener) =>
        parent.removeStatusListener(listener);

    public override AnimationStatus status => parent.status;
}

internal class _ChainedEvaluation__tween<T> : Animatable<T>
{
    internal virtual Animatable<double> _parent { get; private set; } = default!;
    internal virtual Animatable<T> _evaluatable { get; private set; } = default!;

    internal _ChainedEvaluation__tween(Animatable<double> _parent, Animatable<T> _evaluatable)
    {
        this._parent = _parent;
        this._evaluatable = _evaluatable;
    }

    public override T transform(double t)
    {
        return _evaluatable.transform(_parent.transform(t));
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public override string ToString()
    {
        return $"{_parent}➩{_evaluatable}";
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }
}

public interface IDartTween
{
    /// <summary>Null when the end point is not set, also in a tween of a type that has no null.</summary>
    object? begin { get; set; }
    /// <inheritdoc cref="begin"/>
    object? end { get; set; }
    object? evaluate(Animation<double> animation);
    object? transform(double t);
}

public class Tween<T> : Animatable<T>, IDartTween
{
    // In Dart, an end point that was left out is null. In Tween<double> it reads as 0 here, so
    // the tween remembers what was set. IDartTween, which the implicit animations use, tells.
    private T? _begin;
    private T? _end;
    private bool _beginIsSet;
    private bool _endIsSet;

    public virtual T? begin
    {
        get => _begin;
        set
        {
            _begin = value;
            _beginIsSet = value is not null;
        }
    }
    public virtual T? end
    {
        get => _end;
        set
        {
            _end = value;
            _endIsSet = value is not null;
        }
    }

    public Tween() { }

    public Tween(T? begin)
    {
        this.begin = begin;
    }

    /// <summary>Takes the place of a <c>begin</c> that is left out, in <c>new Tween&lt;double&gt;(end: 1)</c>.</summary>
    public readonly struct NoBegin;

    public Tween(NoBegin noBegin = default, T? end = default)
    {
        this.end = end;
    }

    public Tween(T? begin, T? end)
    {
        this.begin = begin;
        this.end = end;
    }

    public virtual T lerp(double t)
    {
        DartRuntimePrimitives.Assert(() => _beginIsSet);
        DartRuntimePrimitives.Assert(() => _endIsSet);
        return DartRuntimePrimitives.LerpTweenValue(
            DartRuntimePrimitives.RequireNonNull(begin),
            DartRuntimePrimitives.RequireNonNull(end),
            t
        );
    }

    public override T transform(double t)
    {
        if (t == 0.0)
        {
            return ((T?)(object?)begin)!;
        }
        if (t == 1.0)
        {
            return ((T?)(object?)end)!;
        }
        return lerp(t);
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public override string ToString() =>
        $"{objectRuntimeTypeFunctions.objectRuntimeType(this, "Animatable")}({((IDartTween)this).begin ?? "null"} → {((IDartTween)this).end ?? "null"})";

    object? IDartTween.begin
    {
        get => _beginIsSet ? begin : null;
        set
        {
            begin = value is null ? default : DartRuntimePrimitives.ConvertValue<T>(value);
            _beginIsSet = value is not null;
        }
    }
    object? IDartTween.end
    {
        get => _endIsSet ? end : null;
        set
        {
            end = value is null ? default : DartRuntimePrimitives.ConvertValue<T>(value);
            _endIsSet = value is not null;
        }
    }

    object? IDartTween.evaluate(Animation<double> animation) => evaluate(animation);

    object? IDartTween.transform(double t) => transform(t);
}

public class ReverseTween<T> : Tween<T>
{
    public virtual Tween<T> parent { get; private set; } = default!;

    public ReverseTween(Tween<T> parent)
    {
        this.parent = parent;
        IDartTween source = parent,
            reversed = this;
        reversed.begin = source.end;
        reversed.end = source.begin;
    }

    public override T lerp(double t) => parent.lerp(1.0 - t);
}

public class ColorTween : Tween<Color?>
{
    public ColorTween(Color? begin = null, Color? end = null)
        : base(begin: begin, end: end) { }

    public override Color? lerp(double t) => DorotiUiLibrary.Color.lerp(begin, end, t);
}

public class SizeTween : Tween<Size?>
{
    public SizeTween(Size? begin = null, Size? end = null)
        : base(begin: begin, end: end) { }

    public override Size? lerp(double t) => DorotiUiLibrary.Size.lerp(begin, end, t);
}

public class RectTween : Tween<Rect?>
{
    public RectTween(Rect? begin = null, Rect? end = null)
        : base(begin: begin, end: end) { }

    public override Rect? lerp(double t) => DorotiUiLibrary.Rect.lerp(begin, end, t);
}

public class IntTween : Tween<long>
{
    public IntTween(long? begin = null, long? end = null)
    {
        IDartTween tween = this;
        tween.begin = begin;
        tween.end = end;
    }

    public override long lerp(double t) => ((begin) + (((end) - (begin)) * t)).round();
}

public class StepTween : Tween<long>
{
    public StepTween(long? begin = null, long? end = null)
    {
        IDartTween tween = this;
        tween.begin = begin;
        tween.end = end;
    }

    public override long lerp(double t) => ((begin) + (((end) - (begin)) * t)).floor();
}

public class ConstantTween<T> : Tween<T>
{
    public ConstantTween(T value)
        : base(begin: value, end: value) { }

    public override T lerp(double t) => ((T?)(object?)begin)!;

    public override string ToString() =>
        $"{objectRuntimeTypeFunctions.objectRuntimeType(this, "ConstantTween")}(value: {begin})";
}

public class CurveTween : Animatable<double>
{
    public virtual Curve curve { get; set; } = default!;

    public CurveTween(Curve curve)
    {
        this.curve = curve;
    }

    public override double transform(double t)
    {
        if ((t == 0.0) || (t == 1.0))
        {
            DartRuntimePrimitives.Assert(() => curve.transform(t).round() == t);
            return t;
        }
        return curve.transform(t);
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public override string ToString() =>
        $"{objectRuntimeTypeFunctions.objectRuntimeType(this, "CurveTween")}(curve: {curve})";
}
