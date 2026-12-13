namespace Domecek.Game;

[Flags]
public enum MF : uint
{
    None = 0,
    Special = 1 << 0,        // can be picked up
    Solid = 1 << 1,
    Shootable = 1 << 2,
    NoSector = 1 << 3,       // not drawn
    NoBlockmap = 1 << 4,     // not collidable with other things
    Ambush = 1 << 5,
    JustHit = 1 << 6,
    JustAttacked = 1 << 7,
    SpawnCeiling = 1 << 8,
    NoGravity = 1 << 9,
    Dropoff = 1 << 10,
    Pickup = 1 << 11,        // can pick up items (players)
    NoClip = 1 << 12,
    Float = 1 << 14,
    Teleport = 1 << 15,
    Missile = 1 << 16,
    Dropped = 1 << 17,
    Shadow = 1 << 18,        // spectre / invisibility
    NoBlood = 1 << 19,
    Corpse = 1 << 20,
    InFloat = 1 << 21,
    CountKill = 1 << 22,
    CountItem = 1 << 23,
    SkullFly = 1 << 24,
    NotDeathmatch = 1 << 25,
}

/// <summary>One animation frame of a map object, with an optional action called on entry.</summary>
public sealed class State
{
    public string Sprite;
    public int Frame;
    public bool Bright;
    public int Tics;           // -1 = forever
    public Action<World, Mobj> Action;
    public State Next;         // null = remove object when tics run out
    public override string ToString() => $"{Sprite}{(char)('A' + Frame)}:{Tics}";
}

/// <summary>Builder that chains frames: Seq.Of("POSS").F("AB",10,look).Loop().</summary>
public sealed class Seq
{
    private readonly List<State> _list = new();
    private readonly string _sprite;
    private Seq(string sprite) { _sprite = sprite; }
    public static Seq Of(string sprite) => new(sprite);

    public Seq F(string frames, int tics, Action<World, Mobj> act = null, bool bright = false) => S(_sprite, frames, tics, act, bright);

    public Seq S(string sprite, string frames, int tics, Action<World, Mobj> act = null, bool bright = false)
    {
        foreach (char c in frames)
        {
            var st = new State { Sprite = sprite, Frame = c - 'A', Tics = tics, Action = act, Bright = bright };
            if (_list.Count > 0) _list[^1].Next = st;
            _list.Add(st);
        }
        return this;
    }

    public State Loop() { _list[^1].Next = _list[0]; return _list[0]; }
    public State Goto(State s) { _list[^1].Next = s; return _list[0]; }
    /// <summary>Last frame stays forever.</summary>
    public State Stay() { _list[^1].Tics = -1; return _list[0]; }
    /// <summary>Object disappears after the last frame.</summary>
    public State Vanish() { _list[^1].Next = null; return _list[0]; }
    public State At(int i) => _list[i];
}

public enum ItemKind
{
    None, Clip, ClipBox, Shells, ShellBox, Rocket, RocketBox, Cell, CellPack, Backpack,
    Shotgun, Chaingun, Launcher, Plasma, Chainsaw, Bfg, SuperShotgun, Megasphere,
    Stimpack, Medikit, HealthBonus, ArmorBonus, GreenArmor, BlueArmor, Soulsphere,
    Invulnerability, Berserk, Invisibility, RadSuit, AllMap, Visor,
    BlueCard, YellowCard, RedCard, BlueSkull, YellowSkull, RedSkull,
}

public sealed class MobjInfo
{
    public string Name;
    public int DoomEdNum = -1;
    public int SpawnHealth = 1000;
    public double Speed;
    public double Radius = 20, Height = 16;
    public int Mass = 100;
    public int Damage;
    public int PainChance;
    public int ReactionTime = 8;
    public MF Flags;
    public State Spawn, See, Pain, Melee, Missile, Death, XDeath, Raise, Heal;
    /// <summary>Things of the same species don't hurt each other with missiles (barons and knights share one).</summary>
    public string Species;
    public string SeeSound, AttackSound, PainSound, DeathSound, ActiveSound;
    public MobjInfo DropItem;
    public ItemKind Item;
    public override string ToString() => Name;
}
