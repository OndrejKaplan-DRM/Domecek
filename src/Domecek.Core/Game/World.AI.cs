using Domecek.Map;

namespace Domecek.Game;

/// <summary>
/// Domeček's monster tactics on top of Doom's chase code:
/// • navigation over a graph of the map's openings (doors and steps included), recomputed every tic,
/// • alerts – a monster that spots the player wakes the others nearby,
/// • flanking – each awake monster keeps its own angle and preferred distance around the target,
/// • strafing after an attack, holding fire when an ally stands in the line of fire,
/// • sidestepping the player's rockets and plasma.
/// The level of all this rises with the skill; everything uses the game's own random numbers, so
/// it is deterministic and survives save/load.
/// </summary>
public sealed partial class World
{
    /// <summary>Off = Doom's original monster code.</summary>
    public bool SmartAI = true;

    private int _slotCounter;
    private static readonly int[] SlotOrder = { 0, -1, 1, -2, 2 };

    public enum Role { Melee, Hitscan, Ranged, Skirmisher }

    public static Role RoleOf(MobjInfo info) => info.Name switch
    {
        "Demon" or "Spectre" or "LostSoul" => Role.Melee,
        "Zombieman" or "ShotgunGuy" or "Chaingunner" or "SpiderMastermind" or "WolfensteinSS" => Role.Hitscan,
        "PainElemental" or "Archvile" => Role.Skirmisher,
        _ => info.Missile != null ? Role.Ranged : Role.Melee,
    };

    private static (double min, double max) PreferredRange(Role r) => r switch
    {
        Role.Melee => (0, 0),
        Role.Hitscan => (192, 512),
        Role.Skirmisher => (384, 896),
        _ => (256, 704),
    };

    private int Tactics => Skill switch { Skill.Baby or Skill.Easy => 1, Skill.Medium => 2, Skill.Hard => 3, _ => 4 };

    // ------------------------------------------------------------------ navigation graph

    private int _navTic = -1;
    private Sector _navSector;
    private double[] _navCost;             // per (line*2 + far side) node
    private double[] _navCostFly;
    private readonly PriorityQueue<int, double> _pq = new();

    private static readonly HashSet<int> MonsterDoors = new() { 1, 32, 33, 34 };

    /// <summary>Can a monster standing in <paramref name="from"/> cross line <paramref name="l"/> into <paramref name="to"/>?</summary>
    private bool Passable(Line l, Sector from, Sector to, bool fly, out double penalty)
    {
        penalty = 0;
        if ((l.Flags & LineFlags.Blocking) != 0 || (l.Flags & LineFlags.BlockMonsters) != 0) return false;
        double top = Math.Min(from.CeilingHeight, to.CeilingHeight);
        double bottom = Math.Max(from.FloorHeight, to.FloorHeight);
        bool door = MonsterDoors.Contains(l.Special) && (l.Flags & LineFlags.Secret) == 0;
        if (top - bottom < 56)
        {
            // A closed door the monster can open by walking into it (manual doors open from either side).
            bool doorSector = door && (l.BackSector == to || l.BackSector == from);
            if (!doorSector) return false;
            penalty = 96;
        }
        if (fly) return true;
        if (to.FloorHeight - from.FloorHeight > MaxStep) return false;
        if (from.FloorHeight - to.FloorHeight > MaxStep) return false;
        return true;
    }

    private void BuildNav(Sector target, double tx, double ty)
    {
        int n = Level.Lines.Length * 2;
        if (_navCost == null || _navCost.Length != n) { _navCost = new double[n]; _navCostFly = new double[n]; }
        Dijkstra(target, tx, ty, false, _navCost);
        Dijkstra(target, tx, ty, true, _navCostFly);
        _navTic = LevelTime;
        _navSector = target;
    }

    private static double MidX(Line l) => (l.V1.X + l.V2.X) / 2;
    private static double MidY(Line l) => (l.V1.Y + l.V2.Y) / 2;

