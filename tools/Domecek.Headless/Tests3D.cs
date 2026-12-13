using Domecek.Game;
using Domecek.Map;
using Domecek.Wad;

namespace Domecek.Headless;

/// <summary>Domeček's new gameplay: jumping, crouching, free-look aiming and the monster tactics.</summary>
public static class Tests3D
{
    private static GameSession Start(WadFile wad, string map, Skill skill = Skill.Medium, bool smart = true)
    {
        var s = new GameSession(wad, 1) { SmartMonsters = smart };
        s.NewGame(map, skill);
        s.Player.God = true;
        s.Tick(new TicCmd());
        return s;
    }

    public static void Run(WadFile wad, Action<bool, string, string> check, string first)
    {
        Jump(wad, check, first);
        Crouch(wad, check, first);
        PitchAim(wad, check, first);
        Navigation(wad, check, first);
        Alerts(wad, check, first);
        LineOfFire(wad, check, first);
        Dodge(wad, check, first);
    }

    static void Jump(WadFile wad, Action<bool, string, string> check, string map)
    {
        var s = Start(wad, map);
        var mo = s.Player.Mo;
        double floor = mo.FloorZ, top = mo.Z;
        int airTics = 0;
        s.Tick(new TicCmd { Jump = true });
        for (int t = 0; t < 40; t++)
        {
            s.Tick(new TicCmd { Jump = true });   // holding the key must not jump again
            top = Math.Max(top, mo.Z);
            if (mo.Z > mo.FloorZ) airTics++;
        }
        double h = top - floor;
        check(h > 20 && h < 40 && mo.Z == mo.FloorZ, "jump: up about 28 units and back on the floor", $"height {h:0.0}, {airTics} tics in the air");
        double z0 = mo.Z;
        for (int t = 0; t < 10; t++) s.Tick(new TicCmd { Jump = true });
        check(mo.Z == z0, "jump: holding the key does not jump again", "");
    }

    static void Crouch(WadFile wad, Action<bool, string, string> check, string map)
    {
        var s = Start(wad, map);
        var p = s.Player; var mo = p.Mo;
        for (int t = 0; t < 20; t++) s.Tick(new TicCmd { Crouch = true });
        check(mo.Height == Player.CrouchHeight && Math.Abs(p.ViewHeight - Player.CrouchView) < 1, "crouch: body 32 units tall, eyes at 22", $"height {mo.Height}, view {p.ViewHeight:0.0}");
        // Lower the ceiling above: standing up must wait until there is room.
        var sec = mo.Sector;
        double ceil = sec.CeilingHeight;
        sec.CeilingHeight = sec.FloorHeight + 44;
        mo.CeilingZ = sec.CeilingHeight;
        for (int t = 0; t < 10; t++) s.Tick(new TicCmd());
        bool stayed = p.Crouched;
        sec.CeilingHeight = ceil; mo.CeilingZ = ceil;
        for (int t = 0; t < 20; t++) s.Tick(new TicCmd());
        check(stayed && !p.Crouched && mo.Height == Player.StandHeight && Math.Abs(p.ViewHeight - Player.StandView) < 1,
            "crouch: cannot stand up under a low ceiling, stands when there is room", $"view {p.ViewHeight:0.0}");
    }

