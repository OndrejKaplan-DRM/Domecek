using Domecek.Graphics;
using Domecek.Map;

namespace Domecek.Voxel;

/// <summary>Sector whose floor and/or ceiling can move: drawn as a separate slab that slides.</summary>
public sealed class MoverInfo
{
    public int Sector;
    public bool Floor, Ceiling;
    public double F0, C0;                 // heights when the level was built
    public double FloorMin, FloorMax, CeilMin, CeilMax;
}

/// <summary>
/// The level as a voxel volume (cells of <see cref="VoxelConst.Size"/> map units), stored in
/// 32³ chunks. Only chunks near open space are allocated; everything else counts as solid rock.
/// Cell values: 0 empty, 1 solid, 0x8000|lineSide relief/fence solid, 0x4000|lineSide carved (empty).
/// </summary>
public sealed partial class VoxelWorld
{
    public const ushort Empty = 0, Solid = 1;
    public const ushort ReliefBit = 0x8000, CarvedBit = 0x4000, CodeMask = 0x3FFF, FlatCode = 0x3FFF;
    public const int S = VoxelConst.Size, C = VoxelConst.Chunk;

    public Level Level { get; private set; }
    public readonly TextureSet Textures;
    public readonly MaterialLibrary Materials;

    public int Nx, Ny, Nz;            // cells
    public double Ox, Oy, Oz;         // map position of cell (0,0,0) corner
    public int Cx, Cy, Cz;            // chunks
    public ushort[][] Chunks;         // null = solid rock
    public short[] ColSector;         // per column (i + j*Nx): sector index or -1
    public double[] StaticFloor, StaticCeil;
    public MoverInfo[] Movers;        // per sector, null when it never moves
    public readonly List<MoverInfo> MoverList = new();
    public int SolidCells, ReliefCells, CarvedCells, FenceCells;

    public VoxelWorld(Level level, TextureSet textures, MaterialLibrary materials)
    {
        Level = level; Textures = textures; Materials = materials;
        Build();
    }

    // ------------------------------------------------------------------ addressing

    public ushort Get(int i, int j, int k)
    {
        if ((uint)i >= (uint)Nx || (uint)j >= (uint)Ny || (uint)k >= (uint)Nz) return Solid;
        var ch = Chunks[(i >> 5) + (j >> 5) * Cx + (k >> 5) * Cx * Cy];
        return ch == null ? Solid : ch[(i & 31) + ((j & 31) << 5) + ((k & 31) << 10)];
    }

    public void Set(int i, int j, int k, ushort v)
    {
        if ((uint)i >= (uint)Nx || (uint)j >= (uint)Ny || (uint)k >= (uint)Nz) return;
        var ch = Chunks[(i >> 5) + (j >> 5) * Cx + (k >> 5) * Cx * Cy];
        if (ch != null) ch[(i & 31) + ((j & 31) << 5) + ((k & 31) << 10)] = v;
    }

    public static bool IsSolid(ushort v) => v == Solid || (v & ReliefBit) != 0;
    public static bool IsOpen(ushort v) => v == Empty || (v & CarvedBit) != 0;

    public int Sector(int i, int j) => (uint)i < (uint)Nx && (uint)j < (uint)Ny ? ColSector[i + j * Nx] : -1;
    public double CellX(int i) => Ox + (i + 0.5) * S;
    public double CellY(int j) => Oy + (j + 0.5) * S;
    public double CellZ(int k) => Oz + (k + 0.5) * S;
    public int CellOfZ(double z) => (int)Math.Floor((z - Oz) / S);

    // ------------------------------------------------------------------ build

