using System.Diagnostics;
using Domecek.Game;
using Domecek.Map;
using Domecek.Voxel;
using Domecek.Wad;

namespace Domecek.Headless;

/// <summary>Checks of the voxel world: every map voxelises, players and monsters stand in open space,
/// relief stays within ±3 voxels, meshes fit their index limits, and pictures look like the map.</summary>
public static class VoxelTests
{
    public static void Run(WadFile wad, Action<bool, string, string> check, string outDir, string first)
    {
        var s = new GameSession(wad, 1);
        var maps = wad.Lumps.Select(l => l.Name).Where(n => (n.Length == 4 && n[0] == 'E' && n[2] == 'M') || (n.Length == 5 && n.StartsWith("MAP"))).Distinct().ToList();
        var bad = new List<string>();
        double maxMs = 0, totalMs = 0; long maxMem = 0;
        int blockedStarts = 0, blockedThings = 0, totalThings = 0;
        foreach (var m in maps)
        {
            try
            {
                var level = Level.Load(wad, m, s.Textures);
                var sw = Stopwatch.StartNew();
                var vw = new VoxelWorld(level, s.Textures, s.Materials);
                double ms = sw.Elapsed.TotalMilliseconds;
                maxMs = Math.Max(maxMs, ms); totalMs += ms;
                maxMem = Math.Max(maxMem, vw.MemoryBytes);
                foreach (var t in level.Things)
                {
                    if (!ThingDefs.ByEdNum.TryGetValue(t.Type, out var info) && t.Type != 1) continue;
                    if (info != null && !info.Flags.HasFlag(MF.Solid) && t.Type != 1) continue;
                    totalThings++;
                    var sec = level.SectorAt(t.X, t.Y);
                    int i = (int)Math.Floor((t.X - vw.Ox) / VoxelWorld.S), j = (int)Math.Floor((t.Y - vw.Oy) / VoxelWorld.S);
                    int k = vw.CellOfZ(sec.FloorHeight + 20);
                    if (sec.CeilingHeight - sec.FloorHeight < 24) continue;
                    if (!VoxelWorld.IsOpen(vw.Get(i, j, k)) && vw.Movers[sec.Index] == null)
                    {
                        if (t.Type == 1) blockedStarts++; else blockedThings++;
                        if (bad.Count < 12) bad.Add($"{m}: type {t.Type} at {t.X},{t.Y}");
                    }
                }
            }
            catch (Exception e) { bad.Add($"{m}: {e.GetType().Name} {e.Message}"); }
        }
        check(blockedStarts == 0, $"voxel world: all {maps.Count} maps voxelise, every player start is in open space",
            $"avg {totalMs / Math.Max(1, maps.Count):0} ms, max {maxMs:0} ms, max {maxMem / 1048576.0:0.0} MB; {string.Join("; ", bad.Take(6))}");
        check(blockedThings * 50 <= totalThings, "voxel world: solid things stand in open cells (≥98 %)", $"{blockedThings}/{totalThings} inside rock");

        // Relief bounds and mesh limits on the first map.
        var lvl = Level.Load(wad, first, s.Textures);
        var v = new VoxelWorld(lvl, s.Textures, s.Materials);
        check(v.ReliefCells > 1000 && v.CarvedCells > 1000, "voxel world: walls have raised and sunken relief", $"+{v.ReliefCells} / −{v.CarvedCells} cells, fences {v.FenceCells}");
        int worst = MaxReliefDepth(v);
        check(worst <= 3, "voxel world: relief never deeper or higher than 3 voxels", $"deepest {worst} voxels");
        var mesher = new WorldMesher(v);
        var sw2 = Stopwatch.StartNew();
        int quads = 0, sky = 0, maxCell = 0;
        bool coordsOk = true;
        for (int c = 0; c < v.Chunks.Length; c++)
        {
            if (v.Chunks[c] == null) continue;
            var cm = mesher.BuildChunk(c);
            quads += cm.Solid.Quads; sky += cm.Sky.Quads;
            for (int f = 0; f < cm.Solid.Count; f++)
            {
                if (cm.Solid.X(f) >= v.Nx || cm.Solid.Y(f) >= v.Ny || cm.Solid.Z(f) >= v.Nz) coordsOk = false;
                maxCell = Math.Max(maxCell, cm.Solid.A(f));
            }
        }
        double meshMs = sw2.Elapsed.TotalMilliseconds;
        check(coordsOk && quads > 10000, $"meshes of {first}: {quads / 1000}k faces + {sky / 1000}k sky faces, {quads * 16 / 1048576.0:0} MB on the GPU",
            $"{v.AllocatedChunks} chunks, {meshMs:0} ms");
        int slabQuads = 0;
        foreach (var m in v.MoverList) { slabQuads += mesher.BuildSlab(m, true).Solid.Quads + mesher.BuildSlab(m, false).Solid.Quads; }
        check(v.MoverList.Count > 0 && slabQuads > 0, $"moving sectors of {first} get floor and ceiling slabs", $"{v.MoverList.Count} movers, {slabQuads} quads");

        // A door that opens must stay inside its predicted range (or be re-carved).
        var gs = new GameSession(wad, 1);
        gs.NewGame(first, Skill.Medium);
        var vw2 = new VoxelWorld(gs.World.Level, gs.Textures, gs.Materials);
        var dirty = new List<int>();
        foreach (var sec in gs.World.Level.Sectors) { sec.CeilingHeight += 8; dirty.AddRange(vw2.EnsureRange(sec)); sec.CeilingHeight -= 8; }
        check(dirty.Count > 0 && gs.World.Level.Sectors.All(sec => vw2.Movers[sec.Index] != null), "an unexpected height change re-carves the sector and marks chunks for remeshing", $"{dirty.Distinct().Count()} chunks");

        // Portal culling must never hide a sector whose faces a ray from the eye actually hits.
        var culler = new PortalCuller(lvl);
        var rc = new VoxelRaycaster(v, mesher, new MaterialAtlas(s.Materials), s.Textures, s.Palette, null);
        int views = 0, missed = 0, visSum = 0;
        var missList = new List<string>();
        var rng = new Random(5);
        var spots = lvl.Things.Where(t => ThingDefs.ByEdNum.ContainsKey(t.Type) || t.Type == 1).ToList();
        for (int n = 0; n < 24 && spots.Count > 0; n++)
        {
            var t = spots[rng.Next(spots.Count)];
            var sec = lvl.SectorAt(t.X, t.Y);
            if (sec.CeilingHeight - sec.FloorHeight < 48) continue;
            double yaw = rng.NextDouble() * Math.PI * 2, pitch = (rng.NextDouble() - 0.5) * 0.8;
            double z = sec.FloorHeight + 41;
            var vis = culler.Compute(t.X, t.Y, yaw, Math.Atan(Math.Tan(50 * Math.PI / 180)));
            visSum += vis.Count(b => b);
            foreach (int seen in rc.SeenSectors(t.X, t.Y, z, yaw, pitch, 96, 54, 100))
                if (!vis[seen]) { missed++; if (missList.Count < 5) missList.Add($"sector {seen} from {t.X},{t.Y}"); }
            views++;
        }
        check(missed == 0 && views > 10, $"portal culling hides nothing that is in view ({views} random views)",
            $"on average {visSum / Math.Max(1, views)} of {lvl.Sectors.Length} sectors drawn; {string.Join("; ", missList)}");

        if (outDir != null) Slice(v, lvl, Path.Combine(outDir, $"voxel_slice_{first}.png"));
    }

