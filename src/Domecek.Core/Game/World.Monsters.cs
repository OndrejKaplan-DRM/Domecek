using Domecek.Map;

namespace Domecek.Game;

/// <summary>Monster behaviour: looking, chasing in 8 directions, attacks.</summary>
public sealed partial class World
{
    private const int DirNone = 8;
    private static readonly double[] DirX = { 1, 0.70710678, 0, -0.70710678, -1, -0.70710678, 0, 0.70710678 };
    private static readonly double[] DirY = { 0, 0.70710678, 1, 0.70710678, 0, -0.70710678, -1, -0.70710678 };
    private const double Ang45 = Math.PI / 4;

    // ------------------------------------------------------------------ noise

    /// <summary>A shot alerts monsters in all sectors connected by open lines (max one sound-block line).</summary>
    public void NoiseAlert(Mobj emitter)
    {
        ValidCount++;
        RecursiveSound(emitter.Sector, 0, emitter);
    }

    private void RecursiveSound(Sector sec, int soundBlocks, Mobj emitter)
    {
        if (sec.ValidCount == ValidCount && sec.SoundTraversed <= soundBlocks + 1) return;
        sec.ValidCount = ValidCount;
        sec.SoundTraversed = soundBlocks + 1;
        sec.SoundTarget = emitter;
        foreach (var l in sec.Lines)
        {
            if (l.BackSector == null) continue;
            LineOpening(l, out double top, out double bottom, out _);
            if (top - bottom <= 0) continue;   // closed door
            var other = l.FrontSector == sec ? l.BackSector : l.FrontSector;
            if ((l.Flags & LineFlags.SoundBlock) != 0)
            {
                if (soundBlocks == 0) RecursiveSound(other, 1, emitter);
            }
            else RecursiveSound(other, soundBlocks, emitter);
        }
    }

    // ------------------------------------------------------------------ looking

    private bool LookForPlayers(Mobj mo, bool allAround)
    {
        var p = Player;
        if (p.Mo == null || p.Health <= 0) return false;
        if (!CheckSight(mo, p.Mo)) return false;
        if (!allAround)
        {
            double an = AngleDiff(PointToAngle(mo.X, mo.Y, p.Mo.X, p.Mo.Y), mo.Angle);
            if (Math.Abs(an) > Math.PI / 2 && Dist(mo, p.Mo) > MeleeRange) return false;
        }
        mo.Target = p.Mo;
        return true;
    }

    public void A_Look(Mobj mo)
    {
        mo.Threshold = 0;
        var targ = mo.Sector.SoundTarget;
        bool found = false;
        if (targ != null && targ.Is(MF.Shootable))
        {
            mo.Target = targ;
            if (!mo.Is(MF.Ambush) || CheckSight(mo, targ)) found = true;
        }
        if (!found && !LookForPlayers(mo, false)) return;

        string see = mo.Info.SeeSound;
        if (!string.IsNullOrEmpty(see))
        {
            see = Variant(see);
            bool boss = mo.Info.Name is "Cyberdemon" or "SpiderMastermind";
            if (boss) SoundSink?.Start(see, null, Player.Mo.X, Player.Mo.Y); else Sound(mo, see);
        }
        SetState(mo, mo.Info.See);
        if (SmartAI && mo.Target?.Player != null) { AssignSlot(mo); AlertAllies(mo, mo.Target); }
    }

    // ------------------------------------------------------------------ chasing

