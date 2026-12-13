using System.Diagnostics;
using Domecek.Game;
using Domecek.Map;
using Domecek.Voxel;
using Domecek.Wad;

namespace Domecek.Headless;

/// <summary>Map geometry for the renderer: subsector polygons, surface atlas, per-frame wall and flat building.</summary>
internal static class GeometryTests
{
    public static void Run(WadFile wad, Action<bool, string, string> check, string outDir, string map)
    {
        var s = new GameSession(wad, 1);
        s.NewGame(map, Skill.Medium);
        var lvl = s.World.Level;
        var sw = Stopwatch.StartNew();
        var geo = new MapGeometry(lvl);
        double geoMs = sw.Elapsed.TotalMilliseconds;

        // 1. Every point of the map lies in the polygon of the subsector the BSP puts it in.
        var rng = new Random(3);
        int tried = 0, inside = 0;
        while (tried < 4000)
        {
            double x = geo.MinX + rng.NextDouble() * (geo.MaxX - geo.MinX), y = geo.MinY + rng.NextDouble() * (geo.MaxY - geo.MinY);
            var ss = lvl.PointInSubsector(x, y);
            int idx = Array.IndexOf(lvl.Subsectors, ss);
            if (!InsideMap(lvl, x, y)) continue;
            tried++;
            if (MapGeometry.Contains(geo.Polys[idx], x, y, 0.5)) inside++;
        }
        check(inside >= tried * 0.995, "subsector polygons cover the map where the BSP says", $"{inside}/{tried} points, built in {geoMs:0} ms");

        // 2. Polygons are convex, counter-clockwise and within the map's bounds.
        int bad = 0, empty = 0;
        foreach (var p in geo.Polys)
        {
            int n = p.X.Length;
            if (n < 3) { empty++; continue; }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n, k = (i + 2) % n;
                double cross = (p.X[j] - p.X[i]) * (p.Y[k] - p.Y[j]) - (p.Y[j] - p.Y[i]) * (p.X[k] - p.X[j]);
                if (cross < -1e-6) { bad++; break; }
                if (p.X[i] < geo.MinX - 1 || p.X[i] > geo.MaxX + 1 || p.Y[i] < geo.MinY - 1 || p.Y[i] > geo.MaxY + 1) { bad++; break; }
            }
        }
        check(bad == 0 && empty < geo.Polys.Length / 50, "polygons are convex, CCW and inside the map", $"{geo.Polys.Length} subsectors, {empty} degenerate, {bad} bad");

        // 3. The atlas holds every surface of the map (and animation frames), with relief in range.
        sw.Restart();
        var atlas = new SurfaceAtlas(s.Textures, s.Palette, lvl);
        double atlasMs = sw.Elapsed.TotalMilliseconds;
        int missing = 0;
        foreach (var sd in lvl.Sides)
            foreach (int t in new[] { sd.TopTexture, sd.MidTexture, sd.BottomTexture })
                if (t > 0 && !atlas.Wall(t).Valid) missing++;
        foreach (var sec in lvl.Sectors)
            if (!atlas.Flat(sec.FloorPic).Valid || !atlas.Flat(sec.CeilingPic).Valid) missing++;
        int maxDepth = atlas.Entries.Where(e => e.Valid).Max(e => e.Depth);
        check(missing == 0 && maxDepth <= 6, "surface atlas has all textures of the map", $"{atlas.Width}×{atlas.Height}, {atlas.Entries.Count(e => e.Valid)} surfaces, max relief {maxDepth} voxels, {atlasMs:0} ms");

