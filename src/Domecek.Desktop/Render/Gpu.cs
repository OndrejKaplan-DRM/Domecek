using System.Collections.Concurrent;
using System.Numerics;
using Domecek.Graphics;
using Domecek.Voxel;
using Raylib_cs;

namespace Domecek.Desktop.Render;

/// <summary>Instanced face buffer on the GPU (see <see cref="FaceBuffer"/> for the 16-byte layout).</summary>
internal sealed unsafe class FaceVao : IDisposable
{
    public uint Vao, Vbo;
    public int Count;
    private const int GlUnsignedByte = 0x1401, GlUnsignedShort = 0x1403;

    /// <summary>Optional sub-ranges (one VAO each) so a direction bucket can be drawn alone.</summary>
    private uint[] _rangeVao;
    private int[] _rangeCount;

    public FaceVao(FaceBuffer fb, int[] ranges = null)
    {
        Count = fb.Count;
        if (Count == 0) return;
        Vao = Rlgl.LoadVertexArray();
        Rlgl.EnableVertexArray(Vao);
        fixed (byte* p = fb.Data) Vbo = Rlgl.LoadVertexBuffer(p, fb.Count * FaceBuffer.Stride, false);
        Attributes(0);
        Rlgl.DisableVertexArray();
        if (ranges != null)
        {
            int n = ranges.Length - 1;
            _rangeVao = new uint[n]; _rangeCount = new int[n];
            for (int r = 0; r < n; r++)
            {
                _rangeCount[r] = ranges[r + 1] - ranges[r];
                if (_rangeCount[r] == 0) continue;
                _rangeVao[r] = Rlgl.LoadVertexArray();
                Rlgl.EnableVertexArray(_rangeVao[r]);
                Rlgl.EnableVertexBuffer(Vbo);
                Attributes(ranges[r] * FaceBuffer.Stride);
                Rlgl.DisableVertexArray();
            }
        }
    }

    private static void Attributes(int baseOffset)
    {
        Rlgl.SetVertexAttribute(0, 4, GlUnsignedShort, false, FaceBuffer.Stride, baseOffset);
        Rlgl.EnableVertexAttribute(0);
        Rlgl.SetVertexAttributeDivisor(0, 1);
        Rlgl.SetVertexAttribute(1, 2, GlUnsignedShort, false, FaceBuffer.Stride, baseOffset + 8);
        Rlgl.EnableVertexAttribute(1);
        Rlgl.SetVertexAttributeDivisor(1, 1);
        Rlgl.SetVertexAttribute(2, 4, GlUnsignedByte, false, FaceBuffer.Stride, baseOffset + 12);
        Rlgl.EnableVertexAttribute(2);
        Rlgl.SetVertexAttributeDivisor(2, 1);
    }

    public void Draw()
    {
        if (Count == 0) return;
        Rlgl.EnableVertexArray(Vao);
        Rlgl.DrawVertexArrayInstanced(0, 6, Count);
        Rlgl.DisableVertexArray();
    }

    /// <summary>Draws only range r (e.g. one face direction).</summary>
    public int DrawRange(int r)
    {
        if (_rangeVao == null || _rangeCount[r] == 0) return 0;
        Rlgl.EnableVertexArray(_rangeVao[r]);
        Rlgl.DrawVertexArrayInstanced(0, 6, _rangeCount[r]);
        Rlgl.DisableVertexArray();
        return _rangeCount[r];
    }

    public void Dispose()
    {
        if (Count == 0) return;
        if (_rangeVao != null) foreach (var v in _rangeVao) if (v != 0) Rlgl.UnloadVertexArray(v);
        Rlgl.UnloadVertexBuffer(Vbo);
        Rlgl.UnloadVertexArray(Vao);
        Count = 0;
    }
}

/// <summary>Per-frame surface triangles (see <see cref="SurfaceBuilder"/> for the vertex layout).</summary>
internal sealed unsafe class SurfaceVbo : IDisposable
{
    private uint _vao, _vbo;
    private int _capacity, _count;
    private readonly int[] _loc;
    private static readonly (string name, int size)[] Attrs =
        { ("aPos", 3), ("aUv", 2), ("aT", 3), ("aB", 3), ("aN", 3), ("aRect", 4), ("aParam", 4), ("aBounds", 4) };
    private const int GlFloat = 0x1406;

    public SurfaceVbo(Shader sh)
    {
        _loc = Attrs.Select(a => Raylib.GetShaderLocationAttrib(sh, a.name)).ToArray();
    }

