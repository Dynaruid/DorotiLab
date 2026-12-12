using System.Numerics;
using System.Runtime.InteropServices;
using Doroti.Framework.Scheduler;
using Doroti.Framework.Widgets;
using Doroti.Generated;
using Doroti.Runtime;
using Doroti.Ui;

namespace DorotiIceApp;

internal sealed class IceController : TickerProvider, IDisposable
{
    private sealed class Contact(Vector2 start)
    {
        public readonly Vector2 Start = start;
        public Vector2 Last = start;
        public Doroti.Runtime.Timer? Hold;
    }

    private readonly Dictionary<long, Contact> _touches = [];
    private readonly IceField _field = new();
    private Vector2 _size = Vector2.One, _light;
    private Vector2 Spacing => _size / new Vector2(IceField.Columns - 1, IceField.Rows - 1);
    private bool _reduced;
    private long _previous;
    private float _intro;
    public IceSettings Settings { get; private set; } = IceSettings.Default;
    public bool Active { get; private set; }
    public GpuEffectController Effect { get; }

    public IceController() => Effect = new(vsync: this, onTick: Tick);
    public Ticker createTicker(Action<Duration> onTick) => new(onTick);

    public void Configure(IceSettings settings, bool supported, bool reduced, double width, double height)
    {
        var size = new Vector2((float)width, (float)height);
        bool active = supported && settings.Enabled && settings.Thickness > 0 && width > 0 && height > 0;
        if (size != _size || !active)
        {
            CancelContacts();
            _size = Vector2.Max(size, Vector2.One);
            _light = _size * new Vector2(.76f, .22f);
        }
        if (active && !Active) _intro = reduced ? 1 : 0;
        Settings = settings;
        Active = active;
        _reduced = reduced;
        _field.Trim(settings.Limit);
        Refresh();
    }

    public void CancelContacts()
    {
        foreach (var contact in _touches.Values) contact.Hold?.cancel();
        _touches.Clear();
    }

    public void Down(long id, Vector2 p)
    {
        if (!Active) return;
        Up(id);
        var contact = new Contact(p);
        _touches[id] = contact;
        contact.Hold = new Doroti.Runtime.Timer(Duration.Create(milliseconds: 550), () => Crack(contact.Start));
        _field.Stroke(p, p, Spacing, 1.25f);
        Refresh();
    }

    public void Move(long id, Vector2 p, bool mouse)
    {
        if (!Active) return;
        if (mouse) _light = p;
        else if (!_touches.ContainsKey(id)) return;
        if (_touches.TryGetValue(id, out var contact))
        {
            if (Vector2.DistanceSquared(contact.Start, p) > 12 * 12) contact.Hold?.cancel();
            _field.Stroke(contact.Last, p, Spacing, 1.15f);
            contact.Last = p;
        }
        Refresh();
    }

    public void Up(long id)
    {
        if (!_touches.Remove(id, out var contact)) return;
        contact.Hold?.cancel();
        Refresh();
    }

    public void CrackCenter() => Crack(_size / 2);
    private void Crack(Vector2 p)
    {
        _field.Crack(p, Settings.Limit, _reduced);
        Refresh();
    }

    public void ClearCracks() { _field.Trim(0); Refresh(); }
    public void MeltAll() { _field.Fill(true); Refresh(); }
    public void RefreezeAll() { _field.Fill(false); Refresh(); }

    private bool Moving => Active && !_reduced && (_intro < 1 || _field.Growing ||
        (Settings.Refreeze > 0 && _field.Warm));

    private void Refresh()
    {
        if (_reduced)
        {
            _intro = 1;
            _field.Grow(1);
            if (Settings.Refreeze > 0 && _touches.Count == 0) _field.Fill(false);
        }
        if (Active) Effect.Update(Snapshot());
        if (!Moving) Effect.Stop();
        else if (!Effect.IsAnimating)
        {
            _previous = 0;
            Effect.Start();
        }
    }

    private GpuEffectParameters Tick(Duration elapsed)
    {
        float dt = Math.Clamp((elapsed.inMicroseconds - _previous) / 1_000_000f, 0, .08f);
        _previous = elapsed.inMicroseconds;
        _intro = Math.Min(1, _intro + dt * 2.8f);
        _field.Grow(dt);
        _field.Cool(dt, (float)Settings.Refreeze);
        foreach (var touch in _touches.Values)
            _field.Stroke(touch.Last, touch.Last, Spacing, dt * 6);
        if (!Moving) Effect.Stop();
        return Snapshot();
    }

    private GpuEffectParameters Snapshot()
    {
        // All members are vec4f-aligned. Generated init-only properties flatten the arrays.
        Span<Vector4> rows = stackalloc Vector4[4 + IceField.Capacity + IceField.Columns * IceField.Rows / 4];
        rows[0] = new(_size, (float)Settings.Thickness * _intro, (float)Settings.Frost);
        rows[1] = new(_light, 1, Settings.Quality == IceQuality.High ? 1 : 0);
        rows[2] = new(Settings.Samples, _field.Count, Settings.Quality == IceQuality.Low ? 0 : 1, 0);
        rows[3] = new(0, 0, Spacing.X, Spacing.Y);
        var impacts = rows.Slice(4, IceField.Capacity);
        impacts.Clear();
        _field.Hits.CopyTo(impacts);
        _field.Cells.CopyTo(MemoryMarshal.Cast<Vector4, float>(rows[(4 + IceField.Capacity)..]));
        var bytes = MemoryMarshal.AsBytes(rows);
        if (!BitConverter.IsLittleEndian || bytes.Length != Effects.Ice.ParameterByteCount)
            throw new InvalidOperationException("Unexpected ice uniform layout.");
        return new GpuEffectParameters(bytes);
    }

    public void Dispose()
    {
        CancelContacts();
        Effect.dispose();
    }
}
