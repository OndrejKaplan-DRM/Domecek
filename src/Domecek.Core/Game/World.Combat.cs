using Domecek.Map;

namespace Domecek.Game;

public sealed partial class World
{
    public Mobj LineTarget;               // set by AimLineAttack
    private readonly List<Line> _pathLines = new();
    private readonly List<(double frac, Line line, Mobj thing)> _intercepts = new();
    private const double Slope100 = 100.0 / 160.0;

    // ------------------------------------------------------------------ path traversal

    /// <summary>Lines in all blockmap cells crossed by the segment (Amanatides–Woo walk).</summary>
    private void CollectPathLines(double x1, double y1, double x2, double y2)
    {
        _pathLines.Clear();
        ValidCount++;
        double bs = Level.BlockSize;
        double fx = (x1 - Level.BlockOriginX) / bs, fy = (y1 - Level.BlockOriginY) / bs;
        double tx = (x2 - Level.BlockOriginX) / bs, ty = (y2 - Level.BlockOriginY) / bs;
        int cx = (int)Math.Floor(fx), cy = (int)Math.Floor(fy);
        int ex = (int)Math.Floor(tx), ey = (int)Math.Floor(ty);
        double dx = tx - fx, dy = ty - fy;
        int stepX = Math.Sign(dx), stepY = Math.Sign(dy);
        double tMaxX = dx == 0 ? double.MaxValue : ((stepX > 0 ? cx + 1 - fx : fx - cx) / Math.Abs(dx));
        double tMaxY = dy == 0 ? double.MaxValue : ((stepY > 0 ? cy + 1 - fy : fy - cy) / Math.Abs(dy));
        double tDX = dx == 0 ? double.MaxValue : 1 / Math.Abs(dx);
        double tDY = dy == 0 ? double.MaxValue : 1 / Math.Abs(dy);
        AddBlock(cx, cy);
        for (int n = Math.Abs(ex - cx) + Math.Abs(ey - cy); n > 0; n--)
        {
            if (Math.Abs(tMaxX - tMaxY) < 1e-9)
            {
                // Passing exactly through a block corner: include both neighbours.
                AddBlock(cx + stepX, cy);
                AddBlock(cx, cy + stepY);
            }
            if (tMaxX < tMaxY) { tMaxX += tDX; cx += stepX; }
            else { tMaxY += tDY; cy += stepY; }
            AddBlock(cx, cy);
        }
    }

    private void AddBlock(int bx, int by)
    {
        if (bx < 0 || by < 0 || bx >= Level.BlockWidth || by >= Level.BlockHeight) return;
        foreach (int li in Level.BlockLines[by * Level.BlockWidth + bx])
        {
            var l = Level.Lines[li];
            if (l.ValidCount == ValidCount) continue;
            l.ValidCount = ValidCount;
            _pathLines.Add(l);
        }
    }

    /// <summary>Fraction along (x1,y1)-(x2,y2) where it crosses the line, or -1.</summary>
    private static double Intersect(double x1, double y1, double x2, double y2, Line l)
    {
        double dx = x2 - x1, dy = y2 - y1;
        double den = dx * l.Dy - dy * l.Dx;
        if (Math.Abs(den) < 1e-9) return -1;
        double ox = l.V1.X - x1, oy = l.V1.Y - y1;
        double t = (ox * l.Dy - oy * l.Dx) / den;
        double u = (ox * dy - oy * dx) / den;
        if (t < 0 || t > 1 || u < 0 || u > 1) return -1;
        return t;
    }

    // ------------------------------------------------------------------ sight

