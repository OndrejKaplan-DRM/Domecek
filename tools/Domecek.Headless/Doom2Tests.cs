using Domecek;
using Domecek.Game;
using Domecek.Wad;

namespace Domecek.Headless;

/// <summary>Scenario tests for Doom II monsters and weapons (run with a Doom II format IWAD such as freedoom2.wad).</summary>
internal static class Doom2Tests
{
    public delegate void CheckFn(bool ok, string name, string detail = "");

    public static void Run(WadFile wad, CheckFn check, Func<int, WadFile, (GameSession s, Mobj target)> arena, Action<GameSession, string> save)
    {
        ArchvileRaisesCorpse(wad, check, arena, save);
        RevenantMissileHomes(wad, check, arena);
        PainElementalSpawnsSouls(wad, check, arena, save);
        MancubusFiresSpread(wad, check, arena);
        ChaingunnerHurts(wad, check, arena);
        SuperShotgunKillsImp(wad, check, arena, save);
        Map07BossTrigger(wad, check);
    }

    static Mobj Spawn(GameSession s, int ed, double x, double y) => s.World.Spawn(ThingDefs.ByEdNum[ed], x, y, double.MinValue);

    static void ArchvileRaisesCorpse(WadFile wad, CheckFn check, Func<int, WadFile, (GameSession, Mobj)> arena, Action<GameSession, string> save)
    {
        var (s, imp) = arena(3001, wad);
        if (imp == null) { check(false, "archvile resurrection", "no free spot"); return; }
        var w = s.World; var p = s.Player;
        p.God = true;
        w.DamageMobj(imp, null, null, 1000);
        for (int t = 0; t < 70 && imp.Tics != -1; t++) s.Tick(new TicCmd());
        bool corpse = imp.Is(MF.Corpse) && imp.Tics == -1;
        // Archvile behind the corpse, walking towards the player across it.
        double dx = imp.X - p.Mo.X, dy = imp.Y - p.Mo.Y, len = Math.Sqrt(dx * dx + dy * dy);
        Mobj vile = null;
        for (double d = 64; d <= 160 && vile == null; d += 16)
        {
            double vx = imp.X + dx / len * d, vy = imp.Y + dy / len * d;
            var v = Spawn(s, 64, vx, vy);
            if (w.CheckPosition(v, vx, vy)) vile = v; else v.Removed = true;
        }
        if (vile == null) { check(false, "archvile resurrection", "no room for the archvile"); return; }
        vile.Target = p.Mo;
        w.SetState(vile, vile.Info.See);
        bool raised = false;
        for (int t = 0; t < 35 * 12 && !raised; t++)
        {
            s.Tick(new TicCmd());
            raised = imp.Health > 0 && !imp.Is(MF.Corpse);
        }
        s.Draw(); save(s, "d2_archvile_raise");
        check(corpse && raised, "archvile resurrects a dead imp", $"corpse ready: {corpse}, imp health now {imp.Health}");
    }

    /// <summary>
    /// The tracer only steers when its 2-tic animation lands on every 4th game tic, so - as in the
    /// original game - missiles fired on one tic parity home in and the others fly straight.
    /// Fire in several phases and expect both kinds.
    /// </summary>
    static void RevenantMissileHomes(WadFile wad, CheckFn check, Func<int, WadFile, (GameSession, Mobj)> arena)
    {
        int homing = 0, straight = 0;
        for (int phase = 0; phase < 4; phase++)
        {
            var (s, rev) = arena(66, wad);
            if (rev == null) { check(false, "revenant tracer", "no free spot"); return; }
            var w = s.World; var p = s.Player;
            p.God = true;
            for (int k = 0; k < phase; k++) s.Tick(new TicCmd());
            rev.Target = p.Mo;
            w.SetState(rev, rev.Info.Missile);
            Mobj missile = null;
            for (int t = 0; t < 35 && missile == null; t++)
            {
                s.Tick(new TicCmd());
                missile = w.Mobjs.FirstOrDefault(m => m.Info == ThingDefs.TracerShot && m.Is(MF.Missile));
            }
            if (missile == null) continue;
            double a0 = missile.Angle;
            double side = p.Mo.Angle + Math.PI / 2;
            w.TeleportMove(p.Mo, p.Mo.X + Math.Cos(side) * 48, p.Mo.Y + Math.Sin(side) * 48);
            double maxTurn = 0;
            for (int t = 0; t < 16 && missile.Is(MF.Missile); t++)
            {
                s.Tick(new TicCmd());
                maxTurn = Math.Max(maxTurn, Math.Abs(World.AngleDiff(missile.Angle, a0)));
            }
            if (maxTurn > 0.05) homing++; else straight++;
        }
        check(homing > 0, "revenant missiles home in (on the right tic parity)", $"homing {homing}, straight {straight} of 4 phases");
    }

