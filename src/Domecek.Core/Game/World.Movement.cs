using Domecek.Map;

namespace Domecek.Game;

public sealed partial class World
{
    // Results of the last CheckPosition call.
    private double _tmFloorZ, _tmCeilingZ, _tmDropoffZ;
    private Line _tmCeilingLine, _tmBlockLine;
    private Mobj _tmBlockThing;
    private readonly List<Line> _specHit = new();
    private readonly List<Line> _lineBuf = new();
    public bool FloatOk;
    private bool _heightsOnly;

    /// <summary>Is (x,y) free for mo? Fills the _tm* fields. Also handles touching items and missile hits.</summary>
    public bool CheckPosition(Mobj mo, double x, double y)
    {
        double r = mo.Radius;
        double bl = x - r, br = x + r, bb = y - r, bt = y + r;
        var ss = Level.PointInSubsector(x, y);
        _tmFloorZ = _tmDropoffZ = ss.Sector.FloorHeight;
        _tmCeilingZ = ss.Sector.CeilingHeight;
        _tmCeilingLine = null; _tmBlockLine = null; _tmBlockThing = null;
        _specHit.Clear();

        if (mo.Is(MF.NoClip)) return true;

        // Things
        if (!_heightsOnly && (!mo.Is(MF.NoBlockmap) || mo.Is(MF.Missile)))
        {
            for (int i = 0; i < Mobjs.Count; i++)
            {
                var th = Mobjs[i];
                if (th == mo || th.Removed) continue;
                if ((th.Flags & (MF.Solid | MF.Special | MF.Shootable)) == 0) continue;
                double bd = th.Radius + r;
                if (Math.Abs(th.X - x) >= bd || Math.Abs(th.Y - y) >= bd) continue;
                if (!CheckThing(mo, th)) { _tmBlockThing = th; return false; }
                if (mo.Removed) return false;
            }
        }

        // Lines
        ValidCount++;
        _lineBuf.Clear();
        Level.LinesInBox(bl, bb, br, bt, _lineBuf, ValidCount);
        foreach (var ld in _lineBuf)
        {
            if (br <= ld.MinX || bl >= ld.MaxX || bt <= ld.MinY || bb >= ld.MaxY) continue;
            if (BoxOnLineSide(bl, br, bb, bt, ld) != -1) continue;
            if (ld.BackSector == null) { _tmBlockLine = ld; return false; }
            if (!mo.Is(MF.Missile))
            {
                if ((ld.Flags & LineFlags.Blocking) != 0) { _tmBlockLine = ld; return false; }
                if (mo.Player == null && (ld.Flags & LineFlags.BlockMonsters) != 0) { _tmBlockLine = ld; return false; }
            }
            LineOpening(ld, out double top, out double bottom, out double low);
            if (top < _tmCeilingZ) { _tmCeilingZ = top; _tmCeilingLine = ld; }
            if (bottom > _tmFloorZ) _tmFloorZ = bottom;
            if (low < _tmDropoffZ) _tmDropoffZ = low;
            if (ld.Special != 0) _specHit.Add(ld);
        }
        return true;
    }

    public static void LineOpening(Line ld, out double top, out double bottom, out double lowFloor)
    {
        var f = ld.FrontSector; var b = ld.BackSector;
        top = Math.Min(f.CeilingHeight, b.CeilingHeight);
        if (f.FloorHeight > b.FloorHeight) { bottom = f.FloorHeight; lowFloor = b.FloorHeight; }
        else { bottom = b.FloorHeight; lowFloor = f.FloorHeight; }
    }

    /// <summary>-1 if the box crosses the line, otherwise the side the whole box is on.</summary>
    public static int BoxOnLineSide(double l, double r, double b, double t, Line ld)
    {
        int s0 = ld.PointSide(l, t), s1 = ld.PointSide(r, t), s2 = ld.PointSide(l, b), s3 = ld.PointSide(r, b);
        return s0 == s1 && s1 == s2 && s2 == s3 ? s0 : -1;
    }

