using Domecek.Graphics;

namespace Domecek.Voxel;

public enum ModelShape { Hull, Inflated, Lathe }

/// <summary>A voxel model of one sprite frame, in thing-local cells (f = forward, l = left, z = up).</summary>
public sealed class VoxelModel
{
    public string Key;
    public FaceBuffer Faces = new();
    public float Cell;                 // edge of one cell in map units
    public int Nf, Nl, Nz;
    public float F0, L0, Z0;           // map-unit position of cell (0,0,0)'s minimum corner, relative to the thing origin
    /// <summary>Render-space origin for the face shader (cell (f,l,z) → (F0 + f·c, Z0 + z·c, −(L0 + (l+1)·c))).</summary>
    public System.Numerics.Vector3 Origin => new(F0, Z0, -L0);
    public ModelShape Shape;
    /// <summary>Single-view models turn to face the camera (they only have a front).</summary>
    public bool FaceCamera;
    public int Cells;
    /// <summary>Average colour of the brightest pixels (for dynamic lights of glowing things).</summary>
    public uint GlowColor;
    public float Height, Radius;
}

/// <summary>
/// Turns Doom sprites into voxel models.
/// • Frames drawn from 8 angles (walking, attacking monsters): the visual hull — a cell is kept
///   when it falls inside the silhouette of the four side-on views and of at least three of the
///   four diagonal views (diagonals are drawn less consistently by the original artists).
/// • Single-view frames (items, corpses, most decorations): inflated, thicker in the middle of
///   the silhouette like a cushion; rotationally symmetric decorations (barrels, columns, lamps)
///   are turned on a lathe instead.
/// Each face takes its colour from the view that looks at it most directly.
/// </summary>
public static class ModelBuilder
{
    private sealed class View
    {
        public Patch P;
        public bool Flip;
        public bool[] Mask;      // [col * H + row]
        public uint[] Color;
        public int W, H;
        public double Phi;       // direction of the viewer, radians CCW from the thing's front
    }

    private static View MakeView(Patch p, bool flip, double phi, uint[] pal)
    {
        var v = new View { P = p, Flip = flip, W = p.Width, H = p.Height, Phi = phi };
        v.Mask = new bool[v.W * v.H];
        v.Color = new uint[v.W * v.H];
        for (int c = 0; c < p.Width; c++)
            foreach (var post in p.Columns[c])
                for (int r = 0; r < post.Length; r++)
                {
                    int row = post.Top + r;
                    if (row < 0 || row >= v.H) continue;
                    int col = flip ? v.W - 1 - c : c;
                    v.Mask[col * v.H + row] = true;
                    v.Color[col * v.H + row] = pal[p.Data[post.DataOffset + r]];
                }
        return v;
    }

    /// <summary>
    /// Screen column of a local point in the view as seen (the mask is stored already mirrored for
    /// flipped patches, and Doom positions both with the lump's left offset).
    /// </summary>
    private static double Col(View v, double f, double l) => -f * Math.Sin(v.Phi) + l * Math.Cos(v.Phi) + v.P.LeftOffset;

    private static double Row(View v, double z) => v.P.TopOffset - z;

    private static bool Opaque(View v, double col, double row, double half)
    {
        int c0 = (int)Math.Floor(col - half), c1 = (int)Math.Floor(col + half - 1e-6);
        int r0 = (int)Math.Floor(row - half), r1 = (int)Math.Floor(row + half - 1e-6);
        for (int c = c0; c <= c1; c++)
        {
            if (c < 0 || c >= v.W) continue;
            for (int r = r0; r <= r1; r++)
            {
                if (r < 0 || r >= v.H) continue;
                if (v.Mask[c * v.H + r]) return true;
            }
        }
        return false;
    }

