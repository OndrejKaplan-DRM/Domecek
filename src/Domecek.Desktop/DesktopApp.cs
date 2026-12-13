using System.Numerics;
using Domecek.Desktop.Render;
using Domecek.Game;
using Domecek.Wad;
using Raylib_cs;

namespace Domecek.Desktop;

/// <summary>
/// Window, input and audio via raylib. The game runs at a fixed 35 tics per second; frames in
/// between are interpolated. The 3D view fills the window, the HUD and menus are an overlay.
/// </summary>
public sealed class DesktopApp : IDisposable
{
    private readonly Options _opt;
    private readonly GameSession _s;
    private readonly bool _closedEarly;
    private SceneRenderer _scene;
    private Ui _ui;
    private AudioStream _stream;
    private readonly short[] _audioBuf = new short[AudioFrames * 2];
    private const int AudioFrames = 1024;
    private MusicDeck _deck;

    private double _accumulator;
    private float _mouseX, _mouseY;
    private int _turnHeld;
    private bool _audioOk, _crouchLatched, _crouchKeyWas;

    public DesktopApp(Options opt)
    {
        _opt = opt;
        Raylib.SetConfigFlags(ConfigFlags.ResizableWindow | ConfigFlags.VSyncHint | ConfigFlags.Msaa4xHint);
        Raylib.InitWindow(opt.WindowWidth, opt.WindowHeight, "Domeček");
        Raylib.SetExitKey(KeyboardKey.Null);
        FitWindowToMonitor();
        _ui = new Ui(null);

        string iwad = opt.Iwad ?? IwadPicker.Choose(opt.FoundIwads);
        if (iwad == null) { _closedEarly = true; return; }
        Raylib.SetWindowTitle("Domeček – " + Options.DisplayName(iwad));
        var paths = new List<string> { iwad };
        paths.AddRange(opt.Pwads);
        var wad = WadFile.Open(paths.ToArray());
        DrawLoading(Lang.T("Loading") + " …");
        _s = new GameSession(wad, 2);
        _ui.Session = _s;
        DrawLoading(Lang.T("Building models") + " …");
        _scene = new SceneRenderer(_s);
        _scene.SetLogo(BuildLogo());
        Raylib.SetTargetFPS(0);

        try
        {
            Raylib.InitAudioDevice();
            Raylib.SetAudioStreamBufferSizeDefault(AudioFrames);
            _stream = Raylib.LoadAudioStream(Audio.SoundMixer.OutputRate, 16, 2);
            Raylib.PlayAudioStream(_stream);
            _audioOk = Raylib.IsAudioDeviceReady();
            if (_audioOk) _deck = new MusicDeck(_s, MusicDeck.DefaultFolder());
        }
        catch { _audioOk = false; }

        if (opt.Warp != null && wad.Has(opt.Warp)) _s.NewGame(opt.Warp, (Skill)opt.Skill);
        else _s.HandleKey(MenuKey.Enter);   // open the main menu over the title scene
    }

    private void DrawLoading(string text)
    {
        for (int i = 0; i < 2; i++)
        {
            Raylib.BeginDrawing();
            _ui.Loading(text, Raylib.GetScreenWidth(), Raylib.GetScreenHeight());
            Raylib.EndDrawing();
        }
    }

    /// <summary>"DOMEČEK" rasterised large in the display font, extruded and bevelled into micro-voxels.</summary>
    private Voxel.VoxelMesh BuildLogo()
    {
        try
        {
            var font = _ui.Font(Face.Display, 360);
            var img = Raylib.ImageTextEx(font, "DOMEČEK", 360, 14, Color.White);
            int w = img.Width, h = img.Height;
            var alpha = new float[w * h];
            unsafe
            {
                var px = Raylib.LoadImageColors(img);
                for (int i = 0; i < w * h; i++) alpha[i] = px[i].A / 255f;
                Raylib.UnloadImageColors(px);
            }
            Raylib.UnloadImage(img);
            // About 38 units tall letters at 240 units from the camera.
            float u = 0.18f;
            var top = new Vector3(1.0f, 0.80f, 0.36f);
            var bottom = new Vector3(0.80f, 0.20f, 0.10f);
            var vol = new Voxel.MaskVolume(alpha, w, h, u, 5f, 2.2f, (cu, cv, depth) =>
            {
                var c = Vector3.Lerp(top, bottom, Math.Clamp((cv - 0.2f) / 0.6f, 0, 1));
                return c * (0.55f + 0.45f * depth);
            });
            return Voxel.Voxelizer.Build(vol, Vector3.Zero, 1f / 6, 21);
        }
        catch (Exception e) { Console.WriteLine("logo: " + e.Message); return null; }
    }

