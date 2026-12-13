using Domecek.Map;

namespace Domecek.Voxel;

/// <summary>Mesh of one 32³ chunk: textured faces, sky faces, and the lines whose textures it uses.</summary>
public sealed class ChunkMesh
{
    public int Index, Cx, Cy, Cz;
    /// <summary>Textured faces sorted by direction: faces of direction n are [DirStart[n], DirStart[n+1]).</summary>
    public FaceBuffer Solid = new();
    public readonly int[] DirStart = new int[7];
    public FaceBuffer Sky = new();
    public readonly HashSet<int> Lines = new();
    /// <summary>Sectors whose light falls on this chunk's faces (used for visibility culling).</summary>
    public readonly HashSet<int> Sectors = new();
    internal readonly FaceBuffer[] ByDir = { new(), new(), new(), new(), new(), new() };
    public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;   // render-space bounds
}

/// <summary>
/// Turns the voxel volume into face meshes. Faces only exist between a solid and an open cell;
/// each face carries the WAD material cell it shows, the sector whose light falls on it and
/// per-vertex ambient occlusion. Rock above a sky ceiling becomes "sky" (drawn with the sky
/// panorama, as Doom does), except where it faces into a non-sky sector, where it shows that
/// line's upper texture.
/// </summary>
public sealed class WorldMesher
{
    public const int FlagLiquid = 1, FlagSlab = 2;
    private readonly VoxelWorld W;
    private readonly int _flatBase;
    private readonly int _sky;

    public WorldMesher(VoxelWorld w)
    {
        W = w;
        _flatBase = w.Materials.Walls.Length;
        _sky = w.Textures.SkyFlat;
    }

    /// <summary>Material table index of a flat.</summary>
    public int FlatId(int flat) => _flatBase + flat;

    private bool SkyCeiling(int s) => s >= 0 && W.Level.Sectors[s].CeilingPic == _sky;

    /// <summary>Solid rock above the ceiling of a sky sector.</summary>
    public bool IsSkyRock(int i, int j, int k)
    {
        int s = W.Sector(i, j);
        return s >= 0 && SkyCeiling(s) && W.CellZ(k) > W.StaticCeil[s];
    }

    public ChunkMesh BuildChunk(int index)
    {
        int cx = index % W.Cx, cy = index / W.Cx % W.Cy, cz = index / (W.Cx * W.Cy);
        var cm = new ChunkMesh { Index = index, Cx = cx, Cy = cy, Cz = cz };
        var ch = W.Chunks[index];
        int S = VoxelWorld.S;
        cm.MinX = (float)(W.Ox + cx * 32 * S); cm.MaxX = cm.MinX + 32 * S;
        cm.MinY = (float)(W.Oz + cz * 32 * S); cm.MaxY = cm.MinY + 32 * S;
        cm.MaxZ = (float)-(W.Oy + cy * 32 * S); cm.MinZ = cm.MaxZ - 32 * S;
        if (ch == null) return cm;
        for (int lz = 0; lz < 32; lz++)
            for (int ly = 0; ly < 32; ly++)
                for (int lx = 0; lx < 32; lx++)
                {
                    ushort v = ch[lx + (ly << 5) + (lz << 10)];
                    if (!VoxelWorld.IsSolid(v)) continue;
                    int i = cx * 32 + lx, j = cy * 32 + ly, k = cz * 32 + lz;
                    for (int n = 0; n < 6; n++)
                    {
                        var (di, dj, dk) = FaceBuffer.ToMap(FaceBuffer.Dir[n].x, FaceBuffer.Dir[n].y, FaceBuffer.Dir[n].z);
                        int ni = i + di, nj = j + dj, nk = k + dk;
                        ushort nv = W.Get(ni, nj, nk);
                        if (!VoxelWorld.IsOpen(nv)) continue;
                        EmitFace(cm, i, j, k, v, ni, nj, nk, nv, n);
                    }
                }
        // Concatenate the direction buckets (the renderer skips whole buckets facing away).
        int total = cm.ByDir.Sum(b => b.Count);
        cm.Solid.Data = new byte[Math.Max(1, total) * FaceBuffer.Stride];
        int at = 0;
        for (int n = 0; n < 6; n++)
        {
            cm.DirStart[n] = at;
            var b = cm.ByDir[n];
            Buffer.BlockCopy(b.Data, 0, cm.Solid.Data, at * FaceBuffer.Stride, b.Count * FaceBuffer.Stride);
            at += b.Count;
            cm.ByDir[n] = null;
        }
        cm.DirStart[6] = at;
        cm.Solid.Count = at;
        return cm;
    }