    private static bool Sample(View v, double col, double row, double half, out uint color)
    {
        color = 0;
        int c0 = (int)Math.Floor(col - half), c1 = (int)Math.Floor(col + half - 1e-6);
        int r0 = (int)Math.Floor(row - half), r1 = (int)Math.Floor(row + half - 1e-6);
        int n = 0; uint rr = 0, gg = 0, bb = 0;
        for (int c = c0; c <= c1; c++)
        {
            if (c < 0 || c >= v.W) continue;
            for (int r = r0; r <= r1; r++)
            {
                if (r < 0 || r >= v.H || !v.Mask[c * v.H + r]) continue;
                uint k = v.Color[c * v.H + r];
                rr += k & 0xFF; gg += (k >> 8) & 0xFF; bb += (k >> 16) & 0xFF; n++;
            }
        }
        if (n == 0) return false;
        color = (uint)(rr / n) | (uint)(gg / n) << 8 | (uint)(bb / n) << 16;
        return true;
    }

    public static VoxelModel Build(SpriteFrame frame, uint[] pal, float cell, bool solidDecoration, string key)
    {
        if (frame == null || frame.Patches[0] == null) return null;
        if (frame.Rotates && frame.Patches.All(p => p != null))
        {
            var views = new View[8];
            for (int r = 0; r < 8; r++) views[r] = MakeView(frame.Patches[r], frame.Flip[r], r * Math.PI / 4, pal);
            var m = Hull(views, cell, key);
            if (m != null) return m;
        }
        var front = MakeView(frame.Patches[0], frame.Flip[0], 0, pal);
        if (solidDecoration && Symmetric(front)) return Lathe(front, cell, key);
        return Inflate(front, cell, key, 0.9, 12);
    }

    /// <summary>First-person weapon frame: a shallow relief at sprite resolution (1 unit per pixel).</summary>
    public static VoxelModel BuildWeapon(SpriteFrame frame, uint[] pal, string key)
    {
        if (frame == null || frame.Patches[0] == null) return null;
        var front = MakeView(frame.Patches[0], frame.Flip[0], 0, pal);
        return Inflate(front, 1, key, 0.55, 6);
    }

    // ------------------------------------------------------------------ the three shapes

    private sealed class Grid
    {
        public int Nf, Nl, Nz;
        public double F0, L0, Z0, C;
        public bool[] In;
        public bool Get(int f, int l, int z) => (uint)f < (uint)Nf && (uint)l < (uint)Nl && (uint)z < (uint)Nz && In[(z * Nl + l) * Nf + f];
        public double Fc(int f) => F0 + (f + 0.5) * C;
        public double Lc(int l) => L0 + (l + 0.5) * C;
        public double Zc(int z) => Z0 + (z + 0.5) * C;
    }

    /// <summary>
    /// Cell grid around the thing origin. Carved and turned shapes need a square footprint (any
    /// direction can see any column); inflated ones only span the picture's columns and a thin depth.
    /// </summary>
    private static Grid MakeGrid(IEnumerable<View> views, double c, double depthHalf = -1)
    {
        double lMin = 0, lMax = 0, top = 1, bottom = 0;
        foreach (var v in views)
        {
            lMin = Math.Min(lMin, -v.P.LeftOffset);
            lMax = Math.Max(lMax, v.W - v.P.LeftOffset);
            top = Math.Max(top, v.P.TopOffset);
            bottom = Math.Min(bottom, v.P.TopOffset - v.H);
        }
        var g = new Grid { C = c };
        if (depthHalf < 0)
        {
            double radius = Math.Max(1, Math.Max(-lMin, lMax));
            int n = (int)Math.Ceiling(radius * 2 / c) + 2;
            g.Nf = g.Nl = n; g.F0 = g.L0 = -n * c / 2;
        }
        else
        {
            g.L0 = Math.Floor(lMin / c) * c - c;
            g.Nl = (int)Math.Ceiling((lMax - g.L0) / c) + 1;
            int nf = (int)Math.Ceiling(depthHalf * 2 / c) + 2;
            g.Nf = nf; g.F0 = -nf * c / 2;
        }
        g.Z0 = Math.Floor(bottom / c) * c;
        g.Nz = (int)Math.Ceiling((top - g.Z0) / c) + 1;
        g.In = new bool[g.Nf * g.Nl * g.Nz];
        return g;
    }