    private void Build()
    {
        double minX = Level.Vertices.Min(v => v.X), maxX = Level.Vertices.Max(v => v.X);
        double minY = Level.Vertices.Min(v => v.Y), maxY = Level.Vertices.Max(v => v.Y);
        AnalyzeMovers();
        double minZ = double.MaxValue, maxZ = double.MinValue;
        foreach (var s in Level.Sectors)
        {
            minZ = Math.Min(minZ, StaticFloor[s.Index]);
            maxZ = Math.Max(maxZ, StaticCeil[s.Index]);
        }
        const int margin = 6;
        Ox = Math.Floor(minX / S) * S - margin * S;
        Oy = Math.Floor(minY / S) * S - margin * S;
        Oz = Math.Floor(minZ / S) * S - margin * S;
        Nx = (int)Math.Ceiling((maxX - Ox) / S) + margin;
        Ny = (int)Math.Ceiling((maxY - Oy) / S) + margin;
        Nz = (int)Math.Ceiling((maxZ - Oz) / S) + margin;
        Cx = (Nx + C - 1) / C; Cy = (Ny + C - 1) / C; Cz = (Nz + C - 1) / C;
        Nx = Cx * C; Ny = Cy * C; Nz = Cz * C;
        Chunks = new ushort[Cx * Cy * Cz][];

        RasterizeColumns();
        AllocateChunks();
        FillCells();
        BuildFences();
        BuildRelief();
    }

    /// <summary>Scanline fill: each column centre takes the sector on the +x side of the last line crossed.</summary>
    private void RasterizeColumns()
    {
        ColSector = new short[Nx * Ny];
        Array.Fill(ColSector, (short)-1);
        var hits = new List<(double x, int sector)>(256);
        var lines = Level.Lines;
        for (int j = 0; j < Ny; j++)
        {
            double yc = CellY(j);
            hits.Clear();
            foreach (var l in lines)
            {
                double y1 = l.V1.Y, y2 = l.V2.Y;
                if (y1 == y2) continue;
                if (!((y1 <= yc && yc < y2) || (y2 <= yc && yc < y1))) continue;
                double x = l.V1.X + (yc - y1) * (l.V2.X - l.V1.X) / (y2 - y1);
                var right = y2 > y1 ? l.FrontSector : l.BackSector;   // sector on the +x side
                hits.Add((x, right?.Index ?? -1));
            }
            if (hits.Count == 0) continue;
            hits.Sort((a, b) => a.x.CompareTo(b.x));
            int h = 0, cur = -1;
            for (int i = 0; i < Nx; i++)
            {
                double xc = CellX(i);
                while (h < hits.Count && hits[h].x <= xc) cur = hits[h++].sector;
                ColSector[i + j * Nx] = (short)(h == 0 || h == hits.Count && hits[^1].x <= xc && cur == -1 ? -1 : cur);
            }
        }
    }

    private void AllocateChunks()
    {
        for (int j = 0; j < Ny; j++)
            for (int i = 0; i < Nx; i++)
            {
                int s = ColSector[i + j * Nx];
                if (s < 0) continue;
                int k0 = Math.Max(0, CellOfZ(StaticFloor[s]) - 4);
                int k1 = Math.Min(Nz - 1, CellOfZ(StaticCeil[s]) + 4);
                for (int di = -1; di <= 1; di++)
                    for (int dj = -1; dj <= 1; dj++)
                    {
                        int ii = i + di, jj = j + dj;
                        if ((uint)ii >= (uint)Nx || (uint)jj >= (uint)Ny) continue;
                        for (int kc = k0 >> 5; kc <= k1 >> 5; kc++)
                        {
                            int idx = (ii >> 5) + (jj >> 5) * Cx + kc * Cx * Cy;
                            Chunks[idx] ??= new ushort[C * C * C];
                        }
                    }
            }
        // Fresh chunks are all zero (empty): fill them as solid first.
        foreach (var ch in Chunks) if (ch != null) Array.Fill(ch, Solid);
    }

