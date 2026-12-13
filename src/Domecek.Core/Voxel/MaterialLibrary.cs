using Domecek.Graphics;

namespace Domecek.Voxel;

/// <summary>A wall texture or flat reduced to one colour (and one relief height) per voxel.</summary>
public sealed class VoxelMaterial
{
    public string Name;
    public int Id;                   // index in the material table (walls first, then flats)
    public int W, H;                 // in voxel cells (texels / 4)
    public uint[] Rgb;               // 0x00BBGGRR per cell
    public sbyte[] Relief;           // -3..+3 voxels per cell
    public bool[] Opaque;            // for masked textures (fences, grates)
    public bool[] Glow;              // bright cells of light fixtures
    public bool Liquid, Emissive, Sky;

    public uint ColorAt(double u, double v) => Rgb[Index(u, v)];
    public int ReliefAt(double u, double v) => Relief[Index(u, v)];

    public int Index(double u, double v)
    {
        int cu = (int)Math.Floor(u / VoxelConst.Size) % W; if (cu < 0) cu += W;
        int cv = (int)Math.Floor(v / VoxelConst.Size) % H; if (cv < 0) cv += H;
        return cv * W + cu;
    }
}

public static class VoxelConst
{
    /// <summary>Edge of one world voxel in map units (Doom maps sit on an 8-unit grid: this is 2× finer).</summary>
    public const int Size = 4;
    public const int Chunk = 32;
    /// <summary>Edge of one model voxel (monsters, items, weapons) in map units.</summary>
    public const int ModelSize = 2;
}

/// <summary>
/// Converts the WAD's textures into voxel materials: colours are the 4×4-texel average of the
/// original art, relief comes from local brightness (mortar and seams sink, bricks and bolts
/// stand out) scaled by a material class guessed from the texture name.
/// </summary>
public sealed class MaterialLibrary
{
    public readonly VoxelMaterial[] Walls;
    public readonly VoxelMaterial[] Flats;
    private readonly uint[] _pal;

    public MaterialLibrary(TextureSet tex, Palette pal)
    {
        _pal = pal.Rgba[0];
        Walls = new VoxelMaterial[tex.Walls.Count];
        for (int i = 0; i < tex.Walls.Count; i++) { Walls[i] = FromWall(tex.Walls[i]); Walls[i].Id = i; }
        Flats = new VoxelMaterial[tex.Flats.Count];
        for (int i = 0; i < tex.Flats.Count; i++) { Flats[i] = FromFlat(tex.FlatNames[i], tex.Flats[i], i == tex.SkyFlat); Flats[i].Id = Walls.Length + i; }
    }