    private static VoxelModel Hull(View[] views, double c, string key)
    {
        var g = MakeGrid(views, c);
        int count = 0;
        double half = c / 2;
        for (int z = 0; z < g.Nz; z++)
            for (int l = 0; l < g.Nl; l++)
                for (int f = 0; f < g.Nf; f++)
                {
                    double fc = g.Fc(f), lc = g.Lc(l), zc = g.Zc(z);
                    bool ok = true;
                    for (int r = 0; r < 8 && ok; r += 2)
                        if (!Opaque(views[r], Col(views[r], fc, lc), Row(views[r], zc), half + 0.5)) ok = false;
                    if (!ok) continue;
                    int diag = 0;
                    for (int r = 1; r < 8; r += 2)
                        if (Opaque(views[r], Col(views[r], fc, lc), Row(views[r], zc), half + 1)) diag++;
                    if (diag < 3) continue;
                    g.In[(z * g.Nl + l) * g.Nf + f] = true;
                    count++;
                }
        // Compare with what the front view alone would make: inconsistent rotations carve too much.
        int frontCells = 0;
        var fv = views[0];
        for (int col = 0; col < fv.W; col++) for (int row = 0; row < fv.H; row++) if (fv.Mask[col * fv.H + row]) frontCells++;
        double expected = frontCells / (c * c) * Math.Max(2, fv.W * 0.25 / c);
        if (count < expected * 0.2) return null;
        return Mesh(g, views, key, ModelShape.Hull, false);
    }

    private static bool Symmetric(View v)
    {
        double diff = 0; int rows = 0;
        for (int row = 0; row < v.H; row++)
        {
            int lo = -1, hi = -1;
            for (int col = 0; col < v.W; col++) if (v.Mask[col * v.H + row]) { if (lo < 0) lo = col; hi = col; }
            if (lo < 0) continue;
            double origin = v.P.LeftOffset;
            diff += Math.Abs((origin - lo) - (hi + 1 - origin));
            rows++;
        }
        return rows > 0 && diff / rows <= 2.5;
    }

    private static VoxelModel Lathe(View v, double c, string key)
    {
        var g = MakeGrid(new[] { v }, c);
        double origin = v.P.LeftOffset;
        for (int z = 0; z < g.Nz; z++)
        {
            double row = Row(v, g.Zc(z));
            int r = (int)Math.Floor(row);
            if (r < 0 || r >= v.H) continue;
            for (int l = 0; l < g.Nl; l++)
                for (int f = 0; f < g.Nf; f++)
                {
                    double d = Math.Sqrt(g.Fc(f) * g.Fc(f) + g.Lc(l) * g.Lc(l));
                    // Inside when the silhouette reaches this radius on either side of the axis.
                    if (Opaque(v, origin + d, row, c / 2) || Opaque(v, origin - d, row, c / 2))
                    {
                        bool solidBetween = Opaque(v, origin + d * 0.5, row, c / 2) || Opaque(v, origin - d * 0.5, row, c / 2) || d < c;
                        if (solidBetween) g.In[(z * g.Nl + l) * g.Nf + f] = true;
                    }
                }
        }
        var m = Mesh(g, new[] { v }, key, ModelShape.Lathe, false);
        return m;
    }

