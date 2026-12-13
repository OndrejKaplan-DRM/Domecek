using Domecek.Map;

namespace Domecek.Voxel;

/// <summary>
/// Builds the triangles of the visible walls, floors and ceilings every frame, at the
/// interpolated heights of their sectors. Each vertex carries its surface frame (tangent,
/// bitangent, normal), the texel coordinates, the atlas rectangle and the relief depth, so
/// the fragment shader can trace the micro-voxels of the surface.
/// </summary>
public sealed class SurfaceBuilder
{
    /// <summary>Floats per vertex: pos 3, uv 2, T 3, B 3, N 3, rect 4, params 4 (depth, flags, light, 0), bounds 4.</summary>
    public const int Floats = 26;
    public float[] Data = new float[Floats * 4096];
    public int Vertices;
    public int Walls, Flats;
    /// <summary>Mark drawn lines as seen for the automap.</summary>
    public bool MarkSeen = true;

    private readonly MapGeometry _geo;
    private readonly SurfaceAtlas _atlas;
    private readonly Level _level;

    public SurfaceBuilder(MapGeometry geo, SurfaceAtlas atlas)
    {
        _geo = geo; _atlas = atlas; _level = geo.Level;
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    public void Build(bool[] visible, double frac, int skyFlat)
    {
        Vertices = 0; Walls = Flats = 0;
        var secs = _level.Sectors;
        int ns = secs.Length;
        // Floors and ceilings
        for (int s = 0; s < ns; s++)
        {
            if (visible != null && !visible[s]) continue;
            var sec = secs[s];
            double f = Lerp(sec.PFloor, sec.FloorHeight, frac), c = Lerp(sec.PCeiling, sec.CeilingHeight, frac);
            if (c <= f) continue;
            var fe = _atlas.Flat(sec.FloorPic);
            var ce = _atlas.Flat(sec.CeilingPic);
            bool drawF = fe.Valid && sec.FloorPic != skyFlat, drawC = ce.Valid && sec.CeilingPic != skyFlat;
            foreach (var p in _geo.SectorPolys[s])
            {
                int n = p.X.Length;
                if (n < 3) continue;
                for (int i = 1; i + 1 < n; i++)
                {
                    if (drawF) { FlatVertex(p, 0, f, fe, sec, true); FlatVertex(p, i, f, fe, sec, true); FlatVertex(p, i + 1, f, fe, sec, true); }
                    if (drawC) { FlatVertex(p, 0, c, ce, sec, false); FlatVertex(p, i + 1, c, ce, sec, false); FlatVertex(p, i, c, ce, sec, false); }
                }
                Flats++;
            }
        }
        // Walls
        foreach (var l in _level.Lines)
        {
            for (int side = 0; side < 2; side++)
            {
                var sd = side == 0 ? l.Front : l.Back;
                if (sd == null) continue;
                var F = sd.Sector;
                if (visible != null && !visible[F.Index]) continue;
                var O = l.TwoSided ? (side == 0 ? l.BackSector : l.FrontSector) : null;
                WallSide(l, sd, F, O, side, frac, skyFlat);
                if (MarkSeen) l.Flags |= LineFlags.Mapped;   // the automap shows what has been seen
            }
        }
    }

    private void WallSide(Line l, Side sd, Sector F, Sector O, int side, double frac, int skyFlat)
    {
        double x1 = side == 0 ? l.V1.X : l.V2.X, y1 = side == 0 ? l.V1.Y : l.V2.Y;
        double x2 = side == 0 ? l.V2.X : l.V1.X, y2 = side == 0 ? l.V2.Y : l.V1.Y;
        double dx = x2 - x1, dy = y2 - y1;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-6) return;
        double fF = Lerp(F.PFloor, F.FloorHeight, frac), fC = Lerp(F.PCeiling, F.CeilingHeight, frac);
        int light = F.LightLevel + (l.Dy == 0 ? -16 : l.Dx == 0 ? 16 : 0);
        double u0 = sd.TextureOffset;
        bool lowerUnpeg = (l.Flags & LineFlags.DontPegBottom) != 0, upperUnpeg = (l.Flags & LineFlags.DontPegTop) != 0;
        if (O == null)
        {
            var e = _atlas.Wall(sd.MidTexture);
            if (!e.Valid) return;
            double th = TexHeight(sd.MidTexture);
            double anchor = lowerUnpeg ? fF + th : fC;
            Quad(x1, y1, x2, y2, len, fF, fC, u0, anchor + sd.RowOffset, e, light, false);
            return;
        }
        double oF = Lerp(O.PFloor, O.FloorHeight, frac), oC = Lerp(O.PCeiling, O.CeilingHeight, frac);
        bool bothSky = F.CeilingPic == skyFlat && O.CeilingPic == skyFlat;
        if (oC < fC && !bothSky)
        {
            var e = _atlas.Wall(sd.TopTexture);
            if (e.Valid)
            {
                double th = TexHeight(sd.TopTexture);
                double anchor = upperUnpeg ? fC : oC + th;
                Quad(x1, y1, x2, y2, len, Math.Max(oC, fF), fC, u0, anchor + sd.RowOffset, e, light, false);
            }
        }
        if (oF > fF)
        {
            var e = _atlas.Wall(sd.BottomTexture);
            if (e.Valid)
            {
                double anchor = lowerUnpeg ? fC : oF;
                Quad(x1, y1, x2, y2, len, fF, Math.Min(oF, fC), u0, anchor + sd.RowOffset, e, light, false);
            }
        }
        if (sd.MidTexture > 0)
        {
            var e = _atlas.Wall(sd.MidTexture);
            if (!e.Valid) return;
            double th = TexHeight(sd.MidTexture);
            double lo = Math.Max(fF, oF), hi = Math.Min(fC, oC);
            double top = (lowerUnpeg ? lo + th : hi) + sd.RowOffset;
            double bot = top - th;
            double z0 = Math.Max(lo, bot), z1 = Math.Min(hi, top);
            if (z1 > z0) Quad(x1, y1, x2, y2, len, z0, z1, u0, top, e, light, true);
        }
    }

