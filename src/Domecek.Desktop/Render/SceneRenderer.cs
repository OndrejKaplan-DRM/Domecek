using System.Numerics;
using Domecek.Game;
using Domecek.Graphics;
using Domecek.Map;
using Domecek.Voxel;
using Raylib_cs;

namespace Domecek.Desktop.Render;

/// <summary>
/// Draws the voxel world: chunk meshes (instanced faces), the moving slabs of doors and lifts,
/// sky faces, voxel models of things, sprites for projectiles and effects, the first-person
/// weapon, and the post pass (depth of field, tints, vignette).
/// </summary>
internal sealed unsafe class SceneRenderer : IDisposable
{
    private readonly GameSession _s;
    private readonly uint[] _pal;
    private Shader _world, _model, _sky, _bill, _post;
    private readonly Dictionary<(uint, string), int> _loc = new();

    private readonly MaterialAtlas _atlas;
    private Texture2D _atlasTex, _tableTex, _lightTex, _skyTex;
    private readonly float[] _table;
    private byte[] _lightBuf = Array.Empty<byte>();
    private string _skyName;

    private World _w;
    private VoxelWorld _vw;
    private WorldMesher _mesher;
    private sealed class ChunkGpu { public FaceVao Solid, Sky; public Vector3 Min, Max; public int[] Sectors; }
    private PortalCuller _culler;
    public int DrawnFaces, DrawnChunks;
    private ChunkGpu[] _chunks = Array.Empty<ChunkGpu>();
    private readonly Dictionary<int, HashSet<int>> _lineChunks = new();
    private List<int>[] _sectorChunks = Array.Empty<List<int>>();
    private sealed class SlabGpu { public WorldMesher.Slab Data; public FaceVao Solid, Sky; }
    private SlabGpu[] _floorSlab = Array.Empty<SlabGpu>(), _ceilSlab = Array.Empty<SlabGpu>();
    private int[] _sideTex = Array.Empty<int>();
    private int[] _sectorPics = Array.Empty<int>();
    private double[] _lastF = Array.Empty<double>(), _lastC = Array.Empty<double>();

    private readonly ModelCache _models;
    private readonly Dictionary<Patch, Texture2D> _patchTex = new();

    private RenderTexture2D _sceneRt, _weaponRt;
    private int _rtW, _rtH;
    private float _time;
    public string Status = "";
    public readonly long[] Prof = new long[6];
    public int PendingModels => _models.Pending;
    public double LastBuildMs;

    public SceneRenderer(GameSession s)
    {
        _s = s;
        _pal = s.Palette.Rgba[0];
        _world = Load(Shaders.WorldVs, Shaders.WorldFs);
        _model = Load(Shaders.ModelVs, Shaders.ModelFs);
        _sky = Load(Shaders.SkyVs, Shaders.SkyFs);
        _bill = Load(Shaders.BillboardVs, Shaders.BillboardFs);
        _post = Raylib.LoadShaderFromMemory(null, Shaders.PostFs);
        foreach (var sh in new[] { _world, _model, _sky })
        {
            Raylib.SetShaderValue(sh, Loc(sh, "texture0"), 0, ShaderUniformDataType.Int);
            Raylib.SetShaderValue(sh, Loc(sh, "texture1"), 1, ShaderUniformDataType.Int);
            Raylib.SetShaderValue(sh, Loc(sh, "texture2"), 2, ShaderUniformDataType.Int);
        }
        _atlas = new MaterialAtlas(s.Materials);
        _atlasTex = Gpu.Texture(_atlas.Pixels, _atlas.Width, _atlas.Height);
        int nm = _atlas.Rects.Length;
        int rows = (nm + 255) / 256;
        _table = new float[256 * rows * 4];
        _tableTex = Gpu.FloatTexture(_table, 256, rows);
        _models = new ModelCache(s.Sprites, _pal);
        _logoModel = ModelBuilder.Logo(2);
    }

    private VoxelModel _logoModel;
    private FaceVao _logoVao;

    private static Shader Load(string vs, string fs)
    {
        var sh = Raylib.LoadShaderFromMemory(vs, fs);
        if (sh.Id == 0 || sh.Id == Rlgl.GetShaderIdDefault()) throw new InvalidOperationException("A shader failed to compile (see the log above). The GPU needs OpenGL 3.3.");
        return sh;
    }

    private int Loc(Shader sh, string name)
    {
        if (_loc.TryGetValue((sh.Id, name), out int l)) return l;
        l = Raylib.GetShaderLocation(sh, name);
        _loc[(sh.Id, name)] = l;
        return l;
    }

    private void F(Shader sh, string n, float v) { int l = Loc(sh, n); if (l >= 0) Raylib.SetShaderValue(sh, l, v, ShaderUniformDataType.Float); }
    private void F2(Shader sh, string n, Vector2 v) { int l = Loc(sh, n); if (l >= 0) Raylib.SetShaderValue(sh, l, v, ShaderUniformDataType.Vec2); }
    private void F3(Shader sh, string n, Vector3 v) { int l = Loc(sh, n); if (l >= 0) Raylib.SetShaderValue(sh, l, v, ShaderUniformDataType.Vec3); }
    private void F4(Shader sh, string n, Vector4 v) { int l = Loc(sh, n); if (l >= 0) Raylib.SetShaderValue(sh, l, v, ShaderUniformDataType.Vec4); }
    private void I(Shader sh, string n, int v) { int l = Loc(sh, n); if (l >= 0) Raylib.SetShaderValue(sh, l, v, ShaderUniformDataType.Int); }
    private void M(Shader sh, string n, Matrix4x4 m) { int l = Loc(sh, n); if (l >= 0) Raylib.SetShaderValueMatrix(sh, l, m); }