    private void Dijkstra(Sector target, double tx, double ty, bool fly, double[] cost)
    {
        Array.Fill(cost, double.MaxValue);
        _pq.Clear();
        foreach (var l in target.Lines)
        {
            if (l.BackSector == null) continue;
            var far = l.FrontSector == target ? l.BackSector : l.FrontSector;
            if (far == target || !Passable(l, far, target, fly, out double pen)) continue;
            int node = l.Index * 2 + (far == l.FrontSector ? 0 : 1);
            double c = Dist(tx - MidX(l), ty - MidY(l)) + pen;
            if (c < cost[node]) { cost[node] = c; _pq.Enqueue(node, c); }
        }
        while (_pq.TryDequeue(out int node, out double c))
        {
            if (c > cost[node]) continue;
            var l = Level.Lines[node >> 1];
            var far = (node & 1) == 0 ? l.FrontSector : l.BackSector;
            foreach (var q in far.Lines)
            {
                if (q == l || q.BackSector == null) continue;
                var u = q.FrontSector == far ? q.BackSector : q.FrontSector;
                if (u == far || !Passable(q, u, far, fly, out double pen)) continue;
                int qn = q.Index * 2 + (u == q.FrontSector ? 0 : 1);
                double nc = c + Dist(MidX(q) - MidX(l), MidY(q) - MidY(l)) + pen;
                if (nc < cost[qn]) { cost[qn] = nc; _pq.Enqueue(qn, nc); }
            }
        }
    }

    /// <summary>Next point to walk to on the way to the target, or false when there is no known path.</summary>
    internal bool NavGoal(Mobj mo, Mobj target, out double gx, out double gy)
    {
        gx = target.X; gy = target.Y;
        if (mo.Sector == target.Sector) return true;
        if (_navTic != LevelTime || _navSector != target.Sector) BuildNav(target.Sector, target.X, target.Y);
        var cost = mo.Is(MF.Float) ? _navCostFly : _navCost;
        double best = double.MaxValue; Line bl = null;
        foreach (var l in mo.Sector.Lines)
        {
            if (l.BackSector == null) continue;
            int node = l.Index * 2 + (mo.Sector == l.FrontSector ? 0 : 1);
            double c = cost[node];
            if (c == double.MaxValue) continue;
            c += Dist(mo.X - MidX(l), mo.Y - MidY(l));
            if (c < best) { best = c; bl = l; }
        }
        if (bl == null) return false;
        // Aim a little past the opening so the monster crosses it instead of stopping on it.
        double len = Math.Max(1, Dist(bl.Dx, bl.Dy));
        double nx = bl.Dy / len, ny = -bl.Dx / len;           // normal pointing to the front side
        if (mo.Sector == bl.FrontSector) { nx = -nx; ny = -ny; }   // we are in front: go toward the back
        // Keep the goal on the line segment, away from its ends, so monsters do not rub door frames.
        double t = Math.Clamp(((mo.X - bl.V1.X) * bl.Dx + (mo.Y - bl.V1.Y) * bl.Dy) / (len * len), 0, 1);
        double margin = Math.Min(0.5, (mo.Radius + 4) / len);
        t = Math.Clamp(t, margin, 1 - margin);
        gx = bl.V1.X + bl.Dx * t + nx * (mo.Radius + 16);
        gy = bl.V1.Y + bl.Dy * t + ny * (mo.Radius + 16);
        return true;
    }

    // ------------------------------------------------------------------ alerts

    /// <summary>A monster that sees the player (or is shot) wakes idle monsters nearby.</summary>
    public void AlertAllies(Mobj mo, Mobj target)
    {
        if (!SmartAI || target == null) return;
        double radius = Tactics >= 3 ? 768 : 512;
        foreach (var o in Mobjs)
        {
            if (o == mo || o.Removed || o.Health <= 0 || !o.Is(MF.CountKill) || o.Player != null) continue;
            if (o.State != o.Info.Spawn || o.Info.See == null) continue;
            if (o.Is(MF.Ambush)) continue;
            if (ApproxDist(o.X - mo.X, o.Y - mo.Y) > radius) continue;
            if (!CheckSight(mo, o) && !SoundConnected(mo.Sector, o.Sector, 3)) continue;
            o.Target = target;
            o.ReactionTime = Math.Max(o.ReactionTime, 2 + Rnd(6));
            AssignSlot(o);
            SetState(o, o.Info.See);
        }
    }

