using CsDoom.Map;

namespace CsDoom.Game;

/// <summary>A map object: player, monster, missile, item or decoration.</summary>
public sealed class Mobj
{
    public MobjInfo Info;
    public double X, Y, Z;
    public double Angle;              // radians, 0 = east, counter-clockwise
    public double MomX, MomY, MomZ;
    public double Radius, Height;
    public double FloorZ, CeilingZ;
    public MF Flags;
    public int Health;

    public State State;
    public int Tics;

    public Subsector Subsector;
    public Sector Sector => Subsector.Sector;

    public Mobj Target;      // who we chase / who shot this missile
    public Mobj Tracer;
    public int MoveDir = 8;  // 8 = no direction
    public int MoveCount;
    public int ReactionTime;
    public int Threshold;
    public Player Player;
    public MapThing SpawnPoint;
    public bool Removed;
    public int ValidCount;

    public bool Is(MF f) => (Flags & f) != 0;
}
