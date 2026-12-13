using Domecek.Map;

namespace Domecek.Game;

/// <summary>Linedef and sector specials: doors, lifts, floors, ceilings, lights, switches, teleports.</summary>
public sealed partial class World
{
    private readonly List<Line> _scrollers = new();
    private readonly List<(Line line, int part, int texture, int timer)> _buttons = new();

    // ------------------------------------------------------------------ plane movement

    public MoveResult MovePlane(Sector s, double speed, double dest, bool crush, bool ceiling, int dir)
    {
        if (!ceiling)
        {
            double last = s.FloorHeight;
            if (dir < 0)
            {
                if (s.FloorHeight - speed < dest)
                {
                    s.FloorHeight = dest;
                    if (ChangeSector(s, crush)) { s.FloorHeight = last; ChangeSector(s, crush); }
                    return MoveResult.PastDest;
                }
                s.FloorHeight -= speed;
                if (ChangeSector(s, crush)) { s.FloorHeight = last; ChangeSector(s, crush); return MoveResult.Crushed; }
            }
            else
            {
                if (s.FloorHeight + speed > dest)
                {
                    s.FloorHeight = dest;
                    if (ChangeSector(s, crush)) { s.FloorHeight = last; ChangeSector(s, crush); }
                    return MoveResult.PastDest;
                }
                s.FloorHeight += speed;
                if (ChangeSector(s, crush))
                {
                    if (crush) return MoveResult.Crushed;
                    s.FloorHeight = last; ChangeSector(s, crush);
                    return MoveResult.Crushed;
                }
            }
        }
        else
        {
            double last = s.CeilingHeight;
            if (dir < 0)
            {
                if (s.CeilingHeight - speed < dest)
                {
                    s.CeilingHeight = dest;
                    if (ChangeSector(s, crush)) { s.CeilingHeight = last; ChangeSector(s, crush); }
                    return MoveResult.PastDest;
                }
                s.CeilingHeight -= speed;
                if (ChangeSector(s, crush))
                {
                    if (crush) return MoveResult.Crushed;
                    s.CeilingHeight = last; ChangeSector(s, crush);
                    return MoveResult.Crushed;
                }
            }
            else
            {
                if (s.CeilingHeight + speed > dest)
                {
                    s.CeilingHeight = dest;
                    if (ChangeSector(s, crush)) { s.CeilingHeight = last; ChangeSector(s, crush); }
                    return MoveResult.PastDest;
                }
                s.CeilingHeight += speed;
                ChangeSector(s, crush);
            }
        }
        return MoveResult.Ok;
    }

    // ------------------------------------------------------------------ neighbour queries

    private static Sector Other(Line l, Sector s) => l.BackSector == null ? null : l.FrontSector == s ? l.BackSector : l.FrontSector;

    private static double LowestFloorAround(Sector s)
    {
        double f = s.FloorHeight;
        foreach (var l in s.Lines) { var o = Other(l, s); if (o != null && o.FloorHeight < f) f = o.FloorHeight; }
        return f;
    }

    private static double HighestFloorAround(Sector s)
    {
        double f = -500; bool any = false;
        foreach (var l in s.Lines) { var o = Other(l, s); if (o != null && (!any || o.FloorHeight > f)) { f = o.FloorHeight; any = true; } }
        return any ? f : s.FloorHeight;
    }

    private static double NextHighestFloor(Sector s, double current)
    {
        double best = double.MaxValue;
        foreach (var l in s.Lines) { var o = Other(l, s); if (o != null && o.FloorHeight > current && o.FloorHeight < best) best = o.FloorHeight; }
        return best == double.MaxValue ? current : best;
    }

    private static double LowestCeilingAround(Sector s)
    {
        double c = double.MaxValue;
        foreach (var l in s.Lines) { var o = Other(l, s); if (o != null && o.CeilingHeight < c) c = o.CeilingHeight; }
        return c == double.MaxValue ? s.CeilingHeight : c;
    }

    private static double HighestCeilingAround(Sector s)
    {
        double c = 0; bool any = false;
        foreach (var l in s.Lines) { var o = Other(l, s); if (o != null && (!any || o.CeilingHeight > c)) { c = o.CeilingHeight; any = true; } }
        return any ? c : s.CeilingHeight;
    }

    private static int MinLightAround(Sector s, int max)
    {
        int min = max;
        foreach (var l in s.Lines) { var o = Other(l, s); if (o != null && o.LightLevel < min) min = o.LightLevel; }
        return min;
    }

    private static int MaxLightAround(Sector s)
    {
        int max = 0;
        foreach (var l in s.Lines) { var o = Other(l, s); if (o != null && o.LightLevel > max) max = o.LightLevel; }
        return max;
    }

    public IEnumerable<Sector> TaggedSectors(int tag)
    {
        foreach (var s in Level.Sectors) if (s.Tag == tag) yield return s;
    }

    // ------------------------------------------------------------------ doors

