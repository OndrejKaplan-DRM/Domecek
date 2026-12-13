using Domecek.Game;
using Domecek.Hud;

namespace Domecek;

public enum MenuItemKind { Action, Toggle, Slider, Choice, Info, Header }

/// <summary>
/// The menus as data: pages of items with live values. The desktop build draws them at the
/// window's resolution with its own fonts (and the mouse can point and click); the headless
/// build can still render a simple version into the 320-wide canvas.
/// </summary>
public sealed class Menu
{
    public sealed class Item
    {
        public string Key;              // English text, translated with Lang.T
        public string Label;            // literal text (save slots)
        public string HintKey;
        public string Detail;           // second column for info pages (key names)
        public MenuItemKind Kind;
        public Action Act;
        public Func<string> Value;
        public Action<int> Change;
        public Func<float> Fraction;    // sliders: 0..1
        public Action<float> SetFraction;
        public string Text => Label ?? Lang.T(Key);
        public string Hint => HintKey == null ? null : Lang.T(HintKey);
        public bool Selectable => Kind != MenuItemKind.Info && Kind != MenuItemKind.Header;
    }

    public sealed class Page
    {
        public string TitleKey;
        public string Title => Lang.T(TitleKey);
        public readonly List<Item> Items = new();
        public int Cursor;
        public Page Parent;
        public bool Info;               // key list: two columns, nothing to select but Back
        public bool Overlay = true;     // darken the game behind
    }

    private readonly GameSession _s;
    private Page _page;
    public int Tics;
    private string _pendingEpisode;
    public bool Active => _page != null;
    public Page Current => _page;

    public Menu(GameSession s) { _s = s; }

    public void Close() => _page = null;

    private static Item Act(string key, Action a, string hint = null) => new() { Key = key, Act = a, Kind = MenuItemKind.Action, HintKey = hint };

    public void OpenMain()
    {
        var p = new Page { TitleKey = null, Overlay = _s.State != SessionState.Title };
        p.Items.Add(Act("New game", OpenEpisodes));
        p.Items.Add(Act("Load game", () => OpenSlots(false, p)));
        p.Items.Add(Act("Options", () => OpenOptions(p)));
        p.Items.Add(Act("Quit game", () => _s.QuitRequested = true));
        _page = p;
    }

    public void OpenPause()
    {
        var p = new Page { TitleKey = "Paused" };
        p.Items.Add(Act("Resume", Close));
        if (_s.State == SessionState.Playing) p.Items.Add(Act("Save game", () => OpenSlots(true, p)));
        p.Items.Add(Act("Load game", () => OpenSlots(false, p)));
        p.Items.Add(Act("Restart level", () => { Close(); _s.RestartLevel(); }));
        p.Items.Add(Act("Options", () => OpenOptions(p)));
        p.Items.Add(Act("Quit to title", _s.ToTitle));
        p.Items.Add(Act("Quit game", () => _s.QuitRequested = true));
        _page = p;
    }

    /// <summary>Six save slots; save writes immediately, load restores the game.</summary>
    public void OpenSlots(bool save, Page parent)
    {
        var p = new Page { TitleKey = save ? "Save game" : "Load game", Parent = parent };
        for (int i = 0; i < GameSession.SaveSlots; i++)
        {
            int slot = i;
            var info = _s.PeekSave(slot);
            string label = info == null ? $"{slot + 1}.  — {Lang.T("empty")} —"
                : $"{slot + 1}.  {info.Map}   {info.LevelTime / 35 / 60}:{info.LevelTime / 35 % 60:D2}   {info.Saved:d. M. HH:mm}";
            p.Items.Add(new Item
            {
                Label = label, Kind = MenuItemKind.Action,
                Act = () =>
                {
                    if (save) { if (_s.SaveGame(slot)) Close(); }
                    else if (info != null && _s.LoadGame(slot)) Close();
                },
            });
        }
        p.Items.Add(Act("Back", () => _page = parent));
        _page = p;
    }

    private static string OnOff(bool b) => Lang.T(b ? "On" : "Off");

    private void OpenOptions(Page parent)
    {
        var p = new Page { TitleKey = "Options", Parent = parent };
        p.Items.Add(Act("Controls", () => OpenControls(p)));
        p.Items.Add(Act("Video", () => OpenVideo(p)));
        p.Items.Add(Act("Sound", () => OpenSound(p)));
        p.Items.Add(Act("Game", () => OpenGame(p)));
        p.Items.Add(Act("Keys", () => OpenKeys(p)));
        p.Items.Add(Act("Back", () => _page = parent));
        _page = p;
    }

    private void Toggle(Page p, string key, Func<bool> get, Action<bool> set, string hint)
        => p.Items.Add(new Item { Key = key, Kind = MenuItemKind.Toggle, HintKey = hint, Value = () => OnOff(get()), Change = _ => { set(!get()); _s.SaveSettings(); } });