    // ------------------------------------------------------------------ level geometry

    private void EnsureLevel(World w)
    {
        if (w == _w) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool reuse = _vw != null && _w != null && _vw.TryRebind(w.Level);
        _w = w;
        if (!reuse)
        {
            FreeLevel();
            _vw = new VoxelWorld(w.Level, _s.Textures, _s.Materials);
            _mesher = new WorldMesher(_vw);
            BuildAllChunks();
        }
        int ns = w.Level.Sectors.Length;
        _culler = new PortalCuller(w.Level);
        _floorSlab = new SlabGpu[ns]; _ceilSlab = new SlabGpu[ns];
        foreach (var m in _vw.MoverList) BuildSlabs(m);
        _sideTex = new int[w.Level.Sides.Length * 3];
        for (int i = 0; i < w.Level.Sides.Length; i++) SnapshotSide(i);
        _sectorPics = new int[ns * 2];
        _lastF = new double[ns]; _lastC = new double[ns];
        for (int i = 0; i < ns; i++)
        {
            _sectorPics[i * 2] = w.Level.Sectors[i].FloorPic; _sectorPics[i * 2 + 1] = w.Level.Sectors[i].CeilingPic;
            _lastF[i] = w.Level.Sectors[i].FloorHeight; _lastC[i] = w.Level.Sectors[i].CeilingHeight;
        }
        _sectorChunks = new List<int>[ns];
        for (int i = 0; i < ns; i++) _sectorChunks[i] = new List<int>();
        var seen = new HashSet<(int, int)>();
        for (int j = 0; j < _vw.Ny; j++)
            for (int i = 0; i < _vw.Nx; i++)
            {
                int s = _vw.ColSector[i + j * _vw.Nx];
                if (s < 0) continue;
                for (int kc = 0; kc < _vw.Cz; kc++)
                {
                    int c = (i >> 5) + (j >> 5) * _vw.Cx + kc * _vw.Cx * _vw.Cy;
                    if (_vw.Chunks[c] != null && seen.Add((s, c))) _sectorChunks[s].Add(c);
                }
            }
        if (_lightBuf.Length < 256 * ((ns + 255) / 256))
        {
            if (_lightTex.Id != 0) Raylib.UnloadTexture(_lightTex);
            _lightBuf = new byte[256 * ((ns + 255) / 256)];
            _lightTex = Gpu.ByteTexture(_lightBuf, 256, (ns + 255) / 256);
        }
        // Prepare models of everything already in the map.
        foreach (var mo in w.Mobjs)
            if (mo.State != null && !mo.Info.Flags.HasFlag(MF.Missile))
                _models.Get(mo.State.Sprite, mo.State.Frame, IsSolidDeco(mo.Info));
        LastBuildMs = sw.Elapsed.TotalMilliseconds;
        Status = $"{w.Level.Name}: {_vw.AllocatedChunks} chunks, built in {LastBuildMs:0} ms{(reuse ? " (reused)" : "")}";
    }

    private void BuildAllChunks()
    {
        var meshes = new ChunkMesh[_vw.Chunks.Length];
        Parallel.For(0, _vw.Chunks.Length, c => { if (_vw.Chunks[c] != null) meshes[c] = _mesher.BuildChunk(c); });
        _chunks = new ChunkGpu[_vw.Chunks.Length];
        _lineChunks.Clear();
        for (int c = 0; c < meshes.Length; c++) if (meshes[c] != null) Upload(meshes[c]);
    }

    private void Upload(ChunkMesh cm)
    {
        var old = _chunks[cm.Index];
        old?.Solid?.Dispose(); old?.Sky?.Dispose();
        _chunks[cm.Index] = new ChunkGpu
        {
            Solid = new FaceVao(cm.Solid, cm.DirStart), Sky = new FaceVao(cm.Sky),
            Min = new Vector3(cm.MinX, cm.MinY, cm.MinZ), Max = new Vector3(cm.MaxX, cm.MaxY, cm.MaxZ),
            Sectors = cm.Sectors.ToArray(),
        };
        foreach (int l in cm.Lines)
        {
            if (!_lineChunks.TryGetValue(l, out var set)) _lineChunks[l] = set = new HashSet<int>();
            set.Add(cm.Index);
        }
    }

    private void Remesh(IEnumerable<int> chunks)
    {
        foreach (int c in chunks.Distinct())
        {
            if (c < 0 || c >= _vw.Chunks.Length) continue;
            if (c >= _chunks.Length) Array.Resize(ref _chunks, _vw.Chunks.Length);
            Upload(_mesher.BuildChunk(c));
        }
    }

