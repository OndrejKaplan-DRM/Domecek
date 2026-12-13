using System.Numerics;
using CsDoom.Game;
using CsDoom.Wad;
using Raylib_cs;

namespace CsDoom.Desktop;

/// <summary>
/// Window, input and audio via raylib. The game runs at a fixed 35 tics per second;
/// the 8-bit framebuffer is converted through the current palette and scaled to 4:3.
/// </summary>
public sealed class DesktopApp : IDisposable
{
    private readonly Options _opt;
    private readonly GameSession _s;
    private readonly uint[] _rgba;
    private readonly bool _closedEarly;
    private Texture2D _tex;
    private AudioStream _stream;
    private readonly short[] _audioBuf = new short[AudioFrames * 2];
    private const int AudioFrames = 1024;

    private double _accumulator;
    private float _mouseX;
    private int _turnHeld;
    private bool _audioOk;

    public DesktopApp(Options opt)
    {
        _opt = opt;
        Raylib.SetConfigFlags(ConfigFlags.ResizableWindow | ConfigFlags.VSyncHint);
        Raylib.InitWindow(opt.WindowWidth, opt.WindowHeight, "CsDoom");
        Raylib.SetExitKey(KeyboardKey.Null);
        FitWindowToMonitor();

        string iwad = opt.Iwad ?? IwadPicker.Choose(opt.FoundIwads);
        if (iwad == null) { _closedEarly = true; return; }
        Raylib.SetWindowTitle("CsDoom – " + Options.DisplayName(iwad));
        var paths = new List<string> { iwad };
        paths.AddRange(opt.Pwads);
        var wad = WadFile.Open(paths.ToArray());
        _s = new GameSession(wad, opt.Scale);
        _rgba = new uint[_s.Renderer.Width * _s.Renderer.Height];
        Raylib.SetTargetFPS(0);
        var img = Raylib.GenImageColor(_s.Renderer.Width, _s.Renderer.Height, Color.Black);
        _tex = Raylib.LoadTextureFromImage(img);
        Raylib.UnloadImage(img);
        Raylib.SetTextureFilter(_tex, TextureFilter.Point);

        try
        {
            Raylib.InitAudioDevice();
            Raylib.SetAudioStreamBufferSizeDefault(AudioFrames);
            _stream = Raylib.LoadAudioStream(Audio.SoundMixer.OutputRate, 16, 2);
            Raylib.PlayAudioStream(_stream);
            _audioOk = Raylib.IsAudioDeviceReady();
        }
        catch { _audioOk = false; }

        if (opt.Warp != null && wad.Has(opt.Warp)) _s.NewGame(opt.Warp, (Skill)opt.Skill);
        else _s.HandleKey(MenuKey.Enter);   // open the main menu over the title picture
    }

    /// <summary>Shrink the window (keeping 4:3) if it would not fit on the current monitor.</summary>
    private static void FitWindowToMonitor()
    {
        int m = Raylib.GetCurrentMonitor();
        int mw = Raylib.GetMonitorWidth(m), mh = Raylib.GetMonitorHeight(m);
        if (mw <= 0 || mh <= 0) return;
        int w = Raylib.GetScreenWidth(), h = Raylib.GetScreenHeight();
        int maxW = (int)(mw * 0.9), maxH = (int)(mh * 0.85);
        if (w <= maxW && h <= maxH) return;
        h = Math.Min(maxH, maxW * 3 / 4);
        w = h * 4 / 3;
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
            UpdateCursor(playing);
            if (playing) _mouseX += Raylib.GetMouseDelta().X;
            else
            {
                Raylib.GetMouseDelta();
                // Don't let the key that just opened the menu also close it in the same frame.
                if (menuBefore == _s.MenuActive && stateBefore == _s.State) HandleMenuKeys();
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

            if (_audioOk) PumpAudio();
            Present();
        }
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
            Raylib.TakeScreenshot($"csdoom_{DateTime.Now:yyyyMMdd_HHmmss}.png");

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
        if (Pressed(KeyboardKey.Space, KeyboardKey.Null) || Raylib.IsMouseButtonPressed(MouseButton.Left))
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
                // Original: slow turn for the first few tics, then full speed (doubled when running).
                double turn = (_turnHeld < 6 ? 320 : run ? 1280 : 640) * Math.PI * 2 / 65536.0;
                cmd.AngleTurn += left ? turn : -turn;
            }
        }
        else _turnHeld = 0;

        // Mouse: all horizontal motion since the last tic.
        cmd.AngleTurn -= _mouseX * 0.0022 * _s.MouseSensitivity;
        _mouseX = 0;

        cmd.Attack = Down(KeyboardKey.LeftControl, KeyboardKey.RightControl) || Raylib.IsMouseButtonDown(MouseButton.Left);
        cmd.Use = Down(KeyboardKey.Space, KeyboardKey.E) || Raylib.IsMouseButtonDown(MouseButton.Right);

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

    private void Present()
    {
        _s.Draw();
        var pal = _s.CurrentPalette;
        var scr = _s.Screen;
        for (int i = 0; i < scr.Length; i++) _rgba[i] = pal[scr[i]];
        Raylib.UpdateTexture(_tex, _rgba);

        int ww = Raylib.GetScreenWidth(), wh = Raylib.GetScreenHeight();
        // The original 320×200 image was shown on 4:3 screens (non-square pixels).
        float dw = ww, dh = ww * 3f / 4f;
        if (dh > wh) { dh = wh; dw = wh * 4f / 3f; }
        var dest = new Rectangle((ww - dw) / 2, (wh - dh) / 2, dw, dh);

        Raylib.BeginDrawing();
        Raylib.ClearBackground(Color.Black);
        Raylib.DrawTexturePro(_tex, new Rectangle(0, 0, _s.Renderer.Width, _s.Renderer.Height), dest, Vector2.Zero, 0, Color.White);
        Raylib.EndDrawing();
    }

    public void Dispose()
    {
        if (_closedEarly) { Raylib.CloseWindow(); return; }
        if (_audioOk)
        {
            Raylib.UnloadAudioStream(_stream);
            Raylib.CloseAudioDevice();
        }
        Raylib.UnloadTexture(_tex);
        Raylib.CloseWindow();
    }
}