    /// <summary>Thickness grows with the distance from the silhouette's edge (a cushion).</summary>
    private static VoxelModel Inflate(View v, double c, string key, double gain, double maxHalf)
    {
        var dist = new double[v.W * v.H];
        const double Big = 1e9;
        for (int i = 0; i < dist.Length; i++) dist[i] = v.Mask[i] ? Big : 0;
        // Two-pass chamfer distance transform (3-4 metric / 3).
        for (int pass = 0; pass < 2; pass++)
        {
            for (int col = 0; col < v.W; col++)
                for (int row = 0; row < v.H; row++)
                {
                    int cc = pass == 0 ? col : v.W - 1 - col, rr = pass == 0 ? row : v.H - 1 - row;
                    int i = cc * v.H + rr;
                    if (dist[i] == 0) continue;
                    int s = pass == 0 ? -1 : 1;
                    double best = dist[i];
                    void Try(int c2, int r2, double w)
                    {
                        if (c2 < 0 || r2 < 0 || c2 >= v.W || r2 >= v.H) { best = Math.Min(best, w); return; }
                        best = Math.Min(best, dist[c2 * v.H + r2] + w);
                    }
                    Try(cc + s, rr, 1); Try(cc, rr + s, 1); Try(cc + s, rr + s, 1.4142); Try(cc - s, rr + s, 1.4142);
                    dist[i] = best;
                }
        }
        var g = MakeGrid(new[] { v }, c, maxHalf + c);
        // Depth axis is f (towards the viewer of the front view).
        for (int z = 0; z < g.Nz; z++)
            for (int l = 0; l < g.Nl; l++)
            {
                double col = Col(v, 0, g.Lc(l)), row = Row(v, g.Zc(z));
                int ci = (int)Math.Floor(col), ri = (int)Math.Floor(row);
                if (ci < 0 || ri < 0 || ci >= v.W || ri >= v.H || !v.Mask[ci * v.H + ri]) continue;
                double halfDepth = Math.Min(maxHalf, dist[ci * v.H + ri] * gain) + c * 0.5;
                for (int f = 0; f < g.Nf; f++)
                    if (Math.Abs(g.Fc(f)) <= halfDepth) g.In[(z * g.Nl + l) * g.Nf + f] = true;
            }
        return Mesh(g, new[] { v }, key, ModelShape.Inflated, true);
    }

    // ------------------------------------------------------------------ meshing

    private static readonly (int f, int l, int z)[] LocalDir =
    {
        // Same order as FaceBuffer.Dir in render space: model render X = f, Y = z, Z = −l.
        (1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, -1, 0), (0, 1, 0),
    };

    private static VoxelModel Mesh(Grid g, View[] views, string key, ModelShape shape, bool faceCamera)
    {
        var m = new VoxelModel
        {
            Key = key, Cell = (float)g.C, Nf = g.Nf, Nl = g.Nl, Nz = g.Nz,
            F0 = (float)g.F0, L0 = (float)g.L0, Z0 = (float)g.Z0, Shape = shape, FaceCamera = faceCamera,
        };
        double half = g.C / 2;
        int zTop = 0; double maxR = 0;
        for (int z = 0; z < g.Nz; z++)
            for (int l = 0; l < g.Nl; l++)
                for (int f = 0; f < g.Nf; f++)
                {
                    if (!g.Get(f, l, z)) continue;
                    m.Cells++;
                    zTop = Math.Max(zTop, z);
                    maxR = Math.Max(maxR, Math.Sqrt(g.Fc(f) * g.Fc(f) + g.Lc(l) * g.Lc(l)));
                    for (int n = 0; n < 6; n++)
                    {
                        var (df, dl, dz) = LocalDir[n];
                        if (g.Get(f + df, l + dl, z + dz)) continue;
                        uint col = FaceColor(g, views, f, l, z, df, dl, dz, half);
                        // Darken faces that point down or away from every view (inside of folds).
                        int a0 = AoM(g, f, l, z, n, 0, 0), a1 = AoM(g, f, l, z, n, 1, 0), a2 = AoM(g, f, l, z, n, 1, 1), a3 = AoM(g, f, l, z, n, 0, 1);
                        // Cell coordinates (f, l, z), like the world's (i, j, k): the shader maps them the same way.
                        m.Faces.Add(f, l, z, (int)(col & 0xFF) | (int)((col >> 8) & 0xFF) << 8, (int)((col >> 16) & 0xFF), 0, 0, n, a0, a1, a2, a3);
                    }
                }
        m.Height = (float)(g.Z0 + (zTop + 1) * g.C);
        m.Radius = (float)maxR;
        m.GlowColor = Glow(views[0]);
        return m.Cells == 0 ? null : m;
    }

