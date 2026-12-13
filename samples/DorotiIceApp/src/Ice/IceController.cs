using System.Numerics;
using System.Runtime.InteropServices;
using Doroti.Framework.Foundation;
using Doroti.Framework.Scheduler;
using Doroti.Framework.Widgets;
using Doroti.Generated;
using Doroti.Runtime;
using Doroti.Ui;

namespace DorotiIceApp;

/// <summary>Owns the view, focus, flame, pane heat and wiped tracks. One tick computes them
/// once and hands the same frame values to both effects, so the passes never disagree.</summary>
internal sealed class IceController : ChangeNotifier
{
    private enum Gesture { None, Pending, Wipe, Peek }
    private const float Slop = 12, HoldSeconds = .3f, PeekReach = 100, ReturnSeconds = .22f;

    private readonly IceField _field = new();
    private readonly Ticker _ticker;
    private Vector2 _view, _returnFrom, _keys, _start, _last, _origin, _peekBase, _tip, _direction = new(1, 0);
    private float _returnTime = ReturnSeconds, _focus, _light = 1, _heat = 1, _adapt, _flameClock, _snowClock;
    private float _stroke, _ring = 1;
    private Gesture _gesture;
    private long _pointer = -1, _previous, _lastMove;
    private int _held;
    private bool _onLantern, _wiped, _peeked, _tapped, _visible = true;
    private Doroti.Runtime.Timer? _hold, _refreeze;

    public IceSettings Settings { get; private set; } = IceSettings.Default;
    public SceneLayout Layout { get; private set; } = SceneLayout.For(1, 1);
    /// <summary>Both effects can run: WGSL is there and the scene pass fits the effect memory.</summary>
    public bool Supported { get; private set; }
    /// <summary>The glass pass fits next to the scene pass.</summary>
    public bool IceFits { get; private set; }
    /// <summary>Why the effects, or the glass pass alone, cannot run. Null when they can.</summary>
    public string? Unavailable { get; private set; }
    public bool Reduced { get; private set; }
    public GpuEffectController Vesper { get; } = new();
    public GpuEffectController Ice { get; } = new();
    /// <summary>Repaints the layered fallback, which has no effect controllers to drive it.</summary>
    public ChangeNotifier Frame { get; } = new();

    public IceController() => _ticker = new Ticker(Tick);

    /// <summary>The second pass runs only with WGSL, Ice on and a nonzero thickness.</summary>
    public bool IceActive => Supported && IceFits && Settings.Enabled && Settings.Thickness > 0;
    public Vector2 View => _view;
    public float Light => _light;
    public bool Lit => Settings.Lit;

    /// <summary>The next gesture to teach. Gestures already used are skipped.</summary>
    public string? Hint => IceActive && !_wiped ? "Drag to clear"
        : !_peeked && !Reduced ? "Hold, then move to look around"
        : !_tapped ? "Tap the lantern" : null;

    public void Configure(IceSettings settings, GraphicsFeatureSupport? features, long budget, double pixelRatio,
        bool reduced, double width, double height)
    {
        var layout = SceneLayout.For(width, height);
        // The scene pass holds a capture and an output; the glass pass adds a mip chain of its own.
        // A window too large for the effect memory loses the glass first, then both passes.
        double target = Math.Ceiling(width * pixelRatio) * Math.Ceiling(height * pixelRatio) * 4;
        bool wgsl = features?.Wgsl == true, supported = wgsl && (budget <= 0 || 2 * target <= budget);
        IceFits = budget <= 0 || 5.34 * target <= budget;
        Unavailable = !wgsl ? "Needs WGSL. " + (features?.Reason ?? "Waiting for the renderer.")
            : !supported || !IceFits ? "This window is larger than the effect memory allows." : null;
        if (layout != Layout || supported != Supported || reduced != Reduced)
        {
            // Rotation, resizing and DPI changes cancel the gesture and recentre the view.
            CancelInput();
            _view = _keys = Vector2.Zero;
            _returnTime = ReturnSeconds;
        }
        Layout = layout;
        Settings = settings;
        Supported = supported;
        Reduced = reduced;
        Refresh();
    }