    /// <summary>A target well above eye level: hit when looking at it, missed when looking straight ahead.</summary>
    static void PitchAim(WadFile wad, Action<bool, string, string> check, string map)
    {
        Tests.First ??= map;
        int Trial(bool aim)
        {
            var (s, imp) = Tests.Arena(wad, 3001);
            if (imp == null) return -1;
            s.Player.God = true;
            imp.Flags |= MF.NoGravity;
            imp.Z += 72; imp.Flags &= ~MF.Shootable; imp.Flags |= MF.Shootable;
            var w = s.World; var mo = s.Player.Mo;
            double dist = World.Dist(imp, mo);
            if (aim) s.Player.Pitch = Math.Atan2(imp.Z + imp.Height / 2 - (mo.Z + s.Player.ViewHeight - 4), dist);
            imp.ReactionTime = 1000; imp.Flags |= MF.Ambush;
            int h0 = imp.Health;
            for (int t = 0; t < 35 * 2; t++) { s.Tick(new TicCmd { Attack = t < 50 }); imp.Z = imp.FloorZ + 72; imp.MomZ = 0; imp.Target = null; }
            return h0 - imp.Health;
        }
        int hit = Trial(true), miss = Trial(false);
        check(hit > 0 && miss == 0, "free look: shots go where you look (with only a narrow aim assist)", $"damage looking up {hit}, looking ahead {miss}");

        var s2 = Start(wad, map);
        s2.Player.Pitch = 0.2;
        foreach (char c in "idkfa") s2.TypeChar(c);
        s2.Player.PendingWeapon = WeaponType.Missile;
        for (int t = 0; t < 80; t++) s2.Tick(new TicCmd());
        var w2 = s2.World;
        Mobj rocket = null;
        var known = new HashSet<Mobj>(w2.Mobjs);
        double speed = 0, up = 0;
        for (int t = 0; t < 30 && rocket == null; t++)
        {
            s2.Tick(new TicCmd { Attack = true, PitchTurn = 0 });
            rocket = w2.Mobjs.FirstOrDefault(m => m.Info == ThingDefs.Rocket && !known.Contains(m));
            // Momentum as fired (it is cleared if the rocket explodes on the spot).
            if (rocket != null) { speed = Math.Sqrt(rocket.MomX * rocket.MomX + rocket.MomY * rocket.MomY + rocket.MomZ * rocket.MomZ); up = Math.Atan2(rocket.MomZ, Math.Sqrt(rocket.MomX * rocket.MomX + rocket.MomY * rocket.MomY)); }
        }
        check(rocket != null && Math.Abs(speed - 20) < 0.5 && Math.Abs(up - 0.2) < 0.05, "free look: rockets fly up at the view angle at full speed", $"speed {speed:0.0}, angle {up:0.00}");
    }

    /// <summary>Monsters that cannot see the player: how many get close within 25 s, with and without the new navigation.</summary>
    static void Navigation(WadFile wad, Action<bool, string, string> check, string map)
    {
        int Reached(bool smart, out int tried, out double gained)
        {
            var s = Start(wad, map, Skill.Medium, smart);
            var w = s.World; var me = s.Player.Mo;
            // Only monsters that can walk to the player at all (Doom monsters never use lifts or drop
            // more than 24 units), out of sight and some way off.
            var far = w.Mobjs.Where(m => m.Is(MF.CountKill) && !m.Is(MF.Float) && World.Dist(m, me) > 400 && World.Dist(m, me) < 2400
                                    && !w.CheckSight(m, me) && m.Sector != me.Sector && w.NavGoal(m, me, out _, out _)).Take(10).ToList();
            tried = far.Count;
            foreach (var m in far) { m.Target = me; m.Flags &= ~MF.Ambush; w.SetState(m, m.Info.See); }
            // Others stay asleep so they do not get in the way.
            foreach (var m in w.Mobjs) if (m.Is(MF.CountKill) && !far.Contains(m)) { m.Removed = true; }
            var best = far.ToDictionary(m => m, m => World.Dist(m, me));
            for (int t = 0; t < 35 * 40; t++)
            {
                s.Tick(new TicCmd());
                foreach (var m in far) if (!m.Removed) best[m] = Math.Min(best[m], World.Dist(m, me));
            }
            if (Environment.GetEnvironmentVariable("DOMECEK_DEBUG") == "1")
                foreach (var m in far) Console.WriteLine($"  {(smart ? "smart" : "classic")} {m.Info.Name} from sector {m.SpawnPoint.X},{m.SpawnPoint.Y} now {m.X:0},{m.Y:0} sector {m.Sector.Index}, best {best[m]:0}, health {m.Health}");
            gained = far.Sum(m => World.Dist(m.SpawnPoint.X - me.X, m.SpawnPoint.Y - me.Y) - best[m]);
            return best.Values.Count(d => d < 200);
        }
        int smartN = Reached(true, out int tried, out double gainSmart), classicN = Reached(false, out _, out double gainClassic);
        check(tried > 0 && smartN >= classicN && gainSmart > gainClassic * 1.2, "smart monsters find their way to the player (doors, corridors, steps)",
            $"{smartN}/{tried} reach the player in 40 s, distance gained {gainSmart:0} (original AI: {classicN}/{tried}, {gainClassic:0})");
    }