    public void A_Chase(Mobj mo)
    {
        if (mo.ReactionTime > 0) mo.ReactionTime--;
        if (mo.Threshold > 0)
        {
            if (mo.Target == null || mo.Target.Health <= 0) mo.Threshold = 0;
            else mo.Threshold--;
        }

        if (mo.MoveDir < 8)
        {
            mo.Angle = Math.Round(mo.Angle / Ang45) * Ang45;
            double delta = AngleDiff(mo.Angle, mo.MoveDir * Ang45);
            if (delta > 0.01) mo.Angle -= Ang45;
            else if (delta < -0.01) mo.Angle += Ang45;
        }

        if (mo.Target == null || !mo.Target.Is(MF.Shootable))
        {
            if (LookForPlayers(mo, true)) return;
            SetState(mo, mo.Info.Spawn);
            return;
        }

        // Seeing a rocket coming matters more than firing back.
        if (SmartAI && Tactics >= 3)
        {
            if (mo.DodgeTics > 0) mo.DodgeTics--;
            else if (TryDodge(mo)) return;
        }

        if (mo.Is(MF.JustAttacked))
        {
            mo.Flags &= ~MF.JustAttacked;
            if (SmartAI && Tactics >= 2) SmartAfterAttack(mo);
            else if (Skill != Skill.Nightmare) NewChaseDir(mo);
            return;
        }

        if (mo.Info.Melee != null && CheckMeleeRange(mo))
        {
            Sound(mo, mo.Info.AttackSound);
            SetState(mo, mo.Info.Melee);
            return;
        }

        if (mo.Info.Missile != null && !(Skill < Skill.Nightmare && mo.MoveCount > 0))
        {
            if (CheckMissileRange(mo))
            {
                SetState(mo, mo.Info.Missile);
                mo.Flags |= MF.JustAttacked;
                return;
            }
        }

        if (SmartAI) SmartChaseMove(mo);
        else if (--mo.MoveCount < 0 || !MonsterMove(mo)) NewChaseDir(mo);

        if (!string.IsNullOrEmpty(mo.Info.ActiveSound) && P_Random() < 3) Sound(mo, mo.Info.ActiveSound);
    }

    private bool CheckMeleeRange(Mobj mo)
    {
        var t = mo.Target;
        if (t == null) return false;
        if (Dist(mo, t) >= MeleeRange - 20 + t.Radius) return false;
        return CheckSight(mo, t);
    }

    private bool CheckMissileRange(Mobj mo)
    {
        if (!CheckSight(mo, mo.Target)) return false;
        mo.SawTarget = true; mo.SightTic = LevelTime;
        // Hold fire rather than shoot a friend in the back (they will strafe to a clear line).
        if (SmartAI && Tactics >= 2 && AllyInLineOfFire(mo)) { mo.MoveCount = 0; return false; }
        if (mo.Is(MF.JustHit)) { mo.Flags &= ~MF.JustHit; return true; }
        if (mo.ReactionTime > 0) return false;
        double dist = ApproxDist(mo.X - mo.Target.X, mo.Y - mo.Target.Y) - 64;
        if (mo.Info.Melee == null) dist -= 128;
        string n = mo.Info.Name;
        if (n is "LostSoul" or "Cyberdemon" or "SpiderMastermind") dist /= 2;
        if (dist > 200) dist = 200;
        if (n == "Cyberdemon" && dist > 160) dist = 160;
        return P_Random() >= dist;
    }

    private bool MonsterMove(Mobj mo)
    {
        if (mo.MoveDir == DirNone) return false;
        double tx = mo.X + mo.Info.Speed * DirX[mo.MoveDir];
        double ty = mo.Y + mo.Info.Speed * DirY[mo.MoveDir];
        if (!TryMove(mo, tx, ty))
        {
            if (mo.Is(MF.Float) && FloatOk)
            {
                mo.Z += mo.Z < _tmFloorZ ? FloatSpeed : -FloatSpeed;
                mo.Flags |= MF.InFloat;
                return true;
            }
            if (_specHit.Count == 0) return false;
            mo.MoveDir = DirNone;
            bool good = false;
            foreach (var ld in _specHit.ToArray())
                if (UseSpecialLine(mo, ld, 0)) good = true;
            return good;
        }
        mo.Flags &= ~MF.InFloat;
        if (!mo.Is(MF.Float)) mo.Z = mo.FloorZ;
        return true;
    }

    private bool TryWalk(Mobj mo)
    {
        if (!MonsterMove(mo)) return false;
        mo.MoveCount = P_Random() & 15;
        return true;
    }

