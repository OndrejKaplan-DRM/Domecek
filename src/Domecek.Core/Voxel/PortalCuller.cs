using Domecek.Map;

namespace Domecek.Voxel;

/// <summary>
/// Which sectors can be seen from a point: a flood through the map's openings (two-sided
/// lines), narrowing the horizontal view window at each one — the 2D portal culling Doom-era
/// engines used. Closed doors stop the flood (the door itself stays visible). Conservative in
/// height, so looking up or down never hides anything.
/// </summary>
public sealed class PortalCuller
{
    private readonly Level _level;
    public bool[] Visible;
    public int Steps;
    private const int MaxSteps = 60000;
    private double _cx, _cy, _cos, _sin;
    private int _stamp;
    private int[] _seen;
    private readonly List<(double lo, double hi)>[] _windows;

    public PortalCuller(Level level)
    {
        _level = level;
        Visible = new bool[level.Sectors.Length];
        _seen = new int[level.Sectors.Length];
        _windows = new List<(double, double)>[level.Sectors.Length];
        for (int i = 0; i < _windows.Length; i++) _windows[i] = new List<(double, double)>(4);
    }

    /// <summary>yaw: view direction (radians, map space); halfFov: half of the horizontal field of view.</summary>
    public bool[] Compute(double x, double y, double yaw, double halfFov)
    {
        Array.Clear(Visible);
        _stamp++;
        Steps = 0;
        _cx = x; _cy = y; _cos = Math.Cos(yaw); _sin = Math.Sin(yaw);
        var start = _level.SectorAt(x, y);
        double w = Math.Min(Math.PI / 2 - 1e-3, halfFov + 0.05);
        Flood(start, -w, w, 0);
        if (Steps >= MaxSteps) Array.Fill(Visible, true);
        return Visible;
    }

    private void Flood(Sector s, double lo, double hi, int depth)
    {
        Visible[s.Index] = true;
        if (++Steps >= MaxSteps || depth > 128) return;
        // Only the parts of the window not yet explored from this sector are followed further:
        // each sector's explored coverage only grows, which keeps the flood linear in practice.
        var list = _windows[s.Index];
        if (_seen[s.Index] != _stamp) { _seen[s.Index] = _stamp; list.Clear(); }
        var pieces = new List<(double lo, double hi)>(2);
        double cur = lo;
        foreach (var (a0, b0) in list)
        {
            if (b0 <= cur) continue;
            if (a0 >= hi) break;
            if (a0 > cur) pieces.Add((cur, Math.Min(a0, hi)));
            cur = Math.Max(cur, b0);
            if (cur >= hi) break;
        }
        if (cur < hi) pieces.Add((cur, hi));
        if (pieces.Count == 0) return;
        Merge(list, lo, hi);

        foreach (var l in s.Lines)
        {
            if (l.BackSector == null) continue;
            var o = l.FrontSector == s ? l.BackSector : l.FrontSector;
            if (o == s) continue;
            bool closed = Math.Min(s.CeilingHeight, o.CeilingHeight) <= Math.Max(s.FloorHeight, o.FloorHeight);
            double near = SegmentDistance(l, _cx, _cy);
            double a = -Math.PI, b = Math.PI;
            // Standing in the opening the angular test is meaningless: keep the window.
            if (near >= 32 && !Window(l, out a, out b)) continue;
            foreach (var (plo, phi) in pieces)
            {
                double nlo = Math.Max(plo, a), nhi = Math.Min(phi, b);
                if (nlo >= nhi) continue;
                Visible[o.Index] = true;
                if (!closed) Flood(o, nlo, nhi, depth + 1);
            }
        }
    }

    public static double SegmentDistance(Line l, double x, double y)
    {
        double dx = l.Dx, dy = l.Dy;
        double len2 = dx * dx + dy * dy;
        double t = len2 < 1e-9 ? 0 : Math.Clamp(((x - l.V1.X) * dx + (y - l.V1.Y) * dy) / len2, 0, 1);
        double px = l.V1.X + dx * t - x, py = l.V1.Y + dy * t - y;
        return Math.Sqrt(px * px + py * py);
    }

    /// <summary>Brightness 0..1 for a sector light level at a distance, like Doom's colormaps.</summary>
    public static double DoomLight(double level, double dist)
    {
        double startmap = 60 - level * 60 / 255.0;
        double idx = Math.Clamp(startmap - 1280 / Math.Max(1, dist), 0, 31);
        return 1 - idx / 32.0;
    }

    /// <summary>Adds [lo, hi] to a sorted list of disjoint intervals.</summary>
    private static void Merge(List<(double lo, double hi)> list, double lo, double hi)
    {
        int i = 0;
        while (i < list.Count && list[i].hi < lo) i++;
        int j = i;
        while (j < list.Count && list[j].lo <= hi) { lo = Math.Min(lo, list[j].lo); hi = Math.Max(hi, list[j].hi); j++; }
        list.RemoveRange(i, j - i);
        list.Insert(i, (lo, hi));
    }

    /// <summary>Angular extent of a line in front of the camera (radians, left positive).</summary>
    private bool Window(Line l, out double a, out double b)
    {
        a = b = 0;
        // Camera space: x forward, y left.
        double x1 = (l.V1.X - _cx) * _cos + (l.V1.Y - _cy) * _sin, y1 = -(l.V1.X - _cx) * _sin + (l.V1.Y - _cy) * _cos;
        double x2 = (l.V2.X - _cx) * _cos + (l.V2.Y - _cy) * _sin, y2 = -(l.V2.X - _cx) * _sin + (l.V2.Y - _cy) * _cos;
        const double nearX = 1;
        if (x1 < nearX && x2 < nearX) return false;
        if (x1 < nearX) { double t = (nearX - x1) / (x2 - x1); x1 = nearX; y1 += (y2 - y1) * t; }
        else if (x2 < nearX) { double t = (nearX - x2) / (x1 - x2); x2 = nearX; y2 += (y1 - y2) * t; }
        double t1 = Math.Atan2(y1, x1), t2 = Math.Atan2(y2, x2);
        a = Math.Min(t1, t2) - 0.01; b = Math.Max(t1, t2) + 0.01;
        return true;
    }
}
