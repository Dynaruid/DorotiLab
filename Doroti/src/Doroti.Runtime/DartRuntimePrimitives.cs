using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Doroti.Runtime;

public sealed class AssertionError(object? message = null)
    : Exception(message?.ToString() ?? "Assertion failed.");

public sealed class NoSuchMethodError(object? message = null)
    : Exception(message?.ToString() ?? "No such method.");

public sealed class TypeError(object? message = null)
    : Exception(message?.ToString() ?? "Type error.");

/// <summary>Describes a Future that completed without an explicit await.</summary>
public sealed record DartFutureDiagnostic(string Operation, Exception Exception);

/// <summary>Typed value contract used by the generic Dart Tween lowering.</summary>
public interface IDartTweenValue<T>
{
    T LerpTo(T end, double t);
}

/// <summary>Runtime bindings for Dart semantics that do not belong to a Flutter framework type.</summary>
public static class DartRuntimePrimitives
{
    /// <summary>Host error sink for intentionally unawaited Futures.</summary>
    public static Action<DartFutureDiagnostic>? FutureDiagnosticSink { get; set; }

    // Kept non-const so Roslyn does not reject the explicit Dart fallback arm
    // after proving that all currently named CLR enum members were matched.
    public static bool NonExhaustiveSwitchGuard => true;

    public static List<T> CreateList<T>(long length, Func<long, T> generator) =>
        Enumerable.Range(0, checked((int)length)).Select(index => generator(index)).ToList();

    public static DateTime CreateDateTime(
        long year,
        long month = 1,
        long day = 1,
        long hour = 0,
        long minute = 0,
        long second = 0,
        long millisecond = 0,
        long microsecond = 0
    ) =>
        // Dart constructors normalize overflowing fields (for example month 13
        // and day 0). Keep that behavior within System.DateTime's supported range.
        new DateTime(checked((int)year), 1, 1, 0, 0, 0, DateTimeKind.Unspecified)
            .AddMonths(checked((int)(month - 1)))
            .AddTicks(
                checked(
                    ((day - 1) * TimeSpan.TicksPerDay)
                    + (hour * TimeSpan.TicksPerHour)
                    + (minute * TimeSpan.TicksPerMinute)
                    + (second * TimeSpan.TicksPerSecond)
                    + (millisecond * TimeSpan.TicksPerMillisecond)
                    + (microsecond * 10)
                )
            );

    private sealed class DartNullRuntimeType;

    public static Exception AsException(object? value) =>
        value as Exception ?? new Exception(value?.ToString() ?? "A null value was thrown.");