    private void NewChaseDir(Mobj mo)
    {
        if (mo.Target == null) return;
        int olddir = mo.MoveDir;
        int turnaround = olddir == DirNone ? DirNone : (olddir + 4) % 8;
        double dx = mo.Target.X - mo.X, dy = mo.Target.Y - mo.Y;
        int d1 = dx > 10 ? 0 : dx < -10 ? 4 : DirNone;
        int d2 = dy < -10 ? 6 : dy > 10 ? 2 : DirNone;

        if (d1 != DirNone && d2 != DirNone)
        {
            int[] diags = { 3, 1, 5, 7 };
            mo.MoveDir = diags[((dy < 0) ? 2 : 0) + (dx > 0 ? 1 : 0)];
            if (mo.MoveDir != turnaround && TryWalk(mo)) return;
        }
        if (P_Random() > 200 || Math.Abs(dy) > Math.Abs(dx)) (d1, d2) = (d2, d1);
        if (d1 == turnaround) d1 = DirNone;
        if (d2 == turnaround) d2 = DirNone;
        if (d1 != DirNone) { mo.MoveDir = d1; if (TryWalk(mo)) return; }
        if (d2 != DirNone) { mo.MoveDir = d2; if (TryWalk(mo)) return; }
        if (olddir != DirNone) { mo.MoveDir = olddir; if (TryWalk(mo)) return; }
        if ((P_Random() & 1) != 0)
        {
            for (int t = 0; t <= 7; t++)
                if (t != turnaround) { mo.MoveDir = t; if (TryWalk(mo)) return; }
        }
        else
        {
            for (int t = 7; t >= 0; t--)
                if (t != turnaround) { mo.MoveDir = t; if (TryWalk(mo)) return; }
        }
        if (turnaround != DirNone) { mo.MoveDir = turnaround; if (TryWalk(mo)) return; }
        mo.MoveDir = DirNone;
    }

    // ------------------------------------------------------------------ attacks

    public void A_FaceTarget(Mobj mo)
    {
        if (mo.Target == null) return;
        mo.Flags &= ~MF.Ambush;
        mo.Angle = PointToAngle(mo.X, mo.Y, mo.Target.X, mo.Target.Y);
        if (mo.Target.Is(MF.Shadow)) mo.Angle += (P_Random() - P_Random()) * (Math.PI * 2 / 2048.0);
    }

    private const double SpreadUnit = Math.PI * 2 / 4096.0;   // Doom's (P_Random()-P_Random())<<20

    public void A_PosAttack(Mobj mo)
    {
        if (mo.Target == null) return;
        A_FaceTarget(mo);
        double an = mo.Angle;
        double slope = AimLineAttack(mo, an, MissileRange);
        Sound(mo, "pistol");
        an += (P_Random() - P_Random()) * SpreadUnit;
        LineAttack(mo, an, MissileRange, slope, (P_Random() % 5 + 1) * 3);
    }

    public void A_SPosAttack(Mobj mo)
    {
        if (mo.Target == null) return;
        Sound(mo, "shotgn");
        A_FaceTarget(mo);
        double ban = mo.Angle;
        double slope = AimLineAttack(mo, ban, MissileRange);
        for (int i = 0; i < 3; i++)
        {
            double an = ban + (P_Random() - P_Random()) * SpreadUnit;
            LineAttack(mo, an, MissileRange, slope, (P_Random() % 5 + 1) * 3);
        }
    }

    public void A_TroopAttack(Mobj mo)
    {
        if (mo.Target == null) return;
        A_FaceTarget(mo);
        if (CheckMeleeRange(mo))
        {
            Sound(mo, "claw");
            DamageMobj(mo.Target, mo, mo, (P_Random() % 8 + 1) * 3);
            return;
        }
        SpawnMissile(mo, mo.Target, ThingDefs.TroopShot);
    }

    public void A_SargAttack(Mobj mo)
    {
        if (mo.Target == null) return;
        A_FaceTarget(mo);
        if (CheckMeleeRange(mo)) DamageMobj(mo.Target, mo, mo, (P_Random() % 10 + 1) * 4);
    }

    public void A_HeadAttack(Mobj mo)
    {
        if (mo.Target == null) return;
        A_FaceTarget(mo);
        if (CheckMeleeRange(mo)) { DamageMobj(mo.Target, mo, mo, (P_Random() % 6 + 1) * 10); return; }
        SpawnMissile(mo, mo.Target, ThingDefs.HeadShot);
    }

    public void A_BruisAttack(Mobj mo)
    {
        if (mo.Target == null) return;
        if (CheckMeleeRange(mo))
        {
            Sound(mo, "claw");
            DamageMobj(mo.Target, mo, mo, (P_Random() % 8 + 1) * 10);
            return;
        }
        SpawnMissile(mo, mo.Target, ThingDefs.BruiserShot);
    }