    private void FillCells()
    {
        for (int cz = 0; cz < Cz; cz++)
            for (int cy = 0; cy < Cy; cy++)
                for (int cx = 0; cx < Cx; cx++)
                {
                    var ch = Chunks[cx + cy * Cx + cz * Cx * Cy];
                    if (ch == null) continue;
                    for (int ly = 0; ly < C; ly++)
                        for (int lx = 0; lx < C; lx++)
                        {
                            int i = cx * C + lx, j = cy * C + ly;
                            int s = ColSector[i + j * Nx];
                            if (s < 0) continue;
                            double f = StaticFloor[s], c = StaticCeil[s];
                            for (int lz = 0; lz < C; lz++)
                            {
                                double zc = CellZ(cz * C + lz);
                                if (zc > f && zc < c) ch[lx + (ly << 5) + (lz << 10)] = Empty;
                            }
                        }
                }
    }

    /// <summary>Two-sided lines with a mid texture (grates, fences, cages) become one-voxel-thick 3D lattices.</summary>
    private void BuildFences()
    {
        foreach (var l in Level.Lines)
        {
            if (l.BackSector == null || l.Index * 2 + 1 >= CodeMask) continue;
            var side = l.Front.MidTexture != 0 ? l.Front : l.Back.MidTexture != 0 ? l.Back : null;
            if (side == null) continue;
            int sideIdx = side == l.Front ? 0 : 1;
            var tex = Textures.Walls[side.MidTexture];
            var mat = Materials.Walls[side.MidTexture];
            var fs = l.FrontSector; var bs = l.BackSector;
            double top = Math.Min(fs.CeilingHeight, bs.CeilingHeight), bottom = Math.Max(fs.FloorHeight, bs.FloorHeight);
            double texTop = (l.Flags & LineFlags.DontPegBottom) != 0 ? bottom + tex.Height : top;
            texTop += side.RowOffset;
            double len = Math.Sqrt(l.Dx * l.Dx + l.Dy * l.Dy);
            if (len < 1) continue;
            ushort code = (ushort)(ReliefBit | (l.Index * 2 + sideIdx));
            for (double d = 0; d <= len; d += 1.0)
            {
                double x = l.V1.X + l.Dx * d / len, y = l.V1.Y + l.Dy * d / len;
                int i = (int)Math.Floor((x - Ox) / S), j = (int)Math.Floor((y - Oy) / S);
                if (IsMoverColumn(i, j)) continue;
                double u = (sideIdx == 0 ? d : len - d) + side.TextureOffset;
                for (double z = Math.Max(bottom, texTop - tex.Height) + S / 2.0; z < Math.Min(top, texTop); z += S)
                {
                    double v = texTop - z;
                    if (!mat.Opaque[mat.Index(u, v)]) continue;
                    int k = CellOfZ(z);
                    if (Get(i, j, k) != Empty) continue;
                    Set(i, j, k, code);
                    FenceCells++;
                }
            }
        }
    }

    public bool IsMoverColumn(int i, int j)
    {
        int s = Sector(i, j);
        return s >= 0 && Movers[s] != null;
    }

    // ------------------------------------------------------------------ relief

    private static readonly int[] Di = { 1, -1, 0, 0 }, Dj = { 0, 0, 1, -1 };