    private void BuildSlabs(MoverInfo m)
    {
        foreach (bool floor in new[] { true, false })
        {
            var arr = floor ? _floorSlab : _ceilSlab;
            var old = arr[m.Sector];
            old?.Solid.Dispose(); old?.Sky.Dispose();
            var d = _mesher.BuildSlab(m, floor);
            arr[m.Sector] = new SlabGpu { Data = d, Solid = new FaceVao(d.Solid), Sky = new FaceVao(d.Sky) };
        }
    }

    private void SnapshotSide(int i)
    {
        var sd = _w.Level.Sides[i];
        _sideTex[i * 3] = sd.TopTexture; _sideTex[i * 3 + 1] = sd.MidTexture; _sideTex[i * 3 + 2] = sd.BottomTexture;
    }

    /// <summary>Reacts to switches, texture changes and sectors moving outside their predicted range.</summary>
    private void UpdateGeometry()
    {
        var lvl = _w.Level;
        var dirty = new List<int>();
        var slabs = new HashSet<int>();
        for (int i = 0; i < lvl.Sectors.Length; i++)
        {
            var sec = lvl.Sectors[i];
            if (sec.FloorHeight != _lastF[i] || sec.CeilingHeight != _lastC[i])
            {
                _lastF[i] = sec.FloorHeight; _lastC[i] = sec.CeilingHeight;
                bool wasMover = _vw.Movers[i] != null;
                var d = _vw.EnsureRange(sec);
                if (d.Count > 0 || !wasMover) { dirty.AddRange(d); slabs.Add(i); }
            }
            if (sec.FloorPic != _sectorPics[i * 2] || sec.CeilingPic != _sectorPics[i * 2 + 1])
            {
                _sectorPics[i * 2] = sec.FloorPic; _sectorPics[i * 2 + 1] = sec.CeilingPic;
                dirty.AddRange(_sectorChunks[i]);
                if (_vw.Movers[i] != null) slabs.Add(i);
                foreach (var l in sec.Lines)
                {
                    var o = l.FrontSector == sec ? l.BackSector : l.FrontSector;
                    if (o != null && _vw.Movers[o.Index] != null) slabs.Add(o.Index);
                }
            }
        }
        for (int i = 0; i < lvl.Sides.Length; i++)
        {
            var sd = lvl.Sides[i];
            if (sd.TopTexture == _sideTex[i * 3] && sd.MidTexture == _sideTex[i * 3 + 1] && sd.BottomTexture == _sideTex[i * 3 + 2]) continue;
            SnapshotSide(i);
            foreach (var l in lvl.Lines)
            {
                if (l.Front != sd && l.Back != sd) continue;
                if (_lineChunks.TryGetValue(l.Index, out var set)) dirty.AddRange(set);
                for (int s = 0; s < _floorSlab.Length; s++)
                    if ((_floorSlab[s]?.Data.Lines.Contains(l.Index) ?? false) || (_ceilSlab[s]?.Data.Lines.Contains(l.Index) ?? false)) slabs.Add(s);
            }
        }
        if (dirty.Count > 0) Remesh(dirty);
        foreach (int s in slabs) if (_vw.Movers[s] != null) BuildSlabs(_vw.Movers[s]);
    }

    private void FreeLevel()
    {
        foreach (var c in _chunks) { c?.Solid?.Dispose(); c?.Sky?.Dispose(); }
        foreach (var s in _floorSlab.Concat(_ceilSlab)) { s?.Solid.Dispose(); s?.Sky.Dispose(); }
        _chunks = Array.Empty<ChunkGpu>();
        _floorSlab = _ceilSlab = Array.Empty<SlabGpu>();
    }

    private static bool IsSolidDeco(MobjInfo info) => info.Flags.HasFlag(MF.Solid) && !info.Flags.HasFlag(MF.Shootable) || info.Name == "Barrel";

    // ------------------------------------------------------------------ per-frame state

    private void UploadTables(World w)
    {
        _atlas.FillTable(_table, _s.Textures.WallTranslation, _s.Textures.FlatTranslation);
        Raylib.UpdateTexture(_tableTex, _table);
        var secs = w.Level.Sectors;
        for (int i = 0; i < secs.Length; i++) _lightBuf[i] = (byte)Math.Clamp(secs[i].LightLevel, 0, 255);
        Raylib.UpdateTexture(_lightTex, _lightBuf);
        string sky = GameSession.SkyTexture(w.Level.Name);
        if (sky != _skyName)
        {
            if (_skyTex.Id != 0) Raylib.UnloadTexture(_skyTex);
            int ti = Math.Max(0, _s.Textures.TextureNum(sky));
            var t = _s.Textures.Walls[ti];
            var px = new uint[t.Width * t.Height];
            for (int x = 0; x < t.Width; x++) for (int y = 0; y < t.Height; y++) px[y * t.Width + x] = _pal[t.Pixels[x * t.Height + y]] | 0xFF000000u;
            _skyTex = Gpu.Texture(px, t.Width, t.Height, TextureFilter.Bilinear);
            Raylib.SetTextureWrap(_skyTex, TextureWrap.Repeat);
            _skyName = sky;
        }
    }

    private readonly Vector4[] _dlPos = new Vector4[16], _dlCol = new Vector4[16];
    private int _dlCount;