    // Reduced motion jumps light, heat and adaptation to their final values.
    private void Settle()
    {
        _light = _heat = Lit ? 1 : 0;
        _adapt = 1 - _light;
        _focus = 0;
        _stroke = 0;
        _ring = 1;
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (!visible) CancelInput();
        Refresh();
    }

    // ---- Pointer rules -------------------------------------------------------------------

    public void Down(long pointer, Vector2 point, Duration time)
    {
        // Until the first pointer lifts, other contacts do not reach the scene.
        if (_pointer != -1) return;
        _pointer = pointer;
        _gesture = Gesture.Pending;
        _start = _last = point;
        _lastMove = time.inMicroseconds;
        _onLantern = Layout.HitsLantern(point, _view);
        // Pressing during the return stops the view where it is.
        _returnTime = ReturnSeconds;
        _keys = Vector2.Zero;
        _hold = new Doroti.Runtime.Timer(Duration.Create(milliseconds: (int)(HoldSeconds * 1000)), BeginPeek);
        Refresh();
    }

    private void BeginPeek()
    {
        if (_gesture != Gesture.Pending) return;
        _gesture = Gesture.Peek;
        _origin = _last;
        _peekBase = _view;
        _tip = _last;
        _ring = 0;
        if (!Reduced && !_peeked) { _peeked = true; notifyListeners(); }
        Refresh();
    }

    public void Move(long pointer, Vector2 point, Duration time)
    {
        if (pointer != _pointer) return;
        float seconds = Math.Clamp((time.inMicroseconds - _lastMove) / 1e6f, 0, .25f);
        _lastMove = time.inMicroseconds;
        if (_gesture == Gesture.Pending && Vector2.Distance(_start, point) > Slop)
        {
            _hold?.cancel();
            _gesture = Gesture.Wipe;
            _refreeze?.cancel();
            // The track starts where the finger first touched.
            _last = _start;
        }
        if (_gesture == Gesture.Wipe && IceActive)
        {
            var travel = point - _last;
            if (travel.LengthSquared() > .01f) _direction = Vector2.Normalize(travel);
            _field.Stroke(_last, point, Layout.Size, seconds);
            _tip = point;
            _stroke = 1;
            if (!_wiped) { _wiped = true; notifyListeners(); }
        }
        else if (_gesture == Gesture.Peek && !Reduced)
        {
            _view = Vector2.Clamp(_peekBase + (point - _origin) / PeekReach, -Vector2.One, Vector2.One);
        }
        _last = point;
        Refresh();
    }

    public void Up(long pointer, Vector2 point)
    {
        if (pointer != _pointer) return;
        var gesture = _gesture;
        bool toggle = gesture == Gesture.Pending && _onLantern && Layout.HitsLantern(point, _view);
        End();
        if (gesture == Gesture.Wipe && IceActive)
        {
            _field.Release(Layout.Size, Reduced);
            // Reduced motion shows the wiped glass for a moment, then refreezes in one step.
            if (Reduced && Settings.Refreeze > 0)
                _refreeze = new Doroti.Runtime.Timer(Duration.Create(milliseconds: 1400), () =>
                {
                    _field.Fill(false);
                    Refresh();
                });
        }
        if (toggle)
        {
            _tapped = true;
            ToggleLight();
        }
        Refresh();
    }

    /// <summary>Drops a pending hold or tap and sends the view home. Wiped tracks stay.</summary>
    public void CancelInput()
    {
        if (_pointer == -1 && _keys == Vector2.Zero) return;
        _keys = Vector2.Zero;
        _held = 0;
        End();
        Refresh();
    }

    public void Cancel(long pointer)
    {
        if (pointer == _pointer) CancelInput();
    }

