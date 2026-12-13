using Domecek.Game;

namespace Domecek.Map;

public sealed class Vertex
{
    public double X, Y;
    public Vertex(double x, double y) { X = x; Y = y; }
}

[Flags]
public enum LineFlags
{
    Blocking = 1,
    BlockMonsters = 2,
    TwoSided = 4,
    DontPegTop = 8,
    DontPegBottom = 16,
    Secret = 32,
    SoundBlock = 64,
    DontDraw = 128,
    Mapped = 256,
}

public sealed class Sector
{
    public int Index;
    public double FloorHeight, CeilingHeight;
    /// <summary>Heights at the start of the current tic (for smooth rendering of movers).</summary>
    public double PFloor, PCeiling;
    public int FloorPic, CeilingPic;
    public int LightLevel;
    public int Special, Tag;

    public readonly List<Line> Lines = new();
    public readonly List<Mobj> Things = new();
    public double MinX = double.MaxValue, MinY = double.MaxValue, MaxX = double.MinValue, MaxY = double.MinValue;
    public double CenterX, CenterY;

    /// <summary>The floor/ceiling mover currently acting on this sector, if any.</summary>
    public object SpecialData;
    public Mobj SoundTarget;
    public int SoundTraversed;
    public int ValidCount;
}

public sealed class Side
{
    public double TextureOffset, RowOffset;
    public int TopTexture, BottomTexture, MidTexture;
    public Sector Sector;
}

public sealed class Line
{
    public int Index;
    public Vertex V1, V2;
    public double Dx, Dy;
    public LineFlags Flags;
    public int Special, Tag;
    public Side Front, Back;
    public Sector FrontSector, BackSector;
    public double MinX, MinY, MaxX, MaxY;
    public int ValidCount;

    public bool TwoSided => Back != null;

    /// <summary>0 = front (right) side, 1 = back side.</summary>
    public int PointSide(double x, double y)
    {
        double cross = (y - V1.Y) * Dx - (x - V1.X) * Dy;
        return cross > 0 ? 1 : 0;
    }
}

public sealed class Seg
{
    public Vertex V1, V2;
    public double Offset;
    public double Angle;     // radians
    public int Side;         // 0 front, 1 back of its linedef
    public Line Line;
    public Side SideDef;
    public Sector FrontSector, BackSector;
    public double Length;
}

public sealed class Subsector
{
    public Sector Sector;
    public int FirstSeg, NumSegs;
}

public sealed class Node
{
    public double X, Y, Dx, Dy;
    // [child][top,bottom,left,right]
    public readonly double[,] BBox = new double[2, 4];
    public readonly int[] Children = new int[2];
    public const int SubsectorFlag = 0x8000;

    public int PointSide(double x, double y)
    {
        double dx = x - X, dy = y - Y;
        return dy * Dx >= Dy * dx ? 1 : 0;
    }
}

public struct MapThing
{
    public double X, Y;
    public int Angle, Type, Flags;
}
