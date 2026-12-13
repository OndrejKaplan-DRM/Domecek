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

    private Texture2D _surfTex, _skyTex, _noiseTex;

    /// <summary>Tiling noise for the micro-voxel grain: r, a white; g, b smoothed over ~3 and ~9 voxels.</summary>
    private static uint[] MakeNoise()
    {
        const int n = 256;
        var rng = new Random(1234);
        float[] White() { var a = new float[n * n]; for (int i = 0; i < a.Length; i++) a[i] = (float)rng.NextDouble(); return a; }
        float[] Smooth(float sigma)
        {
            var b = SurfaceAtlas.WrapBlur(White(), n, n, sigma);
            float mn = b.Min(), mx = b.Max();
            for (int i = 0; i < b.Length; i++) b[i] = (b[i] - mn) / Math.Max(1e-6f, mx - mn);
            return b;
        }
        float[] r = White(), g = Smooth(1.2f), bl = Smooth(3.5f), a = White();
        var px = new uint[n * n];
        for (int i = 0; i < px.Length; i++)
            px[i] = (uint)(r[i] * 255) | (uint)(g[i] * 255) << 8 | (uint)(bl[i] * 255) << 16 | (uint)(a[i] * 255) << 24;
        return px;
    }
    private string _skyName;

    private World _w;
    private MapGeometry _geo;
    private SurfaceAtlas _surfAtlas;
    private SurfaceBuilder _surfaces;
    private SurfaceVbo _vbo;
    private PortalCuller _culler;
    public int DrawnFaces, DrawnChunks;

    private readonly ModelCache _models;
    private readonly CreatureCache _creatures = new();
    private readonly Dictionary<Patch, Texture2D> _patchTex = new();

    private RenderTexture2D _sceneRt, _weaponRt;
    private int _rtW, _rtH;
    private float _time;
    public string Status = "";
    public readonly long[] Prof = new long[6];
    public int PendingModels => _models.Pending + _creatures.Pending;
    public int DrawnCreatureFaces;
    public double LastBuildMs;

    public SceneRenderer(GameSession s)
    {
        _s = s;
        _pal = s.Palette.Rgba[0];
        _world = Load(Shaders.SurfaceVs, Shaders.SurfaceFs);
        _model = Load(Shaders.ModelVs, Shaders.ModelFs);
        _sky = Load(null, Shaders.SkyFs);
        _bill = Load(Shaders.BillboardVs, Shaders.BillboardFs);
        _post = Raylib.LoadShaderFromMemory(null, Shaders.PostFs);
        foreach (var sh in new[] { _world, _model })
        {
            Raylib.SetShaderValue(sh, Loc(sh, "texture0"), 0, ShaderUniformDataType.Int);
            Raylib.SetShaderValue(sh, Loc(sh, "texture1"), 1, ShaderUniformDataType.Int);
            Raylib.SetShaderValue(sh, Loc(sh, "texture2"), 2, ShaderUniformDataType.Int);
        }
        _vbo = new SurfaceVbo(_world);
        _noiseTex = Gpu.Texture(MakeNoise(), 256, 256);
        _models = new ModelCache(s.Sprites, _pal);
    }

    private VoxelMesh _logoMesh;
    private FaceVao _logoVao;

    /// <summary>The title logo (voxelised from the interface's display font).</summary>
    public void SetLogo(VoxelMesh m)
    {
        _logoVao?.Dispose();
        _logoMesh = m;
        _logoVao = m == null ? null : new FaceVao(m.Faces);
    }

    private static Shader Load(string vs, string fs)
    {
        var sh = Raylib.LoadShaderFromMemory(vs, fs);
        if (sh.Id == 0 || (vs != null && sh.Id == Rlgl.GetShaderIdDefault())) throw new InvalidOperationException("A shader failed to compile (see the log above). The GPU needs OpenGL 3.3.");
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
        bool sameMap = _w != null && _geo != null && _w.Level.Name == w.Level.Name && _w.Level.Lines.Length == w.Level.Lines.Length;
        _w = w;
        _geo = new MapGeometry(w.Level);
        _culler = new PortalCuller(w.Level);
        if (!sameMap)
        {
            _surfAtlas = new SurfaceAtlas(_s.Textures, _s.Palette, w.Level);
            if (_surfTex.Id != 0) Raylib.UnloadTexture(_surfTex);
            _surfTex = Gpu.Texture(_surfAtlas.Pixels, _surfAtlas.Width, _surfAtlas.Height);
            Raylib.GenTextureMipmaps(ref _surfTex);
            Raylib.SetTextureFilter(_surfTex, TextureFilter.Trilinear);
        }
        else
        {
            // Same map in another World (title scene → new game): the atlas still fits.
            _surfAtlas = new SurfaceAtlas(_s.Textures, _s.Palette, w.Level);
        }
        _surfaces = new SurfaceBuilder(_geo, _surfAtlas);
        foreach (var mo in w.Mobjs)
        {
            if (mo.State == null || mo.Info.Flags.HasFlag(MF.Missile)) continue;
            if (_creatures.Known(mo.Info.Name)) _creatures.Get(mo.Info.Name);
            else if (CorpseOf(mo) is var (cn, _) && cn != null) _creatures.Get(cn);
            else _models.Get(mo.State.Sprite, mo.State.Frame, IsSolidDeco(mo.Info), bright: mo.State.Bright);
        }
        LastBuildMs = sw.Elapsed.TotalMilliseconds;
        Status = $"{w.Level.Name}: {_geo.Polys.Length} subsectors, atlas {_surfAtlas.Width}×{_surfAtlas.Height}, {LastBuildMs:0} ms";
    }

    private static bool IsSolidDeco(MobjInfo info) => info.Flags.HasFlag(MF.Solid) && !info.Flags.HasFlag(MF.Shootable) || info.Name == "Barrel";

    // ------------------------------------------------------------------ per-frame state

    private void UploadSky(World w)
    {
        string sky = GameSession.SkyTexture(w.Level.Name);
        if (sky == _skyName) return;
        if (_skyTex.Id != 0) Raylib.UnloadTexture(_skyTex);
        int ti = Math.Max(0, _s.Textures.TextureNum(sky));
        var t = _s.Textures.Walls[ti];
        var px = new uint[t.Width * t.Height];
        for (int x = 0; x < t.Width; x++) for (int y = 0; y < t.Height; y++) px[y * t.Width + x] = _pal[t.Pixels[x * t.Height + y]] | 0xFF000000u;
        _skyTex = Gpu.Texture(px, t.Width, t.Height, TextureFilter.Bilinear);
        Raylib.SetTextureWrap(_skyTex, TextureWrap.Repeat);
        _skyName = sky;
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
        long a1 = System.Diagnostics.Stopwatch.GetTimestamp();
        UploadSky(v.World);
        _models.Upload();
        _creatures.Upload();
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
        DrawSky(cam, eye);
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
        F4(sh, "dof", dof ? new Vector4(20, 3, 1600, 4600) : new Vector4(-1, -2, 1e6f, 2e6f));
    }

    private void DrawSky(Camera3D cam, Vector3 eye)
    {
        // Same projection as the 3D pass, so the reconstructed rays match the world.
        float aspect = (float)_rtW / _rtH;
        var proj = Raymath.MatrixPerspective(cam.FovY * MathF.PI / 180f, aspect, 2, 12000);
        var view = Raymath.MatrixLookAt(cam.Position, cam.Target, cam.Up);
        var inv = Raymath.MatrixInvert(Raymath.MatrixMultiply(view, proj));
        Rlgl.DisableColorBlend();
        Raylib.BeginShaderMode(_sky);
        M(_sky, "invVP", inv);
        F2(_sky, "viewSize", new Vector2(_rtW, _rtH));
        F3(_sky, "camPos", eye);
        F2(_sky, "skySize", new Vector2(_skyTex.Width, _skyTex.Height));
        Raylib.DrawTexturePro(_skyTex, new Rectangle(0, 0, 1, 1), new Rectangle(0, 0, _rtW, _rtH), Vector2.Zero, 0, Color.White);
        Raylib.EndShaderMode();
        Rlgl.EnableColorBlend();
    }

    private void DrawWorld(ViewState v, Matrix4x4 vp, Vector3 eye, Player player)
    {
        double hfov = _s.FieldOfView * Math.PI / 180;
        double aspect = (double)_rtW / _rtH;
        double halfH = Math.Atan(Math.Tan(hfov / 2) / (16.0 / 9.0) * aspect);
        _vis = _culler.Compute(v.X, v.Y, v.Yaw, halfH);
        _surfaces.Build(_vis, _frac, _s.Textures.SkyFlat);
        DrawnFaces = _surfaces.Vertices / 3; DrawnChunks = _surfaces.Walls;
        _vbo.Upload(_surfaces.Data, _surfaces.Vertices);
        Rlgl.EnableShader(_world.Id);
        M(_world, "mvp", vp);
        Common(_world, eye, player);
        F2(_world, "atlasSize", new Vector2(_surfAtlas.Width, _surfAtlas.Height));
        F(_world, "maxSteps", _s.SurfaceDetail switch { 0 => 0, 1 => 16, _ => 40 });
        Gpu.Bind(0, _surfTex);
        Gpu.Bind(1, _noiseTex);
        _vbo.Draw();
        Gpu.UnbindAll();
        Rlgl.DisableShader();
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
            if (_creatures.Known(info.Name))
            {
                var gc = _creatures.Get(info.Name);
                if (gc != null)
                {
                    var anim = StateClassifier.Classify(mo, frac, _time);
                    DrawCreature(gc, mo, anim, x, y, z, vp, eye, frac);
                    // Bursting floaters: the explosion picture plays over the model.
                    if (anim.Cat == AnimCat.Death && (gc.Model.Def.Rig == RigKind.Orb || info.Name == "PainElemental")) billboards.Add((mo, x, y, z));
                    continue;
                }
                // Still being built: the original picture stands in for a moment.
                billboards.Add((mo, x, y, z));
                continue;
            }
            // Corpses placed by the map (dead soldiers, imps …) are the creatures themselves, lying down.
            if (CorpseOf(mo) is var (cname, ccat) && cname != null)
            {
                var gc = _creatures.Get(cname);
                if (gc != null)
                {
                    var anim = new AnimInput { Cat = ccat, Phase = 1, Time = _time, Seed = mo.SpawnPoint.GetHashCode() };
                    DrawCreature(gc, mo, anim, x, y, z, vp, eye, frac);
                    continue;
                }
            }
            bool effect = info.Flags.HasFlag(MF.Missile) || (info.DoomEdNum < 0 && info.Name != "Player" && !info.Flags.HasFlag(MF.CountKill) && !info.Flags.HasFlag(MF.Special));
            GpuModel g = effect ? null : _models.Get(mo.State.Sprite, mo.State.Frame, IsSolidDeco(info), bright: mo.State.Bright);
            if (g == null) { billboards.Add((mo, x, y, z)); continue; }
            // Fixed orientation: pickups and decorations keep the direction the map gave them.
            double yaw = mo.Angle;
            if (info.Flags.HasFlag(MF.Special) && g.Model.Kind != SpriteShape.Flat) z += 2.5 + 1.5 * Math.Sin(_time * 2.2 + mo.SpawnPoint.X * 0.1);
            var mm = Raymath.MatrixMultiply(Raymath.MatrixRotateY((float)yaw), Raymath.MatrixTranslate((float)x, (float)z, (float)-y));
            int lod = LodFor(Math.Sqrt(dx * dx + dy * dy + (z - v.Z) * (z - v.Z)), SpriteModel.LodCell, g.Model.Lods.Length);
            var mesh = g.Mesh(lod);
            M(_model, "mvp", Raymath.MatrixMultiply(mm, vp));
            M(_model, "matModel", mm);
            F3(_model, "origin", mesh.Origin); F(_model, "cellSize", mesh.Cell); F3(_model, "offset", Vector3.Zero);
            F(_model, "level", mo.Sector.LightLevel);
            F(_model, "fullBright", 0);
            F(_model, "fuzz", mo.Is(MF.Shadow) ? 1 : 0);
            F(_model, "forceSharp", 0);
            g.Vao(lod).Draw();
        }
        Rlgl.DisableShader();

        // Projectiles and effects: camera-facing sprites (upright, like the original).
        Raylib.BeginShaderMode(_bill);
        F3(_bill, "camPos", eye);
        F4(_bill, "dof", _s.DepthOfField ? new Vector4(20, 3, 1600, 4600) : new Vector4(-1, -2, 1e6f, 2e6f));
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
            double b = mo.State.Bright || _s.LightAmp ? 1 : PortalCuller.DoomLight(Math.Min(255, mo.Sector.LightLevel + (player?.ExtraLight ?? 0) * 16), dist);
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

    private static readonly Dictionary<string, int> CorpseSprites = new()
    {
        ["POSS"] = 3004, ["SPOS"] = 9, ["TROO"] = 3001, ["SARG"] = 3002, ["HEAD"] = 3005, ["BOSS"] = 3003, ["BOS2"] = 69,
        ["SKEL"] = 66, ["FATT"] = 67, ["BSPI"] = 68, ["CPOS"] = 65, ["SSWV"] = 84, ["VILE"] = 64, ["PAIN"] = 71,
    };

    /// <summary>A map decoration that shows a dead monster: which creature, lying dead or torn apart.</summary>
    private (string, AnimCat) CorpseOf(Mobj mo)
    {
        if (mo.Info.Flags.HasFlag(MF.CountKill) || mo.State == null || !CorpseSprites.TryGetValue(mo.State.Sprite, out int ed)) return (null, AnimCat.Idle);
        if (!ThingDefs.ByEdNum.TryGetValue(ed, out var mon) || !Bestiary.Has(mon.Name)) return (null, AnimCat.Idle);
        for (var st = mon.XDeath; st != null; st = st.Tics < 0 ? null : st.Next)
            if (st.Frame == mo.State.Frame) return (mon.Name, AnimCat.XDeath);
        return (mon.Name, AnimCat.Death);
    }

    private int LodFor(double dist, float[] cells, int count)
    {
        double k = _rtH / (2 * Math.Tan(VerticalFov() * Math.PI / 360));
        int lod = 0;
        while (lod < count - 1 && cells[lod] * k / Math.Max(1, dist) < 0.55) lod++;
        return lod;
    }

    private void DrawCreature(GpuCreature gc, Mobj mo, AnimInput anim, double x, double y, double z, Matrix4x4 vp, Vector3 eye, double frac)
    {
        var def = gc.Model.Def;
        CreatureAnim.Apply(def, gc.Pose, anim);
        double pa = mo.PAngle, a = mo.Angle;
        double d = World.AngleDiff(a, pa);
        double yaw = Math.Abs(d) < Math.PI / 2 ? pa + d * frac : a;
        var thing = Raymath.MatrixMultiply(Raymath.MatrixRotateY((float)yaw), Raymath.MatrixTranslate((float)x, (float)z, (float)-y));
        double dist = Math.Max(1, Math.Sqrt((x - eye.X) * (x - eye.X) + (y + eye.Z) * (y + eye.Z) + (z - eye.Y) * (z - eye.Y)));
        int lod = LodFor(dist, CreatureModel.LodCell, gc.Lods.Length);
        F(_model, "level", mo.Sector.LightLevel);
        F(_model, "fullBright", 0);
        F(_model, "fuzz", mo.Is(MF.Shadow) ? 1 : 0);
        F(_model, "forceSharp", 0);
        F4(_model, "tint", new Vector4(0.42f, 0.03f, 0.02f, gc.Pose.Blood));
        var parts = gc.Model.Lods[lod];
        var vaos = gc.Lods[lod];
        for (int b = 0; b < parts.Length; b++)
        {
            if (vaos[b] == null) continue;
            var pm = Matrix4x4.Transpose(gc.Pose.World[b]);
            var mm = Raymath.MatrixMultiply(pm, thing);
            M(_model, "mvp", Raymath.MatrixMultiply(mm, vp));
            M(_model, "matModel", mm);
            F3(_model, "origin", parts[b].Origin); F(_model, "cellSize", parts[b].Cell); F3(_model, "offset", Vector3.Zero);
            vaos[b].Draw();
            DrawnCreatureFaces += vaos[b].Count;
        }
        F4(_model, "tint", Vector4.Zero);
    }

    /// <summary>The title logo floats in front of the attract camera, above the world (own pass, no depth clash).</summary>
    private void DrawLogo(float vfov)
    {
        if (_logoVao == null) return;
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
        var mm = Raymath.MatrixMultiply(Raymath.MatrixMultiply(Raymath.MatrixRotateY((float)yaw), Raymath.MatrixRotateZ((float)pitch)), Raymath.MatrixTranslate(240, 62, 0));
        M(_model, "mvp", Raymath.MatrixMultiply(mm, vp));
        M(_model, "matModel", mm);
        F3(_model, "origin", _logoMesh.Origin); F(_model, "cellSize", _logoMesh.Cell); F3(_model, "offset", Vector3.Zero);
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
        double shift = _s.HudMode == HudStyle.Minimal ? 16 : 0;
        foreach (var psp in new[] { p.WeaponSprite, p.FlashSprite })
        {
            if (psp.State == null) continue;
            var g = _models.Get(psp.State.Sprite, psp.State.Frame, false, weapon: true, bright: psp.State.Bright);
            if (g == null) continue;
            // Local (l, z) → screen (sx + l, sy − z); render Y = 200 − screenY, render Z = −screenX.
            float sx = (float)psp.Sx, sy = (float)(psp.Sy + shift);
            // Turn the relief slightly around the middle of the picture so its depth shows.
            var mesh = g.Mesh(0);
            float lc = (mesh.Min.Y + mesh.Max.Y) / 2, zc = (mesh.Min.Z + mesh.Max.Z) / 2;
            var toCenter = Raymath.MatrixTranslate(0, -zc, lc);
            var turn = Raymath.MatrixMultiply(Raymath.MatrixRotateY(0.20f), Raymath.MatrixRotateZ(-0.09f));
            var back = Raymath.MatrixTranslate(0, zc, -lc);
            var mm = Raymath.MatrixMultiply(Raymath.MatrixMultiply(Raymath.MatrixMultiply(toCenter, turn), back), Raymath.MatrixTranslate(0, 200 - sy, -sx));
            M(_model, "mvp", Raymath.MatrixMultiply(mm, vp));
            M(_model, "matModel", mm);
            F3(_model, "origin", mesh.Origin); F(_model, "cellSize", mesh.Cell); F3(_model, "offset", Vector3.Zero);
            double level = p.Mo?.Sector.LightLevel ?? 160;
            F(_model, "level", (float)Math.Min(255, level + 40));
            F(_model, "fullBright", psp.State.Bright ? 1 : 0);
            F(_model, "fuzz", p.Powers[(int)PowerType.Invisibility] > 4 * 32 || (p.Powers[(int)PowerType.Invisibility] & 8) != 0 ? 1 : 0);
            F(_model, "forceSharp", 1);
            g.Vao(0).Draw();
        }
        Rlgl.DisableShader();
        Rlgl.EnableColorBlend();
        Raylib.EndMode3D();
    }

    public void Dispose()
    {
        _vbo.Dispose();
        _models.Dispose();
        _creatures.Dispose();
        _logoVao?.Dispose();
        foreach (var t in _patchTex.Values) Raylib.UnloadTexture(t);
        if (_rtW > 0) { Raylib.UnloadRenderTexture(_sceneRt); Raylib.UnloadRenderTexture(_weaponRt); }
        if (_surfTex.Id != 0) Raylib.UnloadTexture(_surfTex);
        if (_skyTex.Id != 0) Raylib.UnloadTexture(_skyTex);
        Raylib.UnloadTexture(_noiseTex);
        foreach (var sh in new[] { _world, _model, _sky, _bill, _post }) Raylib.UnloadShader(sh);
    }
}
