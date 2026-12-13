using System.Numerics;

namespace Domecek.Voxel;

/// <summary>Colour and surface character of a part of a model.</summary>
public sealed class Mat
{
    public Vector3 Color;              // linear 0..1 (sRGB-ish, as the palette)
    public float Var = 0.12f;          // brightness noise
    public float Freq = 0.35f;         // noise frequency (per map unit)
    public Vector3 Color2;             // second colour for patterns
    public Pattern Pattern;
    public float Period = 6, Duty = 0.5f;
    public Vector3 Axis = Vector3.UnitZ;
    public bool Emissive;
    public float Gloss;                // 0..1: brighter, smoother faces (metal, wet)

    public static Mat Of(uint rgb, float var = 0.12f) => new() { Color = Rgb(rgb), Var = var };
    public static Vector3 Rgb(uint c) => new(((c >> 16) & 0xFF) / 255f, ((c >> 8) & 0xFF) / 255f, (c & 0xFF) / 255f);
}

public enum Pattern { None, Bands, Camo, Spots, Scales }

public enum PrimKind { Sphere, Ellipsoid, Capsule, Box, Paint }

/// <summary>
/// One signed-distance primitive in model space (x forward, y left, z up, map units).
/// Primitives of a part are combined with smooth unions; subtractive ones carve (mouths, eye
/// sockets); paint primitives only recolour what they cover.
/// </summary>
public sealed class Prim
{
    public PrimKind Kind;
    public Vector3 A, B;               // centre / capsule ends
    public Vector3 Radii;              // ellipsoid radii or box half sizes
    public float R1, R2;               // capsule radii (tapered), box rounding
    public Quaternion Rot = Quaternion.Identity;   // orientation of ellipsoids and boxes
    public float Blend = 2f;           // smooth-union width
    public bool Subtract;
    public int Mat;
    public float Bump;                 // organic lumps (map units)
    public float BumpFreq = 0.4f;
    public Prim PaintShape;            // for paint: the shape that is recoloured

    private Quaternion _inv;
    private bool _ready;

    public void Prepare() { _inv = Quaternion.Inverse(Rot); _ready = true; }

    public float Eval(Vector3 p)
    {
        if (!_ready) Prepare();
        float d;
        switch (Kind)
        {
            case PrimKind.Sphere: d = (p - A).Length() - R1; break;
            case PrimKind.Ellipsoid:
            {
                var q = Vector3.Transform(p - A, _inv);
                float k0 = (q / Radii).Length(), k1 = (q / (Radii * Radii)).Length();
                d = k1 < 1e-6f ? -Math.Min(Radii.X, Math.Min(Radii.Y, Radii.Z)) : k0 * (k0 - 1) / k1;
                break;
            }
            case PrimKind.Box:
            {
                var q = Vector3.Abs(Vector3.Transform(p - A, _inv)) - Radii + new Vector3(R1);
                d = Vector3.Max(q, Vector3.Zero).Length() + Math.Min(Math.Max(q.X, Math.Max(q.Y, q.Z)), 0) - R1;
                break;
            }
            case PrimKind.Capsule: d = RoundCone(p, A, B, R1, R2); break;
            case PrimKind.Paint: d = PaintShape.Eval(p); break;
            default: d = 1e9f; break;
        }
        if (Bump > 0) d += Bump * (Noise.Value3(p * BumpFreq, 7) - 0.5f) * 2f;
        return d;
    }

    /// <summary>Tapered capsule (iq's round cone).</summary>
    private static float RoundCone(Vector3 p, Vector3 a, Vector3 b, float r1, float r2)
    {
        var ba = b - a;
        float l2 = ba.LengthSquared();
        if (l2 < 1e-8f) return (p - a).Length() - Math.Max(r1, r2);
        float rr = r1 - r2;
        float a2 = l2 - rr * rr;
        float il2 = 1f / l2;
        var pa = p - a;
        float y = Vector3.Dot(pa, ba);
        float z = y - l2;
        var xv = pa * l2 - ba * y;
        float x2 = xv.LengthSquared();
        float y2 = y * y * l2;
        float z2 = z * z * l2;
        float k = Math.Sign(rr) * rr * rr * x2;
        if (Math.Sign(z) * a2 * z2 > k) return MathF.Sqrt(x2 + z2) * il2 - r2;
        if (Math.Sign(y) * a2 * y2 < k) return MathF.Sqrt(x2 + y2) * il2 - r1;
        return (MathF.Sqrt(x2 * a2 * il2) + y * rr) * il2 - r1;
    }

    /// <summary>Conservative bounds (map units).</summary>
    public (Vector3 min, Vector3 max) Bounds()
    {
        float pad = Blend + Bump + 0.5f;
        switch (Kind)
        {
            case PrimKind.Sphere: return (A - new Vector3(R1 + pad), A + new Vector3(R1 + pad));
            case PrimKind.Capsule:
            {
                float r = Math.Max(R1, R2) + pad;
                return (Vector3.Min(A, B) - new Vector3(r), Vector3.Max(A, B) + new Vector3(r));
            }
            case PrimKind.Paint: return PaintShape.Bounds();
            default:
            {
                float r = Radii.Length() + pad;
                return (A - new Vector3(r), A + new Vector3(r));
            }
        }
    }
}