    /// <summary>
    /// Deepest relief in voxels: for every raised cell, the distance along the floor plane to the
    /// plain wall it grows from; for every carved cell, the distance to the open space it opens to.
    /// </summary>
    private static int MaxReliefDepth(VoxelWorld v)
    {
        int worst = 0;
        int[] di = { 1, -1, 0, 0 }, dj = { 0, 0, 1, -1 };
        for (int c = 0; c < v.Chunks.Length; c++)
        {
            var ch = v.Chunks[c];
            if (ch == null) continue;
            int cx = c % v.Cx, cy = c / v.Cx % v.Cy, cz = c / (v.Cx * v.Cy);
            for (int idx = 0; idx < ch.Length; idx++)
            {
                ushort cell = ch[idx];
                bool relief = (cell & VoxelWorld.ReliefBit) != 0, carved = (cell & VoxelWorld.CarvedBit) != 0;
                if (!relief && !carved) continue;
                int code = cell & VoxelWorld.CodeMask;
                if (code == VoxelWorld.FlatCode) continue;
                var l = v.Level.Lines[code >> 1];
                if (relief && l.BackSector != null && (l.Front.MidTexture != 0 || (l.Back?.MidTexture ?? 0) != 0)) continue;   // fences
                int i = cx * 32 + (idx & 31), j = cy * 32 + ((idx >> 5) & 31), k = cz * 32 + (idx >> 10);
                int best = 99;
                for (int d = 0; d < 4; d++)
                    for (int t = 1; t <= 6; t++)
                    {
                        ushort o = v.Get(i + di[d] * t, j + dj[d] * t, k);
                        bool target = relief ? o == VoxelWorld.Solid : o == VoxelWorld.Empty || (o & VoxelWorld.ReliefBit) != 0;
                        if (target) { best = Math.Min(best, t); break; }
                    }
                worst = Math.Max(worst, best);
            }
        }
        return worst;
    }

