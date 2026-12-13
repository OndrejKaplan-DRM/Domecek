using System.Numerics;
using Domecek.Graphics;

namespace Domecek.Voxel;

public enum SpriteShape { Relief, Lathe, Flat }

/// <summary>
/// A sprite picture turned into a solid at micro-voxel resolution: the silhouette is upsampled
/// (6 voxels per pixel, edges smoothed), colours are interpolated between pixels with a little
/// grain, and the volume is either turned on a lathe (round things: barrels, lamps, columns),
/// inflated into a relief that is thickest in the middle (most items and decorations), or laid
/// flat on the floor (weapons lying around). Model space: x forward, y left, z up.
/// </summary>
public sealed class SpriteVolume : IVolume
{
    public const int Up = 6;
    private readonly int _w, _h;          // upsampled size
    private readonly float[] _sd;         // signed distance to the silhouette (map units), [row * w + col]
    private readonly float[] _thick;      // relief half thickness at each upsampled pixel
    private readonly uint[] _px;          // original colours, 0 where empty
    private readonly int _pw, _ph;
    private readonly float _lo, _to;      // left / top offsets
    public readonly SpriteShape Kind;
    private readonly bool _glow;
    private readonly float _maxHalf;
    private readonly float _lift;

    public SpriteVolume(Patch p, bool flip, uint[] pal, SpriteShape kind, bool glow = false, float depthGain = 0.9f, float maxHalf = 10, float lift = 0)
    {
        Kind = kind;
        _glow = glow;
        _maxHalf = maxHalf;
        _lift = lift;
        _pw = p.Width; _ph = p.Height;
        _lo = p.LeftOffset; _to = p.TopOffset;
        _px = new uint[_pw * _ph];
        var a = new float[_pw * _ph];
        for (int c = 0; c < p.Width; c++)
            foreach (var post in p.Columns[c])
                for (int r = 0; r < post.Length; r++)
                {
                    int row = post.Top + r;
                    if (row < 0 || row >= _ph) continue;
                    int col = flip ? _pw - 1 - c : c;
                    _px[row * _pw + col] = (pal[p.Data[post.DataOffset + r]] & 0xFFFFFFu) | 0xFF000000u;
                    a[row * _pw + col] = 1;
                }
        // Upsampled coverage (bilinear), thresholded at ½: smooth outlines instead of 6×6 steps.
        _w = (_pw + 2) * Up; _h = (_ph + 2) * Up;
        var inside = new bool[_w * _h];
        for (int y = 0; y < _h; y++)
            for (int x = 0; x < _w; x++)
            {
                float u = (x + 0.5f) / Up - 1 - 0.5f, v = (y + 0.5f) / Up - 1 - 0.5f;
                int x0 = (int)MathF.Floor(u), y0 = (int)MathF.Floor(v);
                float fx = u - x0, fy = v - y0;
                float A(int xx, int yy) => xx < 0 || yy < 0 || xx >= _pw || yy >= _ph ? 0 : a[yy * _pw + xx];
                float cov = (A(x0, y0) * (1 - fx) + A(x0 + 1, y0) * fx) * (1 - fy) + (A(x0, y0 + 1) * (1 - fx) + A(x0 + 1, y0 + 1) * fx) * fy;
                inside[y * _w + x] = cov >= 0.5f;
            }
        var dIn = Chamfer(inside, true);
        var dOut = Chamfer(inside, false);
        _sd = new float[_w * _h];
        _thick = new float[_w * _h];
        for (int i = 0; i < _sd.Length; i++)
        {
            _sd[i] = (inside[i] ? -dIn[i] : dOut[i]) / Up;
            // Cushion: thickness grows like a dome from the edge inwards.
            float din = dIn[i] / Up;
            _thick[i] = inside[i] ? Math.Min(maxHalf, MathF.Sqrt(din * (2.2f * maxHalf)) * depthGain * 0.75f + 0.25f) : 0;
        }
    }

