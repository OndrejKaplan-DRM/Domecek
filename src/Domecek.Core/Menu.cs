using Domecek.Game;
using Domecek.Hud;

namespace Domecek;

/// <summary>Main / episode / skill / pause / options menus, drawn with the WAD's menu graphics when present.</summary>
internal sealed class Menu
{
    internal sealed class Item
    {
        public string Text, Pic;
        public Action Act;
        public Func<string> Value;
        public Action<int> Change;
    }

    internal sealed class Page
    {
        public string TitlePic, Title;
        public bool TitleIsPic => TitlePic != null;
        public int X = 97, Y = 64;
        public readonly List<Item> Items = new();
        public int Cursor;
        public Page Parent;
        public bool UsePics = true;
        public int Spacing = 16;
    }

    private readonly GameSession _s;
    private Page _page;
    private int _tics;
    private string _pendingEpisode;
    public bool Active => _page != null;

    public Menu(GameSession s) { _s = s; }

    public void Close() => _page = null;

    public void OpenMain()
    {
        // In the title scene the 3D logo is the title; elsewhere use the WAD's picture.
        bool logo = _s.State == SessionState.Title && _s.TitleWorld != null;
        var p = new Page { TitlePic = logo ? null : "M_DOOM", X = 97, Y = logo ? 104 : 72 };
        p.Items.Add(new Item { Text = "New Game", Pic = "M_NGAME", Act = OpenEpisodes });
        p.Items.Add(new Item { Text = "Options", Pic = "M_OPTION", Act = () => OpenOptions(p) });
        p.Items.Add(new Item { Text = "Load Game", Pic = "M_LOADG", Act = () => OpenSlots(false, p) });
        p.Items.Add(new Item { Text = "Quit Game", Pic = "M_QUITG", Act = () => _s.QuitRequested = true });
        _page = p;
    }

    public void OpenPause()
    {
        var p = new Page { Title = "PAUSED", X = 90, Y = 60, UsePics = false };
        p.Items.Add(new Item { Text = "Resume", Act = Close });
        if (_s.State == SessionState.Playing) p.Items.Add(new Item { Text = "Save game", Act = () => OpenSlots(true, p) });
        p.Items.Add(new Item { Text = "Load game", Act = () => OpenSlots(false, p) });
        p.Items.Add(new Item { Text = "Restart level", Act = () => { Close(); _s.RestartLevel(); } });
        p.Items.Add(new Item { Text = "Options", Act = () => OpenOptions(p) });
        p.Items.Add(new Item { Text = "Quit to title", Act = _s.ToTitle });
        p.Items.Add(new Item { Text = "Quit game", Act = () => _s.QuitRequested = true });
        _page = p;
    }

    /// <summary>Six save slots; save writes immediately, load restores the game.</summary>
    public void OpenSlots(bool save, Page parent)
    {
        var p = new Page { Title = save ? "SAVE GAME" : "LOAD GAME", TitlePic = save ? "M_SAVEG" : "M_LOADG", X = 40, Y = 54, UsePics = false, Parent = parent };
        for (int i = 0; i < GameSession.SaveSlots; i++)
        {
            int slot = i;
            var info = _s.PeekSave(slot);
            string label = info == null ? $"{slot + 1}. - empty -"
                : $"{slot + 1}. {info.Map}  {info.LevelTime / 35 / 60}:{info.LevelTime / 35 % 60:D2}  {info.Saved:d.M. HH:mm}";
            p.Items.Add(new Item
            {
                Text = label,
                Act = () =>
                {
                    if (save) { if (_s.SaveGame(slot)) Close(); }
                    else if (info != null && _s.LoadGame(slot)) Close();
                },
            });
        }
        _page = p;
    }

    private static string OnOff(bool b) => b ? "ON" : "OFF";

    private void OpenOptions(Page parent)
    {
        var p = new Page { Title = "OPTIONS", X = 44, Y = 34, UsePics = false, Parent = parent, Spacing = 12 };
        void Add(string text, Func<string> value, Action<int> change) => p.Items.Add(new Item { Text = text, Value = value, Change = d => { change(d); _s.SaveSettings(); } });
        Add("Sound volume", () => $"{(int)Math.Round(_s.Sound.MasterVolume * 10)}",
            d => _s.Sound.MasterVolume = Math.Clamp(_s.Sound.MasterVolume + d * 0.1f, 0f, 1f));
        Add("Music volume", () => $"{(int)Math.Round(_s.Sound.MusicVolume * 10)}",
            d => _s.Sound.MusicVolume = Math.Clamp(_s.Sound.MusicVolume + d * 0.1f, 0f, 1f));
        Add("Mouse speed", () => $"{_s.MouseSensitivity:0.0}",
            d => _s.MouseSensitivity = Math.Clamp(Math.Round(_s.MouseSensitivity + d * 0.1, 1), 0.1, 5));
        Add("Mouse look", () => OnOff(_s.MouseLook), _ => _s.MouseLook = !_s.MouseLook);
        Add("Invert mouse", () => OnOff(_s.InvertMouse), _ => _s.InvertMouse = !_s.InvertMouse);
        Add("Always run", () => OnOff(_s.AlwaysRun), _ => _s.AlwaysRun = !_s.AlwaysRun);
        Add("Crouch toggle", () => OnOff(_s.CrouchToggle), _ => _s.CrouchToggle = !_s.CrouchToggle);
        Add("HUD", () => _s.HudMode.ToString().ToUpperInvariant(), d => _s.HudMode = (HudStyle)(((int)_s.HudMode + d + 3) % 3));
        Add("Field of view", () => $"{_s.FieldOfView}", d => _s.FieldOfView = Math.Clamp(_s.FieldOfView + d * 5, 70, 120));
        Add("Depth of field", () => OnOff(_s.DepthOfField), _ => _s.DepthOfField = !_s.DepthOfField);
        Add("Render scale", () => $"{_s.RenderScale}%", d => _s.RenderScale = Math.Clamp(_s.RenderScale + d * 25, 25, 100));
        Add("Smart monsters", () => OnOff(_s.SmartMonsters), _ =>
        {
            _s.SmartMonsters = !_s.SmartMonsters;
            if (_s.World != null) _s.World.SmartAI = _s.SmartMonsters;
        });
        p.Items.Add(new Item { Text = "Back", Act = () => _page = parent });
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
        var p = new Page { TitlePic = "M_EPISOD", X = 48, Y = 63, Parent = parent };
        for (int i = 0; i < _s.Episodes.Count; i++)
        {
            string map = _s.Episodes[i];
            p.Items.Add(new Item { Text = $"Episode {i + 1}", Pic = $"M_EPI{i + 1}", Act = () => { _pendingEpisode = map; OpenSkills(p); } });
        }
        _page = p;
    }

