namespace Domecek.Voxel;

/// <summary>
/// Faces as compact 16-byte records, drawn on the GPU with instancing (one instance = one face,
/// the vertex shader builds the two triangles). Record layout:
///   0  ushort x, y, z   – cell coordinates (map i, map j, map k for the world; model cells for models)
///   6  ushort a         – world: material id;   models: red + 256·green
///   8  ushort b         – world: sector index;  models: blue
///   10 ushort reserved
///   12 byte   cu, cv    – material cell (world)
///   14 byte   nf        – face direction 0..5 (render +X −X +Y −Y +Z −Z) + 8·flags
///   15 byte   ao        – four 2-bit occlusion levels (corners p0, p0+u, p0+u+v, p0+v)
/// About a sixth of the memory of plain indexed quads.
/// </summary>
public sealed class FaceBuffer
{
    public const int Stride = 16;
    public byte[] Data = new byte[Stride * 64];
    public int Count;
    public int Quads => Count;

    private void Grow()
    {
        if ((Count + 1) * Stride <= Data.Length) return;
        Array.Resize(ref Data, Data.Length * 2);
    }

    public void Add(int x, int y, int z, int a, int b, int cu, int cv, int nf, int ao0, int ao1, int ao2, int ao3)
    {
        Grow();
        int o = Count * Stride;
        var d = Data;
        d[o] = (byte)x; d[o + 1] = (byte)(x >> 8);
        d[o + 2] = (byte)y; d[o + 3] = (byte)(y >> 8);
        d[o + 4] = (byte)z; d[o + 5] = (byte)(z >> 8);
        d[o + 6] = (byte)a; d[o + 7] = (byte)(a >> 8);
        d[o + 8] = (byte)b; d[o + 9] = (byte)(b >> 8);
        d[o + 10] = 0; d[o + 11] = 0;
        d[o + 12] = (byte)cu; d[o + 13] = (byte)cv;
        d[o + 14] = (byte)nf;
        d[o + 15] = (byte)(ao0 | ao1 << 2 | ao2 << 4 | ao3 << 6);
        Count++;
    }

    public int X(int f) => Data[f * Stride] | Data[f * Stride + 1] << 8;
    public int Y(int f) => Data[f * Stride + 2] | Data[f * Stride + 3] << 8;
    public int Z(int f) => Data[f * Stride + 4] | Data[f * Stride + 5] << 8;
    public int A(int f) => Data[f * Stride + 6] | Data[f * Stride + 7] << 8;
    public int B(int f) => Data[f * Stride + 8] | Data[f * Stride + 9] << 8;
    public int N(int f) => Data[f * Stride + 14] & 7;

    /// <summary>Six render-space face directions: +X, −X, +Y, −Y, +Z, −Z, and the two edge axes of each face.</summary>
    public static readonly (int x, int y, int z)[] Dir = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
    public static readonly (int x, int y, int z)[] U = { (0, 0, -1), (0, 0, 1), (1, 0, 0), (1, 0, 0), (1, 0, 0), (-1, 0, 0) };
    public static readonly (int x, int y, int z)[] V = { (0, 1, 0), (0, 1, 0), (0, 0, -1), (0, 0, 1), (0, 1, 0), (0, 1, 0) };

    /// <summary>Converts a render-space direction to a map-space cell offset (render Z = −map y).</summary>
    public static (int di, int dj, int dk) ToMap(int x, int y, int z) => (x, -z, y);
}