    public bool StartDoor(Sector sec, DoorKind kind)
    {
        if (sec.SpecialData != null) return false;
        var d = new Door { Kind = kind, Sector = sec, TopWait = 150, Speed = 2 };
        sec.SpecialData = d;
        AddThinker(d);
        switch (kind)
        {
            case DoorKind.BlazeClose:
                d.TopHeight = LowestCeilingAround(sec) - 4; d.Direction = -1; d.Speed = 8; SectorSound(sec, "bdcls"); break;
            case DoorKind.Close:
                d.TopHeight = LowestCeilingAround(sec) - 4; d.Direction = -1; SectorSound(sec, "dorcls"); break;
            case DoorKind.Close30ThenOpen:
                d.TopHeight = sec.CeilingHeight; d.Direction = -1; SectorSound(sec, "dorcls"); break;
            case DoorKind.BlazeRaise: case DoorKind.BlazeOpen:
                d.Direction = 1; d.TopHeight = LowestCeilingAround(sec) - 4; d.Speed = 8;
                if (d.TopHeight != sec.CeilingHeight) SectorSound(sec, "bdopn");
                break;
            case DoorKind.Normal: case DoorKind.Open:
                d.Direction = 1; d.TopHeight = LowestCeilingAround(sec) - 4;
                if (d.TopHeight != sec.CeilingHeight) SectorSound(sec, "doropn");
                break;
            case DoorKind.RaiseIn5Mins:
                d.Direction = 2; d.TopHeight = LowestCeilingAround(sec) - 4; d.TopCountdown = 5 * 60 * 35; break;
        }
        return true;
    }

    private bool DoDoor(Line line, DoorKind kind)
    {
        bool any = false;
        foreach (var s in TaggedSectors(line.Tag)) any |= StartDoor(s, kind);
        return any;
    }

    private bool HasKey(Mobj thing, int special)
    {
        var p = thing.Player;
        if (p == null) return false;
        bool blue = p.Cards[(int)CardType.BlueCard] || p.Cards[(int)CardType.BlueSkull];
        bool yellow = p.Cards[(int)CardType.YellowCard] || p.Cards[(int)CardType.YellowSkull];
        bool red = p.Cards[(int)CardType.RedCard] || p.Cards[(int)CardType.RedSkull];
        (bool ok, string color) = special switch
        {
            26 or 32 or 99 or 133 => (blue, "blue"),
            27 or 34 or 136 or 137 => (yellow, "yellow"),
            28 or 33 or 134 or 135 => (red, "red"),
            _ => (true, ""),
        };
        if (!ok)
        {
            SetMessage($"You need a {color} key to open this door");
            Sound(thing, "oof");
        }
        return ok;
    }

    /// <summary>Manual door on the back side of the used line.</summary>
    private bool VerticalDoor(Line line, Mobj thing)
    {
        if (line.Special is 26 or 27 or 28 or 32 or 33 or 34)
        {
            if (thing.Player == null) return false;
            if (!HasKey(thing, line.Special)) return false;
        }
        if (line.BackSector == null) return false;
        var sec = line.BackSector;
        if (sec.SpecialData is Door door)
        {
            if (line.Special is 1 or 26 or 27 or 28 or 117)
            {
                if (door.Direction == -1) door.Direction = 1;
                else
                {
                    if (thing.Player == null) return false;   // monsters never close doors
                    door.Direction = -1;
                }
                return true;
            }
        }
        if (sec.SpecialData != null) return false;

        DoorKind kind = line.Special switch
        {
            31 or 32 or 33 or 34 => DoorKind.Open,
            117 => DoorKind.BlazeRaise,
            118 => DoorKind.BlazeOpen,
            _ => DoorKind.Normal,
        };
        var d = new Door { Kind = kind, Sector = sec, Direction = 1, TopWait = 150, Speed = kind is DoorKind.BlazeRaise or DoorKind.BlazeOpen ? 8 : 2 };
        d.TopHeight = LowestCeilingAround(sec) - 4;
        sec.SpecialData = d;
        AddThinker(d);
        SectorSound(sec, d.Speed > 2 ? "bdopn" : "doropn");
        if (kind is DoorKind.Open or DoorKind.BlazeOpen) line.Special = 0;
        return true;
    }

    // ------------------------------------------------------------------ floors

