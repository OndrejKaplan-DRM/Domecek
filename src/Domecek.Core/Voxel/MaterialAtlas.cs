namespace Domecek.Voxel;

/// <summary>
/// All voxel materials packed into one RGBA image (one texel per voxel cell) plus a table of
/// where each material sits. Alpha 255 = normal cell, 200 = glowing cell (light fixtures).
/// The table is indexed through the texture animation, so animated walls and flats change
/// colour on the GPU without remeshing.
/// </summary>
public sealed class MaterialAtlas
{
    public readonly int Width, Height;
    public readonly uint[] Pixels;                 // 0xAABBGGRR
    public readonly (int x, int y, int w, int h)[] Rects;
    public readonly MaterialLibrary Library;

    public MaterialAtlas(MaterialLibrary lib)
    {
        Library = lib;
        var all = lib.Walls.Concat(lib.Flats).ToArray();
        Rects = new (int, int, int, int)[all.Length];
        int width = 1024;
        // Shelf packing, tallest first.
        var order = Enumerable.Range(0, all.Length).OrderByDescending(i => all[i].H).ThenByDescending(i => all[i].W).ToArray();
        int x = 0, y = 0, shelf = 0;
        foreach (int i in order)
        {
            var m = all[i];
            if (x + m.W > width) { x = 0; y += shelf; shelf = 0; }
            Rects[i] = (x, y, m.W, m.H);
            x += m.W; shelf = Math.Max(shelf, m.H);
        }
        int height = 1;
        while (height < y + shelf) height *= 2;
        Width = width; Height = height;
        Pixels = new uint[width * height];
        for (int i = 0; i < all.Length; i++)
        {
            var m = all[i]; var (rx, ry, _, _) = Rects[i];
            for (int cy = 0; cy < m.H; cy++)
                for (int cx = 0; cx < m.W; cx++)
                {
                    int k = cy * m.W + cx;
                    uint a = m.Glow[k] ? 200u : 255u;
                    Pixels[(ry + cy) * width + rx + cx] = m.Rgb[k] | (a << 24);
                }
        }
    }

    /// <summary>
    /// Material table for this tic: for every material id, the atlas rectangle of the frame it
    /// currently shows (x, y, w, h), as 4 floats per entry.
    /// </summary>
    public void FillTable(float[] table, int[] wallTranslation, int[] flatTranslation)
    {
        int nw = Library.Walls.Length;
        for (int i = 0; i < Rects.Length; i++)
        {
            int src = i < nw ? wallTranslation[i] : nw + flatTranslation[i - nw];
            var r = Rects[src];
            table[i * 4] = r.x; table[i * 4 + 1] = r.y; table[i * 4 + 2] = r.w; table[i * 4 + 3] = r.h;
        }
    }

    /// <summary>Colour of a material cell as the GPU would see it (for previews and tests).</summary>
    public uint Sample(int material, int cu, int cv, int[] wallTranslation, int[] flatTranslation)
    {
        int nw = Library.Walls.Length;
        int src = material < nw ? wallTranslation[material] : nw + flatTranslation[material - nw];
        var r = Rects[src];
        cu %= r.w; cv %= r.h;
        return Pixels[(r.y + cv) * Width + r.x + cu];
    }
}
