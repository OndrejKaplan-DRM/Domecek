namespace Domecek.Game;

/// <summary>Doom II monster behaviour.</summary>
public sealed partial class World
{
    private readonly List<Mobj> _brainTargets = new();
    private int _brainTargetOn;
    private bool _brainEasyToggle;

    // ------------------------------------------------------------------ hitscanners

    public void A_CPosAttack(Mobj mo)
    {
        if (mo.Target == null) return;
        Sound(mo, "shotgn");
        A_FaceTarget(mo);
        double ban = mo.Angle;
        double slope = AimLineAttack(mo, ban, MissileRange);
        double an = ban + (P_Random() - P_Random()) * SpreadUnit;
        LineAttack(mo, an, MissileRange, slope, (P_Random() % 5 + 1) * 3);
    }

    public void A_CPosRefire(Mobj mo)
    {
        A_FaceTarget(mo);
        if (P_Random() < 40) return;
        if (mo.Target == null || mo.Target.Health <= 0 || !CheckSight(mo, mo.Target)) SetState(mo, mo.Info.See);
    }

    // ------------------------------------------------------------------ revenant

    public void A_SkelFist(Mobj mo)
    {
        if (mo.Target == null) return;
        A_FaceTarget(mo);
        if (!CheckMeleeRange(mo)) return;
        Sound(mo, "skepch");
        DamageMobj(mo.Target, mo, mo, (P_Random() % 10 + 1) * 6);
    }

    public void A_SkelMissile(Mobj mo)
    {
        if (mo.Target == null) return;
        A_FaceTarget(mo);
        mo.Z += 16;
        var m = SpawnMissile(mo, mo.Target, ThingDefs.TracerShot);
        mo.Z -= 16;
        if (m.Removed || !m.Is(MF.Missile)) return;
        m.X += m.MomX; m.Y += m.MomY;
        m.Subsector = Level.PointInSubsector(m.X, m.Y);
        m.Tracer = mo.Target;
    }

    /// <summary>Homing missile: leaves a smoke trail and turns towards its target every 4 tics.</summary>
    public void A_Tracer(Mobj mo)
    {
        if ((LevelTime & 3) != 0) return;
        SpawnPuff(mo.X, mo.Y, mo.Z, MissileRange);
        var smoke = Spawn(ThingDefs.Smoke, mo.X - mo.MomX, mo.Y - mo.MomY, mo.Z);
        smoke.MomZ = 1;
        smoke.Tics = Math.Max(1, smoke.Tics - (P_Random() & 3));

        var dest = mo.Tracer;
        if (dest == null || dest.Health <= 0 || dest.Removed) return;
        double exact = PointToAngle(mo.X, mo.Y, dest.X, dest.Y);
        double d = AngleDiff(exact, mo.Angle);
        const double traceAngle = 16.875 * Math.PI / 180;
        mo.Angle = Math.Abs(d) <= traceAngle ? exact : mo.Angle + Math.Sign(d) * traceAngle;
        double speed = mo.Info.Speed;
        mo.MomX = speed * Math.Cos(mo.Angle);
        mo.MomY = speed * Math.Sin(mo.Angle);
        double dist = Math.Max(1, ApproxDist(dest.X - mo.X, dest.Y - mo.Y) / speed);
        double slope = (dest.Z + 40 - mo.Z) / dist;
        mo.MomZ += slope < mo.MomZ ? -0.125 : 0.125;
    }

    // ------------------------------------------------------------------ mancubus, arachnotron

    public void A_FatAttack(Mobj mo, int pattern)
    {
        if (mo.Target == null) return;
        const double spread = Math.PI / 16;
        A_FaceTarget(mo);
        switch (pattern)
        {
            case 1:
                mo.Angle += spread;
                SpawnMissile(mo, mo.Target, ThingDefs.FatShot);
                Rotate(SpawnMissile(mo, mo.Target, ThingDefs.FatShot), spread);
                break;
            case 2:
                mo.Angle -= spread;
                SpawnMissile(mo, mo.Target, ThingDefs.FatShot);
                Rotate(SpawnMissile(mo, mo.Target, ThingDefs.FatShot), -spread * 2);
                break;
            default:
                Rotate(SpawnMissile(mo, mo.Target, ThingDefs.FatShot), -spread / 2);
                Rotate(SpawnMissile(mo, mo.Target, ThingDefs.FatShot), spread / 2);
                break;
        }
    }