    public bool StartFloor(Sector sec, FloorKind kind, Line line = null)
    {
        if (sec.SpecialData != null) return false;
        var f = new FloorMover { Kind = kind, Sector = sec, Speed = 1 };
        switch (kind)
        {
            case FloorKind.LowerFloor: f.Direction = -1; f.Dest = HighestFloorAround(sec); break;
            case FloorKind.LowerFloorToLowest: f.Direction = -1; f.Dest = LowestFloorAround(sec); break;
            case FloorKind.TurboLower:
                f.Direction = -1; f.Speed = 4; f.Dest = HighestFloorAround(sec);
                if (f.Dest != sec.FloorHeight) f.Dest += 8;
                break;
            case FloorKind.RaiseFloorCrush:
            case FloorKind.RaiseFloor:
                f.Direction = 1; f.Crush = kind == FloorKind.RaiseFloorCrush;
                f.Dest = Math.Min(LowestCeilingAround(sec), sec.CeilingHeight);
                if (f.Crush) f.Dest -= 8;
                break;
            case FloorKind.RaiseFloorTurbo: f.Direction = 1; f.Speed = 4; f.Dest = NextHighestFloor(sec, sec.FloorHeight); break;
            case FloorKind.RaiseFloorToNearest: f.Direction = 1; f.Dest = NextHighestFloor(sec, sec.FloorHeight); break;
            case FloorKind.RaiseFloor24: f.Direction = 1; f.Dest = sec.FloorHeight + 24; break;
            case FloorKind.RaiseFloor512: f.Direction = 1; f.Dest = sec.FloorHeight + 512; break;
            case FloorKind.RaiseFloor24AndChange:
                f.Direction = 1; f.Dest = sec.FloorHeight + 24;
                if (line != null) { f.Texture = line.FrontSector.FloorPic; f.NewSpecial = line.FrontSector.Special; }
                break;
            case FloorKind.RaiseToTexture:
            {
                f.Direction = 1;
                int minSize = int.MaxValue;
                foreach (var l in sec.Lines)
                {
                    if (l.BackSector == null) continue;
                    foreach (var side in new[] { l.Front, l.Back })
                        if (side.BottomTexture > 0) minSize = Math.Min(minSize, Textures.Walls[side.BottomTexture].Height);
                }
                f.Dest = sec.FloorHeight + (minSize == int.MaxValue ? 0 : minSize);
                break;
            }
            case FloorKind.LowerAndChange:
            {
                f.Direction = -1; f.Dest = LowestFloorAround(sec); f.Texture = sec.FloorPic;
                foreach (var l in sec.Lines)
                {
                    var o = Other(l, sec);
                    if (o != null && o.FloorHeight == f.Dest) { f.Texture = o.FloorPic; f.NewSpecial = o.Special; break; }
                }
                break;
            }
        }
        sec.SpecialData = f;
        AddThinker(f);
        return true;
    }

    private bool DoFloor(Line line, FloorKind kind)
    {
        bool any = false;
        foreach (var s in TaggedSectors(line.Tag)) any |= StartFloor(s, kind, line);
        return any;
    }

    private bool BuildStairs(Line line, double stepSize, double speed)
    {
        bool any = false;
        foreach (var start in TaggedSectors(line.Tag))
        {
            if (start.SpecialData != null) continue;
            any = true;
            var sec = start;
            double height = sec.FloorHeight + stepSize;
            AddStep(sec, height, speed);
            int texture = sec.FloorPic;
            bool ok;
            do
            {
                ok = false;
                foreach (var l in sec.Lines)
                {
                    if (l.BackSector == null || l.FrontSector != sec) continue;
                    var next = l.BackSector;
                    if (next.FloorPic != texture) continue;
                    height += stepSize;
                    if (next.SpecialData != null) continue;
                    sec = next;
                    AddStep(sec, height, speed);
                    ok = true;
                    break;
                }
            } while (ok);
        }
        return any;
    }

    private void AddStep(Sector s, double dest, double speed)
    {
        var f = new FloorMover { Kind = FloorKind.RaiseFloor, Sector = s, Direction = 1, Speed = speed, Dest = dest };
        s.SpecialData = f;
        AddThinker(f);
    }

    private bool Donut(Line line)
    {
        bool any = false;
        foreach (var s1 in TaggedSectors(line.Tag))
        {
            if (s1.SpecialData != null || s1.Lines.Count == 0) continue;
            var s2 = Other(s1.Lines[0], s1);
            if (s2 == null) continue;
            foreach (var l in s2.Lines)
            {
                var s3 = Other(l, s2);
                if (s3 == null || s3 == s1) continue;
                any = true;
                var rise = new FloorMover { Kind = FloorKind.DonutRaise, Sector = s2, Direction = 1, Speed = 0.5, Dest = s3.FloorHeight, Texture = s3.FloorPic, NewSpecial = 0 };
                s2.SpecialData = rise; AddThinker(rise);
                var low = new FloorMover { Kind = FloorKind.LowerFloor, Sector = s1, Direction = -1, Speed = 0.5, Dest = s3.FloorHeight };
                s1.SpecialData = low; AddThinker(low);
                break;
            }
        }
        return any;
    }

    // ------------------------------------------------------------------ ceilings