    private void Slider(Page p, string key, Func<double> get, Action<double> set, double min, double max, double step, Func<double, string> show, string hint)
        => p.Items.Add(new Item
        {
            Key = key, Kind = MenuItemKind.Slider, HintKey = hint, Value = () => show(get()),
            Fraction = () => (float)((get() - min) / (max - min)),
            Change = d => { set(Math.Clamp(Math.Round((get() + d * step) / step) * step, min, max)); _s.SaveSettings(); },
            SetFraction = f => { set(Math.Clamp(Math.Round((min + f * (max - min)) / step) * step, min, max)); _s.SaveSettings(); },
        });

    private void Choice(Page p, string key, string[] names, Func<int> get, Action<int> set, string hint)
        => p.Items.Add(new Item
        {
            Key = key, Kind = MenuItemKind.Choice, HintKey = hint, Value = () => Lang.T(names[Math.Clamp(get(), 0, names.Length - 1)]),
            Change = d => { set(((get() + d) % names.Length + names.Length) % names.Length); _s.SaveSettings(); },
        });

    private void OpenControls(Page parent)
    {
        var p = new Page { TitleKey = "Controls", Parent = parent };
        Slider(p, "Mouse speed", () => _s.MouseSensitivity, v => _s.MouseSensitivity = v, 0.1, 5, 0.1, v => $"{v:0.0}", "How fast the view follows the mouse");
        Toggle(p, "Mouse look", () => _s.MouseLook, v => _s.MouseLook = v, "Look up and down with the mouse");
        Toggle(p, "Invert mouse", () => _s.InvertMouse, v => _s.InvertMouse = v, "Moving the mouse up looks down");
        Toggle(p, "Always run", () => _s.AlwaysRun, v => _s.AlwaysRun = v, "Shift walks instead");
        Toggle(p, "Crouch toggle", () => _s.CrouchToggle, v => _s.CrouchToggle = v, "Press C once to crouch, again to stand");
        p.Items.Add(Act("Keys", () => OpenKeys(p)));
        p.Items.Add(Act("Back", () => _page = parent));
        _page = p;
    }

    private void OpenVideo(Page parent)
    {
        var p = new Page { TitleKey = "Video", Parent = parent };
        Choice(p, "HUD", new[] { "Modern", "Minimal", "None" }, () => _s.HudMode switch { HudStyle.Off => 2, HudStyle.Minimal => 1, _ => 0 },
            v => _s.HudMode = v switch { 2 => HudStyle.Off, 1 => HudStyle.Minimal, _ => HudStyle.Modern }, "Health, armour and ammunition on screen");
        Slider(p, "Field of view", () => _s.FieldOfView, v => _s.FieldOfView = (int)v, 70, 120, 5, v => $"{v:0}°", "Wider sees more, narrower looks closer");
        Choice(p, "Surface detail", new[] { "Low", "Medium", "High" }, () => _s.SurfaceDetail, v => _s.SurfaceDetail = v, "Relief of walls and floors: 0.5 cm voxels traced per pixel");
        Toggle(p, "Depth of field", () => _s.DepthOfField, v => _s.DepthOfField = v, "Slight blur very near and very far");
        Slider(p, "Render scale", () => _s.RenderScale, v => _s.RenderScale = (int)v, 25, 100, 5, v => $"{v:0} %", "Lower is faster on weak graphics cards");
        p.Items.Add(Act("Back", () => _page = parent));
        _page = p;
    }

    private void OpenSound(Page parent)
    {
        var p = new Page { TitleKey = "Sound", Parent = parent };
        Slider(p, "Sound volume", () => _s.Sound.MasterVolume, v => _s.Sound.MasterVolume = (float)v, 0, 1, 0.05, v => $"{v * 100:0} %", null);
        Slider(p, "Music volume", () => _s.Sound.MusicVolume, v => _s.Sound.MusicVolume = (float)v, 0, 1, 0.05, v => $"{v * 100:0} %", null);
        p.Items.Add(Act("Back", () => _page = parent));
        _page = p;
    }

    private void OpenGame(Page parent)
    {
        var p = new Page { TitleKey = "Game", Parent = parent };
        Choice(p, "Language", new[] { "Čeština", "English" }, () => (int)Lang.Current, v => Lang.Current = (Language)v, null);
        Toggle(p, "Smart monsters", () => _s.SmartMonsters, v => { _s.SmartMonsters = v; if (_s.World != null) _s.World.SmartAI = v; },
            "Enemies flank, dodge and keep out of each other's line of fire");
        Toggle(p, "Show messages", () => _s.ShowMessages, v => _s.ShowMessages = v, "Pick-up messages and hints");
        p.Items.Add(Act("Back", () => _page = parent));
        _page = p;
    }

    private void OpenKeys(Page parent)
    {
        var p = new Page { TitleKey = "Keys", Parent = parent, Info = true };
        void K(string what, string keys) => p.Items.Add(new Item { Key = what, Detail = keys, Kind = MenuItemKind.Info });
        K("Move", "W A S D / ↑ ↓ ← →");
        K("Turn / look", Lang.T("Mouse"));
        K("Fire", $"{Lang.T("Left button")} / {Lang.T("Right Ctrl")}");
        K("Use, open", $"E / F / {Lang.T("Right button")}");
        K("Jump", Lang.T("Space"));
        K("Crouch", $"C / {Lang.T("Left Ctrl")}");
        K("Run", "Shift");
        K("Weapons", $"1 – 7 / {Lang.T("Wheel")}");
        K("Map", "Tab");
        K("Look up / down", "PgUp / PgDn");
        K("Centre the view", $"End / {Lang.T("Middle button")}");
        K("Quick save / load", "F6 / F9");
        K("Menu, pause", "Esc");
        p.Items.Add(Act("Back", () => _page = parent));
        p.Cursor = p.Items.Count - 1;
        _page = p;
    }

