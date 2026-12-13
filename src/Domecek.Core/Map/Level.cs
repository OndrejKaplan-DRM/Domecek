using Domecek.Graphics;
using Domecek.Wad;

namespace Domecek.Map;

/// <summary>Geometry of one map (E1M1 …) loaded from the WAD map lumps.</summary>
public sealed class Level
{
    public string Name;
    public Vertex[] Vertices;
    public Sector[] Sectors;
    public Side[] Sides;
    public Line[] Lines;
    public Seg[] Segs;
    public Subsector[] Subsectors;
    public Node[] Nodes;
    public MapThing[] Things;
    public byte[] Reject;

    // Blockmap
    public double BlockOriginX, BlockOriginY;
    public int BlockWidth, BlockHeight;
    public int[][] BlockLines;
    public const int BlockSize = 128;

    public static bool Exists(WadFile wad, string name) => wad.Has(name);

    public static Level Load(WadFile wad, string name, TextureSet tex)
    {
        int idx = wad.IndexOf(name);
        if (idx < 0) throw new KeyNotFoundException($"Map {name} not found");
        byte[] L(int off)
        {
            var lump = wad.Lumps[idx + off];
            return lump.Data;
        }
        var lv = new Level { Name = name };

        var vx = L(4);
        lv.Vertices = new Vertex[vx.Length / 4];
        for (int i = 0; i < lv.Vertices.Length; i++)
            lv.Vertices[i] = new Vertex(BitConverter.ToInt16(vx, i * 4), BitConverter.ToInt16(vx, i * 4 + 2));

        var sc = L(8);
        lv.Sectors = new Sector[sc.Length / 26];
        for (int i = 0; i < lv.Sectors.Length; i++)
        {
            int o = i * 26;
            lv.Sectors[i] = new Sector
            {
                Index = i,
                FloorHeight = BitConverter.ToInt16(sc, o),
                CeilingHeight = BitConverter.ToInt16(sc, o + 2),
                FloorPic = tex.FlatNum(WadFile.ReadName(sc, o + 4)),
                CeilingPic = tex.FlatNum(WadFile.ReadName(sc, o + 12)),
                LightLevel = BitConverter.ToInt16(sc, o + 20),
                Special = BitConverter.ToInt16(sc, o + 22),
                Tag = BitConverter.ToInt16(sc, o + 24),
            };
        }

        var sd = L(3);
        lv.Sides = new Side[sd.Length / 30];
        for (int i = 0; i < lv.Sides.Length; i++)
        {
            int o = i * 30;
            int sec = BitConverter.ToInt16(sd, o + 28);
            lv.Sides[i] = new Side
            {
                TextureOffset = BitConverter.ToInt16(sd, o),
                RowOffset = BitConverter.ToInt16(sd, o + 2),
                TopTexture = tex.TextureNum(WadFile.ReadName(sd, o + 4)),
                BottomTexture = tex.TextureNum(WadFile.ReadName(sd, o + 12)),
                MidTexture = tex.TextureNum(WadFile.ReadName(sd, o + 20)),
                Sector = lv.Sectors[Math.Clamp(sec, 0, lv.Sectors.Length - 1)],
            };
        }

        var ld = L(2);
        lv.Lines = new Line[ld.Length / 14];
        for (int i = 0; i < lv.Lines.Length; i++)
        {
            int o = i * 14;
            var v1 = lv.Vertices[BitConverter.ToUInt16(ld, o)];
            var v2 = lv.Vertices[BitConverter.ToUInt16(ld, o + 2)];
            int right = BitConverter.ToInt16(ld, o + 10);
            int left = BitConverter.ToInt16(ld, o + 12);
            var line = new Line
            {
                Index = i, V1 = v1, V2 = v2, Dx = v2.X - v1.X, Dy = v2.Y - v1.Y,
                Flags = (LineFlags)BitConverter.ToUInt16(ld, o + 4),
                Special = BitConverter.ToInt16(ld, o + 6),
                Tag = BitConverter.ToInt16(ld, o + 8),
                Front = right >= 0 && right < lv.Sides.Length ? lv.Sides[right] : null,
                Back = left >= 0 && left < lv.Sides.Length ? lv.Sides[left] : null,
                MinX = Math.Min(v1.X, v2.X), MaxX = Math.Max(v1.X, v2.X),
                MinY = Math.Min(v1.Y, v2.Y), MaxY = Math.Max(v1.Y, v2.Y),
            };
            if ((line.Flags & LineFlags.TwoSided) == 0) line.Back = null;
            line.FrontSector = line.Front?.Sector;
            line.BackSector = line.Back?.Sector;
            lv.Lines[i] = line;
        }

        var sg = L(5);
        lv.Segs = new Seg[sg.Length / 12];
        for (int i = 0; i < lv.Segs.Length; i++)
        {
            int o = i * 12;
            var line = lv.Lines[BitConverter.ToUInt16(sg, o + 6)];
            int side = BitConverter.ToInt16(sg, o + 8);
            var seg = new Seg
            {
                V1 = lv.Vertices[BitConverter.ToUInt16(sg, o)],
                V2 = lv.Vertices[BitConverter.ToUInt16(sg, o + 2)],
                Angle = BitConverter.ToUInt16(sg, o + 4) / 65536.0 * Math.PI * 2,
                Offset = BitConverter.ToInt16(sg, o + 10),
                Line = line, Side = side,
            };
            seg.SideDef = side == 0 ? line.Front : line.Back;
            seg.FrontSector = seg.SideDef?.Sector ?? line.FrontSector;
            seg.BackSector = line.TwoSided ? (side == 0 ? line.BackSector : line.FrontSector) : null;
            seg.Length = Math.Sqrt((seg.V2.X - seg.V1.X) * (seg.V2.X - seg.V1.X) + (seg.V2.Y - seg.V1.Y) * (seg.V2.Y - seg.V1.Y));
            lv.Segs[i] = seg;
        }

        var ss = L(6);
        lv.Subsectors = new Subsector[ss.Length / 4];
        for (int i = 0; i < lv.Subsectors.Length; i++)
        {
            var sub = new Subsector { NumSegs = BitConverter.ToUInt16(ss, i * 4), FirstSeg = BitConverter.ToUInt16(ss, i * 4 + 2) };
            sub.Sector = lv.Segs[sub.FirstSeg].FrontSector;
            lv.Subsectors[i] = sub;
        }

        var nd = L(7);
        lv.Nodes = new Node[nd.Length / 28];
        for (int i = 0; i < lv.Nodes.Length; i++)
        {
            int o = i * 28;
            var n = new Node
            {
                X = BitConverter.ToInt16(nd, o), Y = BitConverter.ToInt16(nd, o + 2),
                Dx = BitConverter.ToInt16(nd, o + 4), Dy = BitConverter.ToInt16(nd, o + 6),
            };
            for (int c = 0; c < 2; c++)
                for (int k = 0; k < 4; k++)
                    n.BBox[c, k] = BitConverter.ToInt16(nd, o + 8 + c * 8 + k * 2);
            n.Children[0] = BitConverter.ToUInt16(nd, o + 24);
            n.Children[1] = BitConverter.ToUInt16(nd, o + 26);
            lv.Nodes[i] = n;
        }

        var th = L(1);
        lv.Things = new MapThing[th.Length / 10];
        for (int i = 0; i < lv.Things.Length; i++)
        {
            int o = i * 10;
            lv.Things[i] = new MapThing
            {
                X = BitConverter.ToInt16(th, o), Y = BitConverter.ToInt16(th, o + 2),
                Angle = BitConverter.ToInt16(th, o + 4), Type = BitConverter.ToInt16(th, o + 6),
                Flags = BitConverter.ToInt16(th, o + 8),
            };
        }

        lv.Reject = L(9);
        lv.LoadBlockmap(L(10));
        lv.GroupLines();
        return lv;
    }

