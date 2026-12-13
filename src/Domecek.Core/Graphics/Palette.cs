using Domecek.Wad;

namespace Domecek.Graphics;

/// <summary>PLAYPAL (14 palettes) and COLORMAP (34 light tables).</summary>
public sealed class Palette
{
    public const int NumPalettes = 14;
    public const int NumColormaps = 34;   // 0..31 light, 32 invulnerability, 33 black
    public const int LightColormaps = 32;

    /// <summary>RGBA packed as 0xAABBGGRR (little-endian RGBA bytes) per palette.</summary>
    public readonly uint[][] Rgba = new uint[NumPalettes][];
    public readonly byte[][] Colormaps = new byte[NumColormaps][];

    public Palette(WadFile wad)
    {
        byte[] pal = wad.Get("PLAYPAL");
        for (int p = 0; p < NumPalettes; p++)
        {
            var table = new uint[256];
            for (int i = 0; i < 256; i++)
            {
                int o = p * 768 + i * 3;
                byte r = pal[o], g = pal[o + 1], b = pal[o + 2];
                table[i] = 0xFF000000u | ((uint)b << 16) | ((uint)g << 8) | r;
            }
            Rgba[p] = table;
        }
        byte[] cm = wad.Get("COLORMAP");
        for (int m = 0; m < NumColormaps; m++)
        {
            Colormaps[m] = new byte[256];
            Buffer.BlockCopy(cm, m * 256, Colormaps[m], 0, 256);
        }
    }
}