    private void CollectLights(ViewState v, Player p)
    {
        var lights = new List<(double d, Vector4 pos, Vector4 col)>();
        foreach (var mo in v.World.Mobjs)
        {
            if (mo.Removed || mo.State == null || !mo.State.Bright) continue;
            if (mo.Player != null) continue;
            double dx = mo.X - v.X, dy = mo.Y - v.Y;
            double d = Math.Sqrt(dx * dx + dy * dy);
            if (d > 2000) continue;
            var fr = _s.Sprites.GetFrame(mo.State.Sprite, mo.State.Frame);
            var patch = fr?.Patches[0];
            if (patch == null) continue;
            uint c = GlowOf(patch);
            bool missile = mo.Info.Flags.HasFlag(MF.Missile);
            float k = missile ? 2.4f : mo.Info.DoomEdNum >= 0 ? 0.9f : 1.6f;
            float radius = Math.Clamp(patch.Height * 4f, 128, missile ? 360 : 260);
            var pos = new Vector4((float)mo.X, (float)(mo.Z + Math.Min(patch.TopOffset, mo.Height + 8) * 0.6), (float)-mo.Y, radius);
            lights.Add((d - (missile ? 400 : 0), pos, new Vector4((c & 0xFF) / 255f * k, ((c >> 8) & 0xFF) / 255f * k, ((c >> 16) & 0xFF) / 255f * k, 1)));
        }
        lights.Sort((a, b) => a.d.CompareTo(b.d));
        _dlCount = 0;
        if (p != null && v.FirstPerson && p.ExtraLight > 0)
        {
            double fx = Math.Cos(v.Yaw), fy = Math.Sin(v.Yaw);
            _dlPos[_dlCount] = new Vector4((float)(v.X + fx * 40), (float)v.Z, (float)-(v.Y + fy * 40), 420);
            float k = 0.6f + 0.35f * p.ExtraLight;
            _dlCol[_dlCount++] = new Vector4(1.0f * k, 0.78f * k, 0.45f * k, 1);
        }
        foreach (var l in lights)
        {
            if (_dlCount >= 16) break;
            _dlPos[_dlCount] = l.pos; _dlCol[_dlCount++] = l.col;
        }
    }

    private readonly Dictionary<Patch, uint> _glow = new();

    private uint GlowOf(Patch p)
    {
        if (_glow.TryGetValue(p, out uint c)) return c;
        var lum = new List<(double, uint)>();
        for (int x = 0; x < p.Width; x++)
            foreach (var post in p.Columns[x])
                for (int r = 0; r < post.Length; r++)
                {
                    uint k = _pal[p.Data[post.DataOffset + r]];
                    lum.Add((0.3 * (k & 0xFF) + 0.59 * ((k >> 8) & 0xFF) + 0.11 * ((k >> 16) & 0xFF), k));
                }
        lum.Sort((a, b) => b.Item1.CompareTo(a.Item1));
        int n = Math.Max(1, lum.Count / 4);
        double rr = 0, gg = 0, bb = 0;
        for (int i = 0; i < Math.Min(n, lum.Count); i++) { rr += lum[i].Item2 & 0xFF; gg += (lum[i].Item2 >> 8) & 0xFF; bb += (lum[i].Item2 >> 16) & 0xFF; }
        // Saturate a little so fire looks like fire.
        double max = Math.Max(1, Math.Max(rr, Math.Max(gg, bb)));
        c = (uint)(rr / max * 255) | (uint)(gg / max * 255) << 8 | (uint)(bb / max * 255) << 16;
        _glow[p] = c;
        return c;
    }

    private Texture2D PatchTex(Patch p)
    {
        if (_patchTex.TryGetValue(p, out var t)) return t;
        t = Gpu.PatchTexture(p, _pal);
        _patchTex[p] = t;
        return t;
    }

    // ------------------------------------------------------------------ frame