    /// <summary>Walls get -3..+3 voxels of relief from their texture; rough floors ±1.</summary>
    private void BuildRelief()
    {
        var extrude = new List<(int i, int j, int k, ushort code, int si, int sj)>();
        var carve = new List<(int i, int j, int k, ushort code)>();
        for (int cz = 0; cz < Cz; cz++)
            for (int cy = 0; cy < Cy; cy++)
                for (int cx = 0; cx < Cx; cx++)
                {
                    var ch = Chunks[cx + cy * Cx + cz * Cx * Cy];
                    if (ch == null) continue;
                    for (int lz = 0; lz < C; lz++)
                        for (int ly = 0; ly < C; ly++)
                            for (int lx = 0; lx < C; lx++)
                            {
                                if (ch[lx + (ly << 5) + (lz << 10)] != Solid) continue;
                                int i = cx * C + lx, j = cy * C + ly, k = cz * C + lz;
                                for (int d = 0; d < 4; d++)
                                {
                                    int ni = i + Di[d], nj = j + Dj[d];
                                    if (Get(ni, nj, k) != Empty) continue;
                                    if (IsMoverColumn(i, j) || IsMoverColumn(ni, nj)) continue;
                                    var w = WallAt(i, j, ni, nj, k);
                                    if (w.Material == null || w.Material.Sky) continue;
                                    int h = w.Material.ReliefAt(w.U, w.V);
                                    if (h == 0) continue;
                                    ushort code = (ushort)(w.Line * 2 + w.Side);
                                    if (h > 0)
                                        for (int t = 0; t < h; t++) extrude.Add((ni + Di[d] * t, nj + Dj[d] * t, k, (ushort)(ReliefBit | code), i, j));
                                    else
                                    {
                                        int depth = -h;
                                        // Only carve where the wall is thicker than the carving.
                                        bool thick = true;
                                        for (int t = 0; t <= depth; t++) if (!IsSolid(Get(i - Di[d] * t, j - Dj[d] * t, k))) { thick = false; break; }
                                        if (!thick) continue;
                                        for (int t = 0; t < depth; t++) carve.Add((i - Di[d] * t, j - Dj[d] * t, k, (ushort)(CarvedBit | code)));
                                    }
                                }
                            }
                }
        foreach (var (i, j, k, code) in carve)
            if (Get(i, j, k) == Solid) { Set(i, j, k, code); CarvedCells++; }
        // A bump only grows from wall that is still there (a corner cell may have been carved
        // by its other face) and only as a continuous run from it.
        foreach (var (i, j, k, code, si, sj) in extrude)
        {
            if (Get(si, sj, k) != Solid) continue;
            int pi = i - Math.Sign(i - si), pj = j - Math.Sign(j - sj);
            if ((pi != si || pj != sj) && (Get(pi, pj, k) & ReliefBit) == 0) continue;
            if (Get(i, j, k) == Empty && !IsMoverColumn(i, j)) { Set(i, j, k, code); ReliefCells++; }
        }

        // Rough floors: ±1 voxel bumps from the flat.
        for (int j = 0; j < Ny; j++)
            for (int i = 0; i < Nx; i++)
            {
                int s = ColSector[i + j * Nx];
                if (s < 0 || Movers[s] != null) continue;
                var sec = Level.Sectors[s];
                var mat = Materials.Flats[sec.FloorPic];
                int k = CellOfZ(StaticFloor[s] - 0.01);   // top solid cell of the floor
                if (Get(i, j, k) != Solid || Get(i, j, k + 1) != Empty) continue;
                int h = mat.ReliefAt(CellX(i), -CellY(j));
                if (h > 0) { Set(i, j, k + 1, ReliefBit | FlatCode); ReliefCells++; }
                else if (h < 0 && Get(i, j, k - 1) == Solid) { Set(i, j, k, CarvedBit | FlatCode); CarvedCells++; }
            }

        foreach (var ch in Chunks) if (ch != null) foreach (var v in ch) if (IsSolid(v)) SolidCells++;
    }

    // ------------------------------------------------------------------ surface lookups

    public readonly struct WallHit
    {
        public readonly VoxelMaterial Material;
        public readonly int Line, Side, LightSector;
        public readonly double U, V;
        public WallHit(VoxelMaterial m, int line, int side, int light, double u, double v) { Material = m; Line = line; Side = side; LightSector = light; U = u; V = v; }
    }

    /// <summary>Wall texture seen on the face between solid column (i,j) and open column (ni,nj) at cell height k.</summary>
    public WallHit WallAt(int i, int j, int ni, int nj, int k)
    {
        int sn = Sector(ni, nj);
        if (sn < 0) return default;
        int sc = Sector(i, j);
        double fx = (CellX(i) + CellX(ni)) / 2, fy = (CellY(j) + CellY(nj)) / 2, z = CellZ(k);
        var sector = Level.Sectors[sn];
        Line best = null; double bestScore = double.MaxValue;
        foreach (var l in sector.Lines)
        {
            var other = l.FrontSector == sector ? l.BackSector : l.FrontSector;
            bool preferred = (other?.Index ?? -1) == sc;
            double score = SegmentDistance(l, fx, fy) + (preferred ? 0 : 6);
            if (score < bestScore) { bestScore = score; best = l; }
        }
        if (best == null) return default;
        int sideIdx = best.FrontSector == sector ? 0 : 1;
        return WallTexel(best, sideIdx, fx, fy, z, sn);
    }