    private static void Rotate(Mobj missile, double delta)
    {
        if (!missile.Is(MF.Missile)) return;
        missile.Angle += delta;
        missile.MomX = missile.Info.Speed * Math.Cos(missile.Angle);
        missile.MomY = missile.Info.Speed * Math.Sin(missile.Angle);
    }

    public void A_BspiAttack(Mobj mo)
    {
        if (mo.Target == null) return;
        A_FaceTarget(mo);
        SpawnMissile(mo, mo.Target, ThingDefs.ArachPlaz);
    }

    // ------------------------------------------------------------------ pain elemental

    public void A_PainAttack(Mobj mo)
    {
        if (mo.Target == null) return;
        A_FaceTarget(mo);
        PainShootSkull(mo, mo.Angle);
    }

    public void A_PainDie(Mobj mo)
    {
        mo.Flags &= ~MF.Solid;
        PainShootSkull(mo, mo.Angle + Math.PI / 2);
        PainShootSkull(mo, mo.Angle + Math.PI);
        PainShootSkull(mo, mo.Angle + Math.PI * 1.5);
    }

    private void PainShootSkull(Mobj mo, double angle)
    {
        var soul = ThingDefs.ByEdNum[3006];
        int count = 0;
        foreach (var m in Mobjs) if (!m.Removed && m.Info == soul) count++;
        foreach (var m in _spawnQueue) if (m.Info == soul) count++;
        if (count > 20) return;   // too many lost souls already

        double prestep = 4 + 3 * (mo.Info.Radius + soul.Radius) / 2;
        double x = mo.X + prestep * Math.Cos(angle), y = mo.Y + prestep * Math.Sin(angle);
        var n = Spawn(soul, x, y, mo.Z + 8);
        n.Angle = angle;
        // Blocked (e.g. spawned inside a wall): the soul dies immediately.
        if (!TryMove(n, n.X, n.Y)) { DamageMobj(n, mo, mo, 10000); return; }
        n.Target = mo.Target;
        A_SkullAttack(n);
    }

    // ------------------------------------------------------------------ archvile

    /// <summary>Chase, but look for a corpse to resurrect next to the next step.</summary>
    public void A_VileChase(Mobj mo)
    {
        if (mo.MoveDir < 8)
        {
            double tx = mo.X + mo.Info.Speed * DirX[mo.MoveDir];
            double ty = mo.Y + mo.Info.Speed * DirY[mo.MoveDir];
            for (int i = 0; i < Mobjs.Count; i++)
            {
                var c = Mobjs[i];
                if (c.Removed || !c.Is(MF.Corpse) || c.Tics != -1 || c.Info.Raise == null || c.Radius <= 0) continue;
                double maxDist = c.Info.Radius + mo.Info.Radius;
                if (Math.Abs(c.X - tx) > maxDist || Math.Abs(c.Y - ty) > maxDist) continue;
                c.MomX = c.MomY = 0;
                double h = c.Height;
                c.Height = c.Info.Height;
                c.Radius = c.Info.Radius;
                bool fits = CheckPosition(c, c.X, c.Y) && _tmCeilingZ - _tmFloorZ >= c.Height;
                if (!fits) { c.Height = h; continue; }

                var oldTarget = mo.Target;
                mo.Target = c;
                A_FaceTarget(mo);
                mo.Target = oldTarget;
                SetState(mo, mo.Info.Heal);
                Sound(c, "slop");
                SetState(c, c.Info.Raise);
                c.Height = c.Info.Height;
                c.Radius = c.Info.Radius;
                c.Flags = c.Info.Flags;
                c.Health = c.Info.SpawnHealth;
                c.Target = null;
                return;
            }
        }
        A_Chase(mo);
    }

    public void A_VileTarget(Mobj mo)
    {
        if (mo.Target == null) return;
        A_FaceTarget(mo);
        var fire = Spawn(ThingDefs.VileFire, mo.Target.X, mo.Target.Y, mo.Target.Z);
        mo.Tracer = fire;
        fire.Target = mo;
        fire.Tracer = mo.Target;
        A_Fire(fire);
    }

