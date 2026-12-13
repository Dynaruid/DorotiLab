using System.Numerics;

namespace DorotiIceApp;

/// <summary>Wetness of the pane on an 80 × 48 grid, plus up to eight drops. Positions are
/// normalised to the window, so a resize keeps every track; radii and travel are logical pixels.</summary>
internal sealed class IceField
{
    public const int Columns = 80, Rows = 48, Capacity = 8;
    private const float Brush = 22, Stamp = 6;

    private struct Drop
    {
        public Vector2 Position;
        public float Radius, Age, Speed, Rest;
        public bool Leaving;
    }

    private float[] _cells = new float[Columns * Rows], _next = new float[Columns * Rows];
    private readonly Drop[] _drops = new Drop[Capacity];
    private readonly List<Vector2> _trail = [];
    private int _seed;

    public ReadOnlySpan<float> Cells => _cells;
    public int Drops { get; private set; }
    /// <summary>Some cell is wet, so cooling still has work to do.</summary>
    public bool Warm { get; private set; }
    /// <summary>A drop is still forming, sliding or fading.</summary>
    public bool Settling { get; private set; }

    public void Fill(bool melted)
    {
        Array.Fill(_cells, melted ? 1f : 0f);
        Warm = melted;
        if (!melted) Drops = 0;
        _trail.Clear();
    }

    private float Random() => (_seed = _seed * 1103515245 + 12345 & int.MaxValue) / (float)int.MaxValue;

    private static float BrushRadius(Vector2 size) =>
        MathF.Max(Brush, 1.6f * MathF.Max(size.X / (Columns - 1), size.Y / (Rows - 1)));