    /// <summary>Two-pass 3-4 chamfer distance (in upsampled pixels) to the nearest pixel of the other kind.</summary>
    private float[] Chamfer(bool[] inside, bool toOutside)
    {
        var d = new float[_w * _h];
        const float Big = 1e6f;
        for (int i = 0; i < d.Length; i++) d[i] = inside[i] == toOutside ? Big : 0;
        for (int y = 0; y < _h; y++)
            for (int x = 0; x < _w; x++)
            {
                int i = y * _w + x;
                if (d[i] == 0) continue;
                float b = d[i];
                if (x > 0) b = Math.Min(b, d[i - 1] + 1);
                if (y > 0) b = Math.Min(b, d[i - _w] + 1);
                if (x > 0 && y > 0) b = Math.Min(b, d[i - _w - 1] + 1.414f);
                if (x < _w - 1 && y > 0) b = Math.Min(b, d[i - _w + 1] + 1.414f);
                d[i] = b;
            }
        for (int y = _h - 1; y >= 0; y--)
            for (int x = _w - 1; x >= 0; x--)
            {
                int i = y * _w + x;
                if (d[i] == 0) continue;
                float b = d[i];
                if (x < _w - 1) b = Math.Min(b, d[i + 1] + 1);
                if (y < _h - 1) b = Math.Min(b, d[i + _w] + 1);
                if (x < _w - 1 && y < _h - 1) b = Math.Min(b, d[i + _w + 1] + 1.414f);
                if (x > 0 && y < _h - 1) b = Math.Min(b, d[i + _w - 1] + 1.414f);
                d[i] = b;
            }
        return d;
    }

    /// <summary>Picture coordinates (pixels, may be fractional) of a model-space point projected on the picture plane.</summary>
    private (float col, float row) Picture(Vector3 p)
    {
        switch (Kind)
        {
            // Seen from the front (looking back along −x) the thing's left (+y) is on the viewer's right.
            case SpriteShape.Flat: return (_lo + p.Y, _ph * 0.5f - p.X);
            case SpriteShape.Lathe: return (_lo + p.Y, _to - p.Z);
            default: return (_lo + p.Y, _to - p.Z);
        }
    }

    private float Sd(float col, float row)
    {
        int x = (int)MathF.Floor((col + 1) * Up), y = (int)MathF.Floor((row + 1) * Up);
        if (x < 0 || y < 0 || x >= _w || y >= _h)
        {
            float dx = Math.Max(0, Math.Max(-x, x - _w + 1)), dy = Math.Max(0, Math.Max(-y, y - _h + 1));
            return 1 + (dx + dy) / Up;
        }
        return _sd[y * _w + x];
    }

    private float Thick(float col, float row)
    {
        int x = (int)MathF.Floor((col + 1) * Up), y = (int)MathF.Floor((row + 1) * Up);
        if (x < 0 || y < 0 || x >= _w || y >= _h) return 0;
        return _thick[y * _w + x];
    }

    public float Eval(Vector3 p, out int mat)
    {
        mat = 0;
        switch (Kind)
        {
            case SpriteShape.Lathe:
            {
                float r = MathF.Sqrt(p.X * p.X + p.Y * p.Y);
                float row = _to - p.Z;
                return Math.Min(Sd(_lo + r, row), Sd(_lo - r, row));
            }
            case SpriteShape.Flat:
            {
                var (col, row) = Picture(p);
                float d2 = Sd(col, row);
                float half = Thick(col, row);
                float zc = _maxHalf * 0.6f + _lift;
                return Math.Max(d2, MathF.Abs(p.Z - zc) - Math.Max(half * 0.6f, 0.3f));
            }
            default:
            {
                var (col, row) = Picture(p);
                float d2 = Sd(col, row);
                float half = Thick(col, row);
                return Math.Max(d2, MathF.Abs(p.X) - Math.Max(half, 0.4f));
            }
        }
    }

    public uint ColorAt(Vector3 p, int mat, int gx, int gy, int gz, int seed)
    {
        var (col, row) = Picture(p);
        if (Kind == SpriteShape.Lathe)
        {
            // Wrap the front picture around: the column follows the angle around the axis.
            float r = MathF.Sqrt(p.X * p.X + p.Y * p.Y);
            float ang = MathF.Atan2(p.Y, Math.Max(0.001f, MathF.Abs(p.X)));
            col = _lo + r * MathF.Sin(ang);
        }
        var c = Bicubic(col, row);
        float lum = 0.299f * c.X + 0.587f * c.Y + 0.114f * c.Z;
        c *= 0.95f + 0.1f * Noise.Hash01(gx, gy, gz, 5 + seed);
        c = Vector3.Clamp(c, Vector3.Zero, Vector3.One);
        uint rgb = (uint)(c.X * 255) | (uint)(c.Y * 255) << 8 | (uint)(c.Z * 255) << 16;
        bool glow = _glow && lum > 0.55f;
        return rgb | (glow ? 1u << 24 : 0);
    }

