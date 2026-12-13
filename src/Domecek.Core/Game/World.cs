using Domecek.Graphics;
using Domecek.Map;

namespace Domecek.Game;

/// <summary>Receives sound events from the simulation. Origin null = non-positional.</summary>
/// <summary>Small xorshift generator whose whole state is one number (so it can be saved).</summary>
public sealed class Rng
{
    public uint State;
    public Rng(int seed)
    {
        State = (uint)seed * 2654435761u ^ 0x9E3779B9u;
        if (State == 0) State = 1;
    }
    public int Next(int n)
    {
        uint x = State;
        x ^= x << 13; x ^= x >> 17; x ^= x << 5;
        State = x;
        return (int)(x % (uint)n);
    }
}

public interface ISoundSink
{
    void Start(string sound, Mobj origin, double x, double y);
}

public abstract class Thinker
{
    public bool Removed;
    public abstract void Think(World w);
}

public enum Skill { Baby = 1, Easy = 2, Medium = 3, Hard = 4, Nightmare = 5 }

/// <summary>
/// The running game world for one level: map, objects, movers and the player.
/// Split over several partial files by subsystem.
/// </summary>
public sealed partial class World
{
    public const int TicRate = 35;
    public const double Gravity = 1.0;
    public const double Friction = 0xE800 / 65536.0;
    public const double MaxMove = 30;
    public const double StopSpeed = 0x1000 / 65536.0;
    public const double MaxStep = 24;
    public const double FloatSpeed = 4;
    public const double ViewHeight = 41;
    public const double MeleeRange = 64;
    public const double MissileRange = 2048;

    public readonly Level Level;
    public readonly TextureSet Textures;
    public readonly Skill Skill;
    public readonly List<Mobj> Mobjs = new(512);
    public readonly List<Thinker> Thinkers = new(128);
    public Player Player;
    public ISoundSink SoundSink;
    public int LevelTime;
    public int TotalKills, TotalItems, TotalSecrets;
    public bool ExitRequested, SecretExit;
    public int ValidCount = 1;

    private readonly Rng _rng;
    private readonly List<Mobj> _spawnQueue = new();
    private bool _iterating;

    public World(Level level, TextureSet textures, Skill skill, Player player, int seed = 1)
        : this(level, textures, skill, player, seed, true) { }

    private World(Level level, TextureSet textures, Skill skill, Player player, int seed, bool populate)
    {
        Level = level;
        Textures = textures;
        Skill = skill;
        Player = player;
        _rng = new Rng(seed);
        if (!populate) return;   // loading a saved game fills everything in
        SpawnMapThings();
        SpawnSectorSpecials();
    }

    /// <summary>Doom-style random byte 0..255.</summary>
    public int P_Random() => _rng.Next(256);
    public int Rnd(int n) => _rng.Next(n);

    // ------------------------------------------------------------------ spawning

    private void SpawnMapThings()
    {
        int skillBit = Skill switch { Skill.Baby or Skill.Easy => 1, Skill.Medium => 2, _ => 4 };
        bool playerSpawned = false;
        foreach (var mt in Level.Things)
        {
            if (mt.Type == 1)
            {
                if (playerSpawned) continue;
                SpawnPlayer(mt);
                playerSpawned = true;
                continue;
            }
            if (mt.Type is 2 or 3 or 4 or 11) continue;     // co-op / deathmatch starts
            if ((mt.Flags & 16) != 0) continue;              // multiplayer only
            if ((mt.Flags & skillBit) == 0) continue;
            if (!ThingDefs.ByEdNum.TryGetValue(mt.Type, out var info)) continue;
            if (info.Spawn == null && mt.Type != 14) continue;

            double z = info.Flags.HasFlag(MF.SpawnCeiling) ? double.MaxValue : double.MinValue;
            var mo = Spawn(info, mt.X, mt.Y, z);
            mo.SpawnPoint = mt;
            mo.Angle = mt.Angle * Math.PI / 180.0;
            if (mo.Tics > 0) mo.Tics = 1 + Rnd(mo.Tics);
            if ((mt.Flags & 8) != 0) mo.Flags |= MF.Ambush;
            if (mo.Is(MF.CountKill)) TotalKills++;
            if (mo.Is(MF.CountItem)) TotalItems++;
        }
        if (!playerSpawned) throw new InvalidDataException($"{Level.Name}: no player 1 start");
    }

    private void SpawnPlayer(MapThing mt)
    {
        var mo = Spawn(ThingDefs.Player, mt.X, mt.Y, double.MinValue);
        mo.Angle = mt.Angle * Math.PI / 180.0;
        mo.Player = Player;
        mo.Health = Player.Health;
        Player.Mo = mo;
        Player.ViewHeight = ViewHeight;
        Player.ViewZ = mo.Z + ViewHeight;
        Player.SetupWeaponsForLevel(this);
    }