    public static IEnumerable<T> ConvertEnumerable<T>(System.Collections.IEnumerable values)
    {
        foreach (var value in values)
        {
            if (value is T typed)
            {
                yield return typed;
            }
            else
            {
                yield return (T)
                    Convert.ChangeType(value!, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
            }
        }
    }

    public static DartMap<TKey, TValue> ConvertMap<TKey, TValue>(
        System.Collections.IDictionary values
    )
    {
        if (values is DartMap<TKey, TValue> alreadyTyped)
        {
            return alreadyTyped;
        }
        var result = new DartMap<TKey, TValue>();
        foreach (System.Collections.DictionaryEntry entry in values)
        {
            var key = entry.Key is TKey typedKey
                ? typedKey
                : (TKey)
                    Convert.ChangeType(
                        entry.Key!,
                        Nullable.GetUnderlyingType(typeof(TKey)) ?? typeof(TKey)
                    );
            var value = entry.Value is TValue typedValue
                ? typedValue
                : (TValue)
                    Convert.ChangeType(
                        entry.Value!,
                        Nullable.GetUnderlyingType(typeof(TValue)) ?? typeof(TValue)
                    );
            result[key] = value;
        }
        return result;
    }

    /// <summary>A value type that already has the requested static type needs no conversion.
    /// Overload resolution picks this for such arguments, so a double, bool or enum is not
    /// boxed on its way through the object overload. Reference types keep the object
    /// overload, whose nullable parameter the generated code relies on.</summary>
    public static T ConvertValue<T>(T value)
        where T : struct => value;

    /// <summary>Converts a dynamically typed Dart value to the statically emitted CLR contract.</summary>
    public static T ConvertValue<T>(object? value)
    {
        if (value is T typed)
        {
            return typed;
        }
        if (value is null)
        {
            return default!;
        }
        var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        if (target.IsEnum)
        {
            return (T)
                Enum.ToObject(target, Convert.ChangeType(value, Enum.GetUnderlyingType(target))!);
        }
        return (T)Convert.ChangeType(value, target);
    }

    public static Action? AdaptAsyncCallback(Func<Future>? callback) =>
        callback is null ? null : () => Observe(callback(), "adapted async callback");

    public static StackTrace StackTraceFrom(object? value) =>
        value is StackTrace stackTrace ? stackTrace : new StackTrace(true);

    public static long MillisecondsSinceEpoch(DateTime value) =>
        new DateTimeOffset(value).ToUnixTimeMilliseconds();

    public static long? MillisecondsSinceEpoch(DateTime? value) =>
        value is { } resolved ? new DateTimeOffset(resolved).ToUnixTimeMilliseconds() : null;

    [return: NotNull]
    public static T RequireReference<T>([NotNull] T value) =>
        value is null ? throw new NullReferenceException("A required value was null.") : value;

    /// <summary>Evaluates a Dart null-aware member access without applying <c>?.</c> to an unconstrained result type.</summary>
    public static TResult? NullAware<TTarget, TResult>(
        TTarget? target,
        Func<TTarget, TResult> access
    )
        where TTarget : class
    {
        ArgumentNullException.ThrowIfNull(access);
        return target is null ? default : access(target);
    }

    public static T Min<T>(T left, T right) =>
        Comparer<T>.Default.Compare(left, right) <= 0 ? left : right;

    public static T Max<T>(T left, T right) =>
        Comparer<T>.Default.Compare(left, right) >= 0 ? left : right;

    /// <summary>
    /// Dart's == between a value stored as an object and a typed value, without boxing the latter.
    /// </summary>
    public static bool StoredValueEquals<T>(object? stored, T value) =>
        stored is T typed
            ? EqualityComparer<T>.Default.Equals(typed, value)
            : stored is null && value is null;

    /// <summary>
    /// Implements Dart's identity relation without boxing value types into a false
    /// <see cref="ReferenceEquals(object?, object?)"/> comparison. Floating-point
    /// identity preserves the sign of zero and the NaN payload.
    /// </summary>
    public static bool Identical<T>(T left, T right) =>
        typeof(T).IsValueType
            ? EqualityComparer<T>.Default.Equals(left, right)
            : ReferenceEquals(left, right);

    public static bool Identical(double left, double right) =>
        BitConverter.DoubleToInt64Bits(left) == BitConverter.DoubleToInt64Bits(right);

    public static bool Identical(double? left, double? right) =>
        left.HasValue == right.HasValue && (!left.HasValue || Identical(left.Value, right!.Value));

    public static void Noop() { }

    /// <summary>Observes an intentionally fire-and-forget Future.</summary>
    public static void Observe(Future future, string operation = "fire-and-forget")
    {
        ArgumentNullException.ThrowIfNull(future);
        ObserveTask(future.asTask(), operation);
    }

    /// <summary>Observes a task created by a host callback or scheduler.</summary>
    public static void ObserveTask(Task task, string operation = "fire-and-forget")
    {
        ArgumentNullException.ThrowIfNull(task);
        _ = ObserveTaskAsync(task, operation);
    }

    private static async Task ObserveTaskAsync(Task task, string operation)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Cancellation is an expected Dart Future completion state.
        }
        catch (Exception error)
        {
            try
            {
                FutureDiagnosticSink?.Invoke(new DartFutureDiagnostic(operation, error));
            }
            catch (Exception diagnosticError)
            {
                Debug.WriteLine($"Doroti Future diagnostic sink failed: {diagnosticError}");
            }
            Debug.WriteLine($"Doroti unobserved Future failure in {operation}: {error}");
        }
    }

    /// <summary>
    /// Observes a discarded Future when a Dart null-aware invocation produced one.
    /// A null result means the receiver was null and the invocation did not run.
    /// </summary>
    public static void Ignore(Future? future)
    {
        if (future is not null)
        {
            Observe(future);
        }
    }

    public static void Ignore<T>(T value)
    {
        if (value is Future future)
        {
            Observe(future);
        }
    }

    /// <summary>Typed implementation of Dart Tween's default interpolation.</summary>
    public static T LerpTweenValue<T>(T begin, T end, double t)
    {
        if (begin is IDartTweenValue<T> typedBegin)
        {
            return typedBegin.LerpTo(end, t);
        }
        // Dart's Tween<double?> interpolates like Tween<double>; a nullable value boxes as its value.
        if (typeof(T) == typeof(double) || typeof(T) == typeof(double?))
        {
            var result =
                (double)(object)begin! + (((double)(object)end! - (double)(object)begin!) * t);
            return (T)(object)result;
        }
        if (typeof(T) == typeof(float))
        {
            var result = (float)(
                (float)(object)begin! + (((float)(object)end! - (float)(object)begin!) * (float)t)
            );
            return (T)(object)result;
        }
        if (typeof(T) == typeof(System.Numerics.Vector2))
        {
            var beginVector = (System.Numerics.Vector2)(object)begin!;
            var endVector = (System.Numerics.Vector2)(object)end!;
            return (T)
                (object)System.Numerics.Vector2.Lerp(beginVector, endVector, checked((float)t));
        }
        throw new TypeError(
            $"Tween<{typeof(T).Name}> requires a typed interpolation implementation."
        );
    }

    /// <summary>Implements the runtime cast performed by Dart's <c>as T</c>.</summary>
    public static T RequireNonNull<T>(T? value)
    {
        if (value is null)
        {
            throw new TypeError("A non-null Tween value was required.");
        }
        return value!;
    }

    /// <summary>Evaluates a Dart void expression used in a dynamic value context.</summary>
    public static object? CaptureVoid(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        action();
        return null;
    }

    public static T? LerpNullable<T>(T? a, T? b, double t, Func<T?, T?, double, T> lerp)
        where T : struct =>
        EqualityComparer<T?>.Default.Equals(a, b) || t == 0 ? a
        : t == 1 ? b
        : lerp(a, b, t);

    /// <summary>Implements Dart's postfix null assertion for reference types.</summary>
    public static T RequireNotNull<T>(T? value)
        where T : class => value ?? throw new NullReferenceException("A required value was null.");

    [Conditional("DEBUG")]
    public static void Assert(Func<bool> condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        if (!condition())
        {
            throw new AssertionError("A generated assertion failed.");
        }
    }

    [Conditional("DEBUG")]
    public static void Assert(Func<bool> condition, Func<object?> message)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(message);
        if (!condition())
        {
            throw new AssertionError(message()?.ToString() ?? "A generated assertion failed.");
        }
    }

    /// <summary>The text of a value as Dart writes it: null has one too.</summary>
    public static string Text(object? value) => value?.ToString() ?? "null";

    public static string RuntimeTypeName(object? value) =>
        value switch
        {
            null => "Null",
            string => "String",
            int => "int",
            double => "double",
            bool => "bool",
            _ => value.GetType().Name,
        };

    public static Type RuntimeType(object? value) =>
        value?.GetType() ?? typeof(DartNullRuntimeType);
}
