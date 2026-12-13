using Domecek.Map;

namespace Domecek.Game;

public enum MoveResult { Ok, Crushed, PastDest }

public enum DoorKind { Normal, Close30ThenOpen, Close, Open, RaiseIn5Mins, BlazeRaise, BlazeOpen, BlazeClose }
public enum FloorKind
{
    LowerFloor, LowerFloorToLowest, TurboLower, RaiseFloor, RaiseFloorToNearest, RaiseToTexture,
    LowerAndChange, RaiseFloor24, RaiseFloor24AndChange, RaiseFloorCrush, RaiseFloorTurbo, DonutRaise, RaiseFloor512,
}
public enum CeilingKind { LowerToFloor, RaiseToHighest, LowerAndCrush, CrushAndRaise, FastCrushAndRaise, SilentCrushAndRaise }
public enum PlatKind { PerpetualRaise, DownWaitUpStay, RaiseAndChange, RaiseToNearestAndChange, BlazeDWUS }

public sealed class Door : Thinker
{
    public DoorKind Kind;
    public Sector Sector;
    public double TopHeight, Speed = 2;
    public int Direction;      // 1 up, 0 waiting, -1 down, 2 initial wait
    public int TopWait = 150, TopCountdown;

    public override void Think(World w)
    {
        switch (Direction)
        {
            case 0:
                if (--TopCountdown > 0) break;
                switch (Kind)
                {
                    case DoorKind.BlazeRaise: Direction = -1; w.SectorSound(Sector, "bdcls"); break;
                    case DoorKind.Normal: Direction = -1; w.SectorSound(Sector, "dorcls"); break;
                    case DoorKind.Close30ThenOpen: Direction = 1; w.SectorSound(Sector, "doropn"); break;
                }
                break;
            case 2:
                if (--TopCountdown > 0) break;
                if (Kind == DoorKind.RaiseIn5Mins) { Direction = 1; Kind = DoorKind.Normal; w.SectorSound(Sector, "doropn"); }
                break;
            case -1:
            {
                var res = w.MovePlane(Sector, Speed, Sector.FloorHeight, false, true, -1);
                if (res == MoveResult.PastDest)
                {
                    switch (Kind)
                    {
                        case DoorKind.BlazeRaise: case DoorKind.BlazeClose:
                            Sector.SpecialData = null; Removed = true; w.SectorSound(Sector, "bdcls"); break;
                        case DoorKind.Normal: case DoorKind.Close:
                            Sector.SpecialData = null; Removed = true; break;
                        case DoorKind.Close30ThenOpen:
                            Direction = 0; TopCountdown = 35 * 30; break;
                    }
                }
                else if (res == MoveResult.Crushed && Kind != DoorKind.BlazeClose && Kind != DoorKind.Close)
                {
                    Direction = 1;
                    w.SectorSound(Sector, "doropn");
                }
                break;
            }
            case 1:
            {
                var res = w.MovePlane(Sector, Speed, TopHeight, false, true, 1);
                if (res == MoveResult.PastDest)
                {
                    switch (Kind)
                    {
                        case DoorKind.BlazeRaise: case DoorKind.Normal:
                            Direction = 0; TopCountdown = TopWait; break;
                        default:
                            Sector.SpecialData = null; Removed = true; break;
                    }
                }
                break;
            }
        }
    }
}

public sealed class FloorMover : Thinker
{
    public FloorKind Kind;
    public bool Crush;
    public Sector Sector;
    public int Direction;
    public int NewSpecial = -1;
    public int Texture = -1;
    public double Dest, Speed = 1;

    public override void Think(World w)
    {
        var res = w.MovePlane(Sector, Speed, Dest, Crush, false, Direction);
        if ((w.LevelTime & 7) == 0) w.SectorSound(Sector, "stnmov");
        if (res != MoveResult.PastDest) return;
        Sector.SpecialData = null;
        if (Texture >= 0) Sector.FloorPic = Texture;
        if (NewSpecial >= 0) Sector.Special = NewSpecial;
        Removed = true;
        w.SectorSound(Sector, "pstop");
    }
}

public sealed class CeilingMover : Thinker
{
    public CeilingKind Kind;
    public Sector Sector;
    public double Bottom, Top, Speed = 1;
    public bool Crush;
    public int Direction, OldDirection;
    public int Tag;
    public bool InStasis;