    /// <summary>Spawn an object. z = double.MinValue → on floor, double.MaxValue → on ceiling.</summary>
    public Mobj Spawn(MobjInfo info, double x, double y, double z)
    {
        var mo = new Mobj
        {
            Info = info, X = x, Y = y, Radius = info.Radius, Height = info.Height,
            Flags = info.Flags, Health = info.SpawnHealth,
            ReactionTime = Skill == Skill.Nightmare ? 0 : info.ReactionTime,
        };
        mo.State = info.Spawn;
        mo.Tics = info.Spawn?.Tics ?? -1;
        mo.Subsector = Level.PointInSubsector(x, y);
        mo.FloorZ = mo.Sector.FloorHeight;
        mo.CeilingZ = mo.Sector.CeilingHeight;
        mo.Z = z == double.MinValue ? mo.FloorZ : z == double.MaxValue ? mo.CeilingZ - mo.Height : z;
        mo.PX = x; mo.PY = y; mo.PZ = mo.Z; mo.PAngle = mo.Angle;
        if (_iterating) _spawnQueue.Add(mo); else Mobjs.Add(mo);
        return mo;
    }

    public void Remove(Mobj mo)
    {
        mo.Removed = true;
    }

    public void AddThinker(Thinker t) => Thinkers.Add(t);

    /// <summary>Set a new state, running zero-tic states and their actions. Returns false if removed.</summary>
    public bool SetState(Mobj mo, State st)
    {
        int guard = 0;
        do
        {
            if (st == null) { Remove(mo); return false; }
            mo.State = st;
            mo.Tics = st.Tics;
            st.Action?.Invoke(this, mo);
            if (mo.Removed) return false;
            if (mo.State != st) return true;   // action jumped elsewhere
            st = st.Next;
        } while (mo.Tics == 0 && ++guard < 100);
        return true;
    }

    // ------------------------------------------------------------------ ticking

    public void Tick(TicCmd cmd)
    {
        Player.Cmd = cmd;
        SnapshotForInterpolation();
        _iterating = true;
        PlayerThink(Player);
        for (int i = 0; i < Thinkers.Count; i++)
            if (!Thinkers[i].Removed) Thinkers[i].Think(this);
        for (int i = 0; i < Mobjs.Count; i++)
        {
            var mo = Mobjs[i];
            if (!mo.Removed) MobjThink(mo);
        }
        _iterating = false;

        Mobjs.RemoveAll(m => m.Removed);
        Thinkers.RemoveAll(t => t.Removed);
        if (_spawnQueue.Count > 0) { Mobjs.AddRange(_spawnQueue); _spawnQueue.Clear(); }

        UpdateSectorSpecials();
        Textures.Animate(LevelTime);
        UpdateSwitches();
        LevelTime++;
    }

    /// <summary>Remembers where everything was before this tic so frames between tics can be interpolated.</summary>
    public void SnapshotForInterpolation()
    {
        foreach (var m in Mobjs) { m.PX = m.X; m.PY = m.Y; m.PZ = m.Z; m.PAngle = m.Angle; }
        foreach (var s in Level.Sectors) { s.PFloor = s.FloorHeight; s.PCeiling = s.CeilingHeight; }
        Player.PViewZ = Player.ViewZ;
    }

    private void MobjThink(Mobj mo)
    {
        if (mo.MomX != 0 || mo.MomY != 0 || mo.Is(MF.SkullFly))
        {
            XYMovement(mo);
            if (mo.Removed) return;
        }
        if (mo.Z != mo.FloorZ || mo.MomZ != 0)
        {
            ZMovement(mo);
            if (mo.Removed) return;
        }
        if (mo.Tics != -1)
        {
            mo.Tics--;
            if (mo.Tics <= 0) SetState(mo, mo.State.Next);
        }
    }

    // ------------------------------------------------------------------ sound helpers

    private static readonly string[] PositSounds = { "posit1", "posit2", "posit3" };
    private static readonly string[] PodthSounds = { "podth1", "podth2", "podth3" };
    private static readonly string[] BgsitSounds = { "bgsit1", "bgsit2" };
    private static readonly string[] BgdthSounds = { "bgdth1", "bgdth2" };

    public string Variant(string s) => s switch
    {
        "posit1" or "posit2" or "posit3" => PositSounds[Rnd(3)],
        "podth1" or "podth2" or "podth3" => PodthSounds[Rnd(3)],
        "bgsit1" or "bgsit2" => BgsitSounds[Rnd(2)],
        "bgdth1" or "bgdth2" => BgdthSounds[Rnd(2)],
        _ => s,
    };

    public void Sound(Mobj origin, string name)
    {
        if (string.IsNullOrEmpty(name) || origin == null) return;
        SoundSink?.Start(name, origin, origin.X, origin.Y);
    }

    public void SectorSound(Sector s, string name) => SoundSink?.Start(name, null, s.CenterX, s.CenterY);

    // ------------------------------------------------------------------ geometry helpers

    public static double PointToAngle(double x1, double y1, double x2, double y2) => Math.Atan2(y2 - y1, x2 - x1);

    public static double AngleDiff(double a, double b)
    {
        double d = a - b;
        while (d > Math.PI) d -= 2 * Math.PI;
        while (d < -Math.PI) d += 2 * Math.PI;
        return d;
    }

    public static double Dist(double dx, double dy) => Math.Sqrt(dx * dx + dy * dy);
    public static double Dist(Mobj a, Mobj b) => Dist(a.X - b.X, a.Y - b.Y);

    /// <summary>Doom's cheap distance approximation (used for gameplay thresholds).</summary>
    public static double ApproxDist(double dx, double dy)
    {
        dx = Math.Abs(dx); dy = Math.Abs(dy);
        return dx < dy ? dx + dy - dx / 2 : dx + dy - dy / 2;
    }

    public void SetMessage(string msg)
    {
        Player.Message = msg;
        Player.MessageTics = 4 * TicRate;
    }
}