    private bool CheckThing(Mobj mo, Mobj th)
    {
        // Charging lost soul slams into things.
        if (mo.Is(MF.SkullFly))
        {
            int dmg = (P_Random() % 8 + 1) * mo.Info.Damage;
            DamageMobj(th, mo, mo, dmg);
            mo.Flags &= ~MF.SkullFly;
            mo.MomX = mo.MomY = mo.MomZ = 0;
            SetState(mo, mo.Info.Spawn);
            return false;
        }
        if (mo.Is(MF.Missile))
        {
            if (mo.Z > th.Z + th.Height) return true;
            if (mo.Z + mo.Height < th.Z) return true;
            if (mo.Target != null && (mo.Target.Info == th.Info || (mo.Target.Info.Species != null && mo.Target.Info.Species == th.Info.Species)))
            {
                if (th == mo.Target) return true;
                if (th.Player == null) return false;   // same species: explode, no damage
            }
            if (!th.Is(MF.Shootable)) return !th.Is(MF.Solid);
            int dmg = (P_Random() % 8 + 1) * mo.Info.Damage;
            DamageMobj(th, mo, mo.Target, dmg);
            return false;
        }
        if (th.Is(MF.Special))
        {
            bool solid = th.Is(MF.Solid);
            if (mo.Is(MF.Pickup))
            {
                double dz = th.Z - mo.Z;
                if (dz <= mo.Height && dz >= -8) TouchSpecialThing(th, mo);
            }
            return !solid;
        }
        return !th.Is(MF.Solid);
    }

    /// <summary>Attempt to move to (x,y). Crossing special lines triggers them.</summary>
    public bool TryMove(Mobj mo, double x, double y)
    {
        FloatOk = false;
        if (!CheckPosition(mo, x, y)) return false;
        if (!mo.Is(MF.NoClip))
        {
            if (_tmCeilingZ - _tmFloorZ < mo.Height) return false;
            FloatOk = true;
            if (_tmCeilingZ - mo.Z < mo.Height) return false;
            if (_tmFloorZ - mo.Z > MaxStep) return false;
            if (!mo.Is(MF.Dropoff | MF.Float) && _tmFloorZ - _tmDropoffZ > MaxStep) return false;
        }
        double oldX = mo.X, oldY = mo.Y;
        mo.FloorZ = _tmFloorZ;
        mo.CeilingZ = _tmCeilingZ;
        mo.X = x; mo.Y = y;
        mo.Subsector = Level.PointInSubsector(x, y);

        if (!mo.Is(MF.NoClip | MF.Teleport))
        {
            // Copy because a crossed line may teleport us and re-run CheckPosition.
            var crossed = _specHit.ToArray();
            for (int i = crossed.Length - 1; i >= 0; i--)
            {
                var ld = crossed[i];
                int side = ld.PointSide(x, y), oldSide = ld.PointSide(oldX, oldY);
                if (side != oldSide) CrossSpecialLine(ld, oldSide, mo);
            }
        }
        return true;
    }

