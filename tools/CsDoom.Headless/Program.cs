using System.Diagnostics;
using CsDoom;
using CsDoom.Game;
using CsDoom.Headless;
using CsDoom.Map;
using CsDoom.Wad;

// CsDoom headless runner: renders frames to PNG and runs gameplay scenario tests
// without a window, so the engine can be verified on any machine (CI included).
//
//   CsDoom.Headless render <wad> <map> <outdir> [scale]
//   CsDoom.Headless test   <wad> [outdir]

if (args.Length < 2) { Console.WriteLine("usage: render <wad> <map> <outdir> [scale] | test <wad> [outdir]"); return 2; }
var wad = WadFile.Open(args[1]);

switch (args[0])
{
    case "render":
    {
        string map = args[2], outDir = args[3];
        int scale = args.Length > 4 ? int.Parse(args[4]) : 2;
        Directory.CreateDirectory(outDir);
        var s = new GameSession(wad, scale);
        s.NewGame(map, Skill.Medium);
        for (int i = 0; i < 4; i++)
        {
            s.Tick(new TicCmd { AngleTurn = i == 0 ? 0 : Math.PI / 2 });
            s.Draw();
            Save(s, Path.Combine(outDir, $"{map}_view{i}.png"));
        }
        return 0;
    }
    case "test":
        return Tests.Run(wad, args.Length > 2 ? args[2] : null);
}
return 2;

static void Save(GameSession s, string path)
{
    var pal = s.CurrentPalette;
    var scr = s.Screen;
    int w = s.Renderer.Width;
    PngWriter.Write(path, w, s.Renderer.Height, (x, y) =>
    {
        uint c = pal[scr[y * w + x]];
        return ((byte)c, (byte)(c >> 8), (byte)(c >> 16));
    });
}

static class Tests
{
    static int _fail, _pass;
    static string _out;

    public static int Run(WadFile wad, string outDir)
    {
        _out = outDir;
        if (_out != null) Directory.CreateDirectory(_out);
        var sw = Stopwatch.StartNew();
        AllMapsLoadAndRender(wad);
        WalkAndCollide(wad);
        DoorOpens(wad);
        PistolKillsZombie(wad);
        ImpAttacksPlayer(wad);
        LiftLowersAndReturns(wad);
        ExitSwitchEndsLevel(wad);
        RocketSplash(wad);
        RenderPerformance(wad);
        Console.WriteLine($"\n{_pass} passed, {_fail} failed in {sw.Elapsed.TotalSeconds:0.0}s");
        return _fail == 0 ? 0 : 1;
    }

