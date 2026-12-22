// <doroti-reviewed-framework-source />
// Flutter 56b8e1a8: packages/flutter/lib/src/scheduler/binding.dart
using System.Diagnostics;
using Doroti.Runtime;
using Doroti.Ui;

namespace Doroti.Framework.Scheduler;

public static partial class BindingLibrary
{
    public static double timeDilation
    {
        get => _timeDilation;
        set
        {
            DartRuntimePrimitives.Assert(() => value > 0.0);
            if (_timeDilation == value)
            {
                return;
            }
            SchedulerBinding._instance?.resetEpoch();
            _timeDilation = value;
        }
    }
}

public static partial class BindingLibrary
{
    internal static double _timeDilation = 1.0;
}

public delegate void FrameCallback(Duration timeStamp);

public delegate object TaskCallback<T>();

public delegate bool SchedulingStrategy(long priority, SchedulerBinding scheduler);

internal interface IScheduledTaskEntry
{
    long priority { get; }
    StackTrace debugStack { get; set; }
    void run();
}

internal class _TaskEntry<T> : IScheduledTaskEntry
{
    public virtual Func<object> task { get; private set; } = default!;
    public virtual long priority { get; private set; } = default!;
    public virtual string? debugLabel { get; private set; }
    public virtual Flow? flow { get; private set; }
    public virtual StackTrace debugStack { get; set; } = default!;
    public virtual Completer<T> completer { get; private set; } = new Completer<T>();

    internal _TaskEntry(Func<object> task, long priority, string? debugLabel, Flow? flow)
    {
        this.task = task;
        this.priority = priority;
        this.debugLabel = debugLabel;
        this.flow = flow;
    }

    public virtual void run()
    {
        try
        {
            if (!ConstantsLibrary.kReleaseMode)
            {
                Timeline.timeSync(
                    debugLabel ?? "Scheduled Task",
                    () =>
                    {
                        completer.complete(task());
                    },
                    flow: (flow is not null) ? Flow.step(flow!.id) : null
                );
            }
            else
            {
                completer.complete(task());
            }
        }
        catch (Exception error)
        {
            completer.completeError(error);
            throw; // The scheduler still reports this failure and advances its queue.
        }
    }
}

internal class _FrameCallbackEntry
{
    public virtual Action<Duration> callback { get; private set; } = default!;
    public static StackTrace? debugCurrentCallbackStack = default;
    public virtual StackTrace? debugStack { get; set; } = default;

    internal _FrameCallbackEntry(Action<Duration> callback, bool rescheduling = false)
    {
        this.callback = callback;
    }
}

public enum SchedulerPhase
{
    idle,
    transientCallbacks,
    midFrameMicrotasks,
    persistentCallbacks,
    postFrameCallbacks,
}

internal delegate void _PerformanceModeCleanupCallback();

public class PerformanceModeRequestHandle
{
    internal virtual Action? _cleanup { get; set; } = default;

    public PerformanceModeRequestHandle(Action _cleanup)
    {
        this._cleanup = _cleanup;
    }

    public virtual void dispose()
    {
        DartRuntimePrimitives.Assert(() => _cleanup is not null);
        DartRuntimePrimitives.Assert(() =>
            Foundation.DebugLibrary.debugMaybeDispatchDisposed(this)
        );
        _cleanup!();
        _cleanup = null;
    }
}