    private void XYMovement(Mobj mo)
    {
        if (mo.MomX == 0 && mo.MomY == 0)
        {
            if (mo.Is(MF.SkullFly))
            {
                mo.Flags &= ~MF.SkullFly;
                mo.MomZ = 0;
                SetState(mo, mo.Info.Spawn);
            }
            return;
        }
        mo.MomX = Math.Clamp(mo.MomX, -MaxMove, MaxMove);
        mo.MomY = Math.Clamp(mo.MomY, -MaxMove, MaxMove);

        double xmove = mo.MomX, ymove = mo.MomY;
        int steps = (int)Math.Ceiling(Math.Max(Math.Abs(xmove), Math.Abs(ymove)) / (MaxMove / 2));
        if (steps < 1) steps = 1;
        double sx = xmove / steps, sy = ymove / steps;
        for (int i = 0; i < steps; i++)
        {
            double tx = mo.X + sx, ty = mo.Y + sy;
            if (TryMove(mo, tx, ty)) continue;
            if (mo.Player != null)
            {
                SlideMove(mo);
                break;
            }
            if (mo.Is(MF.Missile))
            {
                // Missiles hitting the sky just vanish.
                if (_tmCeilingLine != null && _tmCeilingLine.BackSector != null &&
                    _tmCeilingLine.BackSector.CeilingPic == Textures.SkyFlat && mo.Z > _tmCeilingLine.BackSector.CeilingHeight)
                {
                    Remove(mo);
                    return;
                }
                if (_tmBlockLine != null) ShootSpecialLine(mo, _tmBlockLine);
                ExplodeMissile(mo);
                return;
            }
            mo.MomX = mo.MomY = 0;
            break;
        }

        if (mo.Is(MF.Missile | MF.SkullFly)) return;
        if (mo.Z > mo.FloorZ) return;   // no friction in the air
        if (mo.Is(MF.Corpse))
        {
            // Corpses keep sliding off ledges.
            if ((mo.MomX > 0.25 || mo.MomX < -0.25 || mo.MomY > 0.25 || mo.MomY < -0.25) && mo.FloorZ != mo.Sector.FloorHeight) return;
        }
        var p = mo.Player;
        if (Math.Abs(mo.MomX) < StopSpeed && Math.Abs(mo.MomY) < StopSpeed &&
            (p == null || (p.Cmd.ForwardMove == 0 && p.Cmd.SideMove == 0)))
        {
            if (p != null && mo.State != null && mo.State.Sprite == "PLAY" && mo.State.Frame <= 3 && mo.State != mo.Info.Spawn)
                SetState(mo, mo.Info.Spawn);
            mo.MomX = mo.MomY = 0;
        }
        else
        {
            mo.MomX *= Friction;
            mo.MomY *= Friction;
        }
    }

    /// <summary>Slide along the blocking wall; falls back to single-axis moves.</summary>
    private void SlideMove(Mobj mo)
    {
        double mx = mo.MomX, my = mo.MomY;
        var line = _tmBlockLine;
        if (line != null)
        {
            double len = Math.Sqrt(line.Dx * line.Dx + line.Dy * line.Dy);
            double lx = line.Dx / len, ly = line.Dy / len;
            double dot = mx * lx + my * ly;
            double nx = dot * lx, ny = dot * ly;
            if (TryMove(mo, mo.X + nx, mo.Y + ny)) { mo.MomX = nx; mo.MomY = ny; return; }
            // Close to a corner: try half the slide.
            if (TryMove(mo, mo.X + nx / 2, mo.Y + ny / 2)) { mo.MomX = nx; mo.MomY = ny; return; }
        }
        if (TryMove(mo, mo.X + mx, mo.Y)) { mo.MomY = 0; return; }
        if (TryMove(mo, mo.X, mo.Y + my)) { mo.MomX = 0; return; }
        mo.MomX = mo.MomY = 0;
    }

    private void ZMovement(Mobj mo)
    {
        var p = mo.Player;
        if (p != null && mo.Z < mo.FloorZ)
        {
            // Smooth stepping up stairs.
            p.ViewHeight -= mo.FloorZ - mo.Z;
            p.DeltaViewHeight = (p.TargetView - p.ViewHeight) / 8;
        }
        mo.Z += mo.MomZ;

        if (mo.Is(MF.Float) && mo.Target != null && !mo.Is(MF.SkullFly) && !mo.Is(MF.InFloat))
        {
            double dist = ApproxDist(mo.X - mo.Target.X, mo.Y - mo.Target.Y);
            double delta = mo.Target.Z + mo.Height / 2 - mo.Z;
            if (delta < 0 && dist < -(delta * 3)) mo.Z -= FloatSpeed;
            else if (delta > 0 && dist < delta * 3) mo.Z += FloatSpeed;
        }

        if (mo.Z <= mo.FloorZ)
        {
            if (mo.Is(MF.SkullFly)) mo.MomZ = -mo.MomZ;
            if (mo.MomZ < 0)
            {
                if (p != null && mo.MomZ < -Gravity * 8)
                {
                    p.DeltaViewHeight = mo.MomZ / 8;
                    if (mo.Health > 0) Sound(mo, "oof");
                }
                mo.MomZ = 0;
            }
            mo.Z = mo.FloorZ;
            if (mo.Is(MF.Missile) && !mo.Is(MF.NoClip)) { ExplodeMissile(mo); return; }
        }
        else if (!mo.Is(MF.NoGravity))
        {
            mo.MomZ = mo.MomZ == 0 ? -Gravity * 2 : mo.MomZ - Gravity;
        }

        if (mo.Z + mo.Height > mo.CeilingZ)
        {
            if (mo.MomZ > 0) mo.MomZ = 0;
            mo.Z = mo.CeilingZ - mo.Height;
            if (mo.Is(MF.SkullFly)) mo.MomZ = -mo.MomZ;
            if (mo.Is(MF.Missile) && !mo.Is(MF.NoClip))
            {
                if (mo.Sector.CeilingPic == Textures.SkyFlat) { Remove(mo); return; }
                ExplodeMissile(mo);
            }
        }
    }