    private void LoadBlockmap(byte[] bm)
    {
        if (bm.Length < 8) { BuildBlockmap(); return; }
        BlockOriginX = BitConverter.ToInt16(bm, 0);
        BlockOriginY = BitConverter.ToInt16(bm, 2);
        BlockWidth = BitConverter.ToInt16(bm, 4);
        BlockHeight = BitConverter.ToInt16(bm, 6);
        BlockLines = new int[BlockWidth * BlockHeight][];
        var tmp = new List<int>();
        for (int i = 0; i < BlockLines.Length; i++)
        {
            int off = BitConverter.ToUInt16(bm, 8 + i * 2) * 2;
            tmp.Clear();
            // Each list starts with a 0 marker and ends with -1.
            for (int p = off + 2; p + 1 < bm.Length; p += 2)
            {
                int v = BitConverter.ToInt16(bm, p);
                if (v == -1) break;
                if (v >= 0 && v < Lines.Length) tmp.Add(v);
            }
            BlockLines[i] = tmp.ToArray();
        }
    }

    private void BuildBlockmap()
    {
        double minX = Vertices.Min(v => v.X), minY = Vertices.Min(v => v.Y);
        double maxX = Vertices.Max(v => v.X), maxY = Vertices.Max(v => v.Y);
        BlockOriginX = Math.Floor(minX) - 8; BlockOriginY = Math.Floor(minY) - 8;
        BlockWidth = (int)((maxX - BlockOriginX) / BlockSize) + 1;
        BlockHeight = (int)((maxY - BlockOriginY) / BlockSize) + 1;
        var lists = new List<int>[BlockWidth * BlockHeight];
        for (int i = 0; i < lists.Length; i++) lists[i] = new List<int>();
        foreach (var l in Lines)
        {
            int x0 = (int)((l.MinX - BlockOriginX) / BlockSize), x1 = (int)((l.MaxX - BlockOriginX) / BlockSize);
            int y0 = (int)((l.MinY - BlockOriginY) / BlockSize), y1 = (int)((l.MaxY - BlockOriginY) / BlockSize);
            for (int by = y0; by <= y1; by++)
                for (int bx = x0; bx <= x1; bx++)
                    lists[by * BlockWidth + bx].Add(l.Index);
        }
        BlockLines = lists.Select(l => l.ToArray()).ToArray();
    }

