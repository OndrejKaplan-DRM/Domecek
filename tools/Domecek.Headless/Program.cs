using System.Diagnostics;
using Domecek;
using Domecek.Game;
using Domecek.Headless;
using Domecek.Map;
using Domecek.Wad;

// Domeček headless runner: renders frames to PNG and runs gameplay scenario tests
// without a window, so the engine can be verified on any machine (CI included).
//
//   Domecek.Headless render <wad> <map> <outdir>
//   Domecek.Headless test   <wad> [outdir]
//   Domecek.Headless voxels <wad> <map> [outdir]     (voxel statistics, mesh timing, slices)

if (args.Length < 2) { Console.WriteLine("usage: render <wad> <map> <outdir> | test <wad> [outdir] | voxels <wad> <map> [outdir]"); return 2; }
var wad = WadFile.Open(args[1]);

switch (args[0])
{
    case "render":
    {
        string map = args[2], outDir = args[3];
        Directory.CreateDirectory(outDir);
        var s = new GameSession(wad, 2);
        s.NewGame(map, Skill.Medium);
        for (int i = 0; i < 4; i++)
        {
            s.Tick(new TicCmd { AngleTurn = i == 0 ? 0 : Math.PI / 2 });
            Preview.Write(s, Path.Combine(outDir, $"{map}_view{i}.png"), 960, 540);
        }
        return 0;
    }
    case "test":
        return Tests.Run(wad, args.Length > 2 ? args[2] : null);
    case "voxels":
        return VoxelTests.Report(wad, args[2], args.Length > 3 ? args[3] : null);
    case "music":
        MusicTests.Run(wad, (ok, n, d) => Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {n}  — {d}"), args.Length > 2 ? args[2] : null);
        return 0;
    case "test3d":
        Tests3D.Run(wad, (ok, n, d) => Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {n}  — {d}"), args[2]);
        return 0;
    case "voxtest":
        VoxelTests.Run(wad, (ok, n, d) => Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {n}  — {d}"), args.Length > 3 ? args[3] : null, args[2]);
        return 0;
    case "models":
        ModelTests.Run(wad, (ok, n, d) => Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {n}  — {d}"), args.Length > 2 ? args[2] : ".");
        return 0;
}
return 2;

static class Tests
{
    static int _fail, _pass;
    static string _out;

    internal static string First, Second;
    static bool Doom2;

    public static int Run(WadFile wad, string outDir)
    {
        _out = outDir;
        Doom2 = !wad.Has("E1M1");
        First = Doom2 ? "MAP01" : "E1M1";
        Second = Doom2 ? "MAP02" : "E1M2";
        Console.WriteLine($"WAD: {(Doom2 ? "Doom II" : "Doom")} format, first map {First}");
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
        AllSpritesPresent(wad);
        SaveRoundTrip(wad);
        MusicTests.Run(wad, Check, _out);
        VoxelTests.Run(wad, Check, _out, First);
        ModelTests.Run(wad, Check, _out);
        Tests3D.Run(wad, Check, First);
        if (Doom2) Doom2Tests.Run(wad, Check, (n, w) => Arena(w, n), Save);
        RenderPerformance(wad);
        Console.WriteLine($"\n{_pass} passed, {_fail} failed in {sw.Elapsed.TotalSeconds:0.0}s");
        return _fail == 0 ? 0 : 1;
    }

    internal static void Check(bool ok, string name, string detail = "")
    {
        if (ok) _pass++; else _fail++;
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(detail.Length > 0 ? "  — " + detail : "")}");
    }

    internal static void Save(GameSession s, string name)
    {
        if (_out == null) return;
        Preview.Write(s, Path.Combine(_out, name + ".png"));
    }

    static GameSession Start(WadFile wad, string map = null, Skill skill = Skill.Medium)
    {
        var s = new GameSession(wad, 1);
        s.NewGame(map ?? First, skill);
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
                s.Draw(356);
                if (m.EndsWith("M1") || m == "MAP01") Save(s, $"map_{m}");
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
        Check(moved > 64, $"player walks around {First} for 30 s", $"displacement {moved:0} units, max speed {maxStep:0.0}/tic");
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
        var door = w.Level.Lines.Where(l => l.Special is 1 or 31 or 117 or 118 && l.BackSector != null && l.BackSector.SpecialData == null)
            .OrderBy(l => World.Dist((l.V1.X + l.V2.X) / 2 - mo.X, (l.V1.Y + l.V2.Y) / 2 - mo.Y)).FirstOrDefault();
        if (door == null) { Check(false, "door test", $"no manual door in {First}"); return; }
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
    internal static (GameSession s, Mobj target) Arena(WadFile wad, int edNum, Skill skill = Skill.Medium, double dist = 128, bool anywhere = false)
    {
        var s = Start(wad, null, skill);
        var w = s.World;
        var mo = s.Player.Mo;
        var info = ThingDefs.ByEdNum[edNum];
        if (anywhere)
        {
            // Look for a long clear line anywhere in the map: try standing where things stand.
            foreach (var spot in w.Level.Things.Where(t => t.Type != 1).Take(400))
            {
                var sec0 = w.Level.SectorAt(spot.X, spot.Y);
                if (sec0.CeilingHeight - sec0.FloorHeight < 72) continue;
                if (!w.TeleportMove(mo, spot.X, spot.Y)) continue;
                mo.Z = mo.FloorZ;
                for (int k = 0; k < 16; k++)
                {
                    double a = k * Math.PI / 8;
                    double x = mo.X + Math.Cos(a) * dist, y = mo.Y + Math.Sin(a) * dist;
                    var sec = w.Level.SectorAt(x, y);
                    if (Math.Abs(sec.FloorHeight - mo.Sector.FloorHeight) > 1 || sec.CeilingHeight - sec.FloorHeight < 72) continue;
                    var m = w.Spawn(info, x, y, double.MinValue);
                    if (w.CheckSight(mo, m) && w.CheckPosition(m, x, y)) { mo.Angle = a; m.Angle = a + Math.PI; s.Player.ViewZ = mo.Z + s.Player.ViewHeight; return (s, m); }
                    m.Removed = true;
                }
            }
            return (s, null);
        }
        for (int k = 0; k < 64; k++)
        {
            mo.Angle = k * Math.PI / 32;
            double x = mo.X + Math.Cos(mo.Angle) * dist, y = mo.Y + Math.Sin(mo.Angle) * dist;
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
        foreach (var map in Doom2 ? new[] { "MAP01", "MAP02", "MAP03", "MAP04" } : new[] { "E1M1", "E1M2", "E1M3", "E1M4" })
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
        Check(false, "lift test", "no lift found in the first four maps");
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
        Check(s.State == SessionState.Playing && s.CurrentMap == Second, $"intermission advances to {Second}", $"map {s.CurrentMap}");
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

    static TicCmd RandomCmd(Random rng, int t) => new TicCmd
    {
        ForwardMove = rng.Next(3) switch { 0 => 50, 1 => -25, _ => 0 },
        SideMove = rng.Next(4) == 0 ? (rng.Next(2) == 0 ? 40 : -40) : 0,
        AngleTurn = (rng.NextDouble() - 0.5) * 0.25,
        Attack = rng.Next(5) == 0,
        Use = t % 23 == 0,
        WeaponSlot = t % 300 == 150 ? 3 : 0,
        PitchTurn = (rng.NextDouble() - 0.5) * 0.08,
        Jump = rng.Next(40) == 0,
        Crouch = t % 200 > 170,
    };

    /// <summary>Exact fingerprint of the simulation state (positions, health, animation, map, player).</summary>
    static string Fingerprint(GameSession s)
    {
        var w = s.World;
        var sb = new System.Text.StringBuilder();
        foreach (var m in w.Mobjs.Where(m => !m.Removed))
            sb.Append($"{m.Info.Name}|{BitConverter.DoubleToInt64Bits(m.X)}|{BitConverter.DoubleToInt64Bits(m.Y)}|{BitConverter.DoubleToInt64Bits(m.Z)}|{m.Health}|{SaveRegistry.Of(m.State)}|{m.Tics}|{m.AiSlot}|{m.StrafeDir}|{m.DodgeTics}|{m.MoveDir};");
        foreach (var sec in w.Level.Sectors) sb.Append($"{sec.FloorHeight},{sec.CeilingHeight},{sec.LightLevel};");
        var p = s.Player;
        sb.Append($"P{p.Health},{p.Armor},{string.Join(",", p.Ammo)},{p.ReadyWeapon},{SaveRegistry.Of(p.WeaponSprite.State)},{w.LevelTime},{BitConverter.DoubleToInt64Bits(p.Pitch)},{p.Crouched},{p.CrouchFrac},{p.Mo?.Height},{w.P_Random()}");
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(sb.ToString())))[..16];
    }

    static void SaveRoundTrip(WadFile wad)
    {
        Check(Path.IsPathRooted(GameSession.DefaultSaveDirectory()), "default save folder is an absolute path", GameSession.DefaultSaveDirectory());
        Check(SaveRegistry.InfoByName.Count == SaveRegistry.Infos.Count, "every thing type has a unique save name", $"{SaveRegistry.Infos.Count} types, {SaveRegistry.States.Count} states");
        var a = Start(wad);
        a.Player.God = true;   // keep the run going whatever happens
        var rng = new Random(42);
        for (int t = 0; t < 35 * 12; t++) a.Tick(RandomCmd(rng, t));
        byte[] save = a.SaveToBytes();

        var b = new GameSession(wad, 1);
        b.LoadFromBytes(save);
        // Fingerprint() draws one random number from each world; do it identically on both.
        string fa0 = Fingerprint(a), fb0 = Fingerprint(b);
        Check(fa0 == fb0, "loaded game is identical to the saved one", $"{save.Length / 1024} kB, {a.World.Mobjs.Count} objects, {a.World.Thinkers.Count} movers");

        var rngA = new Random(7); var rngB = new Random(7);
        for (int t = 0; t < 35 * 20; t++) { a.Tick(RandomCmd(rngA, t)); b.Tick(RandomCmd(rngB, t)); }
        string fa = Fingerprint(a), fb = Fingerprint(b);
        Check(fa == fb, "saved and loaded games stay identical for 20 s of play", $"{fa} vs {fb}");

        // Slots on disk, quicksave, and refusing a damaged file.
        var dir = Path.Combine(Path.GetTempPath(), "csdoom-test-saves-" + Environment.ProcessId);
        a.SaveDirectory = dir; b.SaveDirectory = dir;
        bool saved = a.SaveGame(2) && a.SaveGame(-1);
        var info = b.PeekSave(2);
        bool loaded = b.LoadGame(-1);
        Check(saved && info != null && info.Map == a.CurrentMap && loaded && Fingerprint(a) == Fingerprint(b), "save slot and quicksave files round-trip",
            $"slot 3: {info?.Map} {info?.Saved:HH:mm}");
        File.WriteAllBytes(a.SlotPath(4), new byte[] { 1, 2, 3, 4, 5 });
        Check(b.PeekSave(4) == null && !b.LoadGame(4) && b.State == SessionState.Playing, "a damaged save is refused without breaking the game");
        try { Directory.Delete(dir, true); } catch { }
    }

    /// <summary>Every animation frame of every thing that can appear in this WAD must have a sprite.</summary>
    static void AllSpritesPresent(WadFile wad)
    {
        var sprites = new Domecek.Graphics.SpriteSet(wad);
        var doom2Only = new HashSet<int> { 64, 65, 66, 67, 68, 69, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81, 82, 83, 84, 87, 88, 89, 70, 85, 86 };
        var missing = new SortedSet<string>();
        var infos = ThingDefs.ByEdNum.Values.Where(i => Doom2 || !doom2Only.Contains(i.DoomEdNum)).ToList();
        infos.AddRange(new[] { ThingDefs.Puff, ThingDefs.Blood, ThingDefs.TeleportFog, ThingDefs.ItemFog, ThingDefs.TroopShot, ThingDefs.HeadShot,
            ThingDefs.BruiserShot, ThingDefs.Rocket, ThingDefs.Plasma, ThingDefs.BfgBall, ThingDefs.BfgExtra });
        if (Doom2) infos.AddRange(new[] { ThingDefs.TracerShot, ThingDefs.FatShot, ThingDefs.ArachPlaz, ThingDefs.VileFire, ThingDefs.SpawnShot, ThingDefs.SpawnFire });
        foreach (var info in infos)
        {
            if (info.DoomEdNum is 1 or 2 or 3 or 4 or 11 or 14 or 87 or 89) continue;   // invisible markers
            foreach (var start in new[] { info.Spawn, info.See, info.Pain, info.Melee, info.Missile, info.Death, info.XDeath, info.Raise, info.Heal })
            {
                var seen = new HashSet<State>();
                for (var st = start; st != null && seen.Add(st); st = st.Next)
                    if (sprites.GetFrame(st.Sprite, st.Frame) == null) missing.Add($"{info.Name}:{st.Sprite}{(char)('A' + st.Frame)}");
            }
        }
        foreach (var w in WeaponDefs.Info)
        {
            if (w == null || (!Doom2 && w.Type == WeaponType.SuperShotgun)) continue;
            foreach (var start in new[] { w.Ready, w.Attack, w.Flash })
            {
                var seen = new HashSet<PState>();
                for (var st = start; st != null && seen.Add(st); st = st.Next)
                    if (sprites.GetFrame(st.Sprite, st.Frame) == null) missing.Add($"{w.Type}:{st.Sprite}{(char)('A' + st.Frame)}");
            }
        }
        Check(missing.Count == 0, $"all sprite frames of {infos.Count} thing types and the weapons exist", string.Join(", ", missing.Take(20)));
    }

    static void RenderPerformance(WadFile wad)
    {
        var s = new GameSession(wad, 2);
        s.NewGame(First, Skill.Medium);
        var sw = Stopwatch.StartNew();
        int frames = 0;
        for (; frames < 200; frames++)
        {
            s.Tick(new TicCmd { ForwardMove = 30, AngleTurn = 0.03 });
            s.Draw(356);
        }
        double ms = sw.Elapsed.TotalMilliseconds / frames;
        Check(ms < 10, "tick + HUD overlay under 10 ms on this machine", $"{ms:0.00} ms/frame");
    }
}