    private bool DoCeiling(Line line, CeilingKind kind)
    {
        bool any = false;
        if (kind is CeilingKind.CrushAndRaise or CeilingKind.FastCrushAndRaise or CeilingKind.SilentCrushAndRaise)
            any = ActivateInStasisCeiling(line.Tag);
        foreach (var sec in TaggedSectors(line.Tag))
        {
            if (sec.SpecialData != null) continue;
            any = true;
            var c = new CeilingMover { Kind = kind, Sector = sec, Tag = sec.Tag, Speed = 1 };
            switch (kind)
            {
                case CeilingKind.FastCrushAndRaise:
                    c.Crush = true; c.Top = sec.CeilingHeight; c.Bottom = sec.FloorHeight + 8; c.Direction = -1; c.Speed = 2; break;
                case CeilingKind.SilentCrushAndRaise:
                case CeilingKind.CrushAndRaise:
                    c.Crush = true; c.Top = sec.CeilingHeight; c.Bottom = sec.FloorHeight + 8; c.Direction = -1; break;
                case CeilingKind.LowerAndCrush:
                    c.Crush = true; c.Bottom = sec.FloorHeight + 8; c.Direction = -1; break;
                case CeilingKind.LowerToFloor:
                    c.Bottom = sec.FloorHeight; c.Direction = -1; break;
                case CeilingKind.RaiseToHighest:
                    c.Top = HighestCeilingAround(sec); c.Direction = 1; break;
            }
            sec.SpecialData = c;
            AddThinker(c);
        }
        return any;
    }

    private bool ActivateInStasisCeiling(int tag)
    {
        bool any = false;
        foreach (var t in Thinkers)
            if (t is CeilingMover c && c.Tag == tag && c.InStasis) { c.InStasis = false; c.Direction = c.OldDirection; any = true; }
        return any;
    }

    private bool CeilingCrushStop(int tag)
    {
        bool any = false;
        foreach (var t in Thinkers)
            if (t is CeilingMover c && c.Tag == tag && !c.InStasis && c.Direction != 0) { c.OldDirection = c.Direction; c.InStasis = true; any = true; }
        return any;
    }

    // ------------------------------------------------------------------ plats

    private bool DoPlat(Line line, PlatKind kind, double amount = 0)
    {
        bool any = false;
        if (kind == PlatKind.PerpetualRaise)
            foreach (var t in Thinkers)
                if (t is Plat pl && pl.Tag == line.Tag && pl.Status == 3) { pl.Status = pl.OldStatus; any = true; }

        foreach (var sec in TaggedSectors(line.Tag))
        {
            if (sec.SpecialData != null) continue;
            any = true;
            var p = new Plat { Kind = kind, Sector = sec, Tag = line.Tag, Speed = 1 };
            switch (kind)
            {
                case PlatKind.RaiseToNearestAndChange:
                    p.Speed = 0.5; sec.FloorPic = line.FrontSector.FloorPic;
                    p.High = NextHighestFloor(sec, sec.FloorHeight); p.Status = 0; sec.Special = 0;
                    SectorSound(sec, "stnmov");
                    break;
                case PlatKind.RaiseAndChange:
                    p.Speed = 0.5; sec.FloorPic = line.FrontSector.FloorPic;
                    p.High = sec.FloorHeight + amount; p.Status = 0;
                    SectorSound(sec, "stnmov");
                    break;
                case PlatKind.DownWaitUpStay:
                case PlatKind.BlazeDWUS:
                    p.Speed = kind == PlatKind.BlazeDWUS ? 8 : 4;
                    p.Low = Math.Min(LowestFloorAround(sec), sec.FloorHeight);
                    p.High = sec.FloorHeight; p.Wait = 35 * 3; p.Status = 1;
                    SectorSound(sec, "pstart");
                    break;
                case PlatKind.PerpetualRaise:
                    p.Speed = 4;
                    p.Low = Math.Min(LowestFloorAround(sec), sec.FloorHeight);
                    p.High = Math.Max(HighestFloorAround(sec), sec.FloorHeight);
                    p.Wait = 35 * 3; p.Status = P_Random() & 1;
                    SectorSound(sec, "pstart");
                    break;
            }
            sec.SpecialData = p;
            AddThinker(p);
        }
        return any;
    }

    private void StopPlat(Line line)
    {
        foreach (var t in Thinkers)
            if (t is Plat p && p.Tag == line.Tag && p.Status != 3) { p.OldStatus = p.Status; p.Status = 3; }
    }

    // ------------------------------------------------------------------ lights

    private void LightTurnOn(Line line, int bright)
    {
        foreach (var s in TaggedSectors(line.Tag))
            s.LightLevel = bright >= 0 ? bright : MaxLightAround(s);
    }

    private void LightsMinNeighbour(Line line)
    {
        foreach (var s in TaggedSectors(line.Tag)) s.LightLevel = MinLightAround(s, s.LightLevel);
    }

    private void StartStrobe(Sector s, int darkTime, bool sync)
    {
        var st = new Strobe { Sector = s, DarkTime = darkTime, Max = s.LightLevel, Min = MinLightAround(s, s.LightLevel) };
        if (st.Min == st.Max) st.Min = 0;
        st.Count = sync ? 1 : (P_Random() & 7) + 1;
        AddThinker(st);
    }

    // ------------------------------------------------------------------ teleport