    /// <summary>When one monster spots the player, idle monsters near it wake up too.</summary>
    static void Alerts(WadFile wad, Action<bool, string, string> check, string map)
    {
        int Woken(bool smart)
        {
            var s = Start(wad, map, Skill.Medium, smart);
            var w = s.World; var me = s.Player.Mo;
            // A monster with neighbours: the one with most idle monsters within 400 units.
            var mons = w.Mobjs.Where(m => m.Is(MF.CountKill) && !m.Is(MF.Ambush)).ToList();
            var leader = mons.OrderByDescending(a => mons.Count(b => b != a && World.Dist(a, b) < 400)).First();
            w.A_Look(leader);
            if (leader.Target == null) { leader.Target = me; w.SetState(leader, leader.Info.See); w.AlertAllies(leader, me); }
            return mons.Count(m => m != leader && m.State != m.Info.Spawn);
        }
        int smartN = Woken(true), classicN = Woken(false);
        check(smartN > classicN, "a monster that spots you wakes its neighbours", $"woken {smartN} (original AI {classicN})");
    }

    static void LineOfFire(WadFile wad, Action<bool, string, string> check, string map)
    {
        Tests.First ??= map;
        var (s, imp) = Tests.Arena(wad, 3001);
        if (imp == null) { check(false, "line of fire", "no arena"); return; }
        var w = s.World; var me = s.Player.Mo;
        imp.Target = me;
        bool clear = w.AllyInLineOfFire(imp);
        var mid = w.Spawn(ThingDefs.ByEdNum[3004], (imp.X + me.X) / 2, (imp.Y + me.Y) / 2, double.MinValue);
        bool blocked = w.AllyInLineOfFire(imp);
        check(!clear && blocked, "monsters hold fire while an ally stands in the line of fire", $"clear {!clear}, blocked {blocked}");
    }

    /// <summary>Rockets fired at imps on Ultra-Violence from 420 units: fewer direct hits with the new dodging.</summary>
    static void Dodge(WadFile wad, Action<bool, string, string> check, string map)
    {
        Tests.First ??= map;
        int Hits(bool smart, out int shots)
        {
            int hits = 0; shots = 0;
            for (int trial = 0; trial < 12; trial++)
            {
                var (s, imp) = Tests.Arena(wad, 3001, Skill.Hard, 420, anywhere: true);
                if (imp == null) return -1;
                s.World.SmartAI = smart;
                s.Player.God = true;
                var w = s.World; var me = s.Player.Mo;
                foreach (var m in w.Mobjs) if (m != imp && m.Is(MF.CountKill)) m.Removed = true;
                for (int k = 0; k < trial * 3; k++) w.P_Random();
                foreach (char c in "idkfa") s.TypeChar(c);
                s.Player.PendingWeapon = WeaponType.Missile;
                imp.ReactionTime = 1000;
                for (int t = 0; t < 80; t++) { s.Tick(new TicCmd()); imp.Target = null; w.SetState(imp, imp.Info.Spawn); }
                // The imp is now awake and chasing; the player fires once it is in the open.
                imp.Target = me; imp.ReactionTime = 0; w.SetState(imp, imp.Info.See);
                for (int t = 0; t < 6; t++) s.Tick(new TicCmd());
                me.Angle = World.PointToAngle(me.X, me.Y, imp.X, imp.Y);
                int h0 = imp.Health;
                for (int t = 0; t < 40; t++) s.Tick(new TicCmd { Attack = t < 2, AngleTurn = 0 });
                shots++;
                if (Environment.GetEnvironmentVariable("DOMECEK_DEBUG") == "1")
                    Console.WriteLine($"  {(smart ? "smart" : "classic")} trial {trial}: imp health {h0} → {imp.Health}");
                if (imp.Health <= h0 - 40) hits++;
            }
            return hits;
        }
        int classic = Hits(false, out int n1), smart = Hits(true, out _);
        check(classic > 0 && smart < classic, "monsters sidestep incoming rockets (Ultra-Violence)", $"direct hits out of {n1}: {smart} (original AI {classic})");
    }
}