    /// <summary>What a face between solid cell (i,j,k) and open neighbour (ni,nj,nk) in direction n shows.</summary>
    public struct FaceInfo
    {
        public bool Emit, Sky, Liquid;
        public int Material, CellU, CellV, Light, Line;
    }

    public FaceInfo Describe(int i, int j, int k, ushort v, int ni, int nj, int nk, ushort nv, int n)
    {
        var f = new FaceInfo { Line = -1 };
        int open = W.Sector(ni, nj);
        // Horizontal caps inside moving sectors are provided by the slabs.
        if ((n == 2 || n == 3) && W.IsMoverColumn(i, j)) return f;
        f.Light = open;
        ushort code = 0;
        if ((nv & VoxelWorld.CarvedBit) != 0) code = (ushort)(nv & VoxelWorld.CodeMask);
        else if ((v & VoxelWorld.ReliefBit) != 0) code = (ushort)(v & VoxelWorld.CodeMask);

        double fx = W.CellX(i) + (W.CellX(ni) - W.CellX(i)) / 2, fy = W.CellY(j) + (W.CellY(nj) - W.CellY(j)) / 2;
        double fz = W.CellZ(k) + (W.CellZ(nk) - W.CellZ(k)) / 2;
        if (code != 0 && code != VoxelWorld.FlatCode)
        {
            var l = W.Level.Lines[code >> 1];
            var h = W.WallTexel(l, code & 1, fx, fy, W.CellZ(k), open);
            if (h.Material == null) return f;
            SetCell(ref f, h.Material, h.U, h.V);
            if (open < 0) f.Light = h.LightSector;
            f.Line = l.Index;
        }
        else if (n == 2)   // up face: a floor
        {
            int s = open >= 0 ? open : W.Sector(i, j);
            if (s < 0) return f;
            var mat = W.Materials.Flats[W.Level.Sectors[s].FloorPic];
            SetCell(ref f, mat, fx, -fy);
            f.Liquid = mat.Liquid;
            f.Light = s;
        }
        else if (n == 3)   // down face: a ceiling
        {
            int s = open >= 0 ? open : W.Sector(i, j);
            if (s < 0) return f;
            var sec = W.Level.Sectors[s];
            if (sec.CeilingPic == _sky) f.Sky = true;
            else SetCell(ref f, W.Materials.Flats[sec.CeilingPic], fx, -fy);
            f.Light = s;
        }
        else if (IsSkyRock(i, j, k) && (open < 0 || SkyCeiling(open) || code == VoxelWorld.FlatCode))
        {
            // Rock above a sky ceiling shows the panorama, unless it borders a non-sky sector.
            f.Sky = true;
        }
        else
        {
            var h = W.WallAt(i, j, ni, nj, k);
            if (h.Material == null)
            {
                // No line nearby (rounding at corners): reuse the floor or ceiling of the open sector.
                if (open < 0) return f;
                var sec = W.Level.Sectors[open];
                int fl = W.CellZ(k) < (sec.FloorHeight + sec.CeilingHeight) / 2 ? sec.FloorPic : sec.CeilingPic;
                if (fl == _sky) fl = sec.FloorPic;
                SetCell(ref f, W.Materials.Flats[fl], fx, fz);
            }
            else
            {
                if (h.Material.Sky) f.Sky = true;
                else SetCell(ref f, h.Material, h.U, h.V);
                f.Line = h.Line;
                f.Light = h.LightSector;
            }
        }
        if (f.Light < 0) f.Light = 0;
        f.Emit = true;
        return f;
    }