    private void End()
    {
        _hold?.cancel();
        _hold = null;
        _pointer = -1;
        _gesture = Gesture.None;
        if (_view != Vector2.Zero)
        {
            _returnFrom = _view;
            _returnTime = 0;
        }
    }

    // ---- Keyboard and settings -----------------------------------------------------------

    /// <summary>Arrow keys hold the view at an edge; releasing them returns it.</summary>
    public void Look(Vector2 direction)
    {
        if (_pointer != -1 || Reduced || direction == _keys) return;
        _keys = direction;
        if (direction == Vector2.Zero)
        {
            _returnFrom = _view;
            _returnTime = 0;
        }
        else if (!_peeked) { _peeked = true; notifyListeners(); }
        Refresh();
    }

    /// <summary>Tracks held arrow keys: left 1, right 2, up 4, down 8.</summary>
    public void Arrow(int bit, bool down)
    {
        _held = down ? _held | bit : _held & ~bit;
        Look(new(((_held & 2) != 0 ? 1 : 0) - ((_held & 1) != 0 ? 1 : 0),
            ((_held & 8) != 0 ? 1 : 0) - ((_held & 4) != 0 ? 1 : 0)));
    }

    public void ReleaseKeys()
    {
        _held = 0;
        Look(Vector2.Zero);
    }

    public event Action<IceSettings>? SettingsChanged;

    public void ToggleLight() => SettingsChanged?.Invoke(Settings with { Lit = !Settings.Lit });

    public void MarkTapped()
    {
        if (_tapped) return;
        _tapped = true;
        notifyListeners();
    }

    public void MeltAll() { _refreeze?.cancel(); _field.Fill(true); Refresh(); }
    public void RefreezeAll() { _refreeze?.cancel(); _field.Fill(false); Refresh(); }

    // ---- Frame ---------------------------------------------------------------------------

    private bool Flickering => Lit && Settings.FlameMotion && !Reduced;
    private bool Peeking => _gesture == Gesture.Peek && !Reduced;
    // A warm pane keeps a track for about a minute; a cold one closes it within seconds.
    private float Cooling => (float)Settings.Refreeze * (.05f + .55f * (1 - _heat));

    // Only a lit, moving flame may request frames without end.
    private bool Moving
    {
        get
        {
            if (!_visible) return false;
            if (Reduced) return false;
            float target = Lit ? 1 : 0;
            return Flickering || _light != target || MathF.Abs(_heat - target) > .004f
                || MathF.Abs(_adapt - (1 - target)) > .004f || _focus != (Peeking ? 1 : 0)
                || _returnTime < ReturnSeconds || _keys != Vector2.Zero && _view != _keys
                || _stroke > 0 || _ring < 1 || _gesture == Gesture.Wipe
                || IceActive && (_field.Settling || _field.Warm && Cooling > 0);
        }
    }

    private void Refresh()
    {
        if (Reduced)
        {
            Settle();
            // A still composition shows a little of the moonlight that the tube would hide.
            _view = new(.55f, 0);
            _returnTime = ReturnSeconds;
            _field.Advance(1, Layout.Size);
        }
        Publish();
        if (!Moving) _ticker.stop();
        else if (!_ticker.isActive)
        {
            _previous = 0;
            _ticker.start();
        }
    }

    private static float Approach(float value, float target, float step) =>
        value < target ? MathF.Min(target, value + step) : MathF.Max(target, value - step);