    /// <summary>Texture and coordinates of a line side at a map point (used for walls, relief and fences).</summary>
    public WallHit WallTexel(Line l, int sideIdx, double x, double y, double z, int lightSector)
    {
        var side = sideIdx == 0 ? l.Front : l.Back;
        if (side == null) { side = l.Front; sideIdx = 0; }
        var front = side.Sector;
        var back = l.TwoSided ? (sideIdx == 0 ? l.BackSector : l.FrontSector) : null;
        double len = Math.Sqrt(l.Dx * l.Dx + l.Dy * l.Dy);
        double along = len < 1e-6 ? 0 : ((x - l.V1.X) * l.Dx + (y - l.V1.Y) * l.Dy) / len;
        double u = (sideIdx == 0 ? along : len - along) + side.TextureOffset;
        bool pegTop = (l.Flags & LineFlags.DontPegTop) != 0, pegBottom = (l.Flags & LineFlags.DontPegBottom) != 0;
        double fc = front.CeilingHeight, ff = front.FloorHeight;
        int tex; double top;
        if (back == null)
        {
            tex = side.MidTexture;
            top = pegBottom ? ff + Textures.Walls[tex].Height : fc;
        }
        else if (z >= back.CeilingHeight)
        {
            tex = side.TopTexture;
            top = pegTop ? fc : back.CeilingHeight + Textures.Walls[tex].Height;
        }
        else if (z <= back.FloorHeight)
        {
            tex = side.BottomTexture;
            top = pegBottom ? fc : back.FloorHeight;
        }
        else
        {
            tex = side.MidTexture;   // fence / grate between two open sectors
            top = pegBottom ? Math.Max(ff, back.FloorHeight) + Textures.Walls[tex].Height : Math.Min(fc, back.CeilingHeight);
        }
        if (tex == 0) tex = side.MidTexture != 0 ? side.MidTexture : side.TopTexture != 0 ? side.TopTexture : side.BottomTexture;
        if (tex == 0) return new WallHit(null, l.Index, sideIdx, lightSector < 0 ? front.Index : lightSector, u, 0);
        double v = top - z + side.RowOffset;
        return new WallHit(Materials.Walls[tex], l.Index, sideIdx, lightSector < 0 ? front.Index : lightSector, u, v);
    }

    public static double SegmentDistance(Line l, double x, double y)
    {
        double dx = l.Dx, dy = l.Dy;
        double len2 = dx * dx + dy * dy;
        double t = len2 < 1e-9 ? 0 : Math.Clamp(((x - l.V1.X) * dx + (y - l.V1.Y) * dy) / len2, 0, 1);
        double px = l.V1.X + dx * t - x, py = l.V1.Y + dy * t - y;
        return Math.Sqrt(px * px + py * py);
    }

    /// <summary>
    /// Points the volume at another loaded copy of the same map (the title scene and a new game
    /// on the first map share one volume). Only allowed while the geometry is identical.
    /// </summary>
    public bool TryRebind(Level other)
    {
        if (other.Name != Level.Name || other.Sectors.Length != Level.Sectors.Length || other.Lines.Length != Level.Lines.Length) return false;
        for (int i = 0; i < other.Sectors.Length; i++)
            if (other.Sectors[i].FloorHeight != Level.Sectors[i].FloorHeight || other.Sectors[i].CeilingHeight != Level.Sectors[i].CeilingHeight) return false;
        Level = other;
        return true;
    }

    /// <summary>Approximate memory of the voxel volume in bytes.</summary>
    public long MemoryBytes => Chunks.Count(c => c != null) * (long)C * C * C * 2 + ColSector.Length * 2L;
    public int AllocatedChunks => Chunks.Count(c => c != null);
}
