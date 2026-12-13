using Domecek.Graphics;
using Domecek.Map;

namespace Domecek.Voxel;

[Flags]
public enum SurfaceFlags { None = 0, Masked = 1, Liquid = 2, Emissive = 4, Sky = 8 }

/// <summary>One wall texture or flat in the atlas.</summary>
public struct SurfaceEntry
{
    public int X, Y, W, H;          // inner rectangle in atlas texels (the padding around it repeats the texture)
    public int Depth;               // relief: how deep (in micro-voxels) the surface may be carved
    public SurfaceFlags Flags;
    public bool Valid;
}

/// <summary>
/// The surfaces of one map at their original resolution. RGB is the colour; alpha holds the
/// relief height (0 = deepest, 255 = flush with the wall) or, for masked textures, coverage.
/// The renderer subdivides every texel into 6 × 6 micro-voxels of ~0.5 cm (a Doom unit is
/// ~3 cm): colours are dithered between neighbouring texels and heights are interpolated and
/// quantised per micro-voxel, so the original pixels never show as blocks.
/// </summary>
public sealed class SurfaceAtlas
{
    /// <summary>Micro-voxels per texel (= per map unit): 1 unit ≈ 3.1 cm, so one voxel ≈ 0.52 cm.</summary>
    public const int Subdiv = 6;
    public const int Pad = 4;

    public int Width = 2048, Height;
    public uint[] Pixels;
    /// <summary>Entries for walls (0 … walls−1) followed by flats.</summary>
    public SurfaceEntry[] Entries;
    public readonly int WallCount;
    private readonly TextureSet _tex;
    private readonly uint[] _pal;
    private static readonly Dictionary<(string, bool), (uint[] px, int w, int h)> Cache = new();

    public SurfaceAtlas(TextureSet tex, Palette pal, Level level)
    {
        _tex = tex;
        _pal = pal.Rgba[0];
        WallCount = tex.Walls.Count;
        Entries = new SurfaceEntry[tex.Walls.Count + tex.Flats.Count];
        var walls = new SortedSet<int>();
        var flats = new SortedSet<int>();
        foreach (var sd in level.Sides) { walls.Add(sd.TopTexture); walls.Add(sd.MidTexture); walls.Add(sd.BottomTexture); }
        foreach (var s in level.Sectors) { flats.Add(s.FloorPic); flats.Add(s.CeilingPic); }
        // Animation frames and the other state of switches must be there too (sectors change flats only through
        // the sector specials, which pick from flats already in the map).
        foreach (int w in walls.ToArray())
        {
            foreach (int f in tex.AnimationFrames(w, false)) walls.Add(f);
            int sw = tex.SwitchPartner(w);
            if (sw > 0) walls.Add(sw);
        }
        foreach (int f in flats.ToArray()) foreach (int g in tex.AnimationFrames(f, true)) flats.Add(g);
        walls.Remove(0);

        var items = new List<(int id, uint[] px, int w, int h)>();
        foreach (int w in walls)
        {
            var t = tex.Walls[w];
            var (px, tw, th) = Build(t.Name, false, () => FromWall(t));
            items.Add((w, px, tw, th));
            Entries[w] = Describe(t.Name, false, tw, th, t.HasHoles);
        }
        foreach (int f in flats)
        {
            string name = tex.FlatNames[f];
            var (px, tw, th) = Build(name, true, () => FromFlat(tex.Flats[f]));
            items.Add((WallCount + f, px, tw, th));
            Entries[WallCount + f] = Describe(name, true, tw, th, false);
            if (f == tex.SkyFlat) Entries[WallCount + f].Flags |= SurfaceFlags.Sky;
        }
        Pack(items);
    }

    public SurfaceEntry Wall(int texture) => texture > 0 && texture < WallCount ? Entries[_tex.WallTranslation[texture]] : default;
    public SurfaceEntry Flat(int flat) => flat >= 0 && flat < _tex.Flats.Count ? Entries[WallCount + _tex.FlatTranslation[flat]] : default;

