using System.Numerics;

namespace Domecek.Voxel;

/// <summary>
/// A flat picture (coverage mask) extruded into a bevelled solid: used for the title logo,
/// which is rasterised from a TrueType font, so its edges are smooth at any voxel size.
/// Picture plane = the model's y–z plane, facing +x.
/// </summary>
public sealed class MaskVolume : IVolume
{
    private readonly int _w, _h;
    private readonly float _u;            // map units per mask pixel
    private readonly float[] _sd;         // signed distance (units)
    private readonly float _depth, _bevel;
    private readonly Func<float, float, float, Vector3> _color;   // (u 0..1 across, v 0..1 down, depth 0..1) → colour

    public MaskVolume(float[] alpha, int w, int h, float unitsPerPixel, float depth, float bevel, Func<float, float, float, Vector3> color)
    {
        _w = w; _h = h; _u = unitsPerPixel; _depth = depth; _bevel = bevel; _color = color;
        var inside = new bool[w * h];
        for (int i = 0; i < inside.Length; i++) inside[i] = alpha[i] >= 0.5f;
        var din = Chamfer(inside, true);
        var dout = Chamfer(inside, false);
        _sd = new float[w * h];
        for (int i = 0; i < _sd.Length; i++) _sd[i] = (inside[i] ? -din[i] : dout[i]) * _u;
    }

    private float[] Chamfer(bool[] inside, bool toOutside)
    {
        int w = _w, h = _h;
        var d = new float[w * h];
        for (int i = 0; i < d.Length; i++) d[i] = inside[i] == toOutside ? 1e6f : 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (d[i] == 0) continue;
                float b = d[i];
                if (x > 0) b = Math.Min(b, d[i - 1] + 1);
                if (y > 0) b = Math.Min(b, d[i - w] + 1);
                if (x > 0 && y > 0) b = Math.Min(b, d[i - w - 1] + 1.414f);
                if (x < w - 1 && y > 0) b = Math.Min(b, d[i - w + 1] + 1.414f);
                d[i] = b;
            }
        for (int y = h - 1; y >= 0; y--)
            for (int x = w - 1; x >= 0; x--)
            {
                int i = y * w + x;
                if (d[i] == 0) continue;
                float b = d[i];
                if (x < w - 1) b = Math.Min(b, d[i + 1] + 1);
                if (y < h - 1) b = Math.Min(b, d[i + w] + 1);
                if (x < w - 1 && y < h - 1) b = Math.Min(b, d[i + w + 1] + 1.414f);
                if (x > 0 && y < h - 1) b = Math.Min(b, d[i + w - 1] + 1.414f);
                d[i] = b;
            }
        return d;
    }

    private (float col, float row) Pic(Vector3 p) => (p.Y / _u + _w / 2f, _h / 2f - p.Z / _u);

    private float Sd(float col, float row)
    {
        int x = (int)MathF.Floor(col), y = (int)MathF.Floor(row);
        if (x < 0 || y < 0 || x >= _w || y >= _h) return 1 + (Math.Max(0, Math.Max(-x, x - _w)) + Math.Max(0, Math.Max(-y, y - _h))) * _u;
        return _sd[y * _w + x];
    }

    public float Eval(Vector3 p, out int mat)
    {
        mat = 0;
        var (c, r) = Pic(p);
        float d2 = Sd(c, r);
        // Bevel: the front face shrinks towards the edges (a chamfered sign).
        float inset = Math.Max(0, p.X) / Math.Max(0.01f, _depth) * _bevel;
        return Math.Max(d2 + inset, Math.Max(p.X - _depth, -p.X - _depth * 0.5f));
    }

    public uint ColorAt(Vector3 p, int mat, int gx, int gy, int gz, int seed)
    {
        var (c, r) = Pic(p);
        var col = _color(c / _w, r / _h, Math.Clamp((p.X + _depth * 0.5f) / (_depth * 1.5f), 0, 1));
        col *= 0.95f + 0.1f * Noise.Hash01(gx, gy, gz, seed + 13);
        col = Vector3.Clamp(col, Vector3.Zero, Vector3.One);
        return (uint)(col.X * 255) | (uint)(col.Y * 255) << 8 | (uint)(col.Z * 255) << 16;
    }

    public (Vector3 min, Vector3 max) Bounds() =>
        (new Vector3(-_depth * 0.5f - 1, -_w / 2f * _u - 1, -_h / 2f * _u - 1), new Vector3(_depth + 1, _w / 2f * _u + 1, _h / 2f * _u + 1));
}