    public void Render(ViewState v, double frac, int sw, int sh)
    {
        _time = (float)(_s.GameTic + frac) / 35f;
        if (v.World == null) { Raylib.ClearBackground(Color.Black); return; }
        long a0 = System.Diagnostics.Stopwatch.GetTimestamp();
        EnsureLevel(v.World);
        UpdateGeometry();
        long a1 = System.Diagnostics.Stopwatch.GetTimestamp();
        UploadTables(v.World);
        _models.Upload();
        var player = v.World == _s.World ? _s.Player : null;
        CollectLights(v, player);
        long a2 = System.Diagnostics.Stopwatch.GetTimestamp();
        Prof[0] += a1 - a0; Prof[1] += a2 - a1;

        int scale = Math.Clamp(_s.RenderScale, 25, 100);
        int w = Math.Max(64, sw * scale / 100), h = Math.Max(48, sh * scale / 100);
        if (w != _rtW || h != _rtH)
        {
            if (_rtW > 0) { Raylib.UnloadRenderTexture(_sceneRt); Raylib.UnloadRenderTexture(_weaponRt); }
            _sceneRt = Raylib.LoadRenderTexture(w, h);
            _weaponRt = Raylib.LoadRenderTexture(w, h);
            Raylib.SetTextureFilter(_sceneRt.Texture, TextureFilter.Bilinear);
            Raylib.SetTextureFilter(_weaponRt.Texture, TextureFilter.Bilinear);
            _rtW = w; _rtH = h;
        }

        // Camera: render X = map x, Y = map z, Z = −map y.
        var eye = new Vector3((float)v.X, (float)v.Z, (float)-v.Y);
        double cp = Math.Cos(v.Pitch);
        var fwd = new Vector3((float)(Math.Cos(v.Yaw) * cp), (float)Math.Sin(v.Pitch), (float)(-Math.Sin(v.Yaw) * cp));
        float vfov = VerticalFov();
        var cam = new Camera3D(eye, eye + fwd, Vector3.UnitY, vfov, CameraProjection.Perspective);

        Raylib.BeginTextureMode(_sceneRt);
        Raylib.ClearBackground(new Color(0, 0, 0, 255));
        Rlgl.SetClipPlanes(2, 12000);
        Raylib.BeginMode3D(cam);
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableColorBlend();
        var view = Rlgl.GetMatrixModelview();
        var proj = Rlgl.GetMatrixProjection();
        var vp = Raymath.MatrixMultiply(view, proj);
        long b0 = System.Diagnostics.Stopwatch.GetTimestamp();
        DrawWorld(v, vp, eye, player);
        Rlgl.DrawRenderBatchActive();
        long b1 = System.Diagnostics.Stopwatch.GetTimestamp();
        DrawThings(v, vp, eye, cam, player);
        Rlgl.DrawRenderBatchActive();
        long b2 = System.Diagnostics.Stopwatch.GetTimestamp();
        Prof[2] += b1 - b0; Prof[3] += b2 - b1;
        Rlgl.EnableColorBlend();
        Raylib.EndMode3D();
        Raylib.EndTextureMode();

        bool weapon = player != null && v.FirstPerson && (player.WeaponSprite.State != null || player.FlashSprite.State != null);
        Raylib.BeginTextureMode(_weaponRt);
        Raylib.ClearBackground(new Color(0, 0, 0, 0));
        if (weapon) DrawWeapon(player, v);
        if (v.Logo) DrawLogo(vfov);
        Raylib.EndTextureMode();
        weapon |= v.Logo;

        // Post: depth of field, tints, vignette; then the weapon through the same pass without blur.
        var tint = _s.Tint;
        void Post(RenderTexture2D rt, bool dofOn, float extraBlur, bool keepAlpha)
        {
            Raylib.BeginShaderMode(_post);
            F2(_post, "texel", new Vector2(1f / _rtW, 1f / _rtH));
            F(_post, "dofOn", dofOn ? 1 : 0);
            F(_post, "extraBlur", extraBlur);
            F(_post, "maxRadius", 5.5f * _rtH / 540f);
            F4(_post, "tint", new Vector4(tint.r, tint.g, tint.b, tint.a));
            F(_post, "inverse", _s.Inverse ? 1 : 0);
            F(_post, "dim", v.Dim);
            F(_post, "keepAlpha", keepAlpha ? 1 : 0);
            Raylib.DrawTexturePro(rt.Texture, new Rectangle(0, 0, _rtW, -_rtH), new Rectangle(0, 0, sw, sh), Vector2.Zero, 0, Color.White);
            Raylib.EndShaderMode();
        }
        Rlgl.DisableColorBlend();
        Post(_sceneRt, _s.DepthOfField || v.Blur > 0, v.Blur * 0.6f, false);
        Rlgl.EnableColorBlend();
        if (weapon) Post(_weaponRt, false, 0, true);
    }

    /// <summary>Field of view is set horizontally for 16:9; other shapes keep the same vertical angle.</summary>
    private float VerticalFov()
    {
        double hfov = _s.FieldOfView * Math.PI / 180;
        return (float)(2 * Math.Atan(Math.Tan(hfov / 2) / (16.0 / 9.0)) * 180 / Math.PI);
    }

    private void Common(Shader sh, Vector3 eye, Player player)
    {
        F3(sh, "camPos", eye);
        F(sh, "time", _time);
        F(sh, "extraLight", player != null ? player.ExtraLight * 16 : 0);
        F(sh, "lightAmp", _s.LightAmp ? 1 : 0);
        I(sh, "dlCount", _dlCount);
        int lp = Loc(sh, "dlPos"), lc = Loc(sh, "dlCol");
        if (lp >= 0) Raylib.SetShaderValueV(sh, lp, _dlPos, ShaderUniformDataType.Vec4, 16);
        if (lc >= 0) Raylib.SetShaderValueV(sh, lc, _dlCol, ShaderUniformDataType.Vec4, 16);
        bool dof = _s.DepthOfField;
        F4(sh, "dof", dof ? new Vector4(44, 6, 1500, 4200) : new Vector4(-1, -2, 1e6f, 2e6f));
    }