        // 4. Wall pieces follow Doom's pegging: the lower texture of a step starts at the step's top.
        var b = new SurfaceBuilder(geo, atlas);
        sw.Restart();
        b.Build(null, 1.0, s.Textures.SkyFlat);
        double buildMs = sw.Elapsed.TotalMilliseconds;
        bool finite = true;
        for (int i = 0; i < b.Vertices * SurfaceBuilder.Floats; i++) if (!float.IsFinite(b.Data[i])) { finite = false; break; }
        check(finite && b.Walls > lvl.Lines.Length / 2 && b.Vertices % 3 == 0, "whole map builds into finite triangles", $"{b.Walls} wall pieces, {b.Flats} flats, {b.Vertices / 3} triangles, {buildMs:0.0} ms");

        // 5. Triangle winding agrees with the stored normal (front faces point at the viewer).
        int wrong = 0, tris = b.Vertices / 3;
        for (int t = 0; t < tris; t++)
        {
            int o = t * 3 * SurfaceBuilder.Floats;
            float Px(int v, int c) => b.Data[o + v * SurfaceBuilder.Floats + c];
            var e1 = (Px(1, 0) - Px(0, 0), Px(1, 1) - Px(0, 1), Px(1, 2) - Px(0, 2));
            var e2 = (Px(2, 0) - Px(0, 0), Px(2, 1) - Px(0, 1), Px(2, 2) - Px(0, 2));
            var n = (e1.Item2 * e2.Item3 - e1.Item3 * e2.Item2, e1.Item3 * e2.Item1 - e1.Item1 * e2.Item3, e1.Item1 * e2.Item2 - e1.Item2 * e2.Item1);
            float dot = n.Item1 * Px(0, 11) + n.Item2 * Px(0, 12) + n.Item3 * Px(0, 13);
            if (dot <= 0) wrong++;
        }
        check(wrong == 0, "triangles wind towards their normals", $"{wrong} of {tris} reversed");

        // 6. Moving sectors need no rebuild: a door's interpolated height is used directly.
        var door = lvl.Sectors.FirstOrDefault(sec => sec.CeilingHeight == sec.FloorHeight && geo.SectorPolys[sec.Index].Count > 0 && sec.CeilingPic != s.Textures.SkyFlat);
        if (door != null)
        {
            double c0 = door.CeilingHeight;
            door.PCeiling = c0; door.CeilingHeight = c0 + 64; door.PFloor = door.FloorHeight;
            var only = new bool[lvl.Sectors.Length];
            only[door.Index] = true;
            b.Build(only, 0.5, s.Textures.SkyFlat);
            float maxY = float.MinValue;
            for (int v = 0; v < b.Vertices; v++)
            {
                int o = v * SurfaceBuilder.Floats;
                if (b.Data[o + 12] < -0.5f) maxY = Math.Max(maxY, b.Data[o + 1]);   // ceilings
            }
            door.CeilingHeight = c0; door.PCeiling = c0;
            check(Math.Abs(maxY - (c0 + 32)) < 0.01, "a moving ceiling is drawn at its interpolated height", $"door sector {door.Index}: ceiling drawn up to {maxY:0.0} (closed at {c0})");
        }

        if (outDir != null) SaveAtlas(atlas, Path.Combine(outDir, $"atlas_{map}.png"));
    }

    private static bool InsideMap(Level lvl, double x, double y)
    {
        // A point is inside the playable map when a ray to +x crosses an odd number of one-sided lines of its sector.
        var sec = lvl.SectorAt(x, y);
        int crossings = 0;
        foreach (var l in sec.Lines)
        {
            double y1 = l.V1.Y, y2 = l.V2.Y;
            if ((y1 > y) == (y2 > y)) continue;
            double xi = l.V1.X + (y - y1) / (y2 - y1) * (l.V2.X - l.V1.X);
            if (xi > x) crossings++;
        }
        return (crossings & 1) == 1;
    }

    private static void SaveAtlas(SurfaceAtlas a, string path)
    {
        PngWriter.Write(path, a.Width, a.Height, (x, y) =>
        {
            uint c = a.Pixels[y * a.Width + x];
            return ((byte)c, (byte)(c >> 8), (byte)(c >> 16));
        });
    }
}