    private Vector3 Px(int x, int y, out bool ok)
    {
        if (x < 0 || y < 0 || x >= _pw || y >= _ph) { ok = false; return default; }
        uint c = _px[y * _pw + x];
        ok = c != 0;
        return new Vector3((c & 0xFF) / 255f, ((c >> 8) & 0xFF) / 255f, ((c >> 16) & 0xFF) / 255f);
    }

    /// <summary>Catmull–Rom over the opaque pixels only (no dark fringes), clamped to the four nearest.</summary>
    private Vector3 Bicubic(float col, float row)
    {
        float u = col - 0.5f, v = row - 0.5f;
        int x0 = (int)MathF.Floor(u), y0 = (int)MathF.Floor(v);
        float fx = u - x0, fy = v - y0;
        Span<float> wx = stackalloc float[4], wy = stackalloc float[4];
        Weights(fx, wx); Weights(fy, wy);
        var sum = Vector3.Zero; float wsum = 0;
        var lo = new Vector3(1); var hi = new Vector3(0);
        bool any = false;
        for (int j = 0; j < 4; j++)
            for (int i = 0; i < 4; i++)
            {
                var c = Px(x0 + i - 1, y0 + j - 1, out bool ok);
                if (!ok) continue;
                float w = wx[i] * wy[j];
                sum += c * w; wsum += w;
                if (i is 1 or 2 && j is 1 or 2) { lo = Vector3.Min(lo, c); hi = Vector3.Max(hi, c); any = true; }
            }
        if (!any)
        {
            // Outside the picture's pixels (the smoothed outline reaches a little further): nearest opaque pixel.
            for (int rr = 1; rr < 4; rr++)
                for (int j = -rr; j <= rr; j++)
                    for (int i = -rr; i <= rr; i++)
                    {
                        var c = Px((int)MathF.Floor(col) + i, (int)MathF.Floor(row) + j, out bool ok);
                        if (ok) return c;
                    }
            return new Vector3(0.3f);
        }
        if (wsum < 0.2f) return (lo + hi) * 0.5f;
        return Vector3.Clamp(sum / wsum, lo, hi);
    }

    private static void Weights(float t, Span<float> w)
    {
        float t2 = t * t, t3 = t2 * t;
        w[0] = (-t3 + 2 * t2 - t) * 0.5f; w[1] = (3 * t3 - 5 * t2 + 2) * 0.5f;
        w[2] = (-3 * t3 + 4 * t2 + t) * 0.5f; w[3] = (t3 - t2) * 0.5f;
    }

    public (Vector3 min, Vector3 max) Bounds()
    {
        float yMin = -_lo, yMax = _pw - _lo;            // y = col − lo
        float top = _to, bot = _to - _ph;
        float m = _maxHalf + 2;
        switch (Kind)
        {
            case SpriteShape.Lathe:
            {
                float rad = Math.Max(Math.Abs(yMin), Math.Abs(yMax)) + 2;
                return (new Vector3(-rad, -rad, bot - 1), new Vector3(rad, rad, top + 1));
            }
            case SpriteShape.Flat:
                return (new Vector3(-_ph * 0.5f - 1, yMin - 1, _lift - 1), new Vector3(_ph * 0.5f + 1, yMax + 1, _lift + 2 * m));
            default:
                return (new Vector3(-m, yMin - 1, bot - 1), new Vector3(m, yMax + 1, top + 1));
        }
    }

    /// <summary>True for pictures that are mirror-symmetric about the thing's origin (candidates for the lathe).</summary>
    public static bool Symmetric(Patch p)
    {
        double diff = 0; int rows = 0;
        var cov = new bool[p.Width * p.Height];
        for (int c = 0; c < p.Width; c++)
            foreach (var post in p.Columns[c])
                for (int r = 0; r < post.Length; r++)
                {
                    int row = post.Top + r;
                    if (row >= 0 && row < p.Height) cov[row * p.Width + c] = true;
                }
        for (int row = 0; row < p.Height; row++)
        {
            int lo = -1, hi = -1;
            for (int col = 0; col < p.Width; col++) if (cov[row * p.Width + col]) { if (lo < 0) lo = col; hi = col; }
            if (lo < 0) continue;
            diff += Math.Abs((p.LeftOffset - lo) - (hi + 1 - p.LeftOffset));
            rows++;
        }
        return rows > 0 && diff / rows <= 2.5;
    }
}