    private static uint Glow(View v)
    {
        // Mean of the brighter half of the pixels.
        var lum = new List<(double l, uint c)>();
        for (int i = 0; i < v.Mask.Length; i++)
            if (v.Mask[i]) { uint c = v.Color[i]; lum.Add((0.3 * (c & 0xFF) + 0.59 * ((c >> 8) & 0xFF) + 0.11 * ((c >> 16) & 0xFF), c)); }
        if (lum.Count == 0) return 0xFFFFFF;
        lum.Sort((a, b) => b.l.CompareTo(a.l));
        uint r = 0, gg = 0, b = 0; int n = Math.Max(1, lum.Count / 3);
        for (int i = 0; i < n; i++) { r += lum[i].c & 0xFF; gg += (lum[i].c >> 8) & 0xFF; b += (lum[i].c >> 16) & 0xFF; }
        return (uint)(r / n) | (uint)(gg / n) << 8 | (uint)(b / n) << 16;
    }

    /// <summary>Colour of a face: the view facing it most directly that sees colour there.</summary>
    private static uint FaceColor(Grid g, View[] views, int f, int l, int z, int df, int dl, int dz, double half)
    {
        double fc = g.Fc(f) + df * half, lc = g.Lc(l) + dl * half, zc = g.Zc(z) + dz * half * 0.5;
        double hx = df, hy = dl;
        if (df == 0 && dl == 0) { hx = g.Fc(f); hy = g.Lc(l); }
        double len = Math.Sqrt(hx * hx + hy * hy);
        if (len < 1e-6) { hx = 1; hy = 0; len = 1; }
        hx /= len; hy /= len;
        uint col = 0x404040;
        if (views.Length == 1)
        {
            var v = views[0];
            if (Sample(v, Col(v, fc, lc), Row(v, zc), half + 0.25, out col) || Sample(v, Col(v, fc, lc), Row(v, zc), half + 2, out col))
                return Shade(col, df, dl, dz);
            return 0x303030;
        }
        var order = views.OrderByDescending(v => Math.Cos(v.Phi) * hx + Math.Sin(v.Phi) * hy).ToArray();
        foreach (var v in order)
            if (Sample(v, Col(v, fc, lc), Row(v, zc), half + 0.25, out col)) return col;
        foreach (var v in order)
            if (Sample(v, Col(v, fc, lc), Row(v, zc), half + 2, out col)) return col;
        return 0x303030;
    }

    /// <summary>Sides and back of a single-view model are a bit darker than its front.</summary>
    private static uint Shade(uint c, int df, int dl, int dz)
    {
        double k = df > 0 ? 1 : df < 0 ? 0.82 : dz != 0 ? 0.9 : 0.86;
        return (uint)((c & 0xFF) * k) | (uint)(((c >> 8) & 0xFF) * k) << 8 | (uint)(((c >> 16) & 0xFF) * k) << 16;
    }

    private static int AoM(Grid g, int f, int l, int z, int n, int a, int b)
    {
        var (df, dl, dz) = LocalDir[n];
        var u = FaceBuffer.U[n]; var v = FaceBuffer.V[n];
        int su = a == 1 ? 1 : -1, sv = b == 1 ? 1 : -1;
        // Render (x, y, z) → local (f, l, z): f = x, z = y, l = −z.
        int uf = u.x * su, uz = u.y * su, ul = -u.z * su;
        int vf = v.x * sv, vz = v.y * sv, vl = -v.z * sv;
        int of = f + df, ol = l + dl, oz = z + dz;
        bool s1 = g.Get(of + uf, ol + ul, oz + uz), s2 = g.Get(of + vf, ol + vl, oz + vz);
        if (s1 && s2) return 0;
        bool c = g.Get(of + uf + vf, ol + ul + vl, oz + uz + vz);
        return 3 - ((s1 ? 1 : 0) + (s2 ? 1 : 0) + (c ? 1 : 0));
    }

    // ------------------------------------------------------------------ title logo

