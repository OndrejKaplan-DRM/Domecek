using Domecek.Audio;
using Domecek.Game;
using Domecek.Graphics;
using Domecek.Hud;
using Domecek.Map;
using Domecek.Voxel;
using Domecek.Wad;

namespace Domecek;

public enum MenuKey { Up, Down, Left, Right, Enter, Back, Automap, ZoomIn, ZoomOut, SaveMenu, LoadMenu, QuickSave, QuickLoad }
public enum SessionState { Title, Playing, Intermission, Finished }

public enum HudStyle { Modern, Minimal, Off }

/// <summary>What the 3D renderer should show this frame.</summary>
public struct ViewState
{
    public World World;
    public double X, Y, Z, Yaw, Pitch;
    public bool FirstPerson;      // draw the weapon, hide the player's body
    public bool Logo;             // the title logo floats in front of the camera
    public float Blur;            // 0..1 extra depth-of-field blur (intermission, menus)
    public float Dim;             // 0..1 darkening
}

/// <summary>
/// Everything above a single level: menus, level progression, intermission, the title scene,
/// HUD composition and screen tints. The platform layer feeds input, renders the 3D view from
/// <see cref="GetView"/> and draws <see cref="Canvas"/> on top.
/// </summary>
public sealed class GameSession
{
    public readonly WadFile Wad;
    public readonly Palette Palette;
    public readonly TextureSet Textures;
    public readonly SpriteSet Sprites;
    public readonly Canvas Canvas;
    public readonly StatusBar StatusBar;
    public readonly ModernHud Hud;
    public readonly Automap Automap = new();
    public readonly SoundMixer Sound;
    public readonly Player Player = new();
    public readonly List<string> Episodes = new();

    public World World;
    public Skill Skill = Skill.Medium;
    public string CurrentMap;
    public SessionState State = SessionState.Title;
    public bool QuitRequested;
    public bool ShowStatusBar => HudMode != HudStyle.Off;
    public int PaletteIndex;
    public int GameTic;

    // Settings (saved to settings.ini next to the saves).
    public HudStyle HudMode = HudStyle.Modern;
    public bool AlwaysRun = true;
    public double MouseSensitivity = 1.0;
    public bool MouseLook = true, InvertMouse, CrouchToggle;
    public int FieldOfView = 100;          // horizontal degrees at 16:9
    public bool DepthOfField = true;
    public int RenderScale = 100;          // percent
    public bool SmartMonsters = true;
    public int SurfaceDetail = 2;          // 0 flat, 1 medium relief, 2 full micro-voxel relief
    public bool ShowMessages = true;

    /// <summary>World of the first map shown behind the title (monsters idle, nobody to see).</summary>
    public World TitleWorld;
    private readonly Player _titlePlayer = new();

    private readonly Menu _menu;
    private int _intermissionTics;
    private (string map, int kills, int items, int secrets, int totalK, int totalI, int totalS, int time) _stats;
    private string _nextMap;
    private string _cheatBuffer = "";
    private int _seed = 1;

    public const int SaveSlots = 6;
    public string SaveDirectory = DefaultSaveDirectory();