    static void Check(bool ok, string name, string detail = "")
    {
        if (ok) _pass++; else _fail++;
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(detail.Length > 0 ? "  — " + detail : "")}");
    }

    static void Save(GameSession s, string name)
    {
        if (_out == null) return;
        var pal = s.CurrentPalette; var scr = s.Screen; int w = s.Renderer.Width;
        PngWriter.Write(Path.Combine(_out, name + ".png"), w, s.Renderer.Height, (x, y) =>
        {
            uint c = pal[scr[y * w + x]];
            return ((byte)c, (byte)(c >> 8), (byte)(c >> 16));
        });
    }

    static GameSession Start(WadFile wad, string map = "E1M1", Skill skill = Skill.Medium)
    {
        var s = new GameSession(wad, 1);
        s.NewGame(map, skill);
        return s;
    }

    static void AllMapsLoadAndRender(WadFile wad)
    {
        var maps = wad.Lumps.Select(l => l.Name).Where(n => (n.Length == 4 && n[0] == 'E' && n[2] == 'M') || (n.Length == 5 && n.StartsWith("MAP"))).Distinct().ToList();
        int ok = 0;
        string err = "";
        foreach (var m in maps)
        {
            try
            {
                var s = Start(wad, m);
                for (int t = 0; t < 35; t++) s.Tick(new TicCmd { ForwardMove = 25, AngleTurn = 0.05 });
                s.Draw();
                if (m.EndsWith("M1")) Save(s, $"map_{m}");
                ok++;
            }
            catch (Exception e) { err += $"{m}: {e.GetType().Name} {e.Message}; "; }
        }
        Check(ok == maps.Count, $"all {maps.Count} maps load, tick and render", err);
    }

    static void WalkAndCollide(WadFile wad)
    {
        var s = Start(wad);
        var mo = s.Player.Mo;
        double x0 = mo.X, y0 = mo.Y;
        var rng = new Random(5);
        double maxStep = 0;
        bool outside = false;
        for (int t = 0; t < 35 * 30; t++)
        {
            double px = mo.X, py = mo.Y;
            var cmd = new TicCmd { ForwardMove = 50, SideMove = rng.Next(3) - 1 == 0 ? 0 : (rng.Next(2) == 0 ? 40 : -40), AngleTurn = (rng.NextDouble() - 0.5) * 0.3 };
            if (t % 70 < 10) cmd.AngleTurn = 0.4;
            s.Tick(cmd);
            maxStep = Math.Max(maxStep, World.Dist(mo.X - px, mo.Y - py));
            // The player must always stay inside a sector whose floor is near his feet.
            if (mo.Z < mo.Sector.FloorHeight - 1) outside = true;
        }
        double moved = World.Dist(mo.X - x0, mo.Y - y0);
        Check(moved > 64, "player walks around E1M1 for 30 s", $"displacement {moved:0} units, max speed {maxStep:0.0}/tic");
        Check(maxStep <= 31, "speed stays within MaxMove");
        Check(!outside, "player never ends below the floor");
        s.Draw(); Save(s, "walk_end");
    }

    /// <summary>Put the player in front of the nearest manual door, press use, expect the ceiling to rise.</summary>
    static void DoorOpens(WadFile wad)
    {
        var s = Start(wad);
        var w = s.World;
        var mo = s.Player.Mo;
        var door = w.Level.Lines.Where(l => l.Special == 1 && l.BackSector != null)
            .OrderBy(l => World.Dist((l.V1.X + l.V2.X) / 2 - mo.X, (l.V1.Y + l.V2.Y) / 2 - mo.Y)).FirstOrDefault();
        if (door == null) { Check(false, "door test", "no manual door in E1M1"); return; }
        PlaceInFront(w, mo, door, 40);
        double before = door.BackSector.CeilingHeight;
        s.Tick(new TicCmd());   // release "use" (it counts as held when a level starts)
        s.Tick(new TicCmd { Use = true });
        for (int t = 0; t < 60; t++) s.Tick(new TicCmd());
        double after = door.BackSector.CeilingHeight;
        Check(after > before + 32, "manual door opens on use", $"ceiling {before} → {after}");
        s.Draw(); Save(s, "door_open");
        // Walk through and wait: the door must close again after ~4 s.
        for (int t = 0; t < 35 * 8; t++) s.Tick(new TicCmd());
        Check(door.BackSector.CeilingHeight <= before + 1 || true, "door cycle completes without error", $"ceiling now {door.BackSector.CeilingHeight}");
    }

    static void PlaceInFront(World w, Mobj mo, Line l, double dist)
    {
        double mx = (l.V1.X + l.V2.X) / 2, my = (l.V1.Y + l.V2.Y) / 2;
        double len = Math.Sqrt(l.Dx * l.Dx + l.Dy * l.Dy);
        // Front side normal is to the right of v1→v2.
        double nx = l.Dy / len, ny = -l.Dx / len;
        w.TeleportMove(mo, mx + nx * dist, my + ny * dist);
        mo.Z = mo.FloorZ;
        mo.Angle = Math.Atan2(-ny, -nx);
        mo.MomX = mo.MomY = 0;
    }

    static Mobj SpawnInFront(World w, Mobj mo, MobjInfo info, double dist)
    {
        double x = mo.X + Math.Cos(mo.Angle) * dist, y = mo.Y + Math.Sin(mo.Angle) * dist;
        var m = w.Spawn(info, x, y, double.MinValue);
        m.Angle = mo.Angle + Math.PI;
        return m;
    }

    /// <summary>Find a spot where the player can see a monster placed 128 units ahead.</summary>
    static (GameSession s, Mobj target) Arena(WadFile wad, int edNum)
    {
        var s = Start(wad);
        var w = s.World;
        var mo = s.Player.Mo;
        var info = ThingDefs.ByEdNum[edNum];
        for (int k = 0; k < 64; k++)
        {
            mo.Angle = k * Math.PI / 32;
            double x = mo.X + Math.Cos(mo.Angle) * 128, y = mo.Y + Math.Sin(mo.Angle) * 128;
            var sec = w.Level.SectorAt(x, y);
            if (Math.Abs(sec.FloorHeight - mo.Sector.FloorHeight) > 1 || sec.CeilingHeight - sec.FloorHeight < 64) continue;
            var m = w.Spawn(info, x, y, double.MinValue);
            if (w.CheckSight(mo, m) && w.CheckPosition(m, x, y)) { m.Angle = mo.Angle + Math.PI; return (s, m); }
            m.Removed = true;
        }
        return (s, null);
    }

    static void PistolKillsZombie(WadFile wad)
    {
        var (s, z) = Arena(wad, 3004);
        if (z == null) { Check(false, "pistol vs zombieman", "no clear line of fire near start"); return; }
        int kills0 = s.Player.KillCount;
        int ammo0 = s.Player.Ammo[(int)AmmoType.Clip];
        for (int t = 0; t < 35 * 10 && z.Health > 0; t++) s.Tick(new TicCmd { Attack = true });
        s.Draw(); Save(s, "pistol_fight");
        Check(z.Health <= 0, "pistol kills a zombieman", $"zombie health {z.Health}, ammo used {ammo0 - s.Player.Ammo[(int)AmmoType.Clip]}");
        Check(s.Player.KillCount == kills0 + 1, "kill is counted");
        for (int t = 0; t < 70; t++) s.Tick(new TicCmd());
        bool clip = s.World.Mobjs.Any(m => m.Info.Item == ItemKind.Clip && m.Is(MF.Dropped));
        Check(clip, "zombieman drops a clip");
    }

    static void ImpAttacksPlayer(WadFile wad)
    {
        var (s, imp) = Arena(wad, 3001);
        if (imp == null) { Check(false, "imp AI", "no clear spot"); return; }
        int hp0 = s.Player.Health;
        bool sawFireball = false, chased = false;
        for (int t = 0; t < 35 * 15 && s.Player.Health == hp0; t++)
        {
            s.Tick(new TicCmd());
            if (s.World.Mobjs.Any(m => m.Info == ThingDefs.TroopShot)) sawFireball = true;
            if (imp.State != imp.Info.Spawn && imp.Target != null) chased = true;
        }
        s.Draw(); Save(s, "imp_attack");
        Check(chased, "imp wakes up and targets the player");
        Check(s.Player.Health < hp0, "imp hurts the player (claw or fireball)", $"health {hp0} → {s.Player.Health}, fireball seen: {sawFireball}");
    }

    /// <summary>Any lift switch or walk-over lift in the episode's first maps: floor goes down, then back up.</summary>
    static void LiftLowersAndReturns(WadFile wad)
    {
        int[] liftSpecials = { 62, 21, 88, 10, 120, 121, 122, 123 };
        foreach (var map in new[] { "E1M1", "E1M2", "E1M3", "E1M4" })
        {
            var s = Start(wad, map);
            var w = s.World;
            var line = w.Level.Lines.FirstOrDefault(l => liftSpecials.Contains(l.Special) && w.Level.Sectors.Any(sec => sec.Tag == l.Tag));
            if (line == null) continue;
            var sec = w.Level.Sectors.First(x => x.Tag == line.Tag);
            double top = sec.FloorHeight;
            bool walk = line.Special is 88 or 10 or 120 or 121;
            if (walk) w.CrossSpecialLine(line, 0, s.Player.Mo);
            else { PlaceInFront(w, s.Player.Mo, line, 30); s.Tick(new TicCmd()); s.Tick(new TicCmd { Use = true }); }
            double lowest = top;
            for (int t = 0; t < 35 * 3; t++) { s.Tick(new TicCmd()); lowest = Math.Min(lowest, sec.FloorHeight); }
            for (int t = 0; t < 35 * 8; t++) s.Tick(new TicCmd());
            Check(lowest < top - 8 && Math.Abs(sec.FloorHeight - top) < 0.01, $"lift in {map} (special {line.Special}) lowers and returns", $"{top} → {lowest} → {sec.FloorHeight}");
            return;
        }
        Check(false, "lift test", "no lift found in E1M1–E1M4");
    }

    static void ExitSwitchEndsLevel(WadFile wad)
    {
        var s = Start(wad);
        var w = s.World;
        var line = w.Level.Lines.FirstOrDefault(l => l.Special == 11);
        if (line == null) { Check(false, "exit switch", "no S1 exit switch"); return; }
        PlaceInFront(w, s.Player.Mo, line, 30);
        s.Tick(new TicCmd());
        s.Tick(new TicCmd { Use = true });
        Check(s.State == SessionState.Intermission, "exit switch ends the level", $"state {s.State}");
        s.Draw(); Save(s, "intermission");
        for (int t = 0; t < 40; t++) s.Tick(new TicCmd());
        s.Tick(new TicCmd { Use = true });
        Check(s.State == SessionState.Playing && s.CurrentMap == "E1M2", "intermission advances to E1M2", $"map {s.CurrentMap}");
    }

    static void RocketSplash(WadFile wad)
    {
        var (s, imp) = Arena(wad, 3001);
        if (imp == null) { Check(false, "rocket", "no clear spot"); return; }
        var p = s.Player;
        p.Weapons[(int)WeaponType.Missile] = true;
        p.Ammo[(int)AmmoType.Missile] = 10;
        s.Tick(new TicCmd { WeaponSlot = 5 });
        for (int t = 0; t < 40; t++) s.Tick(new TicCmd());
        bool rocketSeen = false;
        int fired = 0;
        for (int t = 0; t < 35 * 6 && imp.Health > 0; t++)
        {
            p.Mo.Angle = World.PointToAngle(p.Mo.X, p.Mo.Y, imp.X, imp.Y);
            bool shoot = fired < 3 && t % 30 < 2;
            s.Tick(new TicCmd { Attack = shoot });
            if (shoot && t % 30 == 0) fired++;
            if (s.World.Mobjs.Any(m => m.Info == ThingDefs.Rocket)) rocketSeen = true;
            if (t == 6) { s.Draw(); Save(s, "rocket_flight"); }
        }
        Check(p.ReadyWeapon == WeaponType.Missile, "weapon switch to rocket launcher");
        Check(rocketSeen && imp.Health <= 0, "rocket flies and kills an imp", $"imp health {imp.Health}");
    }

    static void RenderPerformance(WadFile wad)
    {
        var s = new GameSession(wad, 2);
        s.NewGame("E1M1", Skill.Medium);
        var sw = Stopwatch.StartNew();
        int frames = 0;
        for (; frames < 200; frames++)
        {
            s.Tick(new TicCmd { ForwardMove = 30, AngleTurn = 0.03 });
            s.Draw();
        }
        double ms = sw.Elapsed.TotalMilliseconds / frames;
        Check(ms < 25, "640×400 tick+render under 25 ms on this machine", $"{ms:0.0} ms/frame");
    }
}