    /// <summary>Shrink the window if it would not fit on the current monitor.</summary>
    private static void FitWindowToMonitor()
    {
        int m = Raylib.GetCurrentMonitor();
        int mw = Raylib.GetMonitorWidth(m), mh = Raylib.GetMonitorHeight(m);
        if (mw <= 0 || mh <= 0) return;
        int w = Raylib.GetScreenWidth(), h = Raylib.GetScreenHeight();
        int maxW = (int)(mw * 0.9), maxH = (int)(mh * 0.85);
        if (w <= maxW && h <= maxH) return;
        double k = Math.Min((double)maxW / w, (double)maxH / h);
        w = (int)(w * k); h = (int)(h * k);
        Raylib.SetWindowSize(w, h);
        Raylib.SetWindowPosition((mw - w) / 2, (mh - h) / 2);
    }

    public void Run()
    {
        if (_closedEarly) return;
        const double ticTime = 1.0 / World.TicRate;
        while (!Raylib.WindowShouldClose() && !_s.QuitRequested)
        {
            double dt = Math.Min(Raylib.GetFrameTime(), 0.25);
            _accumulator += dt;

            bool menuBefore = _s.MenuActive;
            var stateBefore = _s.State;
            HandleSystemKeys();
            bool playing = _s.State == SessionState.Playing && !_s.MenuActive;
            UpdateCursor(playing && _opt.AutoShots == null);
            if (playing)
            {
                var md = Raylib.GetMouseDelta();
                _mouseX += md.X; _mouseY += md.Y;
            }
            else
            {
                Raylib.GetMouseDelta();
                _mouseX = _mouseY = 0;
                // Don't let the key that just opened the menu also close it in the same frame.
                if (menuBefore == _s.MenuActive && stateBefore == _s.State) { _ui.Mouse(); HandleMenuKeys(); }
            }

            int tics = 0;
            while (_accumulator >= ticTime && tics < 8)
            {
                _accumulator -= ticTime;
                var cmd = playing ? BuildTicCmd() : MenuTicCmd();
                _s.Tick(cmd);
                tics++;
            }
            if (tics == 8) _accumulator = 0;

            if (_audioOk) { _deck?.Update(); PumpAudio(); }
            Present(_accumulator / ticTime);
            if (_opt.AutoShots != null && AutoShot()) break;
        }
        if (_opt.AutoShots == null) _s.SaveSettings();
    }

    // ------------------------------------------------------------------ scripted screenshots (testing)

    private int _shotFrame, _shotIndex;
    private double _shotYaw;
    private static readonly (string name, double turn, double pitch, bool crouch, bool menu)[] Shots =
    {
        ("view_start", 0, 0, false, false), ("view_right", -1.2, 0, false, false), ("view_back", Math.PI, 0, false, false),
        ("view_left", 1.4, 0, false, false), ("look_up", 0, 0.8, false, false), ("look_down", 0, -0.7, false, false),
        ("crouch", 0, 0, true, false), ("jump", 0, 0, false, false), ("menu", 0, 0, false, true), ("options", 0, 0, false, true), ("automap", 0, 0, false, false),
        ("monster", 0, 0, false, false), ("rocket", 0, 0, false, false), ("door", 0, 0, false, false), ("intermission", 0, 0, false, false),
    };

