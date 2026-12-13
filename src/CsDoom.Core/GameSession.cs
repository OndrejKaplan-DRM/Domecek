using CsDoom.Audio;
using CsDoom.Game;
using CsDoom.Graphics;
using CsDoom.Hud;
using CsDoom.Map;
using CsDoom.Render;
using CsDoom.Wad;

namespace CsDoom;

public enum MenuKey { Up, Down, Left, Right, Enter, Back, Automap, ZoomIn, ZoomOut, SaveMenu, LoadMenu, QuickSave, QuickLoad }
public enum SessionState { Title, Playing, Intermission, Finished }

/// <summary>
/// Everything above a single level: menus, level progression, intermission,
/// HUD composition and palette effects. Platform layers feed input and present Screen.
/// </summary>
public sealed class GameSession
{
    public readonly WadFile Wad;
    public readonly Palette Palette;
    public readonly TextureSet Textures;
    public readonly SpriteSet Sprites;
    public readonly Renderer Renderer;
    public readonly Canvas Canvas;
    public readonly StatusBar StatusBar;
    public readonly Automap Automap = new();
    public readonly SoundMixer Sound;
    public readonly Player Player = new();
    public readonly List<string> Episodes = new();

    public World World;
    public Skill Skill = Skill.Medium;
    public string CurrentMap;
    public SessionState State = SessionState.Title;
    public bool QuitRequested;
    public bool ShowStatusBar = true;
    public bool AlwaysRun = true;
    public double MouseSensitivity = 1.0;
    public int PaletteIndex;
    public int GameTic;

    private readonly Menu _menu;
    private int _intermissionTics;
    private (string map, int kills, int items, int secrets, int totalK, int totalI, int totalS, int time) _stats;
    private string _nextMap;
    private string _cheatBuffer = "";
    private int _seed = 1;

    public const int SaveSlots = 6;
    public string SaveDirectory = DefaultSaveDirectory();