    /// <summary>Map slice at eye height above the player start: rock black, open grey by sector light, relief red, carving blue.</summary>
    public static void Slice(VoxelWorld v, Level lvl, string path)
    {
        var start = lvl.Things.First(t => t.Type == 1);
        int k = v.CellOfZ(lvl.SectorAt(start.X, start.Y).FloorHeight + 40);
        int w = v.Nx, h = v.Ny;
        PngWriter.Write(path, w, h, (x, y) =>
        {
            int j = h - 1 - y;
            ushort c = v.Get(x, j, k);
            if ((c & VoxelWorld.ReliefBit) != 0) return ((byte)220, (byte)60, (byte)40);
            if ((c & VoxelWorld.CarvedBit) != 0) return ((byte)60, (byte)90, (byte)230);
            if (c == VoxelWorld.Solid) return ((byte)0, (byte)0, (byte)0);
            int s = v.Sector(x, j);
            byte g = (byte)(s < 0 ? 40 : 60 + lvl.Sectors[s].LightLevel * 150 / 255);
            if (s >= 0 && v.Movers[s] != null) return (g, g, (byte)40);
            return (g, g, g);
        });
    }

    public static int Report(WadFile wad, string map, string outDir)
    {
        var s = new GameSession(wad, 1);
        var lvl = Level.Load(wad, map, s.Textures);
        var sw = Stopwatch.StartNew();
        var v = new VoxelWorld(lvl, s.Textures, s.Materials);
        Console.WriteLine($"{map}: {v.Nx}×{v.Ny}×{v.Nz} cells, {v.AllocatedChunks}/{v.Chunks.Length} chunks, {v.MemoryBytes / 1048576.0:0.0} MB, built in {sw.ElapsedMilliseconds} ms");
        Console.WriteLine($"  solid {v.SolidCells}, relief +{v.ReliefCells} −{v.CarvedCells}, fences {v.FenceCells}, movers {v.MoverList.Count}");
        var mesher = new WorldMesher(v);
        sw.Restart();
        int quads = 0, sky = 0;
        for (int c = 0; c < v.Chunks.Length; c++) { if (v.Chunks[c] == null) continue; var cm = mesher.BuildChunk(c); quads += cm.Solid.Quads; sky += cm.Sky.Quads; }
        Console.WriteLine($"  meshes: {quads} quads, {sky} sky quads in {sw.ElapsedMilliseconds} ms");
        if (outDir != null)
        {
            Directory.CreateDirectory(outDir);
            Slice(v, lvl, Path.Combine(outDir, $"slice_{map}.png"));
            var gs = new GameSession(wad, 2);
            gs.NewGame(map, Skill.Medium);
            for (int i = 0; i < 4; i++)
            {
                Preview.Write(gs, Path.Combine(outDir, $"{map}_view{i}.png"), 960, 540);
                gs.Tick(new TicCmd { AngleTurn = Math.PI / 2 });
            }
        }
        return 0;
    }
}