    private bool SoundConnected(Sector a, Sector b, int depth)
    {
        if (a == b) return true;
        if (depth == 0) return false;
        foreach (var l in a.Lines)
        {
            if (l.BackSector == null) continue;
            LineOpening(l, out double top, out double bottom, out _);
            if (top - bottom <= 0) continue;
            var o = l.FrontSector == a ? l.BackSector : l.FrontSector;
            if (o == b || (depth > 1 && SoundConnected(o, b, depth - 1))) return true;
        }
        return false;
    }

    private void AssignSlot(Mobj mo)
    {
        mo.AiSlot = SlotOrder[_slotCounter++ % SlotOrder.Length];
        mo.StrafeDir = (P_Random() & 1) == 0 ? -1 : 1;
    }

    // ------------------------------------------------------------------ movement

    /// <summary>Replaces Doom's NewChaseDir/MonsterMove pair inside A_Chase.</summary>
    private void SmartChaseMove(Mobj mo)
    {
        var t = mo.Target;
        if (mo.AiSlot == int.MinValue) AssignSlot(mo);

        // 1) Keep walking in the chosen direction for a while (Doom's movecount).
        if (--mo.MoveCount >= 0 && mo.MoveDir != DirNone && MonsterMove(mo)) return;

        // 2) An arch-vile goes for the nearest corpse it can raise before anything else.
        if (mo.Info.Heal != null && FindCorpse(mo) is Mobj corpse)
        {
            if (!WalkToward(mo, AngleToDir(PointToAngle(mo.X, mo.Y, corpse.X, corpse.Y)))) NewChaseDir(mo);
            return;
        }

        // 3) Decide where to go.
        bool sees = mo.SightTic == LevelTime ? mo.SawTarget : (mo.SawTarget = CheckSight(mo, t));
        mo.SightTic = LevelTime;
        double gx, gy;
        var role = RoleOf(mo.Info);
        double dist = Dist(mo, t);
        bool lateral = false;
        if (sees || !NavGoal(mo, t, out gx, out gy))
        {
            gx = t.X; gy = t.Y;
            if (sees && Tactics >= 2 && role != Role.Melee)
            {
                var (min, max) = PreferredRange(role);
                if (mo.Health * 4 < mo.Info.SpawnHealth) min = max;          // hurt: keep away
                double ang = PointToAngle(t.X, t.Y, mo.X, mo.Y) + mo.AiSlot * (Math.PI / 4.5);
                double want = dist < min ? max : dist > max ? (min + max) / 2 : dist;
                gx = t.X + Math.Cos(ang) * want;
                gy = t.Y + Math.Sin(ang) * want;
                lateral = dist >= min && dist <= max;
            }
            else if (sees && role == Role.Melee && Tactics >= 3 && dist > 160)
            {
                // Melee monsters close in on an angle instead of a straight line.
                double ang = PointToAngle(t.X, t.Y, mo.X, mo.Y) + mo.AiSlot * 0.35;
                gx = t.X + Math.Cos(ang) * dist * 0.5;
                gy = t.Y + Math.Sin(ang) * dist * 0.5;
            }
        }
        int dir;
        if (lateral)
        {
            // In the sweet spot: circle-strafe around the target, swap side now and then.
            if (P_Random() < 40) mo.StrafeDir = -mo.StrafeDir;
            double toT = PointToAngle(mo.X, mo.Y, t.X, t.Y);
            dir = AngleToDir(toT + mo.StrafeDir * Math.PI / 2);
        }
        else dir = AngleToDir(PointToAngle(mo.X, mo.Y, gx, gy));
        if (!WalkToward(mo, dir)) NewChaseDir(mo);
    }

    private Mobj FindCorpse(Mobj mo)
    {
        Mobj best = null; double bd = 640;
        foreach (var c in Mobjs)
        {
            if (c.Removed || !c.Is(MF.Corpse) || c.Tics != -1 || c.Info.Raise == null) continue;
            double d = Dist(c, mo);
            if (d >= bd || !CheckSight(mo, c)) continue;
            bd = d; best = c;
        }
        return best;
    }

    private static int AngleToDir(double a)
    {
        a %= Math.PI * 2; if (a < 0) a += Math.PI * 2;
        return (int)Math.Round(a / Ang45) % 8;
    }