    /// <summary>%APPDATA%\CsDoom\saves on Windows, ~/.config/CsDoom/saves elsewhere; next to the game as a fallback.</summary>
    public static string DefaultSaveDirectory()
    {
        string root = "";
        try { root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create); } catch { }
        if (string.IsNullOrEmpty(root)) root = AppContext.BaseDirectory;
        return Path.GetFullPath(Path.Combine(root, "CsDoom", "saves"));
    }

    public bool MenuActive => _menu.Active;
    public byte[] Screen => Renderer.Screen;
    public uint[] CurrentPalette => Palette.Rgba[PaletteIndex];

    public GameSession(WadFile wad, int scale = 2)
    {
        Wad = wad;
        Palette = new Palette(wad);
        Textures = new TextureSet(wad);
        Sprites = new SpriteSet(wad);
        Renderer = new Renderer(Palette, Textures, Sprites, scale);
        Canvas = new Canvas(Renderer.Screen, Renderer.Width, Renderer.Height, Renderer.Scale, Sprites);
        StatusBar = new StatusBar(Canvas);
        Sound = new SoundMixer(wad);
        var bank = GenMidiBank.Load(wad.TryGet("GENMIDI"));
        if (bank != null) Sound.Music = new MusicPlayer(bank, SoundMixer.OutputRate);
        for (int e = 1; e <= 4; e++) if (wad.Has($"E{e}M1")) Episodes.Add($"E{e}M1");
        if (Episodes.Count == 0 && wad.Has("MAP01")) Episodes.Add("MAP01");
        _menu = new Menu(this);
        PlayMusic(Doom2 ? "D_DM2TTL" : "D_INTRO", false);
    }

    public bool Doom2 => !Wad.Has("E1M1") && Wad.Has("MAP01");

    // ------------------------------------------------------------------ flow

    public void NewGame(string map, Skill skill)
    {
        Skill = skill;
        Player.ResetForNewGame();
        StartMap(map);
    }

    public void StartMap(string map)
    {
        CurrentMap = map;
        Sound.StopAll();
        var level = Level.Load(Wad, map, Textures);
        // Textures can be animated or switched; reset translation for the new map.
        for (int i = 0; i < Textures.WallTranslation.Length; i++) Textures.WallTranslation[i] = i;
        for (int i = 0; i < Textures.FlatTranslation.Length; i++) Textures.FlatTranslation[i] = i;
        World = new World(level, Textures, Skill, Player, _seed++) { SoundSink = Sound };
        Sound.Listener = Player.Mo;
        Renderer.SetSky(map);
        Automap.Active = false;
        State = SessionState.Playing;
        _menu.Close();
        PlayMusic(MapMusic(map), true);
    }

    public void RestartLevel()
    {
        Player.ResetForNewGame();
        StartMap(CurrentMap);
    }

    public void ToTitle()
    {
        Sound.StopAll();
        World = null;
        State = SessionState.Title;
        _menu.OpenMain();
        PlayMusic(Doom2 ? "D_DM2TTL" : "D_INTRO", false);
    }

    public static string NextMap(string cur, bool secret, WadFile wad)
    {
        if (cur.Length == 4 && cur[0] == 'E' && cur[2] == 'M')
        {
            int e = cur[1] - '0', m = cur[3] - '0';
            int secretFrom = e switch { 1 => 3, 2 => 5, 3 => 6, _ => 2 };
            if (secret && m == secretFrom && wad.Has($"E{e}M9")) return $"E{e}M9";
            if (m == 9) return $"E{e}M{secretFrom + 1}";
            if (m == 8) return wad.Has($"E{e + 1}M1") ? $"E{e + 1}M1" : null;
            return $"E{e}M{m + 1}";
        }
        if (cur.StartsWith("MAP") && int.TryParse(cur.AsSpan(3), out int n))
        {
            if (secret && n == 15) return "MAP31";
            if (secret && n == 31) return "MAP32";
            if (n is 31 or 32) return "MAP16";
            if (n >= 30) return null;
            return $"MAP{n + 1:D2}";
        }
        return null;
    }

    // ------------------------------------------------------------------ music

    private static readonly string[] Doom2Music =
    {
        "RUNNIN", "STALKS", "COUNTD", "BETWEE", "DOOM", "THE_DA", "SHAWN", "DDTBLU", "IN_CIT", "DEAD",
        "STLKS2", "THEDA2", "DOOM2", "DDTBL2", "RUNNI2", "DEAD2", "STLKS3", "ROMERO", "SHAWN2", "MESSAG",
        "COUNT2", "DDTBL3", "AMPIE", "THEDA3", "ADRIAN", "MESSG2", "ROMER2", "TENSE", "SHAWN3", "OPENIN",
        "EVIL", "ULTIMA",
    };

    // Episode 4 of The Ultimate Doom reuses earlier tracks.
    private static readonly string[] Episode4Music = { "E3M4", "E3M2", "E3M3", "E1M5", "E2M7", "E2M4", "E2M6", "E2M5", "E1M9" };

    public string MapMusic(string map)
    {
        if (map.StartsWith("MAP") && int.TryParse(map.AsSpan(3), out int n) && n >= 1 && n <= Doom2Music.Length) return "D_" + Doom2Music[n - 1];
        if (map.Length == 4 && map[0] == 'E')
        {
            string direct = "D_" + map;
            if (Wad.Has(direct)) return direct;
            if (map[1] == '4' && map[3] >= '1' && map[3] <= '9') return "D_" + Episode4Music[map[3] - '1'];
        }
        return null;
    }

    public void PlayMusic(string lump, bool loop)
    {
        var m = Sound.Music;
        if (m == null) return;
        if (lump == null) { m.Stop(); return; }
        if (m.CurrentName == lump && m.Playing) return;
        var score = MusicScore.Load(Wad.TryGet(lump));
        if (score == null || score.Events.Count == 0) { m.Stop(); return; }
        m.Play(score, lump, loop);
    }

    // ------------------------------------------------------------------ input

    public void HandleKey(MenuKey key)
    {
        if (_menu.Active) { _menu.Key(key); return; }
        switch (State)
        {
            case SessionState.Title:
            case SessionState.Finished:
                if (key is MenuKey.Enter or MenuKey.Back) _menu.OpenMain();
                else if (key == MenuKey.LoadMenu) _menu.OpenSlots(false, null);
                else if (key == MenuKey.QuickLoad) LoadGame(-1);
                break;
            case SessionState.Playing:
                if (key == MenuKey.Back) _menu.OpenPause();
                else if (key == MenuKey.SaveMenu) _menu.OpenSlots(true, null);
                else if (key == MenuKey.LoadMenu) _menu.OpenSlots(false, null);
                else if (key == MenuKey.QuickSave) SaveGame(-1);
                else if (key == MenuKey.QuickLoad) LoadGame(-1);
                else if (key == MenuKey.Automap) Automap.Active = !Automap.Active;
                else if (key == MenuKey.ZoomIn && Automap.Active) Automap.ZoomIn();
                else if (key == MenuKey.ZoomOut && Automap.Active) Automap.ZoomOut();
                break;
            case SessionState.Intermission:
                if (key is MenuKey.Enter && _intermissionTics > 20) AdvanceFromIntermission();
                else if (key == MenuKey.Back) _menu.OpenPause();
                break;
        }
    }

    /// <summary>Typed characters, used for the classic cheat codes.</summary>
    public void TypeChar(char c)
    {
        if (State != SessionState.Playing || World == null || _menu.Active) return;
        _cheatBuffer = (_cheatBuffer + char.ToLowerInvariant(c));
        if (_cheatBuffer.Length > 16) _cheatBuffer = _cheatBuffer[^16..];
        var p = Player;
        if (_cheatBuffer.EndsWith("iddqd"))
        {
            p.God = !p.God;
            if (p.God) { p.Health = 100; p.Mo.Health = 100; }
            World.SetMessage(p.God ? "Degreelessness Mode On" : "Degreelessness Mode Off");
            _cheatBuffer = "";
        }
        else if (_cheatBuffer.EndsWith("idkfa") || _cheatBuffer.EndsWith("idfa"))
        {
            bool keys = _cheatBuffer.EndsWith("idkfa");
            for (int i = 0; i < (int)WeaponType.NumWeapons; i++) p.Weapons[i] = true;
            if (!p.Backpack) { for (int i = 0; i < 4; i++) p.MaxAmmo[i] *= 2; p.Backpack = true; }
            for (int i = 0; i < 4; i++) p.Ammo[i] = p.MaxAmmo[i];
            p.Armor = 200; p.ArmorType = 2;
            if (keys) for (int i = 0; i < 6; i++) p.Cards[i] = true;
            World.SetMessage(keys ? "Very Happy Ammo Added" : "Ammo (no keys) Added");
            _cheatBuffer = "";
        }
        else if (_cheatBuffer.EndsWith("idclip") || _cheatBuffer.EndsWith("idspispopd"))
        {
            p.NoClip = !p.NoClip;
            World.SetMessage(p.NoClip ? "No Clipping Mode ON" : "No Clipping Mode OFF");
            _cheatBuffer = "";
        }
        else if (_cheatBuffer.EndsWith("iddt"))
        {
            p.Powers[(int)PowerType.AllMap] = p.Powers[(int)PowerType.AllMap] > 0 ? 0 : 1;
            _cheatBuffer = "";
        }
        else if (_cheatBuffer.Length >= 7 && _cheatBuffer[^7..^2] == "idclev")
        {
            string m = CurrentMap.StartsWith("E") ? $"E{_cheatBuffer[^2]}M{_cheatBuffer[^1]}" : $"MAP{_cheatBuffer[^2]}{_cheatBuffer[^1]}";
            if (Wad.Has(m)) StartMap(m);
            _cheatBuffer = "";
        }
    }

    // ------------------------------------------------------------------ save / load

    public sealed record SaveInfo(string Map, Skill Skill, int LevelTime, DateTime Saved);

    private const string SaveMagic = "CSDOOMSV";
    private const int SaveVersion = 1;

    public string SlotPath(int slot) => Path.Combine(SaveDirectory, slot < 0 ? "quicksave.dsg" : $"save{slot}.dsg");

    /// <summary>Slot -1 is the quick-save slot.</summary>
    public bool SaveGame(int slot)
    {
        if (State != SessionState.Playing || World == null || Player.Status != PlayerStatus.Alive)
        {
            World?.SetMessage("You can't save if you aren't playing!");
            return false;
        }
        try
        {
            Directory.CreateDirectory(SaveDirectory);
            string path = SlotPath(slot), tmp = path + ".tmp";
            File.WriteAllBytes(tmp, SaveToBytes());
            File.Move(tmp, path, true);
            World.SetMessage(slot < 0 ? "Quicksaved." : $"Game saved to slot {slot + 1}.");
            return true;
        }
        catch (Exception e)
        {
            World.SetMessage("Save failed: " + e.Message);
            return false;
        }
    }

    public bool LoadGame(int slot)
    {
        string path = SlotPath(slot);
        if (!File.Exists(path)) { World?.SetMessage(slot < 0 ? "No quicksave yet." : "That slot is empty."); return false; }
        try
        {
            LoadFromBytes(File.ReadAllBytes(path));
            World.SetMessage(slot < 0 ? "Quickloaded." : $"Loaded slot {slot + 1}.");
            return true;
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or IOException)
        {
            World?.SetMessage("Can't load: " + e.Message);
            return false;
        }
    }

    public byte[] SaveToBytes()
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
        {
            w.Write(SaveMagic); w.Write(SaveVersion);
            w.Write(SaveRegistry.Fingerprint);
            w.Write(Wad.Lumps.Count);
            w.Write(CurrentMap); w.Write((int)Skill); w.Write(World.LevelTime); w.Write(DateTime.Now.ToBinary());
            World.Save(w);
        }
        return ms.ToArray();
    }

    public void LoadFromBytes(byte[] data)
    {
        using var r = new BinaryReader(new MemoryStream(data), System.Text.Encoding.UTF8);
        var info = ReadHeader(r) ?? throw new InvalidDataException("not a CsDoom save");
        var level = Level.Load(Wad, info.Map, Textures);
        for (int i = 0; i < Textures.WallTranslation.Length; i++) Textures.WallTranslation[i] = i;
        for (int i = 0; i < Textures.FlatTranslation.Length; i++) Textures.FlatTranslation[i] = i;
        Sound.StopAll();
        var world = World.Load(r, level, Textures, info.Skill, Player);
        world.SoundSink = Sound;
        World = world;
        Skill = info.Skill;
        CurrentMap = info.Map;
        Sound.Listener = Player.Mo;
        Renderer.SetSky(info.Map);
        Automap.Active = false;
        State = SessionState.Playing;
        _menu.Close();
        PlayMusic(MapMusic(info.Map), true);
    }

    private SaveInfo ReadHeader(BinaryReader r)
    {
        if (r.ReadString() != SaveMagic) return null;
        if (r.ReadInt32() != SaveVersion) throw new InvalidDataException("save from another version of CsDoom");
        if (r.ReadUInt32() != SaveRegistry.Fingerprint) throw new InvalidDataException("save from another version of CsDoom");
        if (r.ReadInt32() != Wad.Lumps.Count) throw new InvalidDataException("save belongs to a different WAD");
        string map = r.ReadString();
        var skill = (Skill)r.ReadInt32();
        int time = r.ReadInt32();
        var saved = DateTime.FromBinary(r.ReadInt64());
        if (!Wad.Has(map)) throw new InvalidDataException($"map {map} is not in this WAD");
        return new SaveInfo(map, skill, time, saved);
    }

    /// <summary>Header of a slot for the menu, or null when empty or unreadable.</summary>
    public SaveInfo PeekSave(int slot)
    {
        try
        {
            string path = SlotPath(slot);
            if (!File.Exists(path)) return null;
            using var r = new BinaryReader(File.OpenRead(path), System.Text.Encoding.UTF8);
            return ReadHeader(r);
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------ tick

    public void Tick(TicCmd cmd)
    {
        GameTic++;
        if (_menu.Active) _menu.Tick();
        if (_menu.Active && State == SessionState.Playing) { UpdatePalette(); return; }   // paused

        switch (State)
        {
            case SessionState.Playing:
                World.Tick(cmd);
                Sound.Listener = Player.Mo;
                Sound.UpdatePositions();
                if (Player.Status == PlayerStatus.Reborn) { RestartLevel(); return; }
                if (World.ExitRequested) EnterIntermission();
                break;
            case SessionState.Intermission:
                _intermissionTics++;
                if ((cmd.Attack || cmd.Use) && _intermissionTics > 35) AdvanceFromIntermission();
                break;
        }
        UpdatePalette();
    }

    private void EnterIntermission()
    {
        var w = World;
        _stats = (CurrentMap, Player.KillCount, Player.ItemCount, Player.SecretCount, w.TotalKills, w.TotalItems, w.TotalSecrets, w.LevelTime / World.TicRate);
        _nextMap = NextMap(CurrentMap, w.SecretExit, Wad);
        State = SessionState.Intermission;
        _intermissionTics = 0;
        Sound.StopAll();
        Sound.Listener = null;
        Sound.Start("barexp", null, 0, 0);
        PlayMusic(Doom2 ? "D_DM2INT" : "D_INTER", true);
    }

    private void AdvanceFromIntermission()
    {
        if (_nextMap == null) { State = SessionState.Finished; World = null; PlayMusic(Doom2 ? "D_READ_M" : "D_VICTOR", true); return; }
        StartMap(_nextMap);
    }

    private void UpdatePalette()
    {
        PaletteIndex = 0;
        if (State != SessionState.Playing || World == null) return;
        var p = Player;
        int cnt = p.DamageCount;
        if (p.Powers[(int)PowerType.Strength] > 0)
        {
            int bz = 12 - (p.Powers[(int)PowerType.Strength] >> 6);
            if (bz > cnt) cnt = bz;
        }
        if (cnt > 0) PaletteIndex = Math.Min((cnt + 7) >> 3, 7) + 1;
        else if (p.BonusCount > 0) PaletteIndex = Math.Min((p.BonusCount + 7) >> 3, 3) + 9;
        else if (p.Powers[(int)PowerType.IronFeet] > 4 * 32 || (p.Powers[(int)PowerType.IronFeet] & 8) != 0) PaletteIndex = 13;
    }

    // ------------------------------------------------------------------ draw

    public void Draw()
    {
        switch (State)
        {
            case SessionState.Title:
                Canvas.DrawFullscreen("TITLEPIC");
                break;
            case SessionState.Finished:
                Canvas.DrawFullscreen(Wad.Has("VICTORY2") ? "VICTORY2" : "TITLEPIC");
                Canvas.DrawTextCentered("THE EPISODE IS OVER. WELL DONE.", 180);
                break;
            case SessionState.Playing:
                DrawPlaying();
                break;
            case SessionState.Intermission:
                DrawIntermission();
                break;
        }
        if (_menu.Active) _menu.Draw(Canvas);
    }

    private void DrawPlaying()
    {
        Renderer.SetViewSize(ShowStatusBar);
        if (Automap.Active) Automap.Draw(Canvas, World, Renderer.ViewHeight);
        else Renderer.RenderPlayerView(World, Player);
        if (ShowStatusBar) StatusBar.Draw(Player, World.LevelTime);
        if (Player.Message != null) Canvas.DrawText(Player.Message, 2, 2);
        if (Player.Status == PlayerStatus.Dead && (World.LevelTime / 18) % 2 == 0)
            Canvas.DrawTextCentered("PRESS USE TO RESTART", 80);
    }

    private void DrawIntermission()
    {
        Canvas.DrawFullscreen(Wad.Has("WIMAP" + (_stats.map.Length == 4 ? (char)(_stats.map[1] - 1) : '0')) ? "WIMAP" + (char)(_stats.map[1] - 1) : "INTERPIC");
        Canvas.Darken(40, 30, 240, 140, Palette.Colormaps[20]);
        Canvas.DrawTextCentered($"{_stats.map} FINISHED", 40);
        int Pct(int a, int b) => b == 0 ? 100 : a * 100 / b;
        var lines = new[]
        {
            ("KILLS", $"{Pct(_stats.kills, _stats.totalK)}%"),
            ("ITEMS", $"{Pct(_stats.items, _stats.totalI)}%"),
            ("SECRETS", $"{Pct(_stats.secrets, _stats.totalS)}%"),
            ("TIME", $"{_stats.time / 60}:{_stats.time % 60:D2}"),
        };
        int y = 70;
        foreach (var (a, b) in lines)
        {
            Canvas.DrawText(a, 80, y);
            Canvas.DrawText(b, 240 - Canvas.TextWidth(b), y);
            y += 16;
        }
        if (_nextMap != null) Canvas.DrawTextCentered($"ENTERING {_nextMap}", 144);
        if (_intermissionTics > 35 && (_intermissionTics / 16) % 2 == 0) Canvas.DrawTextCentered("PRESS FIRE OR ENTER", 158);
    }
}