public abstract class SchedulerBinding : BindingBase
{
    private static readonly Doroti.Ui.DispatcherLocal<SchedulerBinding?> _contextLocal_instance = new(() => default);
    internal static SchedulerBinding? _instance { get => _contextLocal_instance.Value; set => _contextLocal_instance.Value = value; }
    internal virtual List<Action<List<FrameTiming>>> _timingsCallbacks { get; private set; } =
        new List<Action<List<FrameTiming>>>();
    internal virtual AppLifecycleState? _lifecycleState { get; set; } = default;
    public virtual SchedulingStrategy schedulingStrategy { get; set; } =
        BindingLibrary.defaultSchedulingStrategy;
    internal virtual System.Collections.Generic.PriorityQueue<IScheduledTaskEntry, long> _taskQueue
    {
        get;
        private set;
    } = new(Comparer<long>.Create((left, right) => right.CompareTo(left)));
    internal virtual bool _hasRequestedAnEventLoopCallback { get; set; } = false;
    internal virtual long _nextFrameCallbackId { get; set; } = 0L;
    internal virtual DartMap<long, _FrameCallbackEntry> _transientCallbacks { get; set; } =
        new DartMap<long, _FrameCallbackEntry>();
    internal virtual HashSet<long> _removedIds { get; private set; } = new HashSet<long>();
    internal virtual List<Action<Duration>> _persistentCallbacks { get; private set; } =
        new List<Action<Duration>>();
    internal virtual List<Action<Duration>> _postFrameCallbacks { get; private set; } =
        new List<Action<Duration>>();
    internal virtual Completer<object?>? _nextFrameCompleter { get; set; } = default;
    internal virtual bool _hasScheduledFrame { get; set; } = false;
    internal virtual SchedulerPhase _schedulerPhase { get; set; } = SchedulerPhase.idle;
    internal virtual bool _framesEnabled { get; set; } = true;
    internal virtual bool _warmUpFrame { get; set; } = false;
    internal virtual Duration? _firstRawTimeStampInEpoch { get; set; } = default;
    internal virtual Duration _epochStart { get; set; } = Duration.zero;
    internal virtual Duration _lastRawTimeStamp { get; set; } = Duration.zero;
    internal virtual Duration? _currentFrameTimeStamp { get; set; } = default;
    internal virtual long _debugFrameNumber { get; set; } = 0L;
    internal virtual string? _debugBanner { get; set; } = default;
    internal virtual bool _rescheduleAfterWarmUpFrame { get; set; } = false;
    internal virtual TimelineTask? _frameTimelineTask { get; private set; } =
        ConstantsLibrary.kReleaseMode ? null : new TimelineTask();
    internal virtual DartPerformanceMode? _performanceMode { get; set; } = default;
    internal virtual long _numPerformanceModeRequests { get; set; } = 0L;

    protected SchedulerBinding(PlatformDispatcher? platformDispatcher = null)
        : base(platformDispatcher) { }

    protected override void initInstances()
    {
        base.initInstances();
        _instance = this;
        if (!ConstantsLibrary.kReleaseMode)
        {
            addTimingsCallback(
                (timings) =>
                {
                    timings.forEach(_profileFramePostEvent);
                }
            );
        }
    }

    public static SchedulerBinding instance => checkInstance(_instance);

    public override void Dispose()
    {
        _framesEnabled = false;
        _hasScheduledFrame = false;
        _transientCallbacks.Clear();
        _persistentCallbacks.Clear();
        _postFrameCallbacks.Clear();
        _timingsCallbacks.Clear();
        _taskQueue.Clear();
        platformDispatcher.onBeginFrame = null;
        platformDispatcher.onDrawFrame = null;
        if (ReferenceEquals(_instance, this)) _instance = null;
        base.Dispose();
    }

    public virtual void addTimingsCallback(Action<List<FrameTiming>> callback)
    {
        _timingsCallbacks.Add(callback);
        if (_timingsCallbacks.Count == 1L)
        {
            DartRuntimePrimitives.Assert(() => platformDispatcher.onReportTimings is null);
            platformDispatcher.onReportTimings = _executeTimingsCallbacks;
        }
        DartRuntimePrimitives.Assert(() =>
            Equals(
                platformDispatcher.onReportTimings,
                (Action<List<FrameTiming>>)_executeTimingsCallbacks
            )
        );
    }

    public virtual void removeTimingsCallback(Action<List<FrameTiming>> callback)
    {
        DartRuntimePrimitives.Assert(() => _timingsCallbacks.Contains(callback));
        _timingsCallbacks.Remove(callback);
        if (_timingsCallbacks.Count == 0)
        {
            platformDispatcher.onReportTimings = null;
        }
    }

    internal virtual void _executeTimingsCallbacks(List<FrameTiming> timings)
    {
        var clonedCallbacks = new List<Action<List<FrameTiming>>>(_timingsCallbacks);
        foreach (var callback in clonedCallbacks)
        {
            try
            {
                if (_timingsCallbacks.Contains(callback))
                {
                    callback(timings);
                }
            }
            catch (Exception exception)
            {
                var stack = new StackTrace();
                InformationCollector? collector = default!;
                DartRuntimePrimitives.Assert(() =>
                {
                    collector = () =>
                        new List<DiagnosticsNode>
                        {
                            new DiagnosticsProperty<Action<List<FrameTiming>>>(
                                "The TimingsCallback that gets executed was",
                                callback,
                                style: DiagnosticsTreeStyle.errorProperty
                            ),
                        };
                    return true;
                });
                FlutterError.reportError(
                    new FlutterErrorDetails(
                        exception: exception,
                        stack: stack,
                        context: new ErrorDescription("while executing callbacks for FrameTiming"),
                        informationCollector: collector
                    )
                );
            }
        }
    }