    /// <summary>Wipes from <paramref name="start"/> to <paramref name="end"/> in logical pixels.
    /// Stamps are evenly spaced and each one melts by the time the finger spent on it: a quick
    /// swipe leaves streaks, a slow rub clears the glass.</summary>
    public void Stroke(Vector2 start, Vector2 end, Vector2 size, float seconds)
    {
        float radius = BrushRadius(size);
        int stamps = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(start, end) / Stamp));
        // The cap keeps a first touch or a stalled frame from punching one clear blob.
        float heat = MathF.Min(.55f, .05f + 40 * Math.Clamp(seconds, 0, .25f) / stamps);
        var spacing = size / new Vector2(Columns - 1, Rows - 1);
        for (int i = 1; i <= stamps; i++)
        {
            var centre = Vector2.Lerp(start, end, i / (float)stamps);
            // Water already standing under the finger is pushed out to the rim of the brush.
            float spill = Sample(centre / size) > .9f ? .35f * heat : 0;
            float reach = radius * (spill > 0 ? 1.35f : 1);
            int x0 = Math.Max(0, (int)((centre.X - reach) / spacing.X)), x1 = Math.Min(Columns - 1, (int)((centre.X + reach) / spacing.X) + 1);
            int y0 = Math.Max(0, (int)((centre.Y - reach) / spacing.Y)), y1 = Math.Min(Rows - 1, (int)((centre.Y + reach) / spacing.Y) + 1);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y) * spacing, centre) / radius;
                float gain = d < 1 ? heat * (1 - d * d * d * d) : spill * Math.Max(0, 1 - (d - 1) / .35f);
                if (gain <= 0) continue;
                ref float cell = ref _cells[y * Columns + x];
                cell = Math.Min(1, cell + gain);
                Warm = true;
            }
            if (_trail.Count == 0 || Vector2.Distance(_trail[^1], centre) > 34) _trail.Add(centre);
        }
    }

    private float Sample(Vector2 normalised)
    {
        int x = Math.Clamp((int)MathF.Round(normalised.X * (Columns - 1)), 0, Columns - 1);
        int y = Math.Clamp((int)MathF.Round(normalised.Y * (Rows - 1)), 0, Rows - 1);
        return _cells[y * Columns + x];
    }

    // Drops hang on the rim of a track, so look at the neighbouring cells as well.
    private float Around(Vector2 normalised)
    {
        int cx = Math.Clamp((int)MathF.Round(normalised.X * (Columns - 1)), 1, Columns - 2);
        int cy = Math.Clamp((int)MathF.Round(normalised.Y * (Rows - 1)), 1, Rows - 2);
        float wettest = 0;
        for (int y = cy - 1; y <= cy + 1; y++)
        for (int x = cx - 1; x <= cx + 1; x++)
            wettest = MathF.Max(wettest, _cells[y * Columns + x]);
        return wettest;
    }

    /// <summary>Ends a stroke. Drops gather on the low side of the track just wiped; small ones
    /// stay where they form and one large one runs down.</summary>
    public void Release(Vector2 size, bool still)
    {
        float radius = BrushRadius(size);
        int count = Math.Min(4, _trail.Count);
        for (int i = 0; i < count; i++)
        {
            var at = _trail[(int)((i + Random() * .8f) * _trail.Count / count) % _trail.Count];
            bool large = i == 0 && _trail.Count > 2;
            var drop = new Drop
            {
                Position = (at + new Vector2((Random() - .5f) * 16, radius * (.78f + .2f * Random()))) / size,
                Radius = large ? 9.5f + 2.5f * Random() : 4.2f + 3.6f * Random(),
                Age = still ? 1 : 0, Speed = large && !still ? 16 + 14 * Random() : 0, Rest = .5f + .6f * Random()
            };
            if (drop.Position.Y > .98f) continue;
            // The newest drop takes the oldest slot.
            if (Drops == Capacity) Array.Copy(_drops, 1, _drops, 0, --Drops);
            _drops[Drops++] = drop;
            Settling = true;
        }
        _trail.Clear();
    }

    public void CopyDrops(Span<Vector4> rows, Vector2 size)
    {
        rows.Clear();
        for (int i = 0; i < Drops; i++)
            rows[i] = new(_drops[i].Position * size, _drops[i].Radius, _drops[i].Age);
    }

    /// <summary>Grows new drops, lets the large ones run and leave a thin wet path, and recycles
    /// any that left the window or froze over.</summary>
    public void Advance(float seconds, Vector2 size)
    {
        Settling = false;
        for (int i = 0; i < Drops; i++)
        {
            ref var drop = ref _drops[i];
            drop.Leaving |= drop.Age >= 1 && Around(drop.Position) < .08f;
            drop.Age = Math.Clamp(drop.Age + seconds * (drop.Leaving ? -1.6f : 3), 0, 1);
            if (drop.Age < 1 || drop.Leaving) Settling = true;
            else if (drop.Speed > 0 && (drop.Rest -= seconds) < 0)
            {
                float y = drop.Position.Y * size.Y;
                drop.Position += new Vector2(MathF.Sin(y / 19) * 5 * seconds, drop.Speed * seconds) / size;
                drop.Radius -= .28f * seconds;
                int column = Math.Clamp((int)MathF.Round(drop.Position.X * (Columns - 1)), 0, Columns - 1);
                int row = Math.Clamp((int)(drop.Position.Y * (Rows - 1)), 0, Rows - 1);
                ref float cell = ref _cells[row * Columns + column];
                cell = Math.Max(cell, .72f);
                Warm = Settling = true;
                drop.Leaving |= drop.Position.Y > 1.03f || drop.Radius < 3.4f;
            }
            if (drop.Age > 0 || !drop.Leaving) continue;
            Array.Copy(_drops, i + 1, _drops, i, --Drops - i);
            i--;
        }
    }

    /// <summary>Frost returns from the cells that already border it, so a track closes from its
    /// edges and crystal tips inward instead of fading evenly.</summary>
    public void Cool(float seconds, float rate)
    {
        if (!Warm || rate <= 0) return;
        Warm = false;
        for (int i = 0; i < _cells.Length; i++)
        {
            float v = _cells[i];
            if (v <= 0) { _next[i] = 0; continue; }
            int x = i % Columns;
            float frozen = 1 - MathF.Min(MathF.Min(x == 0 ? 0 : _cells[i - 1], x == Columns - 1 ? 0 : _cells[i + 1]),
                MathF.Min(i < Columns ? 0 : _cells[i - Columns], i >= _cells.Length - Columns ? 0 : _cells[i + Columns]));
            float next = v - seconds * rate * (.12f + 1.5f * frozen);
            _next[i] = next > .002f ? next : 0;
            Warm |= _next[i] > 0;
        }
        (_cells, _next) = (_next, _cells);
    }
}
