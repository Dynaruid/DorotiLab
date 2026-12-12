using System.Numerics;

namespace DorotiIceApp;

internal sealed class IceField
{
    public const int Columns = 40, Rows = 24, Capacity = 8;
    private const float Radius = 121;
    private float[] _cells = new float[Columns * Rows], _next = new float[Columns * Rows];
    private readonly Vector4[] _hits = new Vector4[Capacity];
    private int _seed;

    public ReadOnlySpan<float> Cells => _cells;
    public ReadOnlySpan<Vector4> Hits => _hits.AsSpan(0, Count);
    public int Count { get; private set; }
    public bool Warm { get; private set; }
    public bool Growing => Count > 0 && _hits[Count - 1].Z < Radius;

    public void Fill(bool melted)
    {
        Array.Fill(_cells, melted ? 1f : 0f);
        Warm = melted;
    }

    public void Trim(int limit)
    {
        if (Count <= limit) return;
        Array.Copy(_hits, Count - limit, _hits, 0, limit);
        Count = limit;
    }

    public void Crack(Vector2 position, int limit, bool instant)
    {
        Trim(limit - 1);
        _hits[Count++] = new(position, instant ? Radius : 1, ++_seed % 257);
    }

    public void Grow(float seconds)
    {
        for (int i = 0; i < Count; i++)
            _hits[i].Z = Math.Min(Radius, _hits[i].Z + seconds * 340);
    }

    // Logical coordinates keep the brush round on tall and wide viewports.
    public void Stroke(Vector2 start, Vector2 end, Vector2 spacing, float heat)
    {
        var axis = end - start;
        float length2 = Math.Max(0.001f, axis.LengthSquared());
        float radius = Math.Max(49, spacing.Length() * 1.45f);
        for (int y = 0; y < Rows; y++)
        for (int x = 0; x < Columns; x++)
        {
            var relative = new Vector2(x, y) * spacing - start;
            var nearest = axis * Math.Clamp(Vector2.Dot(relative, axis) / length2, 0, 1);
            float weight = 1 - Vector2.DistanceSquared(relative, nearest) / (radius * radius);
            if (weight <= 0) continue;
            ref float cell = ref _cells[y * Columns + x];
            cell = Math.Min(1, cell + weight * heat);
            Warm = true;
        }
    }

    public void Cool(float seconds, float rate)
    {
        if (!Warm || rate <= 0) return;
        float mix = Math.Min(0.20f, seconds * 1.7f);
        Warm = false;
        for (int i = 0; i < _cells.Length; i++)
        {
            float v = _cells[i];
            float total = (i % Columns == 0 ? v : _cells[i - 1])
                        + (i % Columns == Columns - 1 ? v : _cells[i + 1])
                        + (i < Columns ? v : _cells[i - Columns])
                        + (i >= _cells.Length - Columns ? v : _cells[i + Columns]);
            float next = v + mix * (total * .25f - v) - seconds * rate;
            _next[i] = next > .002f ? next : 0;
            Warm |= _next[i] > 0;
        }
        (_cells, _next) = (_next, _cells);
    }
}