    private void OpenSkills(Page parent)
    {
        var p = new Page { TitlePic = "M_SKILL", X = 48, Y = 63, Parent = parent, Cursor = 2 };
        string[] pics = { "M_JKILL", "M_ROUGH", "M_HURT", "M_ULTRA", "M_NMARE" };
        string[] names = { "I'm too young to die", "Hey, not too rough", "Hurt me plenty", "Ultra-Violence", "Nightmare!" };
        for (int i = 0; i < 5; i++)
        {
            var skill = (Skill)(i + 1);
            p.Items.Add(new Item { Text = names[i], Pic = pics[i], Act = () => { Close(); _s.NewGame(_pendingEpisode, skill); } });
        }
        _page = p;
    }

    public void Key(MenuKey k)
    {
        var p = _page;
        if (p == null) return;
        switch (k)
        {
            case MenuKey.Up: p.Cursor = (p.Cursor + p.Items.Count - 1) % p.Items.Count; _s.Sound.Start("pstop", null, 0, 0); break;
            case MenuKey.Down: p.Cursor = (p.Cursor + 1) % p.Items.Count; _s.Sound.Start("pstop", null, 0, 0); break;
            case MenuKey.Left: p.Items[p.Cursor].Change?.Invoke(-1); _s.Sound.Start("stnmov", null, 0, 0); break;
            case MenuKey.Right: p.Items[p.Cursor].Change?.Invoke(1); _s.Sound.Start("stnmov", null, 0, 0); break;
            case MenuKey.Enter:
            {
                var it = p.Items[p.Cursor];
                _s.Sound.Start("pistol", null, 0, 0);
                if (it.Act != null) it.Act();
                else it.Change?.Invoke(1);
                break;
            }
            case MenuKey.Back:
                _s.Sound.Start("swtchx", null, 0, 0);
                if (p.Parent != null) _page = p.Parent;
                else if (_s.State == SessionState.Playing || _s.State == SessionState.Intermission) Close();
                else Close();
                break;
        }
    }

    public void Tick() => _tics++;

    public void Draw(Canvas c)
    {
        var p = _page;
        c.OffsetX = 0;
        if (_s.State != SessionState.Title || p.TitlePic != null) c.Darken(0, 0, c.VirtualWidth, 200, _s.Palette.Colormaps[16], 120);
        c.OffsetX = c.Center320;
        if (p.TitlePic != null && c.Pic(p.TitlePic) != null)
        {
            var tp = c.Pic(p.TitlePic);
            int tx = p.TitlePic switch { "M_DOOM" => 94, "M_SAVEG" or "M_LOADG" => 72, _ => 54 };
            int ty = p.TitlePic switch { "M_DOOM" => 2, "M_SAVEG" or "M_LOADG" => 28, _ => 38 };
            c.DrawPatch(tp, tx, ty);
        }
        else if (p.Title != null) c.DrawTextCentered(p.Title, p.Y - 20);

        for (int i = 0; i < p.Items.Count; i++)
        {
            var it = p.Items[i];
            int y = p.Y + i * p.Spacing;
            var pic = p.UsePics && it.Pic != null ? c.Pic(it.Pic) : null;
            if (pic != null) c.DrawPatch(pic, p.X, y);
            else c.DrawText(it.Text, p.X, y + 3);
            if (it.Value != null) c.DrawText(it.Value(), 236, y + 3);
        }
        var skull = c.Pic((_tics / 8) % 2 == 0 ? "M_SKULL1" : "M_SKULL2");
        if (skull != null && p.Spacing >= 16) c.DrawPatch(skull, p.X - 32, p.Y - 5 + p.Cursor * p.Spacing);
        else c.DrawText(">", p.X - 12, p.Y + 3 + p.Cursor * p.Spacing);
        c.OffsetX = 0;
    }
}