    public void Upload(float[] data, int vertices)
    {
        if (vertices > _capacity) Recreate(Math.Max(16384, vertices * 3 / 2));
        _count = vertices;
        if (vertices == 0) return;
        fixed (float* p = data) Rlgl.UpdateVertexBuffer(_vbo, p, vertices * SurfaceBuilder.Floats * 4, 0);
    }

    private void Recreate(int capacity)
    {
        Dispose();
        _capacity = capacity;
        _vao = Rlgl.LoadVertexArray();
        Rlgl.EnableVertexArray(_vao);
        _vbo = Rlgl.LoadVertexBuffer(null, capacity * SurfaceBuilder.Floats * 4, true);
        int off = 0, stride = SurfaceBuilder.Floats * 4;
        for (int i = 0; i < Attrs.Length; i++)
        {
            if (_loc[i] >= 0)
            {
                Rlgl.SetVertexAttribute((uint)_loc[i], Attrs[i].size, GlFloat, false, stride, off);
                Rlgl.EnableVertexAttribute((uint)_loc[i]);
            }
            off += Attrs[i].size * 4;
        }
        Rlgl.DisableVertexArray();
    }

    public void Draw()
    {
        if (_count == 0) return;
        Rlgl.EnableVertexArray(_vao);
        Rlgl.DrawVertexArray(0, _count);
        Rlgl.DisableVertexArray();
    }

    public void Dispose()
    {
        if (_vao == 0) return;
        Rlgl.UnloadVertexBuffer(_vbo);
        Rlgl.UnloadVertexArray(_vao);
        _vao = _vbo = 0;
        _capacity = 0;
    }
}

internal static unsafe class Gpu
{
    public static Texture2D Texture(uint[] rgba, int w, int h, TextureFilter filter = TextureFilter.Point)
    {
        uint id;
        fixed (uint* p = rgba) id = Rlgl.LoadTexture(p, w, h, PixelFormat.UncompressedR8G8B8A8, 1);
        var t = new Texture2D { Id = id, Width = w, Height = h, Mipmaps = 1, Format = PixelFormat.UncompressedR8G8B8A8 };
        Raylib.SetTextureFilter(t, filter);
        return t;
    }

    public static Texture2D FloatTexture(float[] rgba, int w, int h)
    {
        uint id;
        fixed (float* p = rgba) id = Rlgl.LoadTexture(p, w, h, PixelFormat.UncompressedR32G32B32A32, 1);
        var t = new Texture2D { Id = id, Width = w, Height = h, Mipmaps = 1, Format = PixelFormat.UncompressedR32G32B32A32 };
        Raylib.SetTextureFilter(t, TextureFilter.Point);
        return t;
    }

    public static Texture2D ByteTexture(byte[] gray, int w, int h)
    {
        uint id;
        fixed (byte* p = gray) id = Rlgl.LoadTexture(p, w, h, PixelFormat.UncompressedGrayscale, 1);
        var t = new Texture2D { Id = id, Width = w, Height = h, Mipmaps = 1, Format = PixelFormat.UncompressedGrayscale };
        Raylib.SetTextureFilter(t, TextureFilter.Point);
        return t;
    }

    public static void Bind(int slot, Texture2D t)
    {
        Rlgl.ActiveTextureSlot(slot);
        Rlgl.EnableTexture(t.Id);
    }

    public static void UnbindAll()
    {
        for (int i = 3; i >= 0; i--) { Rlgl.ActiveTextureSlot(i); Rlgl.EnableTexture(0); }
    }

    /// <summary>A WAD picture as an RGBA texture (transparent where the patch has no pixels).</summary>
    public static Texture2D PatchTexture(Patch p, uint[] pal)
    {
        var px = new uint[Math.Max(1, p.Width * p.Height)];
        for (int c = 0; c < p.Width; c++)
            foreach (var post in p.Columns[c])
                for (int r = 0; r < post.Length; r++)
                {
                    int row = post.Top + r;
                    if (row < 0 || row >= p.Height) continue;
                    px[row * p.Width + c] = (pal[p.Data[post.DataOffset + r]] & 0x00FFFFFFu) | 0xFF000000u;
                }
        return Texture(px, Math.Max(1, p.Width), Math.Max(1, p.Height));
    }