    public override void Think(World w)
    {
        if (InStasis) return;
        if (Direction == 1)
        {
            var res = w.MovePlane(Sector, Speed, Top, false, true, 1);
            if ((w.LevelTime & 7) == 0 && Kind != CeilingKind.SilentCrushAndRaise) w.SectorSound(Sector, "stnmov");
            if (res == MoveResult.PastDest)
            {
                switch (Kind)
                {
                    case CeilingKind.RaiseToHighest: Sector.SpecialData = null; Removed = true; break;
                    case CeilingKind.SilentCrushAndRaise: w.SectorSound(Sector, "pstop"); Direction = -1; break;
                    case CeilingKind.FastCrushAndRaise: case CeilingKind.CrushAndRaise: Direction = -1; break;
                }
            }
        }
        else if (Direction == -1)
        {
            var res = w.MovePlane(Sector, Speed, Bottom, Crush, true, -1);
            if ((w.LevelTime & 7) == 0 && Kind != CeilingKind.SilentCrushAndRaise) w.SectorSound(Sector, "stnmov");
            if (res == MoveResult.PastDest)
            {
                switch (Kind)
                {
                    case CeilingKind.SilentCrushAndRaise: w.SectorSound(Sector, "pstop"); Speed = 1; Direction = 1; break;
                    case CeilingKind.CrushAndRaise: Speed = 1; Direction = 1; break;
                    case CeilingKind.FastCrushAndRaise: Direction = 1; break;
                    case CeilingKind.LowerAndCrush: case CeilingKind.LowerToFloor: Sector.SpecialData = null; Removed = true; break;
                }
            }
            else if (res == MoveResult.Crushed)
            {
                // Normal crushers slow down while crushing.
                if (Kind is CeilingKind.SilentCrushAndRaise or CeilingKind.CrushAndRaise or CeilingKind.LowerAndCrush) Speed = 1.0 / 8;
            }
        }
    }
}

public sealed class Plat : Thinker
{
    public PlatKind Kind;
    public Sector Sector;
    public double Speed, Low, High;
    public int Wait, Count;
    public int Status;   // 0 up, 1 down, 2 waiting, 3 stasis
    public int OldStatus;
    public bool Crush;
    public int Tag;

    public override void Think(World w)
    {
        switch (Status)
        {
            case 0:
            {
                var res = w.MovePlane(Sector, Speed, High, Crush, false, 1);
                if (Kind is PlatKind.RaiseAndChange or PlatKind.RaiseToNearestAndChange && (w.LevelTime & 7) == 0) w.SectorSound(Sector, "stnmov");
                if (res == MoveResult.Crushed && !Crush)
                {
                    Count = Wait; Status = 1; w.SectorSound(Sector, "pstart");
                }
                else if (res == MoveResult.PastDest)
                {
                    Count = Wait; Status = 2; w.SectorSound(Sector, "pstop");
                    if (Kind is PlatKind.BlazeDWUS or PlatKind.DownWaitUpStay or PlatKind.RaiseAndChange or PlatKind.RaiseToNearestAndChange)
                    {
                        Sector.SpecialData = null; Removed = true;
                    }
                }
                break;
            }
            case 1:
            {
                var res = w.MovePlane(Sector, Speed, Low, false, false, -1);
                if (res == MoveResult.PastDest) { Count = Wait; Status = 2; w.SectorSound(Sector, "pstop"); }
                break;
            }
            case 2:
                if (--Count > 0) break;
                Status = Sector.FloorHeight == Low ? 0 : 1;
                w.SectorSound(Sector, "pstart");
                break;
        }
    }
}

// ---------------------------------------------------------------- lighting effects

public sealed class LightFlash : Thinker
{
    public Sector Sector; public int Max, Min, MaxTime = 64, MinTime = 7, Count;
    public override void Think(World w)
    {
        if (--Count > 0) return;
        if (Sector.LightLevel == Max) { Sector.LightLevel = Min; Count = (w.P_Random() & MinTime) + 1; }
        else { Sector.LightLevel = Max; Count = (w.P_Random() & MaxTime) + 1; }
    }
}

public sealed class Strobe : Thinker
{
    public Sector Sector; public int Max, Min, DarkTime, BrightTime = 5, Count;
    public override void Think(World w)
    {
        if (--Count > 0) return;
        if (Sector.LightLevel == Min) { Sector.LightLevel = Max; Count = BrightTime; }
        else { Sector.LightLevel = Min; Count = DarkTime; }
    }
}

public sealed class Glow : Thinker
{
    public Sector Sector; public int Max, Min, Direction = -1;
    public override void Think(World w)
    {
        if (Direction == -1)
        {
            Sector.LightLevel -= 8;
            if (Sector.LightLevel <= Min) { Sector.LightLevel += 8; Direction = 1; }
        }
        else
        {
            Sector.LightLevel += 8;
            if (Sector.LightLevel >= Max) { Sector.LightLevel -= 8; Direction = -1; }
        }
    }
}

public sealed class FireFlicker : Thinker
{
    public Sector Sector; public int Max, Min, Count = 4;
    public override void Think(World w)
    {
        if (--Count > 0) return;
        int amount = (w.P_Random() & 3) * 16;
        Sector.LightLevel = Sector.LightLevel - amount < Min ? Min : Max - amount;
        Count = 4;
    }
}