    private void OpenEpisodes()
    {
        var parent = _page;
        if (_s.Episodes.Count <= 1)
        {
            _pendingEpisode = _s.Episodes.FirstOrDefault() ?? "E1M1";
            OpenSkills(parent);
            return;
        }
        var p = new Page { TitleKey = "Choose episode", Parent = parent };
        for (int i = 0; i < _s.Episodes.Count; i++)
        {
            string map = _s.Episodes[i];
            p.Items.Add(new Item { Label = $"{Lang.T("Episode")} {i + 1}", Kind = MenuItemKind.Action, Act = () => { _pendingEpisode = map; OpenSkills(p); } });
        }
        p.Items.Add(Act("Back", () => _page = parent));
        _page = p;
    }

    private void OpenSkills(Page parent)
    {
        var p = new Page { TitleKey = "Difficulty", Parent = parent, Cursor = 2 };
        string[] names = { "I'm too young to die", "Hey, not too rough", "Hurt me plenty", "Ultra-Violence", "Nightmare!" };
        string[] hints = { "Lots of health, gentle enemies", "A little easier than normal", "The intended challenge", "Faster, angrier, more of them", "Fast respawning monsters. Not fair." };
        for (int i = 0; i < 5; i++)
        {
            var skill = (Skill)(i + 1);
            p.Items.Add(Act(names[i], () => { Close(); _s.NewGame(_pendingEpisode, skill); }, hints[i]));
        }
        p.Items.Add(Act("Back", () => _page = parent));
        _page = p;
    }

    private void Move(Page p, int dir)
    {
        int n = p.Items.Count;
        for (int k = 0; k < n; k++)
        {
            p.Cursor = (p.Cursor + dir + n) % n;
            if (p.Items[p.Cursor].Selectable) break;
        }
    }

    public void Key(MenuKey k)
    {
        var p = _page;
        if (p == null) return;
        var it = p.Items[Math.Clamp(p.Cursor, 0, p.Items.Count - 1)];
        switch (k)
        {
            case MenuKey.Up: Move(p, -1); _s.Sound.Start("pstop", null, 0, 0); break;
            case MenuKey.Down: Move(p, 1); _s.Sound.Start("pstop", null, 0, 0); break;
            case MenuKey.Left: if (it.Change != null) { it.Change(-1); _s.Sound.Start("stnmov", null, 0, 0); } break;
            case MenuKey.Right: if (it.Change != null) { it.Change(1); _s.Sound.Start("stnmov", null, 0, 0); } break;
            case MenuKey.Enter:
                if (!it.Selectable) break;
                _s.Sound.Start("pistol", null, 0, 0);
                if (it.Act != null) it.Act();
                else it.Change?.Invoke(1);
                break;
            case MenuKey.Back:
                _s.Sound.Start("swtchx", null, 0, 0);
                if (p.Parent != null) _page = p.Parent;
                else Close();
                break;
        }
    }

    /// <summary>The mouse is over item i.</summary>
    public void Hover(int i)
    {
        var p = _page;
        if (p == null || i < 0 || i >= p.Items.Count || !p.Items[i].Selectable || p.Cursor == i) return;
        p.Cursor = i;
        _s.Sound.Start("pstop", null, 0, 0);
    }

    /// <summary>Click on item i; for sliders, <paramref name="fraction"/> is where on the bar.</summary>
    public void Click(int i, float? fraction = null, int side = 0)
    {
        var p = _page;
        if (p == null || i < 0 || i >= p.Items.Count || !p.Items[i].Selectable) return;
        p.Cursor = i;
        var it = p.Items[i];
        if (fraction.HasValue && it.SetFraction != null) { it.SetFraction(fraction.Value); _s.Sound.Start("stnmov", null, 0, 0); return; }
        if (side != 0 && it.Change != null) { it.Change(side); _s.Sound.Start("stnmov", null, 0, 0); return; }
        Key(MenuKey.Enter);
    }

    public void Tick() => Tics++;

    /// <summary>A plain rendition into the 320-wide canvas (headless builds and tests).</summary>
    public void Draw(Canvas c)
    {
        var p = _page;
        c.OffsetX = c.Center320;
        int y = 40;
        if (p.Title != null) { c.DrawTextCentered(p.Title.ToUpperInvariant(), 20); }
        for (int i = 0; i < p.Items.Count; i++)
        {
            var it = p.Items[i];
            c.DrawText((i == p.Cursor ? "> " : "  ") + it.Text, 60, y);
            string v = it.Value?.Invoke() ?? it.Detail;
            if (v != null) c.DrawText(v, 200, y);
            y += 11;
        }
        c.OffsetX = 0;
    }
}