    /// <summary>
    /// Clip-space test of an axis-aligned box: false when all eight corners are outside one plane.
    /// (raymath matrices: clip = M · v with rows (M11..M14), (M21..M24), …)
    /// </summary>
    public static bool BoxVisible(Matrix4x4 m, Vector3 min, Vector3 max)
    {
        int outL = 0, outR = 0, outB = 0, outT = 0, outN = 0, outF = 0;
        for (int i = 0; i < 8; i++)
        {
            float x = (i & 1) != 0 ? max.X : min.X, y = (i & 2) != 0 ? max.Y : min.Y, z = (i & 4) != 0 ? max.Z : min.Z;
            float cx = x * m.M11 + y * m.M12 + z * m.M13 + m.M14;
            float cy = x * m.M21 + y * m.M22 + z * m.M23 + m.M24;
            float cz = x * m.M31 + y * m.M32 + z * m.M33 + m.M34;
            float cw = x * m.M41 + y * m.M42 + z * m.M43 + m.M44;
            if (cx < -cw) outL++;
            if (cx > cw) outR++;
            if (cy < -cw) outB++;
            if (cy > cw) outT++;
            if (cz < -cw) outN++;
            if (cz > cw) outF++;
        }
        return outL < 8 && outR < 8 && outB < 8 && outT < 8 && outN < 8 && outF < 8;
    }
}

/// <summary>GPU model of one sprite frame (levels of detail).</summary>
internal sealed class GpuModel
{
    public SpriteModel Model;
    public FaceVao[] Vaos;
    public VoxelMesh Mesh(int lod) => Model.Lods[Math.Min(lod, Model.Lods.Length - 1)];
    public FaceVao Vao(int lod) => Vaos[Math.Min(lod, Vaos.Length - 1)];
}

/// <summary>
/// Builds voxel models from sprite frames on a background thread and uploads them on the main
/// thread (a few per frame). Until a model is ready the renderer draws the flat sprite.
/// </summary>
internal sealed class ModelCache : IDisposable
{
    private readonly SpriteSet _sprites;
    private readonly uint[] _pal;
    private readonly Dictionary<string, GpuModel> _ready = new();
    private readonly HashSet<string> _requested = new();
    private readonly BlockingCollection<(string key, string sprite, SpriteFrame frame, bool solid, bool bright, bool weapon)> _queue = new();
    private readonly ConcurrentQueue<(string key, SpriteModel model)> _built = new();
    private readonly Thread _worker;
    private volatile bool _stop;

    public ModelCache(SpriteSet sprites, uint[] pal)
    {
        _sprites = sprites; _pal = pal;
        _worker = new Thread(Work) { IsBackground = true, Name = "voxel models", Priority = ThreadPriority.BelowNormal };
        _worker.Start();
    }

    private void Work()
    {
        foreach (var job in _queue.GetConsumingEnumerable())
        {
            if (_stop) return;
            SpriteModel m = null;
            try { m = SpriteModels.Build(job.frame, job.sprite, _pal, job.solid, job.bright, job.weapon); }
            catch (Exception e) { Console.WriteLine($"model {job.key}: {e.Message}"); m = null; }
            _built.Enqueue((job.key, m));
        }
    }

    public GpuModel Get(string sprite, int frame, bool solidDecoration, bool weapon = false, bool bright = false)
    {
        string key = (weapon ? "W:" : "") + sprite + (char)('A' + frame) + (bright ? "*" : "");
        if (_ready.TryGetValue(key, out var g)) return g;
        if (_requested.Add(key))
        {
            var fr = _sprites.GetFrame(sprite, frame);
            if (fr == null) { _ready[key] = null; return null; }
            _queue.Add((key, sprite, fr, solidDecoration, bright, weapon));
        }
        return null;
    }

    public void Add(string key, SpriteModel m) =>
        _ready[key] = m == null ? null : new GpuModel { Model = m, Vaos = m.Lods.Select(l => new FaceVao(l.Faces)).ToArray() };

    /// <summary>Uploads finished models; at most <paramref name="budget"/> per call.</summary>
    public void Upload(int budget = 12)
    {
        while (budget-- > 0 && _built.TryDequeue(out var b)) Add(b.key, b.model);
    }

    public int Pending => _queue.Count + _built.Count;

    public void Dispose()
    {
        _stop = true;
        _queue.CompleteAdding();
        foreach (var g in _ready.Values) if (g != null) foreach (var v in g.Vaos) v.Dispose();
        _ready.Clear();
    }
}