    /// <summary>Try the direction, then its neighbours, then perpendiculars.</summary>
    private bool WalkToward(Mobj mo, int dir)
    {
        int turnaround = mo.MoveDir == DirNone ? DirNone : (mo.MoveDir + 4) % 8;
        int[] order = { 0, 1, -1, 2, -2, 3, -3 };
        bool first = (P_Random() & 1) == 0;
        foreach (int o in order)
        {
            int d = (dir + (first ? o : -o) + 8) % 8;
            if (d == turnaround && o != 0) continue;
            mo.MoveDir = d;
            if (MonsterMove(mo)) { mo.MoveCount = 2 + (P_Random() & 7); return true; }
        }
        mo.MoveDir = DirNone;
        return false;
    }

    /// <summary>After an attack: step sideways instead of a random new direction.</summary>
    private void SmartAfterAttack(Mobj mo)
    {
        if (mo.Target == null) { NewChaseDir(mo); return; }
        if (P_Random() < 96) mo.StrafeDir = -mo.StrafeDir;
        double toT = PointToAngle(mo.X, mo.Y, mo.Target.X, mo.Target.Y);
        if (!WalkToward(mo, AngleToDir(toT + mo.StrafeDir * Math.PI / 2))) NewChaseDir(mo);
        else mo.MoveCount = 3 + (P_Random() & 3);
    }

    private readonly List<Mobj> _threats = new();
    private int _threatTic = -1;

    internal bool TryDodge(Mobj mo)
    {
        if (mo.Info.Name is "Cyberdemon" or "SpiderMastermind" or "Spectre") return false;
        if (_threatTic != LevelTime)
        {
            _threats.Clear();
            foreach (var m in Mobjs)
                if (!m.Removed && m.Is(MF.Missile) && m.Target?.Player != null) _threats.Add(m);
            _threatTic = LevelTime;
        }
        foreach (var m in _threats)
        {
            double vx = m.MomX, vy = m.MomY;
            double v2 = vx * vx + vy * vy;
            if (v2 < 1) continue;
            double rx = mo.X - m.X, ry = mo.Y - m.Y;
            double tHit = (rx * vx + ry * vy) / v2;
            if (tHit <= 0 || tHit > 24) continue;
            double cx = m.X + vx * tHit - mo.X, cy = m.Y + vy * tHit - mo.Y;
            double miss = Math.Sqrt(cx * cx + cy * cy);
            if (miss > mo.Radius + m.Radius + 24) continue;
            double mz = m.Z + m.MomZ * tHit;
            if (mz > mo.Z + mo.Height + 16 || mz + m.Height < mo.Z - 16) continue;
            int chance = Tactics >= 4 ? 200 : 140;
            mo.DodgeTics = 18;
            if (P_Random() >= chance) return false;
            // Step away from the projectile's path; if that side is blocked, the other one.
            double side = (cx * -vy + cy * vx) > 0 ? -1 : 1;
            if (miss < 1) side = P_Random() < 128 ? 1 : -1;
            double along = Math.Atan2(vy, vx);
            foreach (double sgn in new[] { side, -side })
            {
                int dir = AngleToDir(along + sgn * Math.PI / 2);
                mo.MoveDir = dir;
                if (MonsterMove(mo)) { mo.MoveCount = 5; return true; }
                // Diagonally back and away also takes it out of the line.
                mo.MoveDir = AngleToDir(along + sgn * Math.PI * 0.75);
                if (MonsterMove(mo)) { mo.MoveCount = 5; return true; }
            }
            mo.MoveDir = DirNone;
            return false;
        }
        return false;
    }

    /// <summary>True when another monster stands between the shooter and its target.</summary>
    internal bool AllyInLineOfFire(Mobj mo)
    {
        var t = mo.Target;
        if (t == null) return false;
        double dx = t.X - mo.X, dy = t.Y - mo.Y;
        double len2 = dx * dx + dy * dy;
        if (len2 < 1) return false;
        foreach (var o in Mobjs)
        {
            if (o == mo || o == t || o.Removed || o.Health <= 0 || !o.Is(MF.Shootable) || o.Player != null || !o.Is(MF.CountKill)) continue;
            double px = o.X - mo.X, py = o.Y - mo.Y;
            double u = (px * dx + py * dy) / len2;
            if (u <= 0.02 || u >= 0.98) continue;
            double cx = px - dx * u, cy = py - dy * u;
            if (cx * cx + cy * cy < (o.Radius + 10) * (o.Radius + 10)) return true;
        }
        return false;
    }
}