    private bool Teleport(Line line, int side, Mobj thing)
    {
        if (thing.Is(MF.Missile)) return false;
        if (side == 1) return false;   // only from the front
        foreach (var mo in Mobjs)
        {
            if (mo.Info.DoomEdNum != 14 || mo.Removed || mo.Sector.Tag != line.Tag) continue;
            double oldX = thing.X, oldY = thing.Y, oldZ = thing.Z;
            if (!TeleportMove(thing, mo.X, mo.Y)) return false;
            thing.Z = thing.FloorZ;
            if (thing.Player != null) thing.Player.ViewZ = thing.Z + thing.Player.ViewHeight;
            var fog = Spawn(ThingDefs.TeleportFog, oldX, oldY, oldZ);
            Sound(fog, "telept");
            var fog2 = Spawn(ThingDefs.TeleportFog, mo.X + 20 * Math.Cos(mo.Angle), mo.Y + 20 * Math.Sin(mo.Angle), thing.Z);
            Sound(fog2, "telept");
            if (thing.Player != null) thing.ReactionTime = 18;
            thing.Angle = mo.Angle;
            thing.MomX = thing.MomY = thing.MomZ = 0;
            thing.PX = thing.X; thing.PY = thing.Y; thing.PZ = thing.Z; thing.PAngle = thing.Angle;
            if (thing.Player != null) thing.Player.PViewZ = thing.Player.ViewZ;
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ walk-over lines

    private static readonly HashSet<int> MonsterCrossable = new() { 39, 97, 125, 126, 4, 10, 88 };

    public void CrossSpecialLine(Line line, int side, Mobj thing)
    {
        if (thing.Player == null)
        {
            if (thing.Is(MF.Missile)) return;   // projectiles never trigger walk lines
            if (!MonsterCrossable.Contains(line.Special)) return;
        }
        int sp = line.Special;
        bool once = true;
        switch (sp)
        {
            // W1
            case 2: DoDoor(line, DoorKind.Open); break;
            case 3: DoDoor(line, DoorKind.Close); break;
            case 4: DoDoor(line, DoorKind.Normal); break;
            case 5: DoFloor(line, FloorKind.RaiseFloor); break;
            case 6: DoCeiling(line, CeilingKind.FastCrushAndRaise); break;
            case 8: BuildStairs(line, 8, 0.25); break;
            case 10: DoPlat(line, PlatKind.DownWaitUpStay); break;
            case 12: LightTurnOn(line, -1); break;
            case 13: LightTurnOn(line, 255); break;
            case 16: DoDoor(line, DoorKind.Close30ThenOpen); break;
            case 17: foreach (var s in TaggedSectors(line.Tag)) StartStrobe(s, 35, false); break;
            case 19: DoFloor(line, FloorKind.LowerFloor); break;
            case 22: DoPlat(line, PlatKind.RaiseToNearestAndChange); break;
            case 25: DoCeiling(line, CeilingKind.CrushAndRaise); break;
            case 30: DoFloor(line, FloorKind.RaiseToTexture); break;
            case 35: LightTurnOn(line, 35); break;
            case 36: DoFloor(line, FloorKind.TurboLower); break;
            case 37: DoFloor(line, FloorKind.LowerAndChange); break;
            case 38: DoFloor(line, FloorKind.LowerFloorToLowest); break;
            case 39: Teleport(line, side, thing); break;
            case 40: DoCeiling(line, CeilingKind.RaiseToHighest); DoFloor(line, FloorKind.LowerFloorToLowest); break;
            case 44: DoCeiling(line, CeilingKind.LowerAndCrush); break;
            case 52: ExitRequested = true; break;
            case 53: DoPlat(line, PlatKind.PerpetualRaise); break;
            case 54: StopPlat(line); break;
            case 56: DoFloor(line, FloorKind.RaiseFloorCrush); break;
            case 57: CeilingCrushStop(line.Tag); break;
            case 58: DoFloor(line, FloorKind.RaiseFloor24); break;
            case 59: DoFloor(line, FloorKind.RaiseFloor24AndChange); break;
            case 100: BuildStairs(line, 16, 4); break;
            case 104: LightsMinNeighbour(line); break;
            case 108: DoDoor(line, DoorKind.BlazeRaise); break;
            case 109: DoDoor(line, DoorKind.BlazeOpen); break;
            case 110: DoDoor(line, DoorKind.BlazeClose); break;
            case 119: DoFloor(line, FloorKind.RaiseFloorToNearest); break;
            case 121: DoPlat(line, PlatKind.BlazeDWUS); break;
            case 124: ExitRequested = true; SecretExit = true; break;
            case 125: if (thing.Player == null) Teleport(line, side, thing); else return; break;
            case 130: DoFloor(line, FloorKind.RaiseFloorTurbo); break;
            case 141: DoCeiling(line, CeilingKind.SilentCrushAndRaise); break;
            default:
                once = false;
                switch (sp)
                {
                    // WR
                    case 72: DoCeiling(line, CeilingKind.LowerAndCrush); break;
                    case 73: DoCeiling(line, CeilingKind.CrushAndRaise); break;
                    case 74: CeilingCrushStop(line.Tag); break;
                    case 75: DoDoor(line, DoorKind.Close); break;
                    case 76: DoDoor(line, DoorKind.Close30ThenOpen); break;
                    case 77: DoCeiling(line, CeilingKind.FastCrushAndRaise); break;
                    case 79: LightTurnOn(line, 35); break;
                    case 80: LightTurnOn(line, -1); break;
                    case 81: LightTurnOn(line, 255); break;
                    case 82: DoFloor(line, FloorKind.LowerFloorToLowest); break;
                    case 83: DoFloor(line, FloorKind.LowerFloor); break;
                    case 84: DoFloor(line, FloorKind.LowerAndChange); break;
                    case 86: DoDoor(line, DoorKind.Open); break;
                    case 87: DoPlat(line, PlatKind.PerpetualRaise); break;
                    case 88: DoPlat(line, PlatKind.DownWaitUpStay); break;
                    case 89: StopPlat(line); break;
                    case 90: DoDoor(line, DoorKind.Normal); break;
                    case 91: DoFloor(line, FloorKind.RaiseFloor); break;
                    case 92: DoFloor(line, FloorKind.RaiseFloor24); break;
                    case 93: DoFloor(line, FloorKind.RaiseFloor24AndChange); break;
                    case 94: DoFloor(line, FloorKind.RaiseFloorCrush); break;
                    case 95: DoPlat(line, PlatKind.RaiseToNearestAndChange); break;
                    case 96: DoFloor(line, FloorKind.RaiseToTexture); break;
                    case 97: Teleport(line, side, thing); break;
                    case 98: DoFloor(line, FloorKind.TurboLower); break;
                    case 105: DoDoor(line, DoorKind.BlazeRaise); break;
                    case 106: DoDoor(line, DoorKind.BlazeOpen); break;
                    case 107: DoDoor(line, DoorKind.BlazeClose); break;
                    case 120: DoPlat(line, PlatKind.BlazeDWUS); break;
                    case 126: if (thing.Player == null) Teleport(line, side, thing); break;
                    case 128: DoFloor(line, FloorKind.RaiseFloorToNearest); break;
                    case 129: DoFloor(line, FloorKind.RaiseFloorTurbo); break;
                }
                break;
        }
        if (once && sp != 0) line.Special = 0;
    }

    // ------------------------------------------------------------------ shot lines

    public void ShootSpecialLine(Mobj thing, Line line)
    {
        if (thing.Player == null && line.Special != 46) return;
        if (thing.Is(MF.Missile) && thing.Target?.Player == null && line.Special != 46) return;
        switch (line.Special)
        {
            case 24: DoFloor(line, FloorKind.RaiseFloor); ChangeSwitch(line, false); break;
            case 46: DoDoor(line, DoorKind.Open); ChangeSwitch(line, true); break;
            case 47: DoPlat(line, PlatKind.RaiseToNearestAndChange); ChangeSwitch(line, false); break;
        }
    }

    // ------------------------------------------------------------------ use lines

    /// <summary>Player presses use: find the first line within 64 units in front.</summary>
    public void UseLines(Player p)
    {
        var mo = p.Mo;
        const double useRange = 64;
        double x2 = mo.X + Math.Cos(mo.Angle) * useRange, y2 = mo.Y + Math.Sin(mo.Angle) * useRange;
        CollectPathLines(mo.X, mo.Y, x2, y2);
        var hits = new List<(double f, Line l)>();
        foreach (var l in _pathLines)
        {
            double f = Intersect(mo.X, mo.Y, x2, y2, l);
            if (f >= 0) hits.Add((f, l));
        }
        hits.Sort((a, b) => a.f.CompareTo(b.f));
        foreach (var (f, l) in hits)
        {
            if (l.Special == 0)
            {
                if (l.BackSector == null) { Sound(mo, "noway"); return; }
                LineOpening(l, out double top, out double bottom, out _);
                if (top - bottom <= 0) { Sound(mo, "noway"); return; }
                continue;
            }
            int side = l.PointSide(mo.X, mo.Y);
            UseSpecialLine(mo, l, side);
            return;
        }
    }

    public bool UseSpecialLine(Mobj thing, Line line, int side)
    {
        if (side != 0) return false;
        if (thing.Player == null)
        {
            if ((line.Flags & LineFlags.Secret) != 0) return false;
            if (line.Special is not (1 or 32 or 33 or 34)) return false;
        }
        int sp = line.Special;
        switch (sp)
        {
            // Manual doors
            case 1: case 26: case 27: case 28: case 31: case 32: case 33: case 34: case 117: case 118:
                return VerticalDoor(line, thing);

            // S1 switches
            case 7: if (BuildStairs(line, 8, 0.25)) ChangeSwitch(line, false); break;
            case 9: if (Donut(line)) ChangeSwitch(line, false); break;
            case 11:
                if (thing.Player != null && thing.Player.Health <= 0) return false;
                ChangeSwitch(line, false, "swtchx"); ExitRequested = true; break;
            case 14: if (DoPlat(line, PlatKind.RaiseAndChange, 32)) ChangeSwitch(line, false); break;
            case 15: if (DoPlat(line, PlatKind.RaiseAndChange, 24)) ChangeSwitch(line, false); break;
            case 18: if (DoFloor(line, FloorKind.RaiseFloorToNearest)) ChangeSwitch(line, false); break;
            case 20: if (DoPlat(line, PlatKind.RaiseToNearestAndChange)) ChangeSwitch(line, false); break;
            case 21: if (DoPlat(line, PlatKind.DownWaitUpStay)) ChangeSwitch(line, false); break;
            case 23: if (DoFloor(line, FloorKind.LowerFloorToLowest)) ChangeSwitch(line, false); break;
            case 29: if (DoDoor(line, DoorKind.Normal)) ChangeSwitch(line, false); break;
            case 41: if (DoCeiling(line, CeilingKind.LowerToFloor)) ChangeSwitch(line, false); break;
            case 49: if (DoCeiling(line, CeilingKind.CrushAndRaise)) ChangeSwitch(line, false); break;
            case 50: if (DoDoor(line, DoorKind.Close)) ChangeSwitch(line, false); break;
            case 51:
                if (thing.Player != null && thing.Player.Health <= 0) return false;
                ChangeSwitch(line, false, "swtchx"); ExitRequested = true; SecretExit = true; break;
            case 55: if (DoFloor(line, FloorKind.RaiseFloorCrush)) ChangeSwitch(line, false); break;
            case 71: if (DoFloor(line, FloorKind.TurboLower)) ChangeSwitch(line, false); break;
            case 101: if (DoFloor(line, FloorKind.RaiseFloor)) ChangeSwitch(line, false); break;
            case 102: if (DoFloor(line, FloorKind.LowerFloor)) ChangeSwitch(line, false); break;
            case 103: if (DoDoor(line, DoorKind.Open)) ChangeSwitch(line, false); break;
            case 111: if (DoDoor(line, DoorKind.BlazeRaise)) ChangeSwitch(line, false); break;
            case 112: if (DoDoor(line, DoorKind.BlazeOpen)) ChangeSwitch(line, false); break;
            case 113: if (DoDoor(line, DoorKind.BlazeClose)) ChangeSwitch(line, false); break;
            case 122: if (DoPlat(line, PlatKind.BlazeDWUS)) ChangeSwitch(line, false); break;
            case 127: if (BuildStairs(line, 16, 4)) ChangeSwitch(line, false); break;
            case 131: if (DoFloor(line, FloorKind.RaiseFloorTurbo)) ChangeSwitch(line, false); break;
            case 140: if (DoFloor(line, FloorKind.RaiseFloor512)) ChangeSwitch(line, false); break;

            // Locked blazing doors (switches)
            case 133: case 135: case 137:
                if (!HasKey(thing, sp)) return false;
                if (DoDoor(line, DoorKind.BlazeOpen)) ChangeSwitch(line, false);
                break;
            case 99: case 134: case 136:
                if (!HasKey(thing, sp)) return false;
                if (DoDoor(line, DoorKind.BlazeOpen)) ChangeSwitch(line, true);
                break;

            // SR switches
            case 42: if (DoDoor(line, DoorKind.Close)) ChangeSwitch(line, true); break;
            case 43: if (DoCeiling(line, CeilingKind.LowerToFloor)) ChangeSwitch(line, true); break;
            case 45: if (DoFloor(line, FloorKind.LowerFloor)) ChangeSwitch(line, true); break;
            case 60: if (DoFloor(line, FloorKind.LowerFloorToLowest)) ChangeSwitch(line, true); break;
            case 61: if (DoDoor(line, DoorKind.Open)) ChangeSwitch(line, true); break;
            case 62: if (DoPlat(line, PlatKind.DownWaitUpStay)) ChangeSwitch(line, true); break;
            case 63: if (DoDoor(line, DoorKind.Normal)) ChangeSwitch(line, true); break;
            case 64: if (DoFloor(line, FloorKind.RaiseFloor)) ChangeSwitch(line, true); break;
            case 65: if (DoFloor(line, FloorKind.RaiseFloorCrush)) ChangeSwitch(line, true); break;
            case 66: if (DoPlat(line, PlatKind.RaiseAndChange, 24)) ChangeSwitch(line, true); break;
            case 67: if (DoPlat(line, PlatKind.RaiseAndChange, 32)) ChangeSwitch(line, true); break;
            case 68: if (DoPlat(line, PlatKind.RaiseToNearestAndChange)) ChangeSwitch(line, true); break;
            case 69: if (DoFloor(line, FloorKind.RaiseFloorToNearest)) ChangeSwitch(line, true); break;
            case 70: if (DoFloor(line, FloorKind.TurboLower)) ChangeSwitch(line, true); break;
            case 114: if (DoDoor(line, DoorKind.BlazeRaise)) ChangeSwitch(line, true); break;
            case 115: if (DoDoor(line, DoorKind.BlazeOpen)) ChangeSwitch(line, true); break;
            case 116: if (DoDoor(line, DoorKind.BlazeClose)) ChangeSwitch(line, true); break;
            case 123: if (DoPlat(line, PlatKind.BlazeDWUS)) ChangeSwitch(line, true); break;
            case 132: if (DoFloor(line, FloorKind.RaiseFloorTurbo)) ChangeSwitch(line, true); break;
            case 138: LightTurnOn(line, 255); ChangeSwitch(line, true); break;
            case 139: LightTurnOn(line, 35); ChangeSwitch(line, true); break;
            default: return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ switches

    /// <summary>Flip SW1/SW2 texture; repeatable switches flip back after one second.</summary>
    private void ChangeSwitch(Line line, bool repeat, string sound = "swtchn")
    {
        if (!repeat) line.Special = 0;
        var side = line.Front;
        if (side == null) return;
        int[] parts = { side.TopTexture, side.MidTexture, side.BottomTexture };
        for (int i = 0; i < 3; i++)
        {
            int partner = Textures.SwitchPartner(parts[i]);
            if (partner < 0) continue;
            SoundSink?.Start(sound, null, (line.V1.X + line.V2.X) / 2, (line.V1.Y + line.V2.Y) / 2);
            if (i == 0) side.TopTexture = partner; else if (i == 1) side.MidTexture = partner; else side.BottomTexture = partner;
            if (repeat) _buttons.Add((line, i, parts[i], 35));
            return;
        }
    }

    private void UpdateSwitches()
    {
        for (int i = _buttons.Count - 1; i >= 0; i--)
        {
            var b = _buttons[i];
            if (--b.timer > 0) { _buttons[i] = b; continue; }
            var side = b.line.Front;
            if (b.part == 0) side.TopTexture = b.texture; else if (b.part == 1) side.MidTexture = b.texture; else side.BottomTexture = b.texture;
            SoundSink?.Start("swtchn", null, (b.line.V1.X + b.line.V2.X) / 2, (b.line.V1.Y + b.line.V2.Y) / 2);
            _buttons.RemoveAt(i);
        }
    }

    // ------------------------------------------------------------------ sector specials

    private void SpawnSectorSpecials()
    {
        foreach (var s in Level.Sectors)
        {
            switch (s.Special)
            {
                case 1: AddThinker(new LightFlash { Sector = s, Max = s.LightLevel, Min = MinLightAround(s, s.LightLevel), Count = (P_Random() & 64) + 1 }); break;
                case 2: StartStrobe(s, 15, false); break;
                case 3: StartStrobe(s, 35, false); break;
                case 4: StartStrobe(s, 15, false); s.Special = 4; break;
                case 8: AddThinker(new Glow { Sector = s, Max = s.LightLevel, Min = MinLightAround(s, s.LightLevel) }); break;
                case 9: TotalSecrets++; break;
                case 10:
                {
                    var d = new Door { Kind = DoorKind.Normal, Sector = s, Direction = 0, TopCountdown = 30 * 35, TopHeight = s.CeilingHeight };
                    s.SpecialData = d; AddThinker(d);
                    break;
                }
                case 12: StartStrobe(s, 35, true); break;
                case 13: StartStrobe(s, 15, true); break;
                case 14: StartDoor(s, DoorKind.RaiseIn5Mins); break;
                case 17: AddThinker(new FireFlicker { Sector = s, Max = s.LightLevel, Min = MinLightAround(s, s.LightLevel) + 16 }); break;
            }
        }
        foreach (var l in Level.Lines) if (l.Special == 48) _scrollers.Add(l);
    }

    private void UpdateSectorSpecials()
    {
        foreach (var l in _scrollers) if (l.Front != null) l.Front.TextureOffset += 1;
    }

    /// <summary>Damage floors and secrets, applied while the player stands in the sector.</summary>
    private void PlayerInSpecialSector(Player p)
    {
        var mo = p.Mo;
        var sec = mo.Sector;
        if (mo.Z != sec.FloorHeight) return;
        bool suit = p.Powers[(int)PowerType.IronFeet] > 0;
        switch (sec.Special)
        {
            case 5: if (!suit && (LevelTime & 31) == 0) DamageMobj(mo, null, null, 10); break;
            case 7: if (!suit && (LevelTime & 31) == 0) DamageMobj(mo, null, null, 5); break;
            case 16: case 4:
                if ((!suit || P_Random() < 5) && (LevelTime & 31) == 0) DamageMobj(mo, null, null, 20); break;
            case 9:
                p.SecretCount++;
                sec.Special = 0;
                SetMessage("A secret is revealed!");
                Sound(mo, "getpow");
                break;
            case 11:
                p.God = false;
                if ((LevelTime & 31) == 0) DamageMobj(mo, null, null, 20);
                if (p.Health <= 10) ExitRequested = true;
                break;
        }
    }
}