    /// <summary>Teleport without collision except telefragging.</summary>
    public bool TeleportMove(Mobj mo, double x, double y)
    {
        // Kill anything standing at the destination.
        for (int i = 0; i < Mobjs.Count; i++)
        {
            var th = Mobjs[i];
            if (th == mo || th.Removed || !th.Is(MF.Shootable)) continue;
            double bd = th.Radius + mo.Radius;
            if (Math.Abs(th.X - x) >= bd || Math.Abs(th.Y - y) >= bd) continue;
            if (mo.Player == null && Level.Name != "MAP30") return false;   // monsters only telefrag on the boss map
            DamageMobj(th, mo, mo, 10000);
        }
        var ss = Level.PointInSubsector(x, y);
        mo.X = x; mo.Y = y;
        mo.Subsector = ss;
        mo.FloorZ = ss.Sector.FloorHeight;
        mo.CeilingZ = ss.Sector.CeilingHeight;
        return true;
    }

    /// <summary>After a floor/ceiling moved: re-fit things. Returns true if something is crushed.</summary>
    public bool ChangeSector(Sector sec, bool crunch)
    {
        bool noFit = false;
        for (int i = 0; i < Mobjs.Count; i++)
        {
            var th = Mobjs[i];
            if (th.Removed) continue;
            if (th.Sector != sec && !TouchesSector(th, sec)) continue;
            bool onFloor = th.Z <= th.FloorZ;
            _heightsOnly = true;
            CheckPosition(th, th.X, th.Y);
            _heightsOnly = false;
            th.FloorZ = _tmFloorZ;
            th.CeilingZ = _tmCeilingZ;
            if (onFloor) th.Z = th.FloorZ;
            else if (th.Z + th.Height > th.CeilingZ) th.Z = th.CeilingZ - th.Height;
            if (th.CeilingZ - th.FloorZ >= th.Height) continue;

            // Does not fit.
            if (th.Health <= 0 && th.Info.Death != null && !th.Is(MF.Missile))
            {
                // Crushed corpses become gibs.
                SetState(th, ThingDefs.Gibs);
                th.Height = 0; th.Radius = 0; th.Flags &= ~MF.Solid;
                continue;
            }
            if (th.Is(MF.Dropped) || th.Is(MF.Special)) { Remove(th); continue; }
            if (!th.Is(MF.Shootable)) continue;
            noFit = true;
            if (crunch && (LevelTime & 3) == 0)
            {
                DamageMobj(th, null, null, 10);
                var b = Spawn(ThingDefs.Blood, th.X, th.Y, th.Z + th.Height / 2);
                b.MomX = (P_Random() - P_Random()) / 16.0;
                b.MomY = (P_Random() - P_Random()) / 16.0;
            }
        }
        return noFit;
    }

    private static bool TouchesSector(Mobj th, Sector sec) =>
        th.X + th.Radius > sec.MinX && th.X - th.Radius < sec.MaxX &&
        th.Y + th.Radius > sec.MinY && th.Y - th.Radius < sec.MaxY;
}