    /// <summary>Relief amplitude in voxels by material family (names are shared by Doom and Freedoom).</summary>
    public static int ReliefAmplitude(string name, bool flat)
    {
        string n = name.ToUpperInvariant();
        if (flat)
        {
            if (IsLiquid(n)) return 0;
            if (n.StartsWith("RROCK") || n.StartsWith("GRASS") || n.StartsWith("FLAT10") || n.StartsWith("MFLR") || n.StartsWith("FLAT5_4") ||
                n.StartsWith("FLAT5_7") || n.StartsWith("FLAT5_8") || n.StartsWith("FLOOR6") || n.StartsWith("SLIME13") || n.StartsWith("SLIME14") || n.StartsWith("SLIME15") || n.StartsWith("SLIME16")) return 1;
            return 0;
        }
        if (n.StartsWith("SKY")) return 0;
        string[] rough = { "STONE", "ROCK", "BRICK", "BIGBRIK", "BRNSMAL", "BROWNGRN", "BROWN1", "BROWNHUG", "GSTONE", "GRAYBIG", "MARBLE", "SP_ROCK",
                           "ASHWALL", "ZIMMER", "SKIN", "SKSNAKE", "SKULWALL", "FLESH", "SP_FACE", "MARBFAC", "GSTVINE", "WOOD", "BLAKWAL", "CRACKLE",
                           "ROCKRED", "SFALL", "BFALL", "TANROCK", "MODWALL", "STUCCO", "BSTONE", "PANEL", "CEMENT" };
        foreach (var r in rough) if (n.StartsWith(r)) return 3;
        string[] smooth = { "DOOR", "EXITDOOR", "BIGDOOR", "SPCDOOR", "LITE", "SW1", "SW2", "PLANET", "COMP", "SILVER", "SHAWN", "NUKE", "STEP", "TEKLITE" };
        foreach (var r in smooth) if (n.StartsWith(r)) return 1;
        return 2;   // tech panels, metal, starts/greys …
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

    private VoxelMaterial FromWall(WallTexture t)
    {
        int s = VoxelConst.Size;
        int w = Math.Max(1, t.Width / s), h = Math.Max(1, t.Height / s);
        var m = new VoxelMaterial { Name = t.Name, W = w, H = h, Rgb = new uint[w * h], Relief = new sbyte[w * h], Opaque = new bool[w * h], Glow = new bool[w * h] };
        m.Sky = t.Name.StartsWith("SKY", StringComparison.OrdinalIgnoreCase);
        var lum = new float[w * h];
        for (int cy = 0; cy < h; cy++)
            for (int cx = 0; cx < w; cx++)
            {
                double r = 0, g = 0, b = 0; int n = 0, opaque = 0;
                for (int dy = 0; dy < s; dy++)
                    for (int dx = 0; dx < s; dx++)
                    {
                        int x = Math.Min(t.Width - 1, cx * s + dx), y = Math.Min(t.Height - 1, cy * s + dy);
                        int idx = x * t.Height + y;
                        if (t.Opaque[idx] == 0) continue;
                        uint c = _pal[t.Pixels[idx]];
                        r += c & 0xFF; g += (c >> 8) & 0xFF; b += (c >> 16) & 0xFF; n++; opaque++;
                    }
                int k = cy * w + cx;
                m.Opaque[k] = opaque * 2 >= s * s;
                if (n > 0) { r /= n; g /= n; b /= n; }
                m.Rgb[k] = (uint)r | ((uint)g << 8) | ((uint)b << 16);
                lum[k] = (float)(0.299 * r + 0.587 * g + 0.114 * b) / 255f;
            }
        Finish(m, lum, ReliefAmplitude(t.Name, false), IsLightFixture(t.Name));
        return m;
    }

    private VoxelMaterial FromFlat(string name, byte[] data, bool sky)
    {
        int s = VoxelConst.Size, w = 64 / s, h = 64 / s;
        var m = new VoxelMaterial { Name = name, W = w, H = h, Rgb = new uint[w * h], Relief = new sbyte[w * h], Opaque = new bool[w * h], Glow = new bool[w * h], Sky = sky };
        m.Liquid = IsLiquid(name);
        var lum = new float[w * h];
        for (int cy = 0; cy < h; cy++)
            for (int cx = 0; cx < w; cx++)
            {
                double r = 0, g = 0, b = 0;
                for (int dy = 0; dy < s; dy++)
                    for (int dx = 0; dx < s; dx++)
                    {
                        uint c = _pal[data[(cy * s + dy) * 64 + cx * s + dx]];
                        r += c & 0xFF; g += (c >> 8) & 0xFF; b += (c >> 16) & 0xFF;
                    }
                r /= s * s; g /= s * s; b /= s * s;
                int k = cy * w + cx;
                m.Rgb[k] = (uint)r | ((uint)g << 8) | ((uint)b << 16);
                m.Opaque[k] = true;
                lum[k] = (float)(0.299 * r + 0.587 * g + 0.114 * b) / 255f;
            }
        Finish(m, lum, ReliefAmplitude(name, true), IsLightFixture(name));
        m.Emissive |= m.Liquid && (name.StartsWith("LAVA", StringComparison.OrdinalIgnoreCase) || name.StartsWith("NUKAGE", StringComparison.OrdinalIgnoreCase));
        return m;
    }

    /// <summary>Relief from local contrast; glowing cells of light fixtures.</summary>
    private static void Finish(VoxelMaterial m, float[] lum, int amp, bool light)
    {
        int w = m.W, h = m.H;
        double mean = lum.Average();
        double var = lum.Select(l => (l - mean) * (l - mean)).Average();
        double std = Math.Sqrt(var) + 0.02;
        // Relief from the difference between a lightly smoothed picture (3×3) and its wider
        // surroundings (7×7): bricks, rivets and panels stand out as whole shapes, mortar and
        // seams sink — rather than every noisy pixel getting its own bump.
        float At(int x, int y) => lum[((y % h + h) % h) * w + (x % w + w) % w];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double small = 0, wide = 0;
                for (int dy = -3; dy <= 3; dy++)
                    for (int dx = -3; dx <= 3; dx++)
                    {
                        float l = At(x + dx, y + dy);
                        wide += l;
                        if (Math.Abs(dx) <= 1 && Math.Abs(dy) <= 1) small += l * (dx == 0 && dy == 0 ? 2 : 1);
                    }
                small /= 10; wide /= 49;
                double d = (small - wide) / std;
                int r = (int)Math.Round(d * amp * 0.75);
                m.Relief[y * w + x] = (sbyte)Math.Clamp(r, -amp, amp);
            }
        if (light)
        {
            m.Emissive = true;
            for (int i = 0; i < lum.Length; i++) m.Glow[i] = lum[i] > Math.Max(0.55, mean + 0.6 * std);
        }
    }
}
