using Domecek.Map;

namespace Domecek.Voxel;

public sealed partial class VoxelWorld
{
    // Specials that never move a floor or ceiling (lights, exits, teleports, scrollers).
    private static readonly HashSet<int> StaticSpecials = new()
    {
        0, 11, 12, 13, 17, 35, 39, 48, 51, 52, 79, 80, 81, 97, 104, 124, 125, 126, 138, 139,
    };
    private static readonly HashSet<int> ManualDoors = new() { 1, 26, 27, 28, 31, 32, 33, 34, 117, 118 };
    private static readonly HashSet<int> StairSpecials = new() { 7, 8, 100, 127 };
    private static readonly HashSet<int> DonutSpecials = new() { 9, 146, 155, 191 };

    /// <summary>
    /// Finds every sector a line special, a boss death or a stair chain could move, and the
    /// widest vertical range it could plausibly use. The static volume is carved over that range
    /// and the moving part is drawn as a separate slab. Unexpected heights are handled later by
    /// <see cref="EnsureRange"/>.
    /// </summary>
    private void AnalyzeMovers()
    {
        var secs = Level.Sectors;
        Movers = new MoverInfo[secs.Length];
        StaticFloor = secs.Select(s => s.FloorHeight).ToArray();
        StaticCeil = secs.Select(s => s.CeilingHeight).ToArray();
        var moving = new HashSet<int>();
        var tags = new HashSet<int> { 666, 667 };
        foreach (var l in Level.Lines)
        {
            if (StaticSpecials.Contains(l.Special)) continue;
            if (ManualDoors.Contains(l.Special) && l.BackSector != null) moving.Add(l.BackSector.Index);
            if (l.Tag != 0) tags.Add(l.Tag);
            if (DonutSpecials.Contains(l.Special))
                foreach (var s in secs.Where(s => s.Tag == l.Tag))
                    foreach (var nl in s.Lines)
                    {
                        var o = nl.FrontSector == s ? nl.BackSector : nl.FrontSector;
                        if (o == null) continue;
                        moving.Add(o.Index);
                        foreach (var nl2 in o.Lines) { var o2 = nl2.FrontSector == o ? nl2.BackSector : nl2.FrontSector; if (o2 != null && o2 != s) moving.Add(o2.Index); }
                    }
            if (StairSpecials.Contains(l.Special))
                foreach (var s in secs.Where(s => s.Tag == l.Tag)) ChainStairs(s, moving);
        }
        foreach (var s in secs) if (s.Tag != 0 && tags.Contains(s.Tag)) moving.Add(s.Index);
        // Things the game itself moves without a tag: E2M8/E3M8/E4M6/E4M8 boss exits use tag 666 (covered above).
        foreach (int i in moving) MakeMover(secs[i], true, true);
    }

    private static void ChainStairs(Sector start, HashSet<int> moving)
    {
        var s = start;
        var seen = new HashSet<Sector>();
        while (s != null && seen.Add(s))
        {
            moving.Add(s.Index);
            Sector next = null;
            foreach (var l in s.Lines)
            {
                if (l.BackSector == null || l.FrontSector != s) continue;
                if (l.BackSector.FloorPic != start.FloorPic || seen.Contains(l.BackSector)) continue;
                next = l.BackSector; break;
            }
            s = next;
        }
    }

    private void MakeMover(Sector s, bool floor, bool ceiling)
    {
        double lo = Math.Min(s.FloorHeight, s.CeilingHeight), hi = Math.Max(s.FloorHeight, s.CeilingHeight);
        foreach (var l in s.Lines)
        {
            var o = l.FrontSector == s ? l.BackSector : l.FrontSector;
            if (o == null) continue;
            lo = Math.Min(lo, o.FloorHeight);
            hi = Math.Max(hi, o.CeilingHeight);
            hi = Math.Max(hi, o.FloorHeight);
        }
        var m = new MoverInfo
        {
            Sector = s.Index, Floor = floor, Ceiling = ceiling,
            F0 = s.FloorHeight, C0 = s.CeilingHeight,
            FloorMin = lo, FloorMax = hi, CeilMin = lo, CeilMax = hi,
        };
        Movers[s.Index] = m;
        MoverList.Add(m);
        StaticFloor[s.Index] = lo;
        StaticCeil[s.Index] = hi;
    }

    /// <summary>Slab thickness for a mover's floor or ceiling, in map units (whole voxels).</summary>
    public static double FloorThickness(MoverInfo m) => Math.Max(S, Math.Ceiling((m.FloorMax - m.FloorMin) / S) * S + S);
    public static double CeilThickness(MoverInfo m) => Math.Max(S, Math.Ceiling((m.CeilMax - m.CeilMin) / S) * S + S);

    /// <summary>
    /// Called when a sector reaches heights outside its predicted range (or a sector that was
    /// thought static moves). Re-carves its columns and returns the chunks that need remeshing.
    /// </summary>
    public List<int> EnsureRange(Sector s)
    {
        var dirty = new List<int>();
        var m = Movers[s.Index];
        double f = s.FloorHeight, c = s.CeilingHeight;
        if (m != null && f >= m.FloorMin && f <= m.FloorMax && c >= m.CeilMin && c <= m.CeilMax) return dirty;
        if (m == null)
        {
            if (f == StaticFloor[s.Index] && c == StaticCeil[s.Index]) return dirty;
            // The static volume was filled with the original heights; the slabs carry the difference.
            double f0 = StaticFloor[s.Index], c0 = StaticCeil[s.Index];
            double cf = s.FloorHeight, cc = s.CeilingHeight;
            s.FloorHeight = f0; s.CeilingHeight = c0;
            MakeMover(s, true, true);
            s.FloorHeight = cf; s.CeilingHeight = cc;
            m = Movers[s.Index];
        }
        double lo = Math.Min(Math.Min(m.FloorMin, f), c), hi = Math.Max(Math.Max(m.CeilMax, c), f);
        m.FloorMin = m.CeilMin = lo;
        m.FloorMax = m.CeilMax = hi;
        StaticFloor[s.Index] = lo;
        StaticCeil[s.Index] = hi;
        Recarve(s.Index, dirty);
        return dirty;
    }

    private void Recarve(int sector, List<int> dirty)
    {
        double lo = StaticFloor[sector], hi = StaticCeil[sector];
        for (int j = 0; j < Ny; j++)
            for (int i = 0; i < Nx; i++)
            {
                if (ColSector[i + j * Nx] != sector) continue;
                int k0 = Math.Max(0, CellOfZ(lo) - 1), k1 = Math.Min(Nz - 1, CellOfZ(hi) + 1);
                for (int k = k0; k <= k1; k++)
                {
                    int idx = (i >> 5) + (j >> 5) * Cx + (k >> 5) * Cx * Cy;
                    if (Chunks[idx] == null) { Chunks[idx] = new ushort[C * C * C]; Array.Fill(Chunks[idx], Solid); }
                    double zc = CellZ(k);
                    Set(i, j, k, zc > lo && zc < hi ? Empty : Solid);
                    for (int di = -1; di <= 1; di++)
                        for (int dj = -1; dj <= 1; dj++)
                        {
                            int ii = i + di, jj = j + dj;
                            if ((uint)ii >= (uint)Nx || (uint)jj >= (uint)Ny) continue;
                            int ci = (ii >> 5) + (jj >> 5) * Cx + (k >> 5) * Cx * Cy;
                            if (!dirty.Contains(ci)) dirty.Add(ci);
                        }
                }
            }
    }
}