    // DOMECEK_SHOTS=lab: close-ups for judging surfaces and models.
    private static readonly (string name, double turn, double pitch, bool crouch, bool menu)[] LabShots =
    {
        ("gallery1", 0, 0, false, false), ("gallery2", 0, 0, false, false), ("gallery3", 0, 0, false, false), ("gallery4", 0, 0, false, false),
        ("wall_close", 0, 0, false, false), ("wall_grazing", 0.95, 0, false, false), ("wall_far", 0, 0, false, false),
        ("floor_close", 0, -1.1, false, false), ("monster_close", 0, 0, false, false),
    };

    private static readonly string[][] Galleries =
    {
        new[] { "Zombieman", "ShotgunGuy", "Chaingunner", "WolfensteinSS", "Imp" },
        new[] { "Demon", "Cacodemon", "LostSoul", "PainElemental", "Revenant" },
        new[] { "Baron", "HellKnight", "Archvile", "Mancubus", "Arachnotron" },
        new[] { "Cyberdemon", "SpiderMastermind" },
    };
    private readonly List<Mobj> _gallery = new();

    /// <summary>Lines up monsters in the largest room, frozen in their idle pose, facing the camera.</summary>
    private void Gallery(int g)
    {
        var w = _s.World; var me = _s.Player.Mo;
        foreach (var m in _gallery) w.Remove(m);
        _gallery.Clear();
        var names = Galleries[g];
        var sec = w.Level.Sectors.Where(x => x.CeilingHeight - x.FloorHeight >= (g == 3 ? 140 : 100) && x.Lines.Count > 0
                && !Voxel.SurfaceAtlas.IsLiquid(_s.Textures.FlatNames[x.FloorPic]))
            .OrderByDescending(x => (x.MaxX - x.MinX) * (x.MaxY - x.MinY)).First();
        double cx = (sec.MinX + sec.MaxX) / 2, cy = (sec.MinY + sec.MaxY) / 2;
        double spacing = g == 3 ? 250 : 64, dist = g == 3 ? 420 : 190;
        for (int i = 0; i < names.Length; i++)
        {
            var info = ThingDefs.ByEdNum.Values.FirstOrDefault(x => x.Name == names[i]);
            if (info == null) continue;
            double y = cy + (i - (names.Length - 1) / 2.0) * spacing;
            var mo = w.Spawn(info, cx + 40, y, sec.FloorHeight);
            mo.Angle = mo.PAngle = Math.PI;
            mo.State = info.Spawn; mo.Tics = -1;
            if (info.Flags.HasFlag(MF.Float)) mo.Z = sec.FloorHeight + 12;
            _gallery.Add(mo);
        }
        w.TeleportMove(me, cx + 40 - dist, cy);
        me.Z = me.FloorZ; me.Angle = 0;
        me.PX = me.X; me.PY = me.Y; me.PZ = me.Z; me.PAngle = me.Angle;
        _s.Player.ViewZ = _s.Player.PViewZ = me.Z + _s.Player.ViewHeight;
        _s.Player.Pitch = g == 3 ? 0.1 : -0.05;
    }
    private (string name, double turn, double pitch, bool crouch, bool menu)[] ShotList =>
        Environment.GetEnvironmentVariable("DOMECEK_SHOTS") == "lab" ? LabShots : Shots;

    /// <summary>Returns true when the series is done. Each shot waits for models to finish building.</summary>
    private int _titleFrames;

    private void Snap(string name)
    {
        Directory.CreateDirectory(_opt.AutoShots);
        var img = Raylib.LoadImageFromScreen();
        Raylib.ExportImage(img, Path.Combine(_opt.AutoShots, name + ".png"));
        Raylib.UnloadImage(img);
        Console.WriteLine($"shot {name}: {_scene.Status}, models pending {_scene.PendingModels}, fps {Raylib.GetFPS()}");
    }