    private void Tick(Duration elapsed)
    {
        float dt = Math.Clamp((elapsed.inMicroseconds - _previous) / 1e6f, 0, .08f);
        _previous = elapsed.inMicroseconds;
        float target = Lit ? 1 : 0;
        // Flame and near reflections: about a third of a second. Dark adaptation: about one
        // second. The pane itself takes several seconds to cool or warm.
        _light = Approach(_light, target, dt / .32f);
        _adapt += (1 - _light - _adapt) * (1 - MathF.Exp(-dt * (1 - _light > _adapt ? 3.2f : 9)));
        _heat += (_light - _heat) * (1 - MathF.Exp(-dt / 2.2f));
        _focus = Approach(_focus, Peeking ? 1 : 0, dt / .3f);
        if (_returnTime < ReturnSeconds)
        {
            _returnTime = MathF.Min(ReturnSeconds, _returnTime + dt);
            float left = 1 - _returnTime / ReturnSeconds;
            _view = _returnFrom * (left * left * left);
        }
        else if (_keys != Vector2.Zero)
        {
            _view = new(Approach(_view.X, _keys.X, dt / .16f), Approach(_view.Y, _keys.Y, dt / .16f));
        }
        if (_gesture != Gesture.Wipe) _stroke = MathF.Max(0, _stroke - dt / .18f);
        _ring = MathF.Min(1, _ring + dt / .42f);
        if (Flickering)
        {
            _flameClock += dt;
            _snowClock += dt;
        }
        if (IceActive)
        {
            _field.Advance(dt, Layout.Size);
            // A resting finger keeps melting; cooling never runs just because the flame moves.
            if (_gesture == Gesture.Wipe) _field.Stroke(_last, _last, Layout.Size, dt * .4f);
            _field.Cool(dt, Cooling);
        }
        Publish();
        if (!Moving) _ticker.stop();
    }

    private float Quality => Settings.Quality switch { IceQuality.Low => 0, IceQuality.Medium => 1, _ => 2 };

    private void Publish()
    {
        if (!Supported)
        {
            Frame.notifyListeners();
            return;
        }
        var size = Layout.Size;
        Span<Vector4> scene = stackalloc Vector4[5];
        scene[0] = new(size, SceneLayout.Margin, Layout.Unit);
        // Only the last pass dithers: this one when the pane is skipped.
        scene[1] = new(_view, _focus, IceActive ? 0 : 1);
        scene[2] = new(Layout.Wick, _light, _adapt);
        scene[3] = new(_flameClock, _snowClock, Quality, 1);
        scene[4] = new(Layout.FarShift, Layout.LanternShift, Layout.SillShift, Layout.Shore);
        Vesper.Update(Parameters(scene, Effects.Vesper));
        if (!IceActive) return;

        Span<Vector4> pane = stackalloc Vector4[16 + IceField.Columns * IceField.Rows / 4];
        pane[0] = new(size, (float)Settings.Thickness, (float)Settings.Frost);
        pane[1] = new(_view, _focus, Quality);
        // The reflection follows the projected wick; the warm patch on the glass does not move.
        pane[2] = new(Layout.ProjectedWick(_view), _light, _heat);
        pane[3] = new(Layout.Wick, Layout.Unit, _field.Drops);
        pane[4] = new(_tip, _direction.X, _direction.Y);
        float pulse = MathF.Sin(_ring * MathF.PI);
        pane[5] = new(_stroke, _ring < 1 ? pulse : 0, 34 + 46 * _ring, 0);
        pane[6] = new(Vector2.Zero, size.X / (IceField.Columns - 1), size.Y / (IceField.Rows - 1));
        pane[7] = default;
        _field.CopyDrops(pane.Slice(8, IceField.Capacity), size);
        _field.Cells.CopyTo(MemoryMarshal.Cast<Vector4, float>(pane[16..]));
        Ice.Update(Parameters(pane, Effects.Ice));
    }

    // All members are vec4f rows, so the CPU layout is the WGSL layout.
    private static GpuEffectParameters Parameters(ReadOnlySpan<Vector4> rows, GpuEffectProgram program)
    {
        var bytes = MemoryMarshal.AsBytes(rows);
        if (!BitConverter.IsLittleEndian || bytes.Length != program.ParameterByteCount)
            throw new InvalidOperationException($"Unexpected {program.AssetId} uniform layout.");
        return new GpuEffectParameters(bytes);
    }

    public override void dispose()
    {
        _hold?.cancel();
        _refreeze?.cancel();
        _ticker.dispose();
        Vesper.dispose();
        Ice.dispose();
        Frame.dispose();
        base.dispose();
    }
}