    public bool CheckSight(Mobj a, Mobj b)
    {
        if (Level.Rejected(a.Sector, b.Sector)) return false;
        double eye = a.Z + a.Height - a.Height / 4;
        double dist = Dist(a, b);
        if (dist < 1) return true;
        double top = (b.Z + b.Height - eye) / dist;
        double bottom = (b.Z - eye) / dist;
        CollectPathLines(a.X, a.Y, b.X, b.Y);
        foreach (var l in _pathLines)
        {
            double f = Intersect(a.X, a.Y, b.X, b.Y, l);
            if (f < 0) continue;
            if (l.BackSector == null) return false;
            var fs = l.FrontSector; var bs = l.BackSector;
            if (fs.FloorHeight == bs.FloorHeight && fs.CeilingHeight == bs.CeilingHeight) continue;
            LineOpening(l, out double ot, out double ob, out _);
            if (ob >= ot) return false;
            double d = f * dist;
            if (d < 1) continue;
            if (fs.FloorHeight != bs.FloorHeight) bottom = Math.Max(bottom, (ob - eye) / d);
            if (fs.CeilingHeight != bs.CeilingHeight) top = Math.Min(top, (ot - eye) / d);
            if (top <= bottom) return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ hitscan

    private void BuildIntercepts(Mobj t1, double x2, double y2)
    {
        _intercepts.Clear();
        CollectPathLines(t1.X, t1.Y, x2, y2);
        foreach (var l in _pathLines)
        {
            double f = Intersect(t1.X, t1.Y, x2, y2, l);
            if (f >= 0) _intercepts.Add((f, l, null));
        }
        double dx = x2 - t1.X, dy = y2 - t1.Y;
        double len2 = dx * dx + dy * dy;
        foreach (var th in Mobjs)
        {
            if (th == t1 || th.Removed || !th.Is(MF.Shootable)) continue;
            // Closest approach of the ray to the thing's centre.
            double t = ((th.X - t1.X) * dx + (th.Y - t1.Y) * dy) / len2;
            if (t < 0 || t > 1) continue;
            double px = t1.X + dx * t - th.X, py = t1.Y + dy * t - th.Y;
            if (px * px + py * py > th.Radius * th.Radius) continue;
            double back = Math.Sqrt(Math.Max(0, th.Radius * th.Radius - px * px - py * py)) / Math.Sqrt(len2);
            _intercepts.Add((Math.Max(0, t - back), null, th));
        }
        _intercepts.Sort((a, b) => a.frac.CompareTo(b.frac));
    }

    /// <summary>Returns the vertical slope to the first shootable target along the angle; sets LineTarget.</summary>
    public double AimLineAttack(Mobj t1, double angle, double distance) => AimLineAttack(t1, angle, distance, Slope100, -Slope100);

    /// <summary>Height shots start from: the eyes for the player, Doom's chest height for monsters.</summary>
    public double ShootZ(Mobj t1) => t1.Player != null ? t1.Z + Math.Max(8, t1.Player.ViewHeight - 4) : t1.Z + t1.Height / 2 + 8;

    public double AimLineAttack(Mobj t1, double angle, double distance, double top, double bottom)
    {
        double x2 = t1.X + Math.Cos(angle) * distance, y2 = t1.Y + Math.Sin(angle) * distance;
        double shootZ = ShootZ(t1);
        LineTarget = null;
        BuildIntercepts(t1, x2, y2);
        foreach (var (frac, line, th) in _intercepts)
        {
            double dist = frac * distance;
            if (line != null)
            {
                if (line.BackSector == null) return 0;
                LineOpening(line, out double ot, out double ob, out _);
                if (ob >= ot) return 0;
                if (dist < 1) continue;
                if (line.FrontSector.FloorHeight != line.BackSector.FloorHeight) bottom = Math.Max(bottom, (ob - shootZ) / dist);
                if (line.FrontSector.CeilingHeight != line.BackSector.CeilingHeight) top = Math.Min(top, (ot - shootZ) / dist);
                if (top <= bottom) return 0;
                continue;
            }
            if (dist < 1) dist = 1;
            double thTop = (th.Z + th.Height - shootZ) / dist;
            if (thTop < bottom) continue;
            double thBottom = (th.Z - shootZ) / dist;
            if (thBottom > top) continue;
            thTop = Math.Min(thTop, top);
            thBottom = Math.Max(thBottom, bottom);
            LineTarget = th;
            return (thTop + thBottom) / 2;
        }
        return 0;
    }

    public void LineAttack(Mobj t1, double angle, double distance, double slope, int damage)
    {
        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        double x2 = t1.X + cos * distance, y2 = t1.Y + sin * distance;
        double shootZ = ShootZ(t1);
        BuildIntercepts(t1, x2, y2);
        foreach (var (frac, line, th) in _intercepts)
        {
            double dist = frac * distance;
            if (line != null)
            {
                if (line.Special != 0) ShootSpecialLine(t1, line);
                double z = shootZ + slope * dist;
                bool hit = line.BackSector == null;
                if (!hit)
                {
                    var fs = line.FrontSector; var bs = line.BackSector;
                    if (fs.FloorHeight != bs.FloorHeight && z < Math.Max(fs.FloorHeight, bs.FloorHeight)) hit = true;
                    if (fs.CeilingHeight != bs.CeilingHeight && z > Math.Min(fs.CeilingHeight, bs.CeilingHeight)) hit = true;
                }
                if (!hit) continue;
                // Hit a wall: back off a little and puff (but not on the sky).
                double hd = Math.Max(0, dist - 4);
                double hz = shootZ + slope * hd;
                var front = line.PointSide(t1.X, t1.Y) == 0 ? line.FrontSector : (line.BackSector ?? line.FrontSector);
                if (front.CeilingPic == Textures.SkyFlat && hz > front.CeilingHeight) return;
                if (line.BackSector != null && line.BackSector.CeilingPic == Textures.SkyFlat && line.FrontSector.CeilingPic == Textures.SkyFlat && hz > Math.Min(line.FrontSector.CeilingHeight, line.BackSector.CeilingHeight)) return;
                SpawnPuff(t1.X + cos * hd, t1.Y + sin * hd, hz, distance);
                return;
            }
            if (dist < 1) dist = 1;
            double thTop = (th.Z + th.Height - shootZ) / dist;
            double thBottom = (th.Z - shootZ) / dist;
            if (slope > thTop || slope < thBottom) continue;
            double d2 = Math.Max(0, dist - 10);
            double hx = t1.X + cos * d2, hy = t1.Y + sin * d2, hz2 = shootZ + slope * d2;
            if (th.Is(MF.NoBlood)) SpawnPuff(hx, hy, hz2, distance);
            else SpawnBlood(hx, hy, hz2, damage);
            if (damage > 0) DamageMobj(th, t1, t1, damage);
            return;
        }
    }

    public void SpawnPuff(double x, double y, double z, double range)
    {
        z += (P_Random() - P_Random()) / 64.0;
        var p = Spawn(ThingDefs.Puff, x, y, z);
        p.MomZ = 1;
        p.Tics = Math.Max(1, p.Tics - (P_Random() & 3));
        if (range <= MeleeRange + 1) SetState(p, p.State.Next.Next);
    }

    public void SpawnBlood(double x, double y, double z, int damage)
    {
        z += (P_Random() - P_Random()) / 64.0;
        var b = Spawn(ThingDefs.Blood, x, y, z);
        b.MomZ = 2;
        b.Tics = Math.Max(1, b.Tics - (P_Random() & 3));
        if (damage <= 12 && damage >= 9) SetState(b, b.State.Next);
        else if (damage < 9) SetState(b, b.State.Next.Next);
    }

    // ------------------------------------------------------------------ damage

    public void DamageMobj(Mobj target, Mobj inflictor, Mobj source, int damage)
    {
        if (!target.Is(MF.Shootable) || target.Health <= 0) return;
        if (target.Is(MF.SkullFly)) target.MomX = target.MomY = target.MomZ = 0;
        var p = target.Player;
        if (p != null && Skill == Skill.Baby) damage >>= 1;

        if (inflictor != null && !target.Is(MF.NoClip) &&
            (source?.Player == null || source.Player.ReadyWeapon != WeaponType.Chainsaw))
        {
            double ang = PointToAngle(inflictor.X, inflictor.Y, target.X, target.Y);
            double thrust = damage * 12.5 / Math.Max(1, target.Info.Mass);
            if (damage < 40 && damage > target.Health && target.Z - inflictor.Z > 64 && (P_Random() & 1) != 0)
            {
                ang += Math.PI;
                thrust *= 4;
            }
            target.MomX += thrust * Math.Cos(ang);
            target.MomY += thrust * Math.Sin(ang);
        }

        if (p != null)
        {
            if ((p.God || p.Powers[(int)PowerType.Invulnerability] > 0) && damage < 1000) return;
            if (p.ArmorType != 0)
            {
                int saved = p.ArmorType == 1 ? damage / 3 : damage / 2;
                if (p.Armor <= saved) { saved = p.Armor; p.ArmorType = 0; }
                p.Armor -= saved;
                damage -= saved;
            }
            p.Health = Math.Max(0, p.Health - damage);
            p.Attacker = source;
            p.DamageCount = Math.Min(100, p.DamageCount + damage);
        }

        target.Health -= damage;
        if (target.Health <= 0) { KillMobj(source, target); return; }

        if (P_Random() < target.Info.PainChance && !target.Is(MF.SkullFly) && target.Info.Pain != null)
        {
            target.Flags |= MF.JustHit;
            SetState(target, target.Info.Pain);
        }
        target.ReactionTime = 0;
        if (target.Threshold == 0 && source != null && source != target && target.Player == null)
        {
            target.Target = source;
            target.Threshold = 100;
            if (target.State == target.Info.Spawn && target.Info.See != null)
            {
                SetState(target, target.Info.See);
                if (SmartAI && target.Target?.Player != null) { AssignSlot(target); AlertAllies(target, target.Target); }
            }
        }
    }

    public void KillMobj(Mobj source, Mobj target)
    {
        target.Flags &= ~(MF.Shootable | MF.Float | MF.SkullFly);
        if (target.Info != ThingDefs.Rocket) target.Flags &= ~MF.NoGravity;
        target.Flags |= MF.Corpse | MF.Dropoff;
        target.Height /= 4;

        if (target.Is(MF.CountKill)) Player.KillCount++;
        if (target.Player != null)
        {
            target.Flags &= ~MF.Solid;
            target.Player.Status = PlayerStatus.Dead;
            DropWeapon(target.Player);
        }

        State st = target.Health < -target.Info.SpawnHealth && target.Info.XDeath != null ? target.Info.XDeath : target.Info.Death;
        if (st == null) { Remove(target); return; }
        if (!SetState(target, st)) return;
        target.Tics = Math.Max(1, target.Tics - (P_Random() & 3));

        if (target.Info.DropItem != null)
        {
            var mo = Spawn(target.Info.DropItem, target.X, target.Y, double.MinValue);
            mo.Flags |= MF.Dropped;
        }
    }

    public void RadiusAttack(Mobj spot, Mobj source, int damage)
    {
        double reach = damage + 32;
        for (int i = 0; i < Mobjs.Count; i++)
        {
            var th = Mobjs[i];
            if (th.Removed || !th.Is(MF.Shootable)) continue;
            if (th.Info.Name is "Cyberdemon" or "SpiderMastermind") continue;
            double dx = Math.Abs(th.X - spot.X), dy = Math.Abs(th.Y - spot.Y);
            if (dx > reach || dy > reach) continue;
            double dist = Math.Max(dx, dy) - th.Radius;
            if (dist < 0) dist = 0;
            if (dist >= damage) continue;
            if (CheckSight(th, spot)) DamageMobj(th, spot, source, damage - (int)dist);
        }
    }

    // ------------------------------------------------------------------ missiles

    public Mobj SpawnMissile(Mobj source, Mobj dest, MobjInfo info)
    {
        var th = Spawn(info, source.X, source.Y, source.Z + 32);
        Sound(th, info.SeeSound);
        th.Target = source;
        double an = PointToAngle(source.X, source.Y, dest.X, dest.Y);
        if (dest.Is(MF.Shadow)) an += (P_Random() - P_Random()) * (Math.PI * 2 / 4096.0);
        th.Angle = an;
        th.MomX = info.Speed * Math.Cos(an);
        th.MomY = info.Speed * Math.Sin(an);
        double dist = Math.Max(1, ApproxDist(dest.X - source.X, dest.Y - source.Y) / info.Speed);
        th.MomZ = (dest.Z - source.Z) / dist;
        CheckMissileSpawn(th);
        return th;
    }

    public Mobj SpawnPlayerMissile(Mobj source, MobjInfo info)
    {
        double an = source.Angle;
        double slope;
        if (source.Player != null)
        {
            slope = PlayerAimSlope(source, 16 * 64, out double nudge);
            an += nudge;
        }
        else
        {
            slope = AimLineAttack(source, an, 16 * 64);
            if (LineTarget == null) slope = 0;
        }
        double z = source.Player != null ? ShootZ(source) - 8 : source.Z + 32;
        var th = Spawn(info, source.X, source.Y, z);
        Sound(th, info.SeeSound);
        th.Target = source;
        th.Angle = an;
        // Keep the missile's speed when it is fired up or down.
        double k = 1 / Math.Sqrt(1 + slope * slope);
        th.MomX = info.Speed * k * Math.Cos(an);
        th.MomY = info.Speed * k * Math.Sin(an);
        th.MomZ = info.Speed * k * slope;
        CheckMissileSpawn(th);
        return th;
    }

    private void CheckMissileSpawn(Mobj th)
    {
        th.Tics = Math.Max(1, th.Tics - (P_Random() & 3));
        // Move a little forward so an angle can be computed if it explodes immediately.
        th.X += th.MomX / 2; th.Y += th.MomY / 2; th.Z += th.MomZ / 2;
        th.Subsector = Level.PointInSubsector(th.X, th.Y);
        if (!TryMove(th, th.X, th.Y)) ExplodeMissile(th);
    }

    public void ExplodeMissile(Mobj mo)
    {
        if (mo.Removed || !mo.Is(MF.Missile)) return;
        mo.MomX = mo.MomY = mo.MomZ = 0;
        mo.Flags &= ~MF.Missile;
        if (!SetState(mo, mo.Info.Death)) return;
        mo.Tics = Math.Max(1, mo.Tics - (P_Random() & 3));
        Sound(mo, mo.Info.DeathSound);
    }
}