public static class Noise
{
    private static uint Hash(int x, int y, int z, int seed)
    {
        uint h = (uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)z * 83492791u ^ (uint)seed * 2654435761u;
        h ^= h >> 13; h *= 1274126177u; h ^= h >> 16;
        return h;
    }

    public static float Hash01(int x, int y, int z, int seed) => (Hash(x, y, z, seed) & 0xFFFF) / 65535f;

    /// <summary>Smooth value noise, 0..1.</summary>
    public static float Value3(Vector3 p, int seed)
    {
        int x0 = (int)MathF.Floor(p.X), y0 = (int)MathF.Floor(p.Y), z0 = (int)MathF.Floor(p.Z);
        float fx = p.X - x0, fy = p.Y - y0, fz = p.Z - z0;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
        float L(int a, int b, int c) => Hash01(x0 + a, y0 + b, z0 + c, seed);
        float x00 = L(0, 0, 0) + (L(1, 0, 0) - L(0, 0, 0)) * fx;
        float x10 = L(0, 1, 0) + (L(1, 1, 0) - L(0, 1, 0)) * fx;
        float x01 = L(0, 0, 1) + (L(1, 0, 1) - L(0, 0, 1)) * fx;
        float x11 = L(0, 1, 1) + (L(1, 1, 1) - L(0, 1, 1)) * fx;
        float y0v = x00 + (x10 - x00) * fy, y1v = x01 + (x11 - x01) * fy;
        return y0v + (y1v - y0v) * fz;
    }

    public static float Fbm(Vector3 p, int seed) => 0.55f * Value3(p, seed) + 0.3f * Value3(p * 2.3f, seed + 1) + 0.15f * Value3(p * 5.1f, seed + 2);
}

/// <summary>Anything the voxeliser can sample: a signed distance (negative inside, at most 1 unit per unit) and a colour.</summary>
public interface IVolume
{
    (Vector3 min, Vector3 max) Bounds();
    float Eval(Vector3 p, out int mat);
    /// <summary>0x00BBGGRR, bit 24 = glows.</summary>
    uint ColorAt(Vector3 p, int mat, int gx, int gy, int gz, int seed);
}

/// <summary>A set of primitives evaluated together (one rigid part of a model).</summary>
public sealed class Shape : IVolume
{
    public readonly List<Prim> Prims = new();
    public readonly List<Mat> Mats;

    public Shape(List<Mat> mats) { Mats = mats; }

    public float Eval(Vector3 p) => Eval(p, out _);

    public float Eval(Vector3 p, out int mat)
    {
        float d = 1e9f;
        mat = 0;
        float best = 1e9f;
        foreach (var pr in Prims)
        {
            if (pr.Kind == PrimKind.Paint) continue;
            float di = pr.Eval(p);
            if (pr.Subtract)
            {
                d = SmoothMax(d, -di, pr.Blend);
                if (-di > -0.6f && di < best + 0.5f) { best = Math.Min(best, Math.Abs(di)); mat = pr.Mat; }
            }
            else
            {
                if (di < best) { best = di; mat = pr.Mat; }
                d = SmoothMin(d, di, pr.Blend);
            }
        }
        return d;
    }

    /// <summary>Material at a surface point: paint primitives win over the shape's own materials.</summary>
    public int MaterialAt(Vector3 p, int shapeMat)
    {
        for (int i = Prims.Count - 1; i >= 0; i--)
        {
            var pr = Prims[i];
            if (pr.Kind == PrimKind.Paint && pr.Eval(p) < 0) return pr.Mat;
        }
        return shapeMat;
    }

    public uint ColorAt(Vector3 p, int mat, int gx, int gy, int gz, int seed) => Voxelizer.ColorAt(Mats[MaterialAt(p, mat)], p, gx, gy, gz, seed);

    public (Vector3 min, Vector3 max) Bounds()
    {
        var min = new Vector3(1e9f); var max = new Vector3(-1e9f);
        foreach (var pr in Prims)
        {
            if (pr.Subtract || pr.Kind == PrimKind.Paint) continue;
            var (a, b) = pr.Bounds();
            min = Vector3.Min(min, a); max = Vector3.Max(max, b);
        }
        return (min, max);
    }

    public static float SmoothMin(float a, float b, float k)
    {
        if (k <= 0) return Math.Min(a, b);
        float h = Math.Clamp(0.5f + 0.5f * (b - a) / k, 0, 1);
        return b + (a - b) * h - k * h * (1 - h);
    }

    public static float SmoothMax(float a, float b, float k) => -SmoothMin(-a, -b, k);
}