    /// <summary>The archvile's flame sticks in front of its victim while the archvile can see it.</summary>
    public void A_Fire(Mobj fire)
    {
        var dest = fire.Tracer;
        var vile = fire.Target;
        if (dest == null || vile == null || dest.Removed) return;
        if (!CheckSight(vile, dest)) return;
        fire.X = dest.X + 24 * Math.Cos(dest.Angle);
        fire.Y = dest.Y + 24 * Math.Sin(dest.Angle);
        fire.Z = dest.Z;
        fire.Subsector = Level.PointInSubsector(fire.X, fire.Y);
    }

    public void A_VileAttack(Mobj mo)
    {
        var t = mo.Target;
        if (t == null) return;
        A_FaceTarget(mo);
        if (!CheckSight(mo, t)) return;
        Sound(mo, "barexp");
        DamageMobj(t, mo, mo, 20);
        t.MomZ = 1000.0 / Math.Max(1, t.Info.Mass);
        var fire = mo.Tracer;
        if (fire == null || fire.Removed) return;
        fire.X = t.X - 24 * Math.Cos(mo.Angle);
        fire.Y = t.Y - 24 * Math.Sin(mo.Angle);
        fire.Subsector = Level.PointInSubsector(fire.X, fire.Y);
        RadiusAttack(fire, mo, 70);
    }

    // ------------------------------------------------------------------ Keen, Icon of Sin

    public void A_KeenDie(Mobj mo)
    {
        mo.Flags &= ~MF.Solid;
        foreach (var other in Mobjs)
            if (other != mo && !other.Removed && other.Info == mo.Info && other.Health > 0) return;
        foreach (var s in TaggedSectors(666)) StartDoor(s, DoorKind.Open);
    }

    public void A_BrainAwake(Mobj mo)
    {
        _brainTargets.Clear();
        foreach (var m in Mobjs) if (m.Info.DoomEdNum == 87 && !m.Removed) _brainTargets.Add(m);
        SoundSink?.Start("bossit", null, Player.Mo.X, Player.Mo.Y);
    }

    public void A_BrainSpit(Mobj mo)
    {
        _brainEasyToggle = !_brainEasyToggle;
        if (Skill <= Skill.Easy && !_brainEasyToggle) return;
        if (_brainTargets.Count == 0) return;
        var targ = _brainTargets[_brainTargetOn++ % _brainTargets.Count];
        var cube = SpawnMissile(mo, targ, ThingDefs.SpawnShot);
        cube.Target = targ;
        double travelTics = Dist(cube, targ) / ThingDefs.SpawnShot.Speed;
        cube.ReactionTime = Math.Max(1, (int)(travelTics / 3));
        SoundSink?.Start("bospit", null, Player.Mo.X, Player.Mo.Y);
    }

    /// <summary>A spawn cube arrives: teleport fog and a random monster appear at its target.</summary>
    public void A_SpawnFly(Mobj mo)
    {
        if (--mo.ReactionTime > 0) return;
        var targ = mo.Target;
        if (targ == null) { Remove(mo); return; }
        var fog = Spawn(ThingDefs.SpawnFire, targ.X, targ.Y, targ.Z);
        Sound(fog, "telept");
        int r = P_Random();
        int ed = r < 50 ? 3001 : r < 90 ? 3002 : r < 120 ? 58 : r < 130 ? 71 : r < 160 ? 3005 : r < 162 ? 64
               : r < 172 ? 66 : r < 192 ? 68 : r < 222 ? 67 : r < 246 ? 69 : 3003;
        var m = Spawn(ThingDefs.ByEdNum[ed], targ.X, targ.Y, double.MinValue);
        if (LookForPlayers(m, true)) SetState(m, m.Info.See);
        TeleportMove(m, m.X, m.Y);
        TotalKills++;
        Remove(mo);
    }

    public void A_BrainScream(Mobj mo)
    {
        for (int i = 0; i < 24; i++)
        {
            double x = mo.X - 196 + P_Random() * 2;
            var e = Spawn(ThingDefs.BrainExplosion, x, mo.Y - 320, 128 + P_Random() * 2);
            e.MomZ = P_Random() / 256.0;
            e.Tics = Math.Max(1, e.Tics - (P_Random() & 7));
        }
        SoundSink?.Start("bosdth", null, Player.Mo.X, Player.Mo.Y);
    }
}