    private void DrawWorld(ViewState v, Matrix4x4 vp, Vector3 eye, Player player)
    {
        var vw = _vw;
        var origin = new Vector3((float)vw.Ox, (float)vw.Oz, (float)-vw.Oy);
        double hfov = _s.FieldOfView * Math.PI / 180;
        double aspect = (double)_rtW / _rtH;
        double halfH = Math.Atan(Math.Tan(hfov / 2) / (16.0 / 9.0) * aspect);
        _vis = _culler.Compute(v.X, v.Y, v.Yaw, halfH);
        var visible = new List<ChunkGpu>(512);
        foreach (var c in _chunks)
        {
            if (c == null || (c.Solid.Count == 0 && c.Sky.Count == 0)) continue;
            bool any = false;
            foreach (int s in c.Sectors) if (_vis[s]) { any = true; break; }
            if (any && Gpu.BoxVisible(vp, c.Min, c.Max)) visible.Add(c);
        }
        DrawnChunks = visible.Count; DrawnFaces = 0;

        // Sky faces
        Rlgl.EnableShader(_sky.Id);
        M(_sky, "mvp", vp); M(_sky, "matModel", Matrix4x4.Identity);
        F3(_sky, "origin", origin); F(_sky, "cellSize", VoxelWorld.S); F3(_sky, "offset", Vector3.Zero);
        F3(_sky, "camPos", eye); F2(_sky, "skySize", new Vector2(_skyTex.Width, _skyTex.Height));
        Gpu.Bind(0, _skyTex);
        foreach (var c in visible) c.Sky.Draw();
        DrawSlabs(_sky, true, origin, v);

        // Textured faces
        Rlgl.EnableShader(_world.Id);
        M(_world, "mvp", vp); M(_world, "matModel", Matrix4x4.Identity);
        F3(_world, "origin", origin); F(_world, "cellSize", VoxelWorld.S); F3(_world, "offset", Vector3.Zero);
        Common(_world, eye, player);
        Gpu.Bind(0, _atlasTex); Gpu.Bind(1, _tableTex); Gpu.Bind(2, _lightTex);
        foreach (var c in visible)
        {
            // Whole direction buckets that face away from the camera are skipped.
            if (eye.X > c.Min.X) DrawnFaces += c.Solid.DrawRange(0);
            if (eye.X < c.Max.X) DrawnFaces += c.Solid.DrawRange(1);
            if (eye.Y > c.Min.Y) DrawnFaces += c.Solid.DrawRange(2);
            if (eye.Y < c.Max.Y) DrawnFaces += c.Solid.DrawRange(3);
            if (eye.Z > c.Min.Z) DrawnFaces += c.Solid.DrawRange(4);
            if (eye.Z < c.Max.Z) DrawnFaces += c.Solid.DrawRange(5);
        }
        DrawSlabs(_world, false, origin, v);
        Gpu.UnbindAll();
        Rlgl.DisableShader();
    }

    private void DrawSlabs(Shader sh, bool sky, Vector3 origin, ViewState v)
    {
        double frac = _frac;
        foreach (var m in _vw.MoverList)
        {
            if (_vis != null && !_vis[m.Sector]) continue;
            var sec = _w.Level.Sectors[m.Sector];
            for (int f = 0; f < 2; f++)
            {
                var slab = f == 0 ? _floorSlab[m.Sector] : _ceilSlab[m.Sector];
                if (slab == null) continue;
                var vao = sky ? slab.Sky : slab.Solid;
                if (vao.Count == 0) continue;
                double cur = f == 0 ? Lerp(sec.PFloor, sec.FloorHeight, frac) : Lerp(sec.PCeiling, sec.CeilingHeight, frac);
                double build = f == 0 ? m.F0 : m.C0;
                F3(sh, "origin", new Vector3(origin.X, (float)(slab.Data.Z0 + cur - build), origin.Z));
                vao.Draw();
            }
        }
        F3(sh, "origin", origin);
    }