    // 7-row bitmap font for the title (only the letters it needs).
    private static readonly Dictionary<char, string[]> Font = new()
    {
        ['D'] = new[] { "XXXX.", "X...X", "X...X", "X...X", "X...X", "X...X", "XXXX." },
        ['O'] = new[] { ".XXX.", "X...X", "X...X", "X...X", "X...X", "X...X", ".XXX." },
        ['M'] = new[] { "X...X", "XX.XX", "X.X.X", "X.X.X", "X...X", "X...X", "X...X" },
        ['E'] = new[] { "XXXXX", "X....", "X....", "XXXX.", "X....", "X....", "XXXXX" },
        ['C'] = new[] { ".XXXX", "X....", "X....", "X....", "X....", "X....", ".XXXX" },
        ['K'] = new[] { "X...X", "X..X.", "X.X..", "XX...", "X.X..", "X..X.", "X...X" },
    };

    /// <summary>"DOMEČEK" in chunky voxels with a háček, coloured like hot metal.</summary>
    public static VoxelModel Logo(float cell)
    {
        string text = "DOMEČEK";
        const int px = 3, depth = 4;     // cells per font pixel, cells of extrusion
        int width = text.Length * 6 * px - px, height = (7 + 3) * px;
        var g = new Grid { C = cell, Nf = depth, Nl = width, Nz = height };
        g.F0 = -depth * cell / 2; g.L0 = -width * cell / 2; g.Z0 = -height * cell / 2;
        g.In = new bool[g.Nf * g.Nl * g.Nz];
        void Pixel(int gx, int gy)
        {
            for (int a = 0; a < px; a++)
                for (int b = 0; b < px; b++)
                {
                    int l = gx * px + a;                       // +l is the viewer's right when the model faces the camera
                    int z = height - 1 - (gy * px + b);
                    if (l < 0 || l >= width || z < 0 || z >= height) continue;
                    for (int f = 0; f < depth; f++) g.In[(z * g.Nl + l) * g.Nf + f] = true;
                }
        }
        for (int ci = 0; ci < text.Length; ci++)
        {
            char ch = text[ci];
            bool hacek = ch == 'Č';
            var glyph = Font[hacek ? 'C' : ch];
            for (int y = 0; y < 7; y++)
                for (int x = 0; x < 5; x++)
                    if (glyph[y][x] == 'X') Pixel(ci * 6 + x, y + 3);
            if (hacek) { Pixel(ci * 6 + 1, 0); Pixel(ci * 6 + 3, 0); Pixel(ci * 6 + 2, 1); }
        }
        var m = new VoxelModel { Key = "LOGO", Cell = cell, Nf = g.Nf, Nl = g.Nl, Nz = g.Nz, F0 = (float)g.F0, L0 = (float)g.L0, Z0 = (float)g.Z0, Shape = ModelShape.Inflated };
        for (int z = 0; z < g.Nz; z++)
            for (int l = 0; l < g.Nl; l++)
                for (int f = 0; f < g.Nf; f++)
                {
                    if (!g.Get(f, l, z)) continue;
                    m.Cells++;
                    double t = (double)z / g.Nz;     // 0 bottom … 1 top
                    for (int n = 0; n < 6; n++)
                    {
                        var (df, dl, dz) = LocalDir[n];
                        if (g.Get(f + df, l + dl, z + dz)) continue;
                        // Front: yellow at the top through orange to deep red; sides darker, rim highlights.
                        double r = 255, gg = 60 + 180 * t * t, b = 20 + 30 * t;
                        if (df > 0) { }                                                  // front, toward the camera
                        else if (df < 0) { r *= 0.3; gg *= 0.3; b *= 0.3; }               // back
                        else if (dz > 0) { r = 255; gg = Math.Min(255, gg + 60); b = 90; }  // top rims catch the light
                        else if (dz < 0) { r *= 0.35; gg *= 0.25; b *= 0.25; }
                        else { r *= 0.6; gg *= 0.45; b *= 0.4; }
                        int a0 = AoM(g, f, l, z, n, 0, 0), a1 = AoM(g, f, l, z, n, 1, 0), a2 = AoM(g, f, l, z, n, 1, 1), a3 = AoM(g, f, l, z, n, 0, 1);
                        m.Faces.Add(f, l, z, (int)r | (int)gg << 8, (int)b, 0, 0, n, a0, a1, a2, a3);
                    }
                }
        m.Height = height * cell; m.Radius = width * cell / 2;
        return m;
    }
}