    private static void SetCell(ref FaceInfo f, VoxelMaterial m, double u, double v)
    {
        int idx = m.Index(u, v);
        f.Material = m.Id; f.CellU = idx % m.W; f.CellV = idx / m.W;
    }

    private void EmitFace(ChunkMesh cm, int i, int j, int k, ushort v, int ni, int nj, int nk, ushort nv, int n)
    {
        var f = Describe(i, j, k, v, ni, nj, nk, nv, n);
        if (!f.Emit) return;
        if (f.Line >= 0) cm.Lines.Add(f.Line);
        cm.Sectors.Add(f.Light);
        if (f.Sky)
        {
            cm.Sky.Add(i, j, k, 0, f.Light, 0, 0, n, 3, 3, 3, 3);
            return;
        }
        int a0 = Ao(ni, nj, nk, n, 0, 0), a1 = Ao(ni, nj, nk, n, 1, 0), a2 = Ao(ni, nj, nk, n, 1, 1), a3 = Ao(ni, nj, nk, n, 0, 1);
        int flags = f.Liquid ? FlagLiquid : 0;
        cm.ByDir[n].Add(i, j, k, f.Material, f.Light, f.CellU, f.CellV, n + 8 * flags, a0, a1, a2, a3);
    }

    /// <summary>Occlusion at a face corner from the three cells around it in the open layer.</summary>
    private int Ao(int i, int j, int k, int n, int a, int b)
    {
        var u = FaceBuffer.U[n]; var v = FaceBuffer.V[n];
        int su = a == 1 ? 1 : -1, sv = b == 1 ? 1 : -1;
        var (ui, uj, uk) = FaceBuffer.ToMap(u.x * su, u.y * su, u.z * su);
        var (vi, vj, vk) = FaceBuffer.ToMap(v.x * sv, v.y * sv, v.z * sv);
        bool s1 = VoxelWorld.IsSolid(W.Get(i + ui, j + uj, k + uk));
        bool s2 = VoxelWorld.IsSolid(W.Get(i + vi, j + vj, k + vk));
        if (s1 && s2) return 0;
        bool c = VoxelWorld.IsSolid(W.Get(i + ui + vi, j + uj + vj, k + uk + vk));
        return 3 - ((s1 ? 1 : 0) + (s2 ? 1 : 0) + (c ? 1 : 0));
    }

    // ------------------------------------------------------------------ moving slabs

    /// <summary>
    /// The moving part of a sector's floor (top at the build height F0, extending down by the
    /// slab thickness) or ceiling (bottom at C0, extending up). Drawn translated by the
    /// difference between the current and the build height.
    /// </summary>
    public sealed class Slab
    {
        public FaceBuffer Solid = new(), Sky = new();
        public HashSet<int> Lines = new();
        /// <summary>Map z of the bottom of cell layer 0 at the build height.</summary>
        public double Z0;
        public bool Floor;
    }