    private bool AutoShot()
    {
        if (_s.State == SessionState.Title)
        {
            _titleFrames++;
            if (_titleFrames == 120) Snap("title_menu");
            if (_titleFrames == 121) _s.HandleKey(MenuKey.Back);
            if (_titleFrames == 200) Snap("title");
            if (_titleFrames == 201) _s.NewGame(_s.Episodes[0], Skill.Medium);
            return false;
        }
        if (_s.State == SessionState.Intermission)
        {
            _shotFrame++;
            if (_shotFrame == 150) { Snap("intermission"); return true; }
            return false;
        }
        if (_s.State != SessionState.Playing || _s.Player.Mo == null) return false;
        _shotFrame++;
        var list = ShotList;
        if (_shotIndex >= list.Length) return true;
        var (name, turn, pitch, crouch, menu) = list[_shotIndex];
        if (_shotFrame == 1)
        {
            if (_shotIndex == 0) _shotYaw = _s.Player.Mo.Angle;
            _s.Player.Mo.Angle = _shotYaw + turn;
            _s.Player.Mo.PAngle = _s.Player.Mo.Angle;
            _s.Player.Pitch = pitch;
            _forceCrouch = crouch;
            if (menu && !_s.MenuActive) _s.HandleKey(MenuKey.Back);
            if (name == "options")
            {
                // Pause → Options → Video
                for (int i = 0; i < 4; i++) _s.HandleKey(MenuKey.Down);
                _s.HandleKey(MenuKey.Enter);
                _s.HandleKey(MenuKey.Down);
                _s.HandleKey(MenuKey.Enter);
                _s.HandleKey(MenuKey.Down);
            }
            if (name == "automap") _s.HandleKey(MenuKey.Automap);
            if (name == "intermission") { foreach (char ch in "iddqd") _s.TypeChar(ch); _s.World.ExitRequested = true; }
            if (name == "monster")
            {
                foreach (char ch in "iddqd") _s.TypeChar(ch);
                FaceNearest(m => m.Is(MF.CountKill) && m.Health > 0 && m.Sector.CeilingHeight - m.Sector.FloorHeight >= 96, 200);
            }
            if (name == "rocket")
            {
                foreach (char ch in "idkfa") _s.TypeChar(ch);
                _s.Player.PendingWeapon = WeaponType.Missile;
                FaceNearest(m => m.Is(MF.CountKill), 420);
            }
            if (name == "door") FaceDoor();
            if (name == "wall_close") FaceWall(22, 0);
            if (name == "wall_grazing") FaceWall(40, 0.95);
            if (name == "wall_far") FaceWall(160, 0);
            if (name == "floor_close") { FaceWall(90, 0); _s.Player.Pitch = pitch; }
            if (name.StartsWith("gallery")) { _s.Player.God = true; Gallery(name[^1] - '1'); }
            if (name == "monster_close") { foreach (char ch in "iddqd") _s.TypeChar(ch); FaceNearest(m => m.Is(MF.CountKill) && m.Health > 0, 90); }
        }
        if (name == "rocket" && _shotFrame > 40 && _shotFrame < 52) _fire = true; else _fire = false;
        if (name == "door") _use = _shotFrame > 10 && _shotFrame < 14;
        _jump = name == "jump" && _shotFrame > 6 && _shotFrame < 9;
        if (_shotFrame < (name == "rocket" ? 58 : name == "door" ? 90 : name == "monster" ? 30 : name == "jump" ? 17 : 70)) return false;
        if (name.StartsWith("gallery") && _scene.PendingModels > 0 && _shotFrame < 2000) return false;
        Snap(name);
        if (name == "jump") Console.WriteLine($"jump: view height {_s.Player.ViewZ - _s.Player.Mo.FloorZ:0.0} above the floor (standing 41)");
        if (menu) while (_s.MenuActive) _s.HandleKey(MenuKey.Back);
        if (name == "automap") _s.HandleKey(MenuKey.Automap);
        _shotIndex++; _shotFrame = 0;
        return false;
    }

    private bool _forceCrouch, _fire, _use, _jump;
    private readonly bool _profile = Environment.GetEnvironmentVariable("DOMECEK_PROFILE") == "1";
    private readonly long[] _prof = new long[3];
    private int _profN;