    private void GroupLines()
    {
        foreach (var l in Lines)
        {
            foreach (var s in new[] { l.FrontSector, l.BackSector })
            {
                if (s == null) continue;
                if (!s.Lines.Contains(l)) s.Lines.Add(l);
                s.MinX = Math.Min(s.MinX, l.MinX); s.MaxX = Math.Max(s.MaxX, l.MaxX);
                s.MinY = Math.Min(s.MinY, l.MinY); s.MaxY = Math.Max(s.MaxY, l.MaxY);
            }
        }
        foreach (var s in Sectors)
        {
            if (s.Lines.Count == 0) continue;
            s.CenterX = (s.MinX + s.MaxX) / 2;
            s.CenterY = (s.MinY + s.MaxY) / 2;
        }
    }

    public Subsector PointInSubsector(double x, double y)
    {
        if (Nodes.Length == 0) return Subsectors[0];
        int n = Nodes.Length - 1;
        while ((n & Node.SubsectorFlag) == 0)
        {
            var node = Nodes[n];
            n = node.Children[node.PointSide(x, y)];
        }
        return Subsectors[n & ~Node.SubsectorFlag];
    }

    public Sector SectorAt(double x, double y) => PointInSubsector(x, y).Sector;

    public bool Rejected(Sector a, Sector b)
    {
        if (Reject == null || Reject.Length == 0) return false;
        int bit = a.Index * Sectors.Length + b.Index;
        int by = bit >> 3;
        if (by >= Reject.Length) return false;
        return (Reject[by] & (1 << (bit & 7))) != 0;
    }

    /// <summary>Iterates line indices of all blocks overlapping the box.</summary>
    public void LinesInBox(double minX, double minY, double maxX, double maxY, List<Line> output, int validCount)
    {
        int x0 = (int)Math.Floor((minX - BlockOriginX) / BlockSize);
        int x1 = (int)Math.Floor((maxX - BlockOriginX) / BlockSize);
        int y0 = (int)Math.Floor((minY - BlockOriginY) / BlockSize);
        int y1 = (int)Math.Floor((maxY - BlockOriginY) / BlockSize);
        x0 = Math.Max(x0, 0); y0 = Math.Max(y0, 0);
        x1 = Math.Min(x1, BlockWidth - 1); y1 = Math.Min(y1, BlockHeight - 1);
        for (int by = y0; by <= y1; by++)
            for (int bx = x0; bx <= x1; bx++)
                foreach (int li in BlockLines[by * BlockWidth + bx])
                {
                    var l = Lines[li];
                    if (l.ValidCount == validCount) continue;
                    l.ValidCount = validCount;
                    output.Add(l);
                }
    }
}