    private static SurfaceEntry Describe(string name, bool flat, int w, int h, bool holes)
    {
        var e = new SurfaceEntry { W = w, H = h, Valid = true, Depth = ReliefDepth(name, flat) };
        if (holes) { e.Flags |= SurfaceFlags.Masked; e.Depth = 0; }
        if (IsLiquid(name)) { e.Flags |= SurfaceFlags.Liquid; e.Depth = 0; }
        if (IsLightFixture(name) || name.StartsWith("FIRE", StringComparison.OrdinalIgnoreCase) || name.StartsWith("LAVA", StringComparison.OrdinalIgnoreCase))
            e.Flags |= SurfaceFlags.Emissive;
        return e;
    }

    private (uint[], int, int) Build(string name, bool flat, Func<(uint[], int, int)> make)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue((name, flat), out var c)) return c;
            var r = make();
            Cache[(name, flat)] = r;
            return r;
        }
    }

    private (uint[], int, int) FromWall(WallTexture t)
    {
        int w = t.Width, h = t.Height;
        var px = new uint[w * h];
        var lum = new float[w * h];
        for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
            {
                int i = x * h + y;
                uint c = _pal[t.Pixels[i]] & 0xFFFFFFu;
                px[y * w + x] = c;
                lum[y * w + x] = Lum(c);
            }
        if (t.HasHoles)
        {
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                    px[y * w + x] |= t.Opaque[x * h + y] != 0 ? 0xFF000000u : 0u;
            return (px, w, h);
        }
        Heights(px, lum, w, h);
        return (px, w, h);
    }

    private (uint[], int, int) FromFlat(byte[] data)
    {
        var px = new uint[64 * 64];
        var lum = new float[64 * 64];
        for (int i = 0; i < 4096; i++) { px[i] = _pal[data[i]] & 0xFFFFFFu; lum[i] = Lum(px[i]); }
        Heights(px, lum, 64, 64);
        return (px, 64, 64);
    }

    private static float Lum(uint c) => (0.299f * (c & 0xFF) + 0.587f * ((c >> 8) & 0xFF) + 0.114f * ((c >> 16) & 0xFF)) / 255f;

    /// <summary>
    /// Height = local contrast at two scales (bricks and panels rise as whole shapes, mortar,
    /// seams and cracks sink; the painted highlights of the original art become real bevels).
    /// </summary>
    private static void Heights(uint[] px, float[] lum, int w, int h)
    {
        var m1 = WrapBlur(lum, w, h, 1.5f);
        var m2 = WrapBlur(lum, w, h, 6f);
        for (int i = 0; i < px.Length; i++)
        {
            double hp = 0.7 * (lum[i] - m1[i]) + 0.5 * (lum[i] - m2[i]);
            double v = Math.Clamp(0.5 + 3.0 * hp, 0, 1);
            px[i] = (px[i] & 0xFFFFFFu) | ((uint)Math.Round(v * 255) << 24);
        }
    }

    public static float[] WrapBlur(float[] src, int w, int h, float sigma)
    {
        int r = Math.Max(1, (int)Math.Ceiling(sigma * 3));
        var k = new float[2 * r + 1];
        float sum = 0;
        for (int i = -r; i <= r; i++) { k[i + r] = MathF.Exp(-i * i / (2 * sigma * sigma)); sum += k[i + r]; }
        for (int i = 0; i < k.Length; i++) k[i] /= sum;
        var tmp = new float[w * h];
        var dst = new float[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float a = 0;
                for (int i = -r; i <= r; i++) a += k[i + r] * src[y * w + ((x + i) % w + w) % w];
                tmp[y * w + x] = a;
            }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float a = 0;
                for (int i = -r; i <= r; i++) a += k[i + r] * tmp[((y + i) % h + h) % h * w + x];
                dst[y * w + x] = a;
            }
        return dst;
    }

    private void Pack(List<(int id, uint[] px, int w, int h)> items)
    {
        // Shelf packing, tallest first.
        items.Sort((a, b) => b.h != a.h ? b.h.CompareTo(a.h) : b.w.CompareTo(a.w));
        int x = 0, y = 0, shelf = 0;
        var pos = new (int x, int y)[items.Count];
        int maxW = items.Count == 0 ? 0 : items.Max(i => i.w + 2 * Pad);
        Width = Math.Max(Width, NextPow2(maxW));
        for (int i = 0; i < items.Count; i++)
        {
            int iw = items[i].w + 2 * Pad, ih = items[i].h + 2 * Pad;
            if (x + iw > Width) { x = 0; y += shelf; shelf = 0; }
            pos[i] = (x, y);
            x += iw;
            shelf = Math.Max(shelf, ih);
        }
        Height = NextPow2(Math.Max(16, y + shelf));
        Pixels = new uint[Width * Height];
        for (int i = 0; i < items.Count; i++)
        {
            var (id, px, w, h) = items[i];
            int ox = pos[i].x + Pad, oy = pos[i].y + Pad;
            for (int yy = -Pad; yy < h + Pad; yy++)
                for (int xx = -Pad; xx < w + Pad; xx++)
                    Pixels[(oy + yy) * Width + ox + xx] = px[((yy % h + h) % h) * w + (xx % w + w) % w];
            Entries[id].X = ox; Entries[id].Y = oy;
        }
    }

    private static int NextPow2(int v) { int p = 1; while (p < v) p <<= 1; return p; }

    // ------------------------------------------------------------------ material families

    /// <summary>How deep the relief of a surface may go, in micro-voxels (−3 … +3 around the middle).</summary>
    public static int ReliefDepth(string name, bool flat)
    {
        string n = name.ToUpperInvariant();
        if (flat)
        {
            if (IsLiquid(n)) return 0;
            string[] roughF = { "RROCK", "GRASS", "MFLR", "FLAT5_4", "FLAT5_7", "FLAT5_8", "FLAT10", "FLOOR6", "SLIME13", "SLIME14", "SLIME15", "SLIME16", "CONS", "GRNROC", "DEM", "FLAT1_2", "FLAT1_3" };
            foreach (var r in roughF) if (n.StartsWith(r)) return 4;
            if (IsLightFixture(n)) return 1;
            return 2;
        }
        if (n.StartsWith("SKY") || n.Contains("-SKY")) return 0;
        string[] rough = { "STONE", "ROCK", "BRICK", "BIGBRIK", "BRNSMAL", "BRNBIG", "BROWNGRN", "BROWN1", "BROWNHUG", "GSTONE", "GRAYBIG", "MARBLE", "SP_ROCK",
                           "ASHWALL", "ZIMMER", "SKIN", "SKSNAKE", "SKULWALL", "FLESH", "SP_FACE", "MARBFAC", "GSTVINE", "WOOD", "BLAKWAL", "CRACKLE",
                           "ROCKRED", "TANROCK", "STUCCO", "BSTONE", "CEMENT", "AQCONC", "AQBRIK", "AQDIRT", "AQROCK", "CAVERN", "AROCK", "A-BRIC", "A-DBRI",
                           "A-VINE", "A-CAMO", "A-BROW", "A-CONC", "A-MUD", "ICKWAL", "CRLWDL", "CRWDL", "ZZZFAC", "ZZWOLF", "SLOPPY", "BROVIN", "REDWAL", "MODWALL" };
        foreach (var r in rough) if (n.StartsWith(r)) return 6;
        string[] smooth = { "DOOR", "EXITDOOR", "BIGDOOR", "SPCDOOR", "LITE", "AQLITE", "SW1", "SW2", "PLANET", "COMP", "STEP", "TEKLITE", "NUKE", "DBRAIN", "FIRE", "SFALL", "WFALL", "BFALL", "GSTFONT" };
        foreach (var r in smooth) if (n.StartsWith(r)) return 2;
        return 4;   // metal, tech panels, supports, pipes …
    }

    public static bool IsLiquid(string n)
    {
        n = n.ToUpperInvariant();
        return n.StartsWith("NUKAGE") || n.StartsWith("FWATER") || n.StartsWith("SWATER") || n.StartsWith("LAVA") || n.StartsWith("BLOOD") ||
               n.StartsWith("SLIME0") || n.StartsWith("SLIME10") || n.StartsWith("SLIME11") || n.StartsWith("SLIME12");
    }

    public static bool IsLightFixture(string n)
    {
        n = n.ToUpperInvariant();
        return n.Contains("LITE") || n.Contains("LIGHT") || n.StartsWith("TLITE") || n is "CEIL1_2" or "CEIL1_3" or "FLOOR1_7" or "GRNLITE1" or "CEIL3_4" or "FLAT2" or "FLAT22";
    }
}