    private void FaceNearest(Func<Mobj, bool> pick, double dist)
    {
        var w = _s.World; var me = _s.Player.Mo;
        Mobj best = null; double bd = double.MaxValue;
        foreach (var m in w.Mobjs)
        {
            if (m.Removed || !pick(m)) continue;
            double d = World.Dist(m, me);
            if (d < bd) { bd = d; best = m; }
        }
        if (best == null) return;
        // Stand in front of it (in its facing direction), looking at it.
        for (int tryA = 0; tryA < 8; tryA++)
        {
            double a = best.Angle + tryA * Math.PI / 4;
            double x = best.X + Math.Cos(a) * dist, y = best.Y + Math.Sin(a) * dist;
            if (!InsideSector(w.Level.SectorAt(x, y), x, y)) continue;
            if (!w.TeleportMove(me, x, y)) continue;
            me.Z = me.FloorZ;
            if (!w.CheckSight(me, best)) continue;
            me.Angle = World.PointToAngle(me.X, me.Y, best.X, best.Y);
            me.PX = me.X; me.PY = me.Y; me.PZ = me.Z; me.PAngle = me.Angle;
            _s.Player.ViewZ = _s.Player.PViewZ = me.Z + _s.Player.ViewHeight;
            _s.Player.Pitch = Math.Atan2(best.Z + best.Height * 0.5 - _s.Player.ViewZ, dist) * 0.8;
            return;
        }
    }

    /// <summary>Stands in front of the nearest long one-sided wall with a deep relief texture.</summary>
    private void FaceWall(double dist, double turn)
    {
        var w = _s.World; var me = _s.Player.Mo;
        Map.Line best = null; double bd = double.MaxValue;
        foreach (var l in w.Level.Lines)
        {
            if (l.Back != null || l.Front == null) continue;
            double len = Math.Sqrt(l.Dx * l.Dx + l.Dy * l.Dy);
            if (len < 96) continue;
            var sec = l.FrontSector;
            if (sec.CeilingHeight - sec.FloorHeight < 96) continue;
            string tex = _s.Textures.WallName(l.Front.MidTexture);
            if (Voxel.SurfaceAtlas.ReliefDepth(tex, false) < 6) continue;
            double mx = (l.V1.X + l.V2.X) / 2, my = (l.V1.Y + l.V2.Y) / 2;
            double nx = l.Dy / len, ny = -l.Dx / len;
            double x = mx + nx * dist, y = my + ny * dist;
            if (!InsideSector(sec, x, y)) continue;
            double d = World.Dist(x - me.X, y - me.Y);
            if (d < bd && w.TeleportMove(me, x, y)) { bd = d; best = l; }
        }
        if (best == null) return;
        {
            double len = Math.Sqrt(best.Dx * best.Dx + best.Dy * best.Dy);
            double nx = best.Dy / len, ny = -best.Dx / len;
            double x = (best.V1.X + best.V2.X) / 2 + nx * dist, y = (best.V1.Y + best.V2.Y) / 2 + ny * dist;
            w.TeleportMove(me, x, y);
            me.Z = me.FloorZ;
            me.Angle = Math.Atan2(-ny, -nx) + turn;
            me.PX = me.X; me.PY = me.Y; me.PZ = me.Z; me.PAngle = me.Angle;
            _s.Player.ViewZ = _s.Player.PViewZ = me.Z + _s.Player.ViewHeight;
            _s.Player.Pitch = 0;
            Console.WriteLine($"wall: line {best.Index} texture {_s.Textures.WallName(best.Front.MidTexture)}");
        }
    }

    /// <summary>Point-in-polygon test (the BSP alone also answers for points outside the map).</summary>
    private static bool InsideSector(Map.Sector s, double x, double y)
    {
        bool inside = false;
        foreach (var l in s.Lines)
        {
            double x1 = l.V1.X, y1 = l.V1.Y, x2 = l.V2.X, y2 = l.V2.Y;
            if ((y1 > y) != (y2 > y) && x < x1 + (y - y1) * (x2 - x1) / (y2 - y1)) inside = !inside;
        }
        return inside;
    }