    protected override void initServiceExtensions()
    {
        base.initServiceExtensions();
        if (!ConstantsLibrary.kReleaseMode)
        {
            registerNumericServiceExtension(
                name: SchedulerServiceExtensions.timeDilation.ToString(),
                getter: () => BindingLibrary.timeDilation,
                setter: (value) =>
                {
                    BindingLibrary.timeDilation = value;
                }
            );
        }
    }

    public virtual AppLifecycleState? lifecycleState => _lifecycleState;

    public virtual void resetInternalState()
    {
        _lifecycleState = null;
        _framesEnabled = true;
    }

    public virtual void handleAppLifecycleStateChanged(AppLifecycleState state)
    {
        if (lifecycleState == state)
        {
            return;
        }
        _lifecycleState = state;
        switch (state)
        {
            case var __case15339 when (__case15339 == AppLifecycleState.resumed):
            case var __case15377 when (__case15377 == AppLifecycleState.inactive):
            {
                _setFramesEnabledState(true);
                break;
            }
            case var __case15454 when (__case15454 == AppLifecycleState.hidden):
            case var __case15491 when (__case15491 == AppLifecycleState.paused):
            case var __case15528 when (__case15528 == AppLifecycleState.detached):
            {
                _setFramesEnabledState(false);
                break;
            }
        }
    }