    private double TexHeight(int tex) => _atlas.Wall(tex).H;

    /// <summary>A wall piece from z0 to z1; v = vTop − z.</summary>
    private void Quad(double x1, double y1, double x2, double y2, double len, double z0, double z1, double u0, double vTop, SurfaceEntry e, int light, bool masked)
    {
        if (z1 - z0 < 1e-4) return;
        float tx = (float)((x2 - x1) / len), tz = (float)(-(y2 - y1) / len);
        // Render space: X = x, Y = z, Z = −y. Front normal = right of the direction.
        var T = (tx, 0f, tz);
        var B = (0f, -1f, 0f);
        var N = (-tz, 0f, tx);
        double u1 = u0 + len;
        double vb = vTop - z0, vt = vTop - z1;
        var b = ((float)u0, (float)u1, (float)vt, (float)vb);
        float depth = masked ? 0 : e.Depth;
        int flags = (int)e.Flags | (masked ? (int)SurfaceFlags.Masked : 0);
        Ensure(6);
        void V(double x, double y, double z, double u, double v) => Put(x, z, -y, u, v, T, B, N, e, depth, flags, light, b);
        V(x1, y1, z0, u0, vb); V(x2, y2, z0, u1, vb); V(x2, y2, z1, u1, vt);
        V(x1, y1, z0, u0, vb); V(x2, y2, z1, u1, vt); V(x1, y1, z1, u0, vt);
        Walls++;
    }

    private void FlatVertex(MapGeometry.Poly p, int i, double z, SurfaceEntry e, Sector sec, bool floor)
    {
        Ensure(1);
        double x = p.X[i], y = p.Y[i];
        var T = (1f, 0f, 0f);
        var B = (0f, 0f, 1f);       // v = −y, render Z = −y
        var N = floor ? (0f, 1f, 0f) : (0f, -1f, 0f);
        const float big = 1e7f;
        Put(x, z, -y, x, -y, T, B, N, e, e.Depth, (int)e.Flags, sec.LightLevel, (-big, big, -big, big));
    }

    private void Ensure(int n)
    {
        if ((Vertices + n) * Floats > Data.Length) Array.Resize(ref Data, Data.Length * 2);
    }

    private void Put(double x, double y, double z, double u, double v, (float, float, float) T, (float, float, float) B, (float, float, float) N,
                     SurfaceEntry e, float depth, int flags, int light, (float, float, float, float) bounds)
    {
        int o = Vertices * Floats;
        var d = Data;
        d[o] = (float)x; d[o + 1] = (float)y; d[o + 2] = (float)z;
        d[o + 3] = (float)u; d[o + 4] = (float)v;
        d[o + 5] = T.Item1; d[o + 6] = T.Item2; d[o + 7] = T.Item3;
        d[o + 8] = B.Item1; d[o + 9] = B.Item2; d[o + 10] = B.Item3;
        d[o + 11] = N.Item1; d[o + 12] = N.Item2; d[o + 13] = N.Item3;
        d[o + 14] = e.X; d[o + 15] = e.Y; d[o + 16] = e.W; d[o + 17] = e.H;
        d[o + 18] = depth; d[o + 19] = flags; d[o + 20] = Math.Clamp(light, 0, 255); d[o + 21] = 0;
        d[o + 22] = bounds.Item1; d[o + 23] = bounds.Item2; d[o + 24] = bounds.Item3; d[o + 25] = bounds.Item4;
        Vertices++;
    }
}