    private void FaceDoor()
    {
        var w = _s.World; var me = _s.Player.Mo;
        Map.Line best = null; double bd = double.MaxValue;
        foreach (var l in w.Level.Lines)
        {
            if (l.Special != 1 || l.BackSector == null) continue;
            double d = World.Dist((l.V1.X + l.V2.X) / 2 - me.X, (l.V1.Y + l.V2.Y) / 2 - me.Y);
            if (d < bd) { bd = d; best = l; }
        }
        if (best == null) return;
        double mx = (best.V1.X + best.V2.X) / 2, my = (best.V1.Y + best.V2.Y) / 2;
        double len = Math.Max(1, World.Dist(best.Dx, best.Dy));
        double nx = best.Dy / len, ny = -best.Dx / len;           // front side normal
        double x = mx + nx * 48, y = my + ny * 48;
        if (!w.TeleportMove(me, x, y)) return;
        me.Z = me.FloorZ;
        me.Angle = World.PointToAngle(x, y, mx, my);
        me.PX = me.X; me.PY = me.Y; me.PZ = me.Z; me.PAngle = me.Angle;
        _s.Player.ViewZ = _s.Player.PViewZ = me.Z + _s.Player.ViewHeight;
        _s.Player.Pitch = 0.1;
    }

    // ------------------------------------------------------------------ input

    private void UpdateCursor(bool capture)
    {
        if (capture && !Raylib.IsCursorHidden()) Raylib.DisableCursor();
        else if (!capture && Raylib.IsCursorHidden()) Raylib.EnableCursor();
    }

    private void HandleSystemKeys()
    {
        if (Raylib.IsKeyPressed(KeyboardKey.F11) || (Raylib.IsKeyPressed(KeyboardKey.Enter) && (Raylib.IsKeyDown(KeyboardKey.LeftAlt) || Raylib.IsKeyDown(KeyboardKey.RightAlt))))
            Raylib.ToggleBorderlessWindowed();
        if (Raylib.IsKeyPressed(KeyboardKey.F12))
            Raylib.TakeScreenshot($"domecek_{DateTime.Now:yyyyMMdd_HHmmss}.png");

        if (!_s.MenuActive)
        {
            if (Raylib.IsKeyPressed(KeyboardKey.F2)) _s.HandleKey(MenuKey.SaveMenu);
            if (Raylib.IsKeyPressed(KeyboardKey.F3)) _s.HandleKey(MenuKey.LoadMenu);
            if (Raylib.IsKeyPressed(KeyboardKey.F6)) _s.HandleKey(MenuKey.QuickSave);
            if (Raylib.IsKeyPressed(KeyboardKey.F9)) _s.HandleKey(MenuKey.QuickLoad);
        }

        if (_s.MenuActive || _s.State != SessionState.Playing)
            return;

        if (Raylib.IsKeyPressed(KeyboardKey.Escape)) _s.HandleKey(MenuKey.Back);
        if (Raylib.IsKeyPressed(KeyboardKey.Tab)) _s.HandleKey(MenuKey.Automap);
        if (Raylib.IsKeyDown(KeyboardKey.Equal) || Raylib.IsKeyDown(KeyboardKey.KpAdd)) _s.HandleKey(MenuKey.ZoomIn);
        if (Raylib.IsKeyDown(KeyboardKey.Minus) || Raylib.IsKeyDown(KeyboardKey.KpSubtract)) _s.HandleKey(MenuKey.ZoomOut);

        // Characters for cheat codes.
        int c;
        while ((c = Raylib.GetCharPressed()) != 0) _s.TypeChar((char)c);
    }

    private void HandleMenuKeys()
    {
        while (Raylib.GetCharPressed() != 0) { }
        if (Pressed(KeyboardKey.Up, KeyboardKey.W)) _s.HandleKey(MenuKey.Up);
        if (Pressed(KeyboardKey.Down, KeyboardKey.S)) _s.HandleKey(MenuKey.Down);
        if (Pressed(KeyboardKey.Left, KeyboardKey.A)) _s.HandleKey(MenuKey.Left);
        if (Pressed(KeyboardKey.Right, KeyboardKey.D)) _s.HandleKey(MenuKey.Right);
        if (Pressed(KeyboardKey.Enter, KeyboardKey.KpEnter) && !Raylib.IsKeyDown(KeyboardKey.LeftAlt)) _s.HandleKey(MenuKey.Enter);
        if (!_s.MenuActive && (Pressed(KeyboardKey.Space, KeyboardKey.Null) || Raylib.IsMouseButtonPressed(MouseButton.Left)))
        {
            if (_s.State == SessionState.Intermission || _s.State == SessionState.Title) _s.HandleKey(MenuKey.Enter);
        }
        if (Raylib.IsKeyPressed(KeyboardKey.Escape) || Raylib.IsKeyPressed(KeyboardKey.Backspace)) _s.HandleKey(MenuKey.Back);
    }