    public virtual Future<T> scheduleTask<T>(
        Func<object> task,
        Priority priority,
        string? debugLabel = null,
        Flow? flow = null
    )
    {
        bool isFirstTask = _taskQueue.Count == 0;
        var entry = new _TaskEntry<T>(task, priority.value, debugLabel, flow);
        _taskQueue.Enqueue(entry, entry.priority);
        if (isFirstTask && !locked)
        {
            _ensureEventLoopCallback();
        }
        return entry.completer.future;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual Future<T> scheduleTask<T>(
        Func<T> task,
        Priority priority,
        string? debugLabel = null,
        Flow? flow = null
    ) => scheduleTask<T>(() => (object?)task()!, priority, debugLabel, flow);

    protected override void unlocked()
    {
        base.unlocked();
        if (_taskQueue.Count != 0)
        {
            _ensureEventLoopCallback();
        }
    }

    internal virtual void _ensureEventLoopCallback()
    {
        DartRuntimePrimitives.Assert(() => !locked);
        DartRuntimePrimitives.Assert(() => _taskQueue.Count != 0);
        if (_hasRequestedAnEventLoopCallback)
        {
            return;
        }
        _hasRequestedAnEventLoopCallback = true;
        Runtime.Timer.run(_runTasks);
    }

    internal virtual void _runTasks()
    {
        _hasRequestedAnEventLoopCallback = false;
        if (handleEventLoopCallback())
        {
            _ensureEventLoopCallback();
        }
    }

    public virtual bool handleEventLoopCallback()
    {
        if ((_taskQueue.Count == 0) || locked)
        {
            return false;
        }
        IScheduledTaskEntry entry = _taskQueue.Peek();
        if (schedulingStrategy(entry.priority, this))
        {
            try
            {
                _taskQueue.Dequeue();
                entry.run();
            }
            catch (Exception exception)
            {
                var exceptionStack = new StackTrace();
                StackTrace? callbackStack = default!;
                DartRuntimePrimitives.Assert(() =>
                {
                    callbackStack = entry.debugStack;
                    return true;
                });
                FlutterError.reportError(
                    new FlutterErrorDetails(
                        exception: exception,
                        stack: exceptionStack,
                        library: "scheduler library",
                        context: new ErrorDescription("during a task callback"),
                        informationCollector: (callbackStack is null)
                            ? null
                            : (
                                () =>
                                {
                                    return new List<DiagnosticsNode>
                                    {
                                        new DiagnosticsStackTrace(
                                            "\nThis exception was thrown in the context of a scheduler callback. "
                                                + "When the scheduler callback was _registered_ (as opposed to when the "
                                                + "exception was thrown), this was the stack",
                                            callbackStack
                                        ),
                                    };
                                }
                            )
                    )
                );
            }
            return _taskQueue.Count != 0;
        }
        return true;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual long transientCallbackCount => _transientCallbacks.Count;

    public virtual long scheduleFrameCallback(
        Action<Duration> callback,
        bool rescheduling = false,
        bool scheduleNewFrame = true
    )
    {
        if (scheduleNewFrame)
        {
            scheduleFrame();
        }
        _nextFrameCallbackId += 1L;
        _transientCallbacks[_nextFrameCallbackId] = new _FrameCallbackEntry(
            callback,
            rescheduling: rescheduling
        );
        return _nextFrameCallbackId;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual void cancelFrameCallbackWithId(long id)
    {
        DartRuntimePrimitives.Assert(() => id > 0L);
        _transientCallbacks.remove(id);
        _removedIds.Add(id);
    }

    public virtual bool debugAssertNoTransientCallbacks(string reason)
    {
        DartRuntimePrimitives.Assert(() =>
        {
            if (transientCallbackCount > 0L)
            {
                long count = transientCallbackCount;
                var callbacks = new DartMap<long, _FrameCallbackEntry>(_transientCallbacks);
                FlutterError.reportError(
                    new FlutterErrorDetails(
                        exception: reason,
                        library: "scheduler library",
                        informationCollector: () =>
                            [
                                new ErrorDescription(
                                    count == 1L
                                        ? "There was one transient callback left. "
                                            + "The stack trace for when it was registered is as follows:"
                                        : $"There were {count} transient callbacks left. "
                                            + "The stack traces for when they were registered are as follows:"
                                ),
                                .. callbacks.Select((entry) =>
                                    new DiagnosticsStackTrace(
                                        $"── callback {entry.Key} ──",
                                        entry.Value.debugStack,
                                        showSeparator: false
                                    )
                                ),
                            ]
                    )
                );
            }
            return true;
        });
        return true;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual bool debugAssertNoPendingPerformanceModeRequests(string reason)
    {
        DartRuntimePrimitives.Assert(() =>
        {
            if (_performanceMode is not null)
            {
                throw new FlutterError(reason);
            }
            return true;
        });
        return true;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual bool debugAssertNoTimeDilation(string reason)
    {
        DartRuntimePrimitives.Assert(() =>
        {
            if (BindingLibrary.timeDilation != 1.0)
            {
                throw new FlutterError(reason);
            }
            return true;
        });
        return true;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public static void debugPrintTransientCallbackRegistrationStack()
    {
        DartRuntimePrimitives.Assert(() =>
        {
            if (_FrameCallbackEntry.debugCurrentCallbackStack is not null)
            {
                PrintLibrary.debugPrint(
                    "When the current transient callback was registered, this was the stack:"
                );
                PrintLibrary.debugPrint(
                    string.Join(
                        "\n",
                        FlutterError.defaultStackFilter(
                            FlutterError
                                .demangleStackTrace(_FrameCallbackEntry.debugCurrentCallbackStack!)
                                .ToString()
                                .trimRight()
                                .split("\n")
                        )
                    )
                );
            }
            else
            {
                PrintLibrary.debugPrint("No transient callback is currently executing.");
            }
            return true;
        });
    }

    public virtual void addPersistentFrameCallback(Action<Duration> callback)
    {
        _persistentCallbacks.Add(callback);
    }

    public virtual void addPostFrameCallback(
        Action<Duration> callback,
        string debugLabel = "callback"
    )
    {
        DartRuntimePrimitives.Assert(() =>
        {
            if (DebugLibrary.debugTracePostFrameCallbacks)
            {
                var originalCallback = callback;
                callback = (timeStamp) =>
                {
                    Timeline.startSync(debugLabel);
                    try
                    {
                        originalCallback(timeStamp);
                    }
                    finally
                    {
                        Timeline.finishSync();
                    }
                };
            }
            return true;
        });
        _postFrameCallbacks.Add(callback);
    }

    public virtual Future endOfFrame
    {
        get
        {
            if (_nextFrameCompleter is null)
            {
                if (schedulerPhase == SchedulerPhase.idle)
                {
                    scheduleFrame();
                }
                _nextFrameCompleter = new Completer<object?>();
                addPostFrameCallback(
                    (timeStamp) =>
                    {
                        _nextFrameCompleter!.complete();
                        _nextFrameCompleter = null;
                    },
                    debugLabel: "SchedulerBinding.completeFrame"
                );
            }
            return _nextFrameCompleter!.future;
        }
    }
    public virtual bool hasScheduledFrame => _hasScheduledFrame;
    public virtual SchedulerPhase schedulerPhase => _schedulerPhase;
    public virtual bool framesEnabled => _framesEnabled;

    /// <summary>Shared bounded frame trace used to differential-check Flutter phase ordering.</summary>
    public DorotiFrameTrace frameTrace => platformDispatcher.frameTrace;

    internal virtual void _setFramesEnabledState(bool enabled)
    {
        if (_framesEnabled == enabled)
        {
            return;
        }
        _framesEnabled = enabled;
        if (enabled)
        {
            scheduleFrame();
        }
    }

    public virtual void ensureFrameCallbacksRegistered()
    {
        platformDispatcher.onBeginFrame ??= _handleBeginFrame;
        platformDispatcher.onDrawFrame ??= _handleDrawFrame;
    }

    public virtual void ensureVisualUpdate()
    {
        switch (schedulerPhase)
        {
            case SchedulerPhase.idle:
            case SchedulerPhase.postFrameCallbacks:
            {
                scheduleFrame();
                return;
            }
            case SchedulerPhase.transientCallbacks:
            case SchedulerPhase.midFrameMicrotasks:
            case SchedulerPhase.persistentCallbacks:
            {
                return;
            }
        }
    }

    public virtual void scheduleFrame()
    {
        if (_hasScheduledFrame || !framesEnabled)
        {
            return;
        }
        DartRuntimePrimitives.Assert(() =>
        {
            if (DebugLibrary.debugPrintScheduleFrameStacks)
            {
                AssertionsLibrary.debugPrintStack(
                    label: $"scheduleFrame() called. Current phase is {schedulerPhase}."
                );
            }
            return true;
        });
        ensureFrameCallbacksRegistered();
        frameTrace.Record(
            DorotiFramePhase.scheduleFrame,
            0,
            DorotiFrameClock.Now,
            reason: schedulerPhase switch
            {
                SchedulerPhase.idle => "idle",
                SchedulerPhase.transientCallbacks => "transientCallbacks",
                SchedulerPhase.midFrameMicrotasks => "midFrameMicrotasks",
                SchedulerPhase.persistentCallbacks => "persistentCallbacks",
                SchedulerPhase.postFrameCallbacks => "postFrameCallbacks",
                _ => null,
            }
        );
        platformDispatcher.scheduleFrame();
        _hasScheduledFrame = true;
    }

    public virtual void scheduleForcedFrame()
    {
        if (_hasScheduledFrame)
        {
            return;
        }
        DartRuntimePrimitives.Assert(() =>
        {
            if (DebugLibrary.debugPrintScheduleFrameStacks)
            {
                AssertionsLibrary.debugPrintStack(
                    label: $"scheduleForcedFrame() called. Current phase is {schedulerPhase}."
                );
            }
            return true;
        });
        ensureFrameCallbacksRegistered();
        frameTrace.Record(
            DorotiFramePhase.scheduleFrame,
            0,
            DorotiFrameClock.Now,
            reason: "forced"
        );
        platformDispatcher.scheduleFrame();
        _hasScheduledFrame = true;
    }

    /// <summary>Reissues queued framework work when every native view that owned
    /// its scheduled callback was removed. The pending callbacks and application
    /// State remain intact; the replacement view supplies a fresh frame source.</summary>
    public virtual void reschedulePendingFrame()
    {
        ensureFrameCallbacksRegistered();
        platformDispatcher.scheduleFrame();
        _hasScheduledFrame = true;
    }

    public virtual void scheduleWarmUpFrame()
    {
        if (_warmUpFrame || (schedulerPhase != SchedulerPhase.idle))
        {
            return;
        }
        _warmUpFrame = true;
        TimelineTask? debugTimelineTask = default!;
        if (!ConstantsLibrary.kReleaseMode)
        {
            debugTimelineTask = (
                (Func<TimelineTask>)(
                    () =>
                    {
                        var __cascade = new TimelineTask();
                        __cascade.start("Warm-up frame");
                        return __cascade;
                    }
                )
            )();
        }
        bool hadScheduledFrame = _hasScheduledFrame;
        PlatformDispatcher.instance.scheduleWarmUpFrame(
            beginFrame: () =>
            {
                DartRuntimePrimitives.Assert(() => _warmUpFrame);
                handleBeginFrame(null);
            },
            drawFrame: () =>
            {
                DartRuntimePrimitives.Assert(() => _warmUpFrame);
                handleDrawFrame();
                resetEpoch();
                _warmUpFrame = false;
                if (hadScheduledFrame)
                {
                    scheduleFrame();
                }
            }
        );
        _ = lockEvents(async () =>
        {
            await endOfFrame;
            if (!ConstantsLibrary.kReleaseMode)
            {
                debugTimelineTask!.finish();
            }
        });
    }

    public virtual void resetEpoch()
    {
        _epochStart = _adjustForEpoch(_lastRawTimeStamp);
        _firstRawTimeStampInEpoch = null;
    }

    internal virtual Duration _adjustForEpoch(Duration rawTimeStamp)
    {
        Duration rawDurationSinceEpoch =
            (_firstRawTimeStampInEpoch is null)
                ? Duration.zero
                : (
                    rawTimeStamp
                    - (
                        _firstRawTimeStampInEpoch
                        ?? throw new global::System.NullReferenceException(
                            "A required value was null."
                        )
                    )
                );
        return new Duration(
            microseconds: (
                rawDurationSinceEpoch.inMicroseconds / BindingLibrary.timeDilation
            ).round() + _epochStart.inMicroseconds
        );
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual Duration currentFrameTimeStamp
    {
        get
        {
            DartRuntimePrimitives.Assert(() => _currentFrameTimeStamp is not null);
            return (
                _currentFrameTimeStamp
                ?? throw new global::System.NullReferenceException("A required value was null.")
            );
        }
    }
    public virtual Duration currentSystemFrameTimeStamp
    {
        get { return _lastRawTimeStamp; }
    }

    internal virtual void _handleBeginFrame(Duration rawTimeStamp)
    {
        if (_warmUpFrame)
        {
            DartRuntimePrimitives.Assert(() => !_rescheduleAfterWarmUpFrame);
            _rescheduleAfterWarmUpFrame = true;
            return;
        }
        handleBeginFrame(rawTimeStamp);
    }

    internal virtual void _handleDrawFrame()
    {
        if (_rescheduleAfterWarmUpFrame)
        {
            _rescheduleAfterWarmUpFrame = false;
            addPostFrameCallback(
                (timeStamp) =>
                {
                    _hasScheduledFrame = false;
                    scheduleFrame();
                },
                debugLabel: "SchedulerBinding.scheduleFrame"
            );
            return;
        }
        handleDrawFrame();
    }

    public virtual void handleBeginFrame(Duration? rawTimeStamp)
    {
        _frameTimelineTask?.start("Frame");
        // Native hosts provide vsync in the shared monotonic clock domain.  A
        // stale callback after pause/resume must not move animation time back.
        if (
            rawTimeStamp is { } supplied
            && supplied.inMicroseconds < _lastRawTimeStamp.inMicroseconds
        )
        {
            rawTimeStamp = _lastRawTimeStamp;
        }
        _firstRawTimeStampInEpoch ??= rawTimeStamp;
        _currentFrameTimeStamp = _adjustForEpoch(rawTimeStamp ?? _lastRawTimeStamp);
        if (rawTimeStamp is Duration rawTimeStamp__value47349)
        {
            _lastRawTimeStamp = (rawTimeStamp__value47349);
        }
        DartRuntimePrimitives.Assert(() =>
        {
            _debugFrameNumber += 1L;
            if (DebugLibrary.debugPrintBeginFrameBanner || DebugLibrary.debugPrintEndFrameBanner)
            {
                var frameTimeStampDescription = new System.Text.StringBuilder();
                if (rawTimeStamp is Duration rawTimeStamp__value47605)
                {
                    _debugDescribeTimeStamp(
                        (
                            _currentFrameTimeStamp
                            ?? throw new global::System.NullReferenceException(
                                "A required value was null."
                            )
                        ),
                        frameTimeStampDescription
                    );
                }
                else
                {
                    frameTimeStampDescription.Append("(warm-up frame)");
                }
                _debugBanner =
                    $"▄▄▄▄▄▄▄▄ Frame {_debugFrameNumber.ToString().padRight(7L)}   {frameTimeStampDescription.ToString().padLeft(18L)} ▄▄▄▄▄▄▄▄";
                if (DebugLibrary.debugPrintBeginFrameBanner)
                {
                    PrintLibrary.debugPrint(_debugBanner);
                }
            }
            return true;
        });
        DartRuntimePrimitives.Assert(() => schedulerPhase == SchedulerPhase.idle);
        _hasScheduledFrame = false;
        try
        {
            _frameTimelineTask?.start("Animate");
            _schedulerPhase = SchedulerPhase.transientCallbacks;
            frameTrace.Record(DorotiFramePhase.beginFrame, 0, ToTimeSpan(_currentFrameTimeStamp));
            frameTrace.Record(
                DorotiFramePhase.transientCallbacks,
                0,
                ToTimeSpan(_currentFrameTimeStamp)
            );
            DartMap<long, _FrameCallbackEntry> callbacks = _transientCallbacks;
            _transientCallbacks = new DartMap<long, _FrameCallbackEntry>();
            callbacks.forEach(
                (id, callbackEntry) =>
                {
                    if (!_removedIds.Contains(id))
                    {
                        _invokeFrameCallback(
                            callbackEntry.callback,
                            (
                                _currentFrameTimeStamp
                                ?? throw new global::System.NullReferenceException(
                                    "A required value was null."
                                )
                            ),
                            callbackEntry.debugStack
                        );
                    }
                }
            );
            _removedIds.Clear();
        }
        finally
        {
            _schedulerPhase = SchedulerPhase.midFrameMicrotasks;
            frameTrace.Record(
                DorotiFramePhase.midFrameMicrotasks,
                0,
                ToTimeSpan(_currentFrameTimeStamp)
            );
        }
    }

    public virtual PerformanceModeRequestHandle? requestPerformanceMode(DartPerformanceMode mode)
    {
        // Managed hosts without a Dart VM decline this optional hint explicitly.
        if (!PlatformDispatcher.instance.supportsDartPerformanceMode)
        {
            return null;
        }

        if ((_performanceMode is not null) && (_performanceMode != mode))
        {
            return null;
        }
        if (_performanceMode == mode)
        {
            DartRuntimePrimitives.Assert(() => _numPerformanceModeRequests > 0L);
            _numPerformanceModeRequests++;
        }
        else
        {
            if (_performanceMode is null)
            {
                DartRuntimePrimitives.Assert(() => _numPerformanceModeRequests == 0L);
                _performanceMode = mode;
                _numPerformanceModeRequests = 1L;
            }
        }
        return new PerformanceModeRequestHandle(_disposePerformanceModeRequest);
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    internal virtual void _disposePerformanceModeRequest()
    {
        _numPerformanceModeRequests--;
        if (_numPerformanceModeRequests == 0L)
        {
            _performanceMode = null;
            PlatformDispatcher.instance.requestDartPerformanceMode(DartPerformanceMode.balanced);
        }
    }

    public virtual DartPerformanceMode? debugGetRequestedPerformanceMode()
    {
        if (!(ConstantsLibrary.kDebugMode || ConstantsLibrary.kProfileMode))
        {
            return null;
        }
        else
        {
            return _performanceMode;
        }
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual void handleDrawFrame()
    {
        DartRuntimePrimitives.Assert(() => _schedulerPhase == SchedulerPhase.midFrameMicrotasks);
        _frameTimelineTask?.finish();
        try
        {
            _schedulerPhase = SchedulerPhase.persistentCallbacks;
            frameTrace.Record(
                DorotiFramePhase.persistentCallbacks,
                0,
                ToTimeSpan(_currentFrameTimeStamp)
            );
            foreach (var callback in new List<Action<Duration>>(_persistentCallbacks))
            {
                _invokeFrameCallback(
                    callback,
                    (
                        _currentFrameTimeStamp
                        ?? throw new global::System.NullReferenceException(
                            "A required value was null."
                        )
                    )
                );
            }
            _schedulerPhase = SchedulerPhase.postFrameCallbacks;
            frameTrace.Record(
                DorotiFramePhase.postFrameCallbacks,
                0,
                ToTimeSpan(_currentFrameTimeStamp)
            );
            var localPostFrameCallbacks = new List<Action<Duration>>(_postFrameCallbacks);
            _postFrameCallbacks.Clear();
            if (!ConstantsLibrary.kReleaseMode)
            {
                FlutterTimeline.startSync("POST_FRAME");
            }
            try
            {
                foreach (var callback in localPostFrameCallbacks)
                {
                    _invokeFrameCallback(
                        callback,
                        (
                            _currentFrameTimeStamp
                            ?? throw new global::System.NullReferenceException(
                                "A required value was null."
                            )
                        )
                    );
                }
            }
            finally
            {
                if (!ConstantsLibrary.kReleaseMode)
                {
                    FlutterTimeline.finishSync();
                }
            }
        }
        finally
        {
            _schedulerPhase = SchedulerPhase.idle;
            frameTrace.Record(DorotiFramePhase.drawFrame, 0, ToTimeSpan(_currentFrameTimeStamp));
            _frameTimelineTask?.finish();
            DartRuntimePrimitives.Assert(() =>
            {
                if (DebugLibrary.debugPrintEndFrameBanner)
                {
                    PrintLibrary.debugPrint(DartCoreExtensions.repeat("▀", _debugBanner!.Length));
                }
                _debugBanner = null;
                return true;
            });
            _currentFrameTimeStamp = null;
        }
    }

    internal virtual void _profileFramePostEvent(FrameTiming frameTiming)
    {
        postEvent(
            "Flutter.Frame",
            new DartMap<string, object>
            {
                ["number"] = frameTiming.frameNumber,
                ["startTime"] = frameTiming.timestampInMicroseconds(FramePhase.buildStart),
                ["elapsed"] = frameTiming.totalSpan.inMicroseconds,
                ["build"] = frameTiming.buildDuration.inMicroseconds,
                ["raster"] = frameTiming.rasterDuration.inMicroseconds,
                ["vsyncOverhead"] = frameTiming.vsyncOverhead.inMicroseconds,
            }
        );
    }

    private static TimeSpan ToTimeSpan(Duration? timestamp) =>
        timestamp is { } value && value > Duration.zero ? (TimeSpan)value : TimeSpan.Zero;

    internal static void _debugDescribeTimeStamp(Duration timeStamp, System.Text.StringBuilder buffer)
    {
        if (timeStamp.inDays > 0L)
        {
            buffer.Append($"{timeStamp.inDays}d ");
        }
        if (timeStamp.inHours > 0L)
        {
            buffer.Append($"{timeStamp.inHours - (timeStamp.inDays * Duration.hoursPerDay)}h ");
        }
        if (timeStamp.inMinutes > 0L)
        {
            buffer.Append(
                $"{timeStamp.inMinutes - (timeStamp.inHours * Duration.minutesPerHour)}m "
            );
        }
        if (timeStamp.inSeconds > 0L)
        {
            buffer.Append(
                $"{timeStamp.inSeconds - (timeStamp.inMinutes * Duration.secondsPerMinute)}s "
            );
        }
        buffer.Append(
            $"{timeStamp.inMilliseconds - (timeStamp.inSeconds * Duration.millisecondsPerSecond)}"
        );
        long microseconds =
            timeStamp.inMicroseconds
            - (timeStamp.inMilliseconds * Duration.microsecondsPerMillisecond);
        if (microseconds > 0L)
        {
            buffer.Append($".{microseconds.ToString().padLeft(3L, "0")}");
        }
        buffer.Append("ms");
    }

    internal virtual void _invokeFrameCallback(
        Action<Duration> callback,
        Duration timeStamp,
        StackTrace? callbackStack = null
    )
    {
        DartRuntimePrimitives.Assert(() => _FrameCallbackEntry.debugCurrentCallbackStack is null);
        DartRuntimePrimitives.Assert(() =>
        {
            _FrameCallbackEntry.debugCurrentCallbackStack = callbackStack;
            return true;
        });
        try
        {
            callback(timeStamp);
        }
        catch (Exception exception)
        {
            var exceptionStack = new StackTrace();
            FlutterError.reportError(
                new FlutterErrorDetails(
                    exception: exception,
                    stack: exceptionStack,
                    library: "scheduler library",
                    context: new ErrorDescription("during a scheduler callback"),
                    informationCollector: (callbackStack is null)
                        ? null
                        : (
                            () =>
                            {
                                return new List<DiagnosticsNode>
                                {
                                    new DiagnosticsStackTrace(
                                        "\nThis exception was thrown in the context of a scheduler callback. "
                                            + "When the scheduler callback was _registered_ (as opposed to when the "
                                            + "exception was thrown), this was the stack",
                                        callbackStack
                                    ),
                                };
                            }
                        )
                )
            );
        }
        DartRuntimePrimitives.Assert(() =>
        {
            _FrameCallbackEntry.debugCurrentCallbackStack = null;
            return true;
        });
    }
}

public static partial class BindingLibrary
{
    public static bool defaultSchedulingStrategy(long priority, SchedulerBinding scheduler)
    {
        if (scheduler.transientCallbackCount > 0L)
        {
            return priority >= Priority.animation.value;
        }
        return true;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }
}