    /// <summary>%APPDATA%\Domecek\saves on Windows, ~/.config/Domecek/saves elsewhere; next to the game as a fallback.</summary>
    public static string DefaultSaveDirectory()
    {
        string root = "";
        try { root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create); } catch { }
        if (string.IsNullOrEmpty(root)) root = AppContext.BaseDirectory;
        return Path.GetFullPath(Path.Combine(root, "Domecek", "saves"));
    }

    public bool MenuActive => _menu.Active;
    public Menu Menu => _menu;
    public string NextMapName => _nextMap;
    public int IntermissionTics => _intermissionTics;
    public (string map, int kills, int items, int secrets, int totalK, int totalI, int totalS, int time) Stats => _stats;
    /// <summary>Overlay palette (the 3D view uses full colour; palette flashes become tints).</summary>
    public uint[] CurrentPalette => Palette.Rgba[0];
    public string SettingsPath => Path.Combine(Path.GetDirectoryName(SaveDirectory) ?? ".", "settings.ini");

    public GameSession(WadFile wad, int scale = 2)
    {
        Wad = wad;
        Palette = new Palette(wad);
        Textures = new TextureSet(wad);
        Sprites = new SpriteSet(wad);
        Canvas = new Canvas(scale, Sprites);
        StatusBar = new StatusBar(Canvas);
        Hud = new ModernHud(Canvas);
        Sound = new SoundMixer(wad);
        LoadSettings();
        var bank = GenMidiBank.Load(wad.TryGet("GENMIDI"));
        if (bank != null) Sound.Music = new MusicPlayer(bank, SoundMixer.OutputRate);
        for (int e = 1; e <= 4; e++) if (wad.Has($"E{e}M1")) Episodes.Add($"E{e}M1");
        if (Episodes.Count == 0 && wad.Has("MAP01")) Episodes.Add("MAP01");
        _menu = new Menu(this);
        PlayMusic(Doom2 ? "D_DM2TTL" : "D_INTRO", false);
        StartTitleWorld();
    }

    /// <summary>The first map, populated but with an invisible, lifeless player nobody reacts to.</summary>
    private void StartTitleWorld()
    {
        string map = Episodes.FirstOrDefault();
        if (map == null) return;
        try
        {
            var level = Level.Load(Wad, map, Textures);
            _titlePlayer.ResetForNewGame();
            TitleWorld = new World(level, Textures, Skill.Medium, _titlePlayer, 7);
            _titlePlayer.Health = 0;
            _titleOrigin = (_titlePlayer.Mo.X, _titlePlayer.Mo.Y, _titlePlayer.Mo.Z, _titlePlayer.Mo.Angle);
        }
        catch { TitleWorld = null; }
    }

    private (double x, double y, double z, double a) _titleOrigin;

    /// <summary>Camera and world for the 3D view. frac = fraction of the current tic (for smooth motion).</summary>
    public ViewState GetView(double frac, double extraYaw = 0, double extraPitch = 0)
    {
        var v = new ViewState();
        if (State == SessionState.Playing && World != null && Player.Mo != null)
        {
            var mo = Player.Mo;
            v.World = World;
            v.X = Lerp(mo.PX, mo.X, frac); v.Y = Lerp(mo.PY, mo.Y, frac);
            v.Z = Lerp(Player.PViewZ, Player.ViewZ, frac);
            v.Yaw = mo.Angle + extraYaw;
            v.Pitch = Math.Clamp(Player.Pitch + extraPitch, -Player.MaxPitch, Player.MaxPitch);
            v.FirstPerson = !Automap.Active;
            if (_menu.Active) { v.Blur = 0.5f; v.Dim = 0.25f; }
            return v;
        }
        if (State == SessionState.Intermission && World != null && Player.Mo != null)
        {
            var mo = Player.Mo;
            v.World = World;
            double t = _intermissionTics / 35.0;
            v.X = mo.X; v.Y = mo.Y; v.Z = Player.ViewZ;
            v.Yaw = mo.Angle + t * 0.08; v.Pitch = 0.05;
            v.Blur = 1; v.Dim = 0.45f;
            return v;
        }
        if (TitleWorld != null)
        {
            double t = (GameTic + frac) / 35.0;
            var (ox, oy, oz, oa) = _titleOrigin;
            v.World = TitleWorld;
            v.X = ox + Math.Sin(t * 0.21) * 24; v.Y = oy + Math.Cos(t * 0.17) * 24;
            v.Z = oz + 44 + Math.Sin(t * 0.13) * 6;
            v.Yaw = oa + Math.Sin(t * 0.09) * 0.9;
            v.Pitch = 0.04 + Math.Sin(t * 0.11) * 0.06;
            v.Logo = State == SessionState.Title;
            v.Blur = _menu.Active ? 0.25f : 0;
            v.Dim = State == SessionState.Finished ? 0.4f : 0.1f;
        }
        return v;
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    /// <summary>Sky texture of a map, as the original chose it.</summary>
    public static string SkyTexture(string map)
    {
        if (map == null) return "SKY1";
        if (map.StartsWith("MAP") && int.TryParse(map.AsSpan(3), out int n)) return n < 12 ? "SKY1" : n < 21 ? "SKY2" : "SKY3";
        return map.Length == 4 && map[1] >= '1' && map[1] <= '4' ? $"SKY{map[1]}" : "SKY1";
    }

    // ------------------------------------------------------------------ settings

    public void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            var lines = new[]
            {
                "; Domeček settings",
                $"sound={Sound.MasterVolume:0.0#}", $"music={Sound.MusicVolume:0.0#}",
                $"mouse={MouseSensitivity:0.0#}", $"mouselook={MouseLook}", $"invert={InvertMouse}", $"alwaysrun={AlwaysRun}",
                $"crouchtoggle={CrouchToggle}", $"hud={HudMode}", $"fov={FieldOfView}", $"dof={DepthOfField}",
                $"renderscale={RenderScale}", $"smartmonsters={SmartMonsters}", $"surface={SurfaceDetail}", $"messages={ShowMessages}",
                $"language={Lang.Current}",
            };
            File.WriteAllLines(SettingsPath, lines.Select(l => l.Replace(',', '.')));
        }
        catch { }
    }

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var raw in File.ReadAllLines(SettingsPath))
            {
                try { ApplySetting(raw, ci); } catch { }
            }
        }
        catch { }
    }

    private void ApplySetting(string raw, System.Globalization.CultureInfo ci)
    {
                int eq = raw.IndexOf('=');
                if (eq < 0 || raw.StartsWith(";")) return;
                string k = raw[..eq].Trim().ToLowerInvariant(), val = raw[(eq + 1)..].Trim();
                switch (k)
                {
                    case "sound": Sound.MasterVolume = Math.Clamp(float.Parse(val, ci), 0, 1); break;
                    case "music": Sound.MusicVolume = Math.Clamp(float.Parse(val, ci), 0, 1); break;
                    case "mouse": MouseSensitivity = Math.Clamp(double.Parse(val, ci), 0.1, 5); break;
                    case "mouselook": MouseLook = bool.Parse(val); break;
                    case "invert": InvertMouse = bool.Parse(val); break;
                    case "alwaysrun": AlwaysRun = bool.Parse(val); break;
                    case "crouchtoggle": CrouchToggle = bool.Parse(val); break;
                    case "hud": HudMode = Enum.TryParse<HudStyle>(val, out var hs) ? hs : HudStyle.Modern; break;
                    case "fov": FieldOfView = Math.Clamp(int.Parse(val), 70, 120); break;
                    case "dof": DepthOfField = bool.Parse(val); break;
                    case "renderscale": RenderScale = Math.Clamp(int.Parse(val), 25, 100); break;
                    case "smartmonsters": SmartMonsters = bool.Parse(val); break;
                    case "surface": SurfaceDetail = Math.Clamp(int.Parse(val), 0, 2); break;
                    case "messages": ShowMessages = bool.Parse(val); break;
                    case "language": if (Enum.TryParse<Language>(val, out var lg)) Lang.Current = lg; break;
                }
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
        World = new World(level, Textures, Skill, Player, _seed++) { SoundSink = Sound, SmartAI = SmartMonsters };
        Sound.Listener = Player.Mo;
        MapChanged = true;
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

    private const string SaveMagic = "DOMECEKS";
    private const int SaveVersion = 2;

    /// <summary>Set when a new World was created; the renderer rebuilds its voxel volume and clears it.</summary>
    public bool MapChanged;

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
        var info = ReadHeader(r) ?? throw new InvalidDataException("not a Domeček save");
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
        MapChanged = true;
        Automap.Active = false;
        State = SessionState.Playing;
        _menu.Close();
        PlayMusic(MapMusic(info.Map), true);
    }

    private SaveInfo ReadHeader(BinaryReader r)
    {
        if (r.ReadString() != SaveMagic) return null;
        if (r.ReadInt32() != SaveVersion) throw new InvalidDataException("save from another version of Domeček");
        if (r.ReadUInt32() != SaveRegistry.Fingerprint) throw new InvalidDataException("save from another version of Domeček");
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
        if (State is SessionState.Title or SessionState.Finished && TitleWorld != null) TitleWorld.Tick(default);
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

    /// <summary>Screen tint replacing Doom's palette flashes: (r, g, b, strength 0..1).</summary>
    public (float r, float g, float b, float a) Tint
    {
        get
        {
            if (PaletteIndex >= 1 && PaletteIndex <= 8) return (1f, 0.05f, 0.02f, PaletteIndex / 8f * 0.55f);
            if (PaletteIndex >= 9 && PaletteIndex <= 12) return (1f, 0.85f, 0.3f, (PaletteIndex - 8) / 4f * 0.3f);
            if (PaletteIndex == 13) return (0.2f, 1f, 0.2f, 0.25f);
            return (0, 0, 0, 0);
        }
    }

    /// <summary>Invulnerability turns the view into an inverted greyscale, as in the original.</summary>
    public bool Inverse => State == SessionState.Playing && World != null &&
        (Player.Powers[(int)PowerType.Invulnerability] > 4 * 32 || (Player.Powers[(int)PowerType.Invulnerability] & 8) != 0);

    /// <summary>Light amplification visor: everything at full brightness.</summary>
    public bool LightAmp => State == SessionState.Playing && World != null &&
        (Player.Powers[(int)PowerType.Infrared] > 4 * 32 || (Player.Powers[(int)PowerType.Infrared] & 8) != 0);

    /// <summary>Composes the 2D overlay (HUD, automap, menus, intermission text) into <see cref="Canvas"/>.</summary>
    public void Draw(int virtualWidth = 320)
    {
        Canvas.Resize(virtualWidth);
        Canvas.Clear();
        switch (State)
        {
            case SessionState.Title:
                if (TitleWorld == null) Canvas.DrawFullscreen("TITLEPIC");
                else if (!_menu.Active && (GameTic / 20) % 2 == 0) { Canvas.OffsetX = Canvas.Center320; Canvas.DrawTextCentered("PRESS ENTER", 186); }
                break;
            case SessionState.Finished:
                Canvas.OffsetX = Canvas.Center320;
                Canvas.DrawTextCentered("THE EPISODE IS OVER. WELL DONE.", 100);
                break;
            case SessionState.Playing:
                DrawPlaying();
                break;
            case SessionState.Intermission:
                DrawIntermission();
                break;
        }
        Canvas.OffsetX = 0;
        if (_menu.Active) _menu.Draw(Canvas);
    }

    private void DrawPlaying()
    {
        if (Automap.Active) Automap.Draw(Canvas, World, Canvas.Height);
        if (HudMode == HudStyle.Modern) Hud.Draw(Player, World, !Automap.Active);
        else if (!Automap.Active) Hud.DrawCrosshair();
        if (Player.Message != null) Canvas.DrawText(Player.Message, 4, 4);
        if (Player.Status == PlayerStatus.Dead && (World.LevelTime / 18) % 2 == 0)
        {
            Canvas.OffsetX = Canvas.Center320;
            Canvas.DrawTextCentered("PRESS USE TO RESTART", 80);
            Canvas.OffsetX = 0;
        }
    }

    private void DrawIntermission()
    {
        Canvas.OffsetX = Canvas.Center320;
        Canvas.Darken(40, 30, 240, 140, Palette.Colormaps[20], 120);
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
        Canvas.OffsetX = 0;
    }
}