    private static bool Pressed(KeyboardKey a, KeyboardKey b) =>
        Raylib.IsKeyPressed(a) || Raylib.IsKeyPressedRepeat(a) || (b != KeyboardKey.Null && (Raylib.IsKeyPressed(b) || Raylib.IsKeyPressedRepeat(b)));

    private static bool Down(params KeyboardKey[] keys)
    {
        foreach (var k in keys) if (Raylib.IsKeyDown(k)) return true;
        return false;
    }

    private TicCmd MenuTicCmd() => new() { Attack = Raylib.IsMouseButtonDown(MouseButton.Left), Use = Down(KeyboardKey.Space, KeyboardKey.E) };

    private const double MouseYaw = 0.0022, MousePitch = 0.0018;

    private TicCmd BuildTicCmd()
    {
        var cmd = new TicCmd();
        bool shift = Down(KeyboardKey.LeftShift, KeyboardKey.RightShift);
        bool run = _s.AlwaysRun ^ shift;
        int fwd = run ? 50 : 25, side = run ? 40 : 24;

        if (Down(KeyboardKey.W, KeyboardKey.Up)) cmd.ForwardMove += fwd;
        if (Down(KeyboardKey.S, KeyboardKey.Down)) cmd.ForwardMove -= fwd;
        if (Down(KeyboardKey.D)) cmd.SideMove += side;
        if (Down(KeyboardKey.A)) cmd.SideMove -= side;

        bool strafeMod = Down(KeyboardKey.LeftAlt, KeyboardKey.RightAlt);
        bool left = Down(KeyboardKey.Left), right = Down(KeyboardKey.Right);
        if (left || right)
        {
            if (strafeMod) cmd.SideMove += right ? side : -side;
            else
            {
                _turnHeld++;
                double turn = (_turnHeld < 6 ? 320 : run ? 1280 : 640) * Math.PI * 2 / 65536.0;
                cmd.AngleTurn += left ? turn : -turn;
            }
        }
        else _turnHeld = 0;

        // Mouse: all motion since the last tic.
        cmd.AngleTurn -= _mouseX * MouseYaw * _s.MouseSensitivity;
        if (_s.MouseLook) cmd.PitchTurn -= _mouseY * MousePitch * _s.MouseSensitivity * (_s.InvertMouse ? -1 : 1);
        if (Down(KeyboardKey.PageUp)) cmd.PitchTurn += 0.05;
        if (Down(KeyboardKey.PageDown)) cmd.PitchTurn -= 0.05;
        cmd.CenterView = Down(KeyboardKey.End) || Raylib.IsMouseButtonPressed(MouseButton.Middle);
        _mouseX = _mouseY = 0;

        cmd.Attack = Down(KeyboardKey.RightControl) || Raylib.IsMouseButtonDown(MouseButton.Left);
        cmd.Use = Down(KeyboardKey.E, KeyboardKey.F) || Raylib.IsMouseButtonDown(MouseButton.Right);
        cmd.Jump = Down(KeyboardKey.Space);
        bool crouchKey = Down(KeyboardKey.C, KeyboardKey.LeftControl);
        if (_s.CrouchToggle)
        {
            if (crouchKey && !_crouchKeyWas) _crouchLatched = !_crouchLatched;
            cmd.Crouch = _crouchLatched;
        }
        else cmd.Crouch = crouchKey;
        _crouchKeyWas = crouchKey;
        if (_forceCrouch) cmd.Crouch = true;
        if (_jump) cmd.Jump = true;
        if (_fire) cmd.Attack = true;
        if (_use) cmd.Use = true;

        for (int k = 1; k <= 7; k++)
            if (Raylib.IsKeyPressed(KeyboardKey.One + k - 1)) cmd.WeaponSlot = k;
        float wheel = Raylib.GetMouseWheelMove();
        if (wheel != 0) { var nw = NextWeapon(wheel < 0 ? 1 : -1); if (nw != WeaponType.None) cmd.SelectWeapon = nw; }
        return cmd;
    }