    public void A_SkullAttack(Mobj mo)
    {
        if (mo.Target == null) return;
        var dest = mo.Target;
        mo.Flags |= MF.SkullFly;
        Sound(mo, mo.Info.AttackSound);
        A_FaceTarget(mo);
        const double skullSpeed = 20;
        mo.MomX = skullSpeed * Math.Cos(mo.Angle);
        mo.MomY = skullSpeed * Math.Sin(mo.Angle);
        double dist = Math.Max(1, ApproxDist(dest.X - mo.X, dest.Y - mo.Y) / skullSpeed);
        mo.MomZ = (dest.Z + dest.Height / 2 - mo.Z) / dist;
    }

    public void A_CyberAttack(Mobj mo)
    {
        if (mo.Target == null) return;
        A_FaceTarget(mo);
        SpawnMissile(mo, mo.Target, ThingDefs.Rocket);
    }

    public void A_SpidRefire(Mobj mo)
    {
        A_FaceTarget(mo);
        if (P_Random() < 10) return;
        if (mo.Target == null || mo.Target.Health <= 0 || !CheckSight(mo, mo.Target)) SetState(mo, mo.Info.See);
    }

    public void A_Pain(Mobj mo) => Sound(mo, mo.Info.PainSound);

    public void A_Scream(Mobj mo)
    {
        string s = mo.Info.DeathSound;
        if (string.IsNullOrEmpty(s)) return;
        s = Variant(s);
        if (mo.Info.Name is "Cyberdemon" or "SpiderMastermind") SoundSink?.Start(s, null, Player.Mo.X, Player.Mo.Y);
        else Sound(mo, s);
    }

    public void A_PlayerScream(Mobj mo) => Sound(mo, mo.Health < -50 ? "pdiehi" : "pldeth");

    public void A_Explode(Mobj mo) => RadiusAttack(mo, mo.Target, 128);

    public void A_BFGSpray(Mobj mo)
    {
        var src = mo.Target;
        if (src == null) return;
        for (int i = 0; i < 40; i++)
        {
            double an = mo.Angle - Math.PI / 4 + Math.PI / 2 / 40 * i;
            AimLineAttack(src, an, 16 * 64);
            if (LineTarget == null) continue;
            var t = LineTarget;
            Spawn(ThingDefs.BfgExtra, t.X, t.Y, t.Z + t.Height / 4);
            int damage = 0;
            for (int j = 0; j < 15; j++) damage += (P_Random() & 7) + 1;
            DamageMobj(t, src, src, damage);
        }
    }

    /// <summary>Episode boss maps: when the last boss of a kind dies, trigger the map event.</summary>
    public void A_BossDeath(Mobj mo)
    {
        string map = Level.Name;
        string type = mo.Info.Name;
        bool relevant = (map, type) switch
        {
            ("E1M8", "Baron") => true,
            ("E2M8", "Cyberdemon") => true,
            ("E3M8", "SpiderMastermind") => true,
            ("E4M6", "Cyberdemon") => true,
            ("E4M8", "SpiderMastermind") => true,
            ("MAP07", "Mancubus") => true,
            ("MAP07", "Arachnotron") => true,
            _ => false,
        };
        if (!relevant || Player.Health <= 0) return;
        foreach (var other in Mobjs)
            if (other != mo && !other.Removed && other.Info == mo.Info && other.Health > 0) return;

        if (map == "MAP07")
        {
            if (type == "Mancubus") foreach (var s in TaggedSectors(666)) StartFloor(s, FloorKind.LowerFloorToLowest);
            else foreach (var s in TaggedSectors(667)) StartFloor(s, FloorKind.RaiseToTexture);
            return;
        }
        switch (map)
        {
            case "E1M8":
            case "E4M8":
                foreach (var s in TaggedSectors(666)) StartFloor(s, FloorKind.LowerFloorToLowest);
                break;
            case "E4M6":
                foreach (var s in TaggedSectors(666)) StartDoor(s, DoorKind.BlazeOpen);
                break;
            default:
                ExitRequested = true;
                break;
        }
    }
}