    public Slab BuildSlab(MoverInfo m, bool floor)
    {
        var slab = new Slab { Floor = floor };
        int S = VoxelWorld.S;
        var sec = W.Level.Sectors[m.Sector];
        double baseZ = floor ? m.F0 : m.C0;
        double thick = floor ? VoxelWorld.FloorThickness(m) : VoxelWorld.CeilThickness(m);
        int nCells = (int)Math.Round(thick / S);
        // Slab cell layers in map z: floor → [F0 - thick, F0], ceiling → [C0, C0 + thick].
        double z0 = floor ? baseZ - thick : baseZ;
        slab.Z0 = z0;
        bool skyCeil = !floor && sec.CeilingPic == _sky;
        for (int j = 0; j < W.Ny; j++)
            for (int i = 0; i < W.Nx; i++)
            {
                if (W.ColSector[i + j * W.Nx] != m.Sector) continue;
                double fx = W.CellX(i), fy = W.CellY(j);
                for (int t = 0; t < nCells; t++)
                {
                    double cz = z0 + t * S;
                    // Cap: the floor's top or the ceiling's bottom.
                    if (floor && t == nCells - 1)
                    {
                        var mat = W.Materials.Flats[sec.FloorPic];
                        int idx = mat.Index(fx, -fy);
                        int fl = (mat.Liquid ? FlagLiquid : 0) | FlagSlab;
                        slab.Solid.Add(i, j, t, mat.Id, m.Sector, idx % mat.W, idx / mat.W, 2 + 8 * fl, 3, 3, 3, 3);
                    }
                    if (!floor && t == 0)
                    {
                        if (skyCeil) slab.Sky.Add(i, j, t, 0, m.Sector, 0, 0, 3, 3, 3, 3, 3);
                        else
                        {
                            var mat = W.Materials.Flats[sec.CeilingPic];
                            int idx = mat.Index(fx, -fy);
                            slab.Solid.Add(i, j, t, mat.Id, m.Sector, idx % mat.W, idx / mat.W, 3 + 8 * FlagSlab, 3, 3, 3, 3);
                        }
                    }
                    // Sides toward other columns.
                    for (int n = 0; n < 6; n++)
                    {
                        if (n == 2 || n == 3) continue;
                        var (di, dj, _) = FaceBuffer.ToMap(FaceBuffer.Dir[n].x, FaceBuffer.Dir[n].y, FaceBuffer.Dir[n].z);
                        int ni = i + di, nj = j + dj;
                        int ns = W.Sector(ni, nj);
                        if (ns == m.Sector || ns < 0) continue;
                        double zc = cz + S / 2.0;
                        var h = SlabWall(m, i, j, ni, nj, zc);
                        if (h.Material == null) continue;
                        if (h.Material.Sky || (skyCeil && SkyCeiling(ns)))
                        {
                            slab.Sky.Add(i, j, t, 0, ns, 0, 0, n, 3, 3, 3, 3);
                            continue;
                        }
                        int idx = h.Material.Index(h.U, h.V);
                        slab.Lines.Add(h.Line);
                        // Slight occlusion where the slab meets its own floor or ceiling surface.
                        int edge = (floor && t == nCells - 1) || (!floor && t == 0) ? 2 : 3;
                        int a0 = 3, a1 = 3, a2 = edge, a3 = edge;
                        if (!floor) { a0 = edge; a1 = edge; a2 = 3; a3 = 3; }
                        slab.Solid.Add(i, j, t, h.Material.Id, ns, idx % h.Material.W, idx / h.Material.W, n + 8 * FlagSlab, a0, a1, a2, a3);
                    }
                }
            }
        return slab;
    }

    /// <summary>Wall texture on the side of a slab, evaluated with the sector at its build heights.</summary>
    private VoxelWorld.WallHit SlabWall(MoverInfo m, int i, int j, int ni, int nj, double z)
    {
        var sec = W.Level.Sectors[m.Sector];
        double cf = sec.FloorHeight, cc = sec.CeilingHeight;
        sec.FloorHeight = m.F0; sec.CeilingHeight = m.C0;
        try
        {
            double fx = (W.CellX(i) + W.CellX(ni)) / 2, fy = (W.CellY(j) + W.CellY(nj)) / 2;
            Line best = null; double bd = double.MaxValue;
            foreach (var l in sec.Lines)
            {
                double d = VoxelWorld.SegmentDistance(l, fx, fy);
                if (d < bd) { bd = d; best = l; }
            }
            if (best == null) return default;
            // The visible side faces away from the mover.
            int side = best.FrontSector == sec ? 1 : 0;
            if (best.BackSector == null) side = 0;
            int ns = W.Sector(ni, nj);
            return W.WallTexel(best, side, fx, fy, z, ns);
        }
        finally { sec.FloorHeight = cf; sec.CeilingHeight = cc; }
    }
}