    private double _frac;
    private bool[] _vis;
    public void SetFrac(double f) => _frac = f;
    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private void DrawThings(ViewState v, Matrix4x4 vp, Vector3 eye, Camera3D cam, Player player)
    {
        double frac = _frac;
        var billboards = new List<(Mobj mo, double x, double y, double z)>();
        Rlgl.EnableShader(_model.Id);
        Common(_model, eye, player);
        foreach (var mo in v.World.Mobjs)
        {
            if (mo.Removed || mo.State == null || mo.State.Sprite == null || mo.State.Sprite == "TNT1") continue;
            if (mo == v.World.Player.Mo && (v.FirstPerson || v.World == _s.TitleWorld)) continue;
            double x = mo.X, y = mo.Y, z = mo.Z;
            if (Math.Abs(mo.X - mo.PX) + Math.Abs(mo.Y - mo.PY) < 64) { x = Lerp(mo.PX, mo.X, frac); y = Lerp(mo.PY, mo.Y, frac); z = Lerp(mo.PZ, mo.Z, frac); }
            double dx = x - v.X, dy = y - v.Y;
            double fwd = dx * Math.Cos(v.Yaw) + dy * Math.Sin(v.Yaw);
            if (fwd < -64 && dx * dx + dy * dy > 128 * 128) continue;
            if (dx * dx + dy * dy > 6000 * 6000) continue;
            if (_vis != null && !_vis[mo.Sector.Index]) continue;
            float rad = (float)Math.Max(mo.Radius, 24);
            if (!Gpu.BoxVisible(vp, new Vector3((float)x - rad, (float)z - 8, (float)-y - rad), new Vector3((float)x + rad, (float)(z + Math.Max(mo.Height, 32) + 40), (float)-y + rad))) continue;
            var info = mo.Info;
            bool effect = info.Flags.HasFlag(MF.Missile) || (info.DoomEdNum < 0 && info.Name != "Player" && !info.Flags.HasFlag(MF.CountKill) && !info.Flags.HasFlag(MF.Special));
            GpuModel g = effect ? null : _models.Get(mo.State.Sprite, mo.State.Frame, IsSolidDeco(info));
            if (g == null) { billboards.Add((mo, x, y, z)); continue; }
            double yaw;
            if (info.Flags.HasFlag(MF.Special)) { yaw = _time * 1.3 + (mo.SpawnPoint.X + mo.SpawnPoint.Y) * 0.01; z += 3 + 2 * Math.Sin(_time * 2.2 + mo.SpawnPoint.X * 0.1); }
            else if (g.Model.FaceCamera) yaw = Math.Atan2(v.Y - y, v.X - x);
            else
            {
                double pa = mo.PAngle, a = mo.Angle;
                double d = World.AngleDiff(a, pa);
                yaw = Math.Abs(d) < Math.PI / 2 ? pa + d * frac : a;
            }
            var mm = Raymath.MatrixMultiply(Raymath.MatrixRotateY((float)yaw), Raymath.MatrixTranslate((float)x, (float)z, (float)-y));
            M(_model, "mvp", Raymath.MatrixMultiply(mm, vp));
            M(_model, "matModel", mm);
            F3(_model, "origin", g.Model.Origin); F(_model, "cellSize", g.Model.Cell); F3(_model, "offset", Vector3.Zero);
            F(_model, "level", mo.Sector.LightLevel);
            F(_model, "fullBright", mo.State.Bright ? 1 : 0);
            F(_model, "fuzz", mo.Is(MF.Shadow) ? 1 : 0);
            F(_model, "forceSharp", 0);
            g.Vao.Draw();
        }
        Rlgl.DisableShader();

        // Projectiles and effects: camera-facing sprites (upright, like the original).
        Raylib.BeginShaderMode(_bill);
        F3(_bill, "camPos", eye);
        F4(_bill, "dof", _s.DepthOfField ? new Vector4(44, 6, 1500, 4200) : new Vector4(-1, -2, 1e6f, 2e6f));
        var right = new Vector3((float)Math.Sin(v.Yaw), 0, (float)Math.Cos(v.Yaw));
        foreach (var (mo, x, y, z) in billboards)
        {
            var fr = _s.Sprites.GetFrame(mo.State.Sprite, mo.State.Frame);
            if (fr == null) continue;
            double ang = Math.Atan2(mo.Y - v.Y, mo.X - v.X);
            int rot = fr.Rotates ? (int)(((ang - mo.Angle + Math.PI + Math.PI / 8) % (Math.PI * 2) + Math.PI * 2) % (Math.PI * 2) / (Math.PI / 4)) & 7 : 0;
            var p = fr.Patches[rot];
            if (p == null) continue;
            bool flip = fr.Flip[rot];
            var tex = PatchTex(p);
            double dist = Math.Sqrt((x - v.X) * (x - v.X) + (y - v.Y) * (y - v.Y));
            double b = mo.State.Bright || _s.LightAmp ? 1 : VoxelRaycaster.DoomLight(Math.Min(255, mo.Sector.LightLevel + (player?.ExtraLight ?? 0) * 16), dist);
            byte cb = (byte)Math.Clamp(b * 255, 0, 255);
            var basePos = new Vector3((float)x, (float)z, (float)-y);
            var left = basePos - right * p.LeftOffset;
            var rgt = left + right * p.Width;
            float top = (float)(z + p.TopOffset), bot = top - p.Height;
            float u0 = flip ? 1 : 0, u1 = flip ? 0 : 1;
            Rlgl.SetTexture(tex.Id);
            Rlgl.Begin(DrawMode.Quads);
            Rlgl.Color4ub(cb, cb, cb, 255);
            Rlgl.TexCoord2f(u0, 0); Rlgl.Vertex3f(left.X, top, left.Z);
            Rlgl.TexCoord2f(u0, 1); Rlgl.Vertex3f(left.X, bot, left.Z);
            Rlgl.TexCoord2f(u1, 1); Rlgl.Vertex3f(rgt.X, bot, rgt.Z);
            Rlgl.TexCoord2f(u1, 0); Rlgl.Vertex3f(rgt.X, top, rgt.Z);
            Rlgl.End();
            Rlgl.SetTexture(0);
        }
        Rlgl.DrawRenderBatchActive();
        Raylib.EndShaderMode();
    }