    private WeaponType NextWeapon(int dir)
    {
        var p = _s.Player;
        var order = new[] { WeaponType.Fist, WeaponType.Chainsaw, WeaponType.Pistol, WeaponType.Shotgun, WeaponType.SuperShotgun,
                            WeaponType.Chaingun, WeaponType.Missile, WeaponType.Plasma, WeaponType.Bfg };
        var cur = p.PendingWeapon != WeaponType.None ? p.PendingWeapon : p.ReadyWeapon;
        int i = Array.IndexOf(order, cur);
        for (int n = 0; n < order.Length; n++)
        {
            i = (i + dir + order.Length) % order.Length;
            if (p.Weapons[(int)order[i]] && order[i] != cur) return order[i];
        }
        return WeaponType.None;
    }

    // ------------------------------------------------------------------ output

    private void PumpAudio()
    {
        while (Raylib.IsAudioStreamProcessed(_stream))
        {
            _s.Sound.Mix(_audioBuf, AudioFrames);
            Raylib.UpdateAudioStream(_stream, (ReadOnlySpan<short>)_audioBuf, AudioFrames);
        }
    }

    private void Present(double frac)
    {
        int ww = Raylib.GetScreenWidth(), wh = Raylib.GetScreenHeight();
        // Mouse motion not yet sent to the game is applied to the camera right away.
        bool playing = _s.State == SessionState.Playing && !_s.MenuActive;
        double extraYaw = playing ? -_mouseX * MouseYaw * _s.MouseSensitivity : 0;
        double extraPitch = playing && _s.MouseLook ? -_mouseY * MousePitch * _s.MouseSensitivity * (_s.InvertMouse ? -1 : 1) : 0;
        var view = _s.GetView(frac, extraYaw, extraPitch);

        Raylib.BeginDrawing();
        Raylib.ClearBackground(Color.Black);
        _scene.SetFrac(frac);
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        _scene.Render(view, frac, ww, wh);
        long t1 = System.Diagnostics.Stopwatch.GetTimestamp();

        // HUD, menus, automap and intermission at the window's own resolution.
        _ui.Draw(ww, wh);
        if (_opt.ShowFps) Raylib.DrawFPS(8, wh - 24);
        long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
        Raylib.EndDrawing();
        long t3 = System.Diagnostics.Stopwatch.GetTimestamp();
        if (_profile)
        {
            _prof[0] += t1 - t0; _prof[1] += t2 - t1; _prof[2] += t3 - t2; _profN++;
            if (_profN == 20)
            {
                double k = 1000.0 / System.Diagnostics.Stopwatch.Frequency / _profN;
                var sp = _scene.Prof;
                Console.WriteLine($"   geometry {sp[0] * k:0.0}  tables {sp[1] * k:0.0}  world {sp[2] * k:0.0}  things {sp[3] * k:0.0}");
                Array.Clear(sp);
                Console.WriteLine($"frame: scene {_prof[0] * k:0.0} ms, overlay {_prof[1] * k:0.0} ms, swap {_prof[2] * k:0.0} ms, mobjs {_s.World?.Mobjs.Count}, gc {GC.CollectionCount(0)}/{GC.CollectionCount(2)}, mem {GC.GetTotalMemory(false) / 1048576} MB");
                Array.Clear(_prof); _profN = 0;
            }
        }
    }

    public void Dispose()
    {
        if (_closedEarly) { Raylib.CloseWindow(); return; }
        _deck?.Dispose();
        if (_audioOk)
        {
            Raylib.UnloadAudioStream(_stream);
            Raylib.CloseAudioDevice();
        }
        _scene?.Dispose();
        _ui?.Dispose();
        Raylib.CloseWindow();
    }
}
