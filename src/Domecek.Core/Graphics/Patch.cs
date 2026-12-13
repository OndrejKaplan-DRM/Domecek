namespace Domecek.Graphics;

/// <summary>A vertical run of opaque pixels inside a patch column.</summary>
public readonly struct Post
{
    public readonly int Top;
    public readonly int Length;
    public readonly int DataOffset;   // index into Patch.Data where the run starts
    public Post(int top, int length, int dataOffset) { Top = top; Length = length; DataOffset = dataOffset; }
}

/// <summary>
/// Doom "picture" format used for sprites, wall patches and HUD graphics.
/// </summary>
public sealed class Patch
{
    public string Name;
    public int Width, Height, LeftOffset, TopOffset;
    public Post[][] Columns;
    public byte[] Data;

    public static Patch Parse(string name, byte[] d)
    {
        var p = new Patch
        {
            Name = name,
            Width = BitConverter.ToInt16(d, 0),
            Height = BitConverter.ToInt16(d, 2),
            LeftOffset = BitConverter.ToInt16(d, 4),
            TopOffset = BitConverter.ToInt16(d, 6),
            Data = d
        };
        p.Columns = new Post[p.Width][];
        var posts = new List<Post>(8);
        for (int x = 0; x < p.Width; x++)
        {
            posts.Clear();
            int o = BitConverter.ToInt32(d, 8 + x * 4);
            int lastTop = -1;
            while (o < d.Length && d[o] != 0xFF)
            {
                int top = d[o];
                // "Tall patch" convention: a delta not greater than the last one is relative.
                if (top <= lastTop) top = lastTop + top;
                int len = d[o + 1];
                posts.Add(new Post(top, len, o + 3));
                lastTop = top;
                o += len + 4;
            }
            p.Columns[x] = posts.ToArray();
        }
        return p;
    }
}