    /// <summary>The title logo floats in front of the attract camera, above the world (own pass, no depth clash).</summary>
    private void DrawLogo(float vfov)
    {
        _logoVao ??= new FaceVao(_logoModel.Faces);
        var cam = new Camera3D(new Vector3(0, 0, 0), new Vector3(1, 0, 0), Vector3.UnitY, vfov, CameraProjection.Perspective);
        Rlgl.SetClipPlanes(2, 2000);
        Raylib.BeginMode3D(cam);
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableColorBlend();
        var vp = Raymath.MatrixMultiply(Rlgl.GetMatrixModelview(), Rlgl.GetMatrixProjection());
        Rlgl.EnableShader(_model.Id);
        Common(_model, new Vector3(0, 0, 0), null);
        I(_model, "dlCount", 0);
        // The model's front (+f) faces the camera: turn it half round, with a slow sway.
        double yaw = Math.PI + Math.Sin(_time * 0.6) * 0.16;
        double pitch = Math.Sin(_time * 0.43) * 0.05;
        var mm = Raymath.MatrixMultiply(Raymath.MatrixMultiply(Raymath.MatrixRotateY((float)yaw), Raymath.MatrixRotateZ((float)pitch)), Raymath.MatrixTranslate(240, 52, 0));
        M(_model, "mvp", Raymath.MatrixMultiply(mm, vp));
        M(_model, "matModel", mm);
        F3(_model, "origin", _logoModel.Origin); F(_model, "cellSize", _logoModel.Cell); F3(_model, "offset", Vector3.Zero);
        F(_model, "level", 255); F(_model, "fullBright", 1); F(_model, "fuzz", 0); F(_model, "forceSharp", 1);
        _logoVao.Draw();
        Rlgl.DisableShader();
        Rlgl.EnableColorBlend();
        Raylib.EndMode3D();
    }

    /// <summary>Weapon as a shallow voxel relief, orthographic, placed where the original drew it.</summary>
    private void DrawWeapon(Player p, ViewState v)
    {
        // A 200-unit-tall orthographic view; x 0..320 is the original 4:3 screen, centred.
        var cam = new Camera3D(new Vector3(400, 100, -160), new Vector3(0, 100, -160), Vector3.UnitY, 200, CameraProjection.Orthographic);
        Rlgl.SetClipPlanes(1, 1000);
        Raylib.BeginMode3D(cam);
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableColorBlend();
        var vp = Raymath.MatrixMultiply(Rlgl.GetMatrixModelview(), Rlgl.GetMatrixProjection());
        Rlgl.EnableShader(_model.Id);
        // Light is computed as if the weapon were at arm's length.
        Common(_model, new Vector3(0, 60, -160), p);
        I(_model, "dlCount", 0);
        double shift = _s.HudMode == HudStyle.Classic ? 16 : 0;
        foreach (var psp in new[] { p.WeaponSprite, p.FlashSprite })
        {
            if (psp.State == null) continue;
            var g = _models.Get(psp.State.Sprite, psp.State.Frame, false, weapon: true);
            if (g == null) continue;
            // Local (l, z) → screen (sx + l, sy − z); render Y = 200 − screenY, render Z = −screenX.
            float sx = (float)psp.Sx, sy = (float)(psp.Sy + shift);
            // Turn the relief slightly around the middle of the picture so its depth shows.
            var mdl = g.Model;
            float lc = mdl.L0 + mdl.Nl * mdl.Cell / 2, zc = mdl.Z0 + mdl.Nz * mdl.Cell / 2;
            var toCenter = Raymath.MatrixTranslate(0, -zc, lc);
            var turn = Raymath.MatrixMultiply(Raymath.MatrixRotateY(0.20f), Raymath.MatrixRotateZ(-0.09f));
            var back = Raymath.MatrixTranslate(0, zc, -lc);
            var mm = Raymath.MatrixMultiply(Raymath.MatrixMultiply(Raymath.MatrixMultiply(toCenter, turn), back), Raymath.MatrixTranslate(0, 200 - sy, -sx));
            M(_model, "mvp", Raymath.MatrixMultiply(mm, vp));
            M(_model, "matModel", mm);
            F3(_model, "origin", g.Model.Origin); F(_model, "cellSize", g.Model.Cell); F3(_model, "offset", Vector3.Zero);
            double level = p.Mo?.Sector.LightLevel ?? 160;
            F(_model, "level", (float)Math.Min(255, level + 40));
            F(_model, "fullBright", psp.State.Bright ? 1 : 0);
            F(_model, "fuzz", p.Powers[(int)PowerType.Invisibility] > 4 * 32 || (p.Powers[(int)PowerType.Invisibility] & 8) != 0 ? 1 : 0);
            F(_model, "forceSharp", 1);
            g.Vao.Draw();
        }
        Rlgl.DisableShader();
        Rlgl.EnableColorBlend();
        Raylib.EndMode3D();
    }

    public void Dispose()
    {
        FreeLevel();
        _models.Dispose();
        _logoVao?.Dispose();
        foreach (var t in _patchTex.Values) Raylib.UnloadTexture(t);
        if (_rtW > 0) { Raylib.UnloadRenderTexture(_sceneRt); Raylib.UnloadRenderTexture(_weaponRt); }
        Raylib.UnloadTexture(_atlasTex); Raylib.UnloadTexture(_tableTex);
        if (_lightTex.Id != 0) Raylib.UnloadTexture(_lightTex);
        if (_skyTex.Id != 0) Raylib.UnloadTexture(_skyTex);
        foreach (var sh in new[] { _world, _model, _sky, _bill, _post }) Raylib.UnloadShader(sh);
    }
}
