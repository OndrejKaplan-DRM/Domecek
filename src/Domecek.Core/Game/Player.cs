namespace Domecek.Game;

/// <summary>One tic of player input.</summary>
public struct TicCmd
{
    public int ForwardMove;     // -50..50 (walk 25, run 50)
    public int SideMove;        // -40..40 (walk 24, run 40)
    public double AngleTurn;    // radians this tic, positive = left
    public bool Attack, Use;
    public int WeaponSlot;      // 0 = none, 1..7 = number keys
    public WeaponType? SelectWeapon; // direct choice (mouse wheel), null = no change
    public double PitchTurn;    // radians this tic, positive = look up
    public bool Jump;           // held
    public bool Crouch;         // held (toggle handling is done by the platform layer)
    public bool CenterView;
}

public enum WeaponType { Fist, Pistol, Shotgun, Chaingun, Missile, Plasma, Bfg, Chainsaw, SuperShotgun, NumWeapons, None }
public enum AmmoType { Clip, Shell, Cell, Missile, NumAmmo, NoAmmo }
public enum PowerType { Invulnerability, Strength, Invisibility, IronFeet, AllMap, Infrared, NumPowers }
public enum CardType { BlueCard, YellowCard, RedCard, BlueSkull, YellowSkull, RedSkull, NumCards }
public enum PlayerStatus { Alive, Dead, Reborn }

/// <summary>State of the player that survives between levels (weapons, ammo, health).</summary>
public sealed class Player
{
    public Mobj Mo;
    public TicCmd Cmd;
    public PlayerStatus Status = PlayerStatus.Alive;

    public int Health = 100;
    public int Armor, ArmorType;
    public readonly bool[] Weapons = new bool[(int)WeaponType.NumWeapons];
    public readonly int[] Ammo = new int[(int)AmmoType.NumAmmo];
    public readonly int[] MaxAmmo = { 200, 50, 300, 50 };
    public readonly bool[] Cards = new bool[(int)CardType.NumCards];
    public readonly int[] Powers = new int[(int)PowerType.NumPowers];
    public bool Backpack;

    public WeaponType ReadyWeapon = WeaponType.Pistol;
    public WeaponType PendingWeapon = WeaponType.None;
    public readonly PSprite WeaponSprite = new();
    public readonly PSprite FlashSprite = new();
    public bool AttackDown, UseDown;
    public int Refire;

    public double ViewZ, ViewHeight, DeltaViewHeight, Bob;
    public double PViewZ;
    /// <summary>Look up (+) / down (−) in radians.</summary>
    public double Pitch;
    public bool Crouched, JumpHeld;
    /// <summary>0 standing … 1 fully crouched (animated).</summary>
    public double CrouchFrac;
    public const double MaxPitch = 1.35;   // ~77°
    public const double StandHeight = 56, CrouchHeight = 32;
    public const double StandView = 41, CrouchView = 22;
    public const double JumpSpeed = 7;
    public double TargetView => StandView + (CrouchView - StandView) * CrouchFrac;
    public int DamageCount, BonusCount, ExtraLight;
    public Mobj Attacker;
    public int KillCount, ItemCount, SecretCount;
    public string Message;
    public int MessageTics;
    public bool God, NoClip;

    public Player() { ResetForNewGame(); }

    public void ResetForNewGame()
    {
        Health = 100; Armor = 0; ArmorType = 0;
        Array.Clear(Weapons); Array.Clear(Ammo); Array.Clear(Cards); Array.Clear(Powers);
        Weapons[(int)WeaponType.Fist] = Weapons[(int)WeaponType.Pistol] = true;
        Ammo[(int)AmmoType.Clip] = 50;
        MaxAmmo[0] = 200; MaxAmmo[1] = 50; MaxAmmo[2] = 300; MaxAmmo[3] = 50;
        Backpack = false;
        ReadyWeapon = WeaponType.Pistol;
        PendingWeapon = WeaponType.None;
        Status = PlayerStatus.Alive;
    }

    /// <summary>Called when a level starts: keys and powers do not carry over.</summary>
    public void SetupWeaponsForLevel(World w)
    {
        Array.Clear(Cards);
        Array.Clear(Powers);
        DamageCount = BonusCount = ExtraLight = 0;
        KillCount = ItemCount = SecretCount = 0;
        Refire = 0; AttackDown = true; UseDown = true;
        Pitch = 0; Crouched = false; CrouchFrac = 0; JumpHeld = true;
        Status = PlayerStatus.Alive;
        Attacker = null;
        PendingWeapon = ReadyWeapon;
        WeaponSprite.State = null; FlashSprite.State = null;
        w.BringUpWeapon(this);
    }
}

/// <summary>Weapon overlay frame (psprite).</summary>
public sealed class PState
{
    public string Sprite;
    public int Frame;
    public bool Bright;
    public int Tics;
    public Action<World, Player, PSprite> Action;
    public PState Next;
}

public sealed class PSprite
{
    public PState State;
    public int Tics;
    public double Sx = 1, Sy = WeaponDefs.WeaponTop;
}