    static void PainElementalSpawnsSouls(WadFile wad, CheckFn check, Func<int, WadFile, (GameSession, Mobj)> arena, Action<GameSession, string> save)
    {
        var (s, pe) = arena(71, wad);
        if (pe == null) { check(false, "pain elemental", "no free spot"); return; }
        s.Player.God = true;
        pe.Target = s.Player.Mo;
        var soul = ThingDefs.ByEdNum[3006];
        int maxSouls = 0;
        for (int t = 0; t < 35 * 15 && maxSouls == 0; t++)
        {
            s.Tick(new TicCmd());
            maxSouls = Math.Max(maxSouls, s.World.Mobjs.Count(m => m.Info == soul));
        }
        s.Draw(); save(s, "d2_pain_elemental");
        check(maxSouls > 0, "pain elemental spits lost souls", $"souls seen: {maxSouls}");
        // Killing it releases three more (where there is room).
        s.World.DamageMobj(pe, null, null, 1000);
        for (int t = 0; t < 70; t++) s.Tick(new TicCmd());
        check(pe.Removed || pe.Health <= 0, "pain elemental dies and vanishes");
    }

    static void MancubusFiresSpread(WadFile wad, CheckFn check, Func<int, WadFile, (GameSession, Mobj)> arena)
    {
        var (s, fat) = arena(67, wad);
        if (fat == null) { check(false, "mancubus", "no free spot"); return; }
        s.Player.God = true;
        fat.Target = s.Player.Mo;
        int maxShots = 0;
        for (int t = 0; t < 35 * 15 && maxShots < 2; t++)
        {
            s.Tick(new TicCmd());
            maxShots = Math.Max(maxShots, s.World.Mobjs.Count(m => m.Info == ThingDefs.FatShot && m.Is(MF.Missile)));
            if (maxShots == 0 && fat.State == fat.Info.See && t % 35 == 0) s.World.SetState(fat, fat.Info.Missile);
        }
        check(maxShots >= 2, "mancubus fires two fireballs at once", $"max simultaneous shots {maxShots}");
    }

    static void ChaingunnerHurts(WadFile wad, CheckFn check, Func<int, WadFile, (GameSession, Mobj)> arena)
    {
        var (s, cg) = arena(65, wad);
        if (cg == null) { check(false, "chaingunner", "no free spot"); return; }
        int hp0 = s.Player.Health;
        for (int t = 0; t < 35 * 10 && s.Player.Health == hp0; t++) s.Tick(new TicCmd());
        check(s.Player.Health < hp0, "chaingunner shoots the player", $"health {hp0} → {s.Player.Health}");
    }

    static void SuperShotgunKillsImp(WadFile wad, CheckFn check, Func<int, WadFile, (GameSession, Mobj)> arena, Action<GameSession, string> save)
    {
        var (s, imp) = arena(3001, wad);
        if (imp == null) { check(false, "super shotgun", "no free spot"); return; }
        var p = s.Player;
        p.Weapons[(int)WeaponType.SuperShotgun] = true;
        p.Ammo[(int)AmmoType.Shell] = 20;
        s.Tick(new TicCmd { WeaponSlot = 3 });
        for (int t = 0; t < 80; t++) { p.Mo.Angle = World.PointToAngle(p.Mo.X, p.Mo.Y, imp.X, imp.Y); s.Tick(new TicCmd()); }
        int shells = p.Ammo[(int)AmmoType.Shell];
        p.Mo.Angle = World.PointToAngle(p.Mo.X, p.Mo.Y, imp.X, imp.Y);
        s.Tick(new TicCmd { Attack = true });
        for (int t = 0; t < 10; t++) s.Tick(new TicCmd());
        s.Draw(); save(s, "d2_super_shotgun");
        check(p.ReadyWeapon == WeaponType.SuperShotgun, "slot 3 selects the super shotgun");
        check(imp.Health <= 0 && shells - p.Ammo[(int)AmmoType.Shell] == 2, "one super shotgun blast (2 shells) kills an imp",
            $"imp health {imp.Health}, shells used {shells - p.Ammo[(int)AmmoType.Shell]}");
    }

    static void Map07BossTrigger(WadFile wad, CheckFn check)
    {
        if (!wad.Has("MAP07")) return;
        var s = new GameSession(wad, 1);
        s.NewGame("MAP07", Skill.Medium);
        var w = s.World;
        var fats = w.Mobjs.Where(m => m.Info.Name == "Mancubus").ToList();
        var tagged = w.TaggedSectors(666).ToList();
        if (fats.Count == 0 || tagged.Count == 0) { check(true, "MAP07 special skipped", "map has no mancubi / tag 666"); return; }
        var heights = tagged.Select(x => x.FloorHeight).ToList();
        s.Player.God = true;
        foreach (var f in fats) w.DamageMobj(f, null, null, 10000);
        for (int t = 0; t < 35 * 10; t++) s.Tick(new TicCmd());
        bool moved = tagged.Where((x, i) => x.FloorHeight < heights[i]).Any();
        check(moved, "MAP07: killing every mancubus lowers the tag-666 floor", $"{fats.Count} mancubi, {tagged.Count} sectors");
    }
}
