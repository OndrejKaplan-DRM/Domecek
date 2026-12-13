using Domecek.Map;

namespace Domecek.Voxel;

/// <summary>
/// The exact shape of a Doom map for rendering: one convex polygon per subsector (the region
/// the BSP gives it, clipped by the partition lines on the way down the tree and by its own
/// segs). Floors and ceilings are drawn from these at the sector's current heights; walls are
/// built per frame from the linedefs, so doors, lifts and crushers need nothing special.
/// </summary>
public sealed class MapGeometry
{
    public sealed class Poly
    {
        public int Subsector, Sector;
        public double[] X, Y;          // counter-clockwise in map space
        public double Area;
    }

    public readonly Level Level;
    public readonly Poly[] Polys;
    /// <summary>Subsector polygons of each sector.</summary>
    public readonly List<Poly>[] SectorPolys;
    public double MinX, MinY, MaxX, MaxY;

    public MapGeometry(Level level)
    {
        Level = level;
        MinX = MinY = double.MaxValue; MaxX = MaxY = double.MinValue;
        foreach (var v in level.Vertices)
        {
            MinX = Math.Min(MinX, v.X); MaxX = Math.Max(MaxX, v.X);
            MinY = Math.Min(MinY, v.Y); MaxY = Math.Max(MaxY, v.Y);
        }
        Polys = new Poly[level.Subsectors.Length];
        SectorPolys = new List<Poly>[level.Sectors.Length];
        for (int i = 0; i < SectorPolys.Length; i++) SectorPolys[i] = new List<Poly>();
        var box = new List<(double, double)>
        {
            (MinX - 64, MinY - 64), (MaxX + 64, MinY - 64), (MaxX + 64, MaxY + 64), (MinX - 64, MaxY + 64),
        };
        if (level.Nodes.Length == 0) Leaf(0, box);
        else Walk(level.Nodes.Length - 1, box);
        for (int i = 0; i < Polys.Length; i++)
            if (Polys[i] == null) Polys[i] = new Poly { Subsector = i, Sector = level.Subsectors[i].Sector.Index, X = Array.Empty<double>(), Y = Array.Empty<double>() };
    }

    private void Walk(int node, List<(double x, double y)> poly)
    {
        if ((node & Node.SubsectorFlag) != 0) { Leaf(node & ~Node.SubsectorFlag, poly); return; }
        var n = Level.Nodes[node];
        // Front (child 0): Dy·(x − X) − Dx·(y − Y) > 0, as in Node.PointSide.
        var front = Clip(poly, n.X, n.Y, n.Dx, n.Dy, true);
        var back = Clip(poly, n.X, n.Y, n.Dx, n.Dy, false);
        if (front.Count >= 3) Walk(n.Children[0], front);
        if (back.Count >= 3) Walk(n.Children[1], back);
    }

    private void Leaf(int ss, List<(double x, double y)> poly)
    {
        var sub = Level.Subsectors[ss];
        for (int i = 0; i < sub.NumSegs && poly.Count >= 3; i++)
        {
            var seg = Level.Segs[sub.FirstSeg + i];
            double dx = seg.V2.X - seg.V1.X, dy = seg.V2.Y - seg.V1.Y;
            if (dx == 0 && dy == 0) continue;
            // A seg's own sector lies on its right: the same "front" test as a partition.
            poly = Clip(poly, seg.V1.X, seg.V1.Y, dx, dy, true);
        }
        var p = new Poly { Subsector = ss, Sector = sub.Sector.Index };
        p.X = new double[poly.Count]; p.Y = new double[poly.Count];
        double area = 0;
        for (int i = 0; i < poly.Count; i++)
        {
            p.X[i] = poly[i].x; p.Y[i] = poly[i].y;
            var q = poly[(i + 1) % poly.Count];
            area += poly[i].x * q.y - q.x * poly[i].y;
        }
        p.Area = area / 2;
        if (p.Area < 0)
        {
            Array.Reverse(p.X); Array.Reverse(p.Y); p.Area = -p.Area;
        }
        if (p.Area < 0.01) { p.X = Array.Empty<double>(); p.Y = Array.Empty<double>(); }
        Polys[ss] = p;
        SectorPolys[p.Sector].Add(p);
    }

    /// <summary>Sutherland–Hodgman against the line (x, y) + t·(dx, dy), keeping the front or back half.</summary>
    private static List<(double x, double y)> Clip(List<(double x, double y)> poly, double x, double y, double dx, double dy, bool front)
    {
        var res = new List<(double, double)>(poly.Count + 2);
        double len = Math.Sqrt(dx * dx + dy * dy);
        double S((double x, double y) p)
        {
            double s = (dy * (p.x - x) - dx * (p.y - y)) / len;
            return front ? s : -s;
        }
        const double eps = 1e-7;
        for (int i = 0; i < poly.Count; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Count];
            double sa = S(a), sb = S(b);
            bool ina = sa >= -eps, inb = sb >= -eps;
            if (ina) res.Add(a);
            if (ina != inb)
            {
                double t = sa / (sa - sb);
                res.Add((a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t));
            }
        }
        // Drop near-duplicate points (they make zero-area triangles).
        for (int i = res.Count - 1; i >= 0 && res.Count > 0; i--)
        {
            var p = res[i];
            var q = res[(i + 1) % res.Count];
            if (res.Count > 1 && Math.Abs(p.Item1 - q.Item1) < 1e-6 && Math.Abs(p.Item2 - q.Item2) < 1e-6) res.RemoveAt(i);
        }
        return res;
    }

    /// <summary>True when (x, y) lies inside polygon p (edges included).</summary>
    public static bool Contains(Poly p, double x, double y, double eps = 1e-6)
    {
        int n = p.X.Length;
        if (n < 3) return false;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            double cross = (p.X[j] - p.X[i]) * (y - p.Y[i]) - (p.Y[j] - p.Y[i]) * (x - p.X[i]);
            if (cross < -eps) return false;
        }
        return true;
    }
}
