namespace Domecek.Game;

public sealed class WeaponInfo
{
    public WeaponType Type;
    public AmmoType Ammo;
    public int AmmoPerShot = 1;
    public PState Up, Down, Ready, Attack, Flash;
}

/// <summary>Weapon overlay animations and per-weapon data.</summary>
public static class WeaponDefs
{
    public const double WeaponTop = 32;
    public const double WeaponBottom = 128;
    public const double RaiseSpeed = 6;
    public const double LowerSpeed = 6;

    public static readonly WeaponInfo[] Info = new WeaponInfo[(int)WeaponType.NumWeapons];

    sealed class P
    {
        readonly List<PState> _l = new();
        readonly string _spr;
        P(string s) { _spr = s; }
        public static P Of(string s) => new(s);
        public P F(string frames, int tics, Action<World, Player, PSprite> act = null, bool bright = false)
        {
            foreach (char c in frames)
            {
                var st = new PState { Sprite = _spr, Frame = c - 'A', Tics = tics, Action = act, Bright = bright };
                if (_l.Count > 0) _l[^1].Next = st;
                _l.Add(st);
            }
            return this;
        }
        public PState Loop() { _l[^1].Next = _l[0]; return _l[0]; }
        public PState Goto(PState s) { _l[^1].Next = s; return _l[0]; }
        public PState End() { _l[^1].Next = null; return _l[0]; }
    }

    static readonly Action<World, Player, PSprite> Ready = (w, p, s) => w.A_WeaponReady(p, s);
    static readonly Action<World, Player, PSprite> Lower = (w, p, s) => w.A_Lower(p, s);
    static readonly Action<World, Player, PSprite> Raise = (w, p, s) => w.A_Raise(p, s);
    static readonly Action<World, Player, PSprite> ReFire = (w, p, s) => w.A_ReFire(p, s);
    static readonly Action<World, Player, PSprite> Light0 = (w, p, s) => p.ExtraLight = 0;
    static readonly Action<World, Player, PSprite> Light1 = (w, p, s) => p.ExtraLight = 1;
    static readonly Action<World, Player, PSprite> Light2 = (w, p, s) => p.ExtraLight = 2;
    static readonly Action<World, Player, PSprite> GunFlash = (w, p, s) => w.A_GunFlash(p);

    static WeaponDefs()
    {
        Def(WeaponType.Fist, AmmoType.NoAmmo, "PUNG", "A",
            att => att.F("B", 4).F("C", 4, (w, p, s) => w.A_Punch(p)).F("D", 5).F("C", 4).F("B", 5, ReFire), null);
        Def(WeaponType.Pistol, AmmoType.Clip, "PISG", "A",
            att => att.F("A", 4).F("B", 6, (w, p, s) => w.A_FirePistol(p)).F("C", 4).F("B", 5, ReFire),
            () => P.Of("PISF").F("A", 7, Light1, true).F("A", 0, Light0).End());
        Def(WeaponType.Shotgun, AmmoType.Shell, "SHTG", "A",
            att => att.F("A", 3).F("A", 7, (w, p, s) => w.A_FireShotgun(p)).F("BCD", 5).F("C", 5).F("B", 5).F("A", 3).F("A", 7, ReFire),
            () => P.Of("SHTF").F("A", 4, Light1, true).F("B", 3, Light2, true).F("B", 0, Light0).End());
        Def(WeaponType.Chaingun, AmmoType.Clip, "CHGG", "A",
            att => att.F("A", 4, (w, p, s) => w.A_FireCGun(p, s)).F("B", 4, (w, p, s) => w.A_FireCGun(p, s)).F("B", 0, ReFire),
            () => P.Of("CHGF").F("A", 5, Light1, true).F("A", 0, Light0).End());
        Def(WeaponType.Missile, AmmoType.Missile, "MISG", "A",
            att => att.F("B", 8, GunFlash).F("B", 12, (w, p, s) => w.A_FireMissile(p)).F("B", 0, ReFire),
            () => P.Of("MISF").F("A", 3, Light1, true).F("B", 4, null, true).F("CD", 4, Light2, true).F("D", 0, Light0).End());
        Def(WeaponType.Plasma, AmmoType.Cell, "PLSG", "A",
            att => att.F("A", 3, (w, p, s) => w.A_FirePlasma(p)).F("B", 20, ReFire),
            () => P.Of("PLSF").F("A", 4, Light1, true).F("A", 0, Light0).End());
        Def(WeaponType.Bfg, AmmoType.Cell, "BFGG", "A",
            att => att.F("A", 20, (w, p, s) => w.Sound(p.Mo, "bfg")).F("B", 10, GunFlash).F("B", 10, (w, p, s) => w.A_FireBFG(p)).F("B", 20, ReFire),
            () => P.Of("BFGF").F("A", 11, Light1, true).F("B", 6, Light2, true).F("B", 0, Light0).End());
        Info[(int)WeaponType.Bfg].AmmoPerShot = 40;
        Def(WeaponType.SuperShotgun, AmmoType.Shell, "SHT2", "A",
            att => att.F("A", 3).F("A", 7, (w, p, s) => w.A_FireShotgun2(p)).F("B", 7).F("C", 7, (w, p, s) => w.A_CheckReload(p))
                      .F("D", 7, (w, p, s) => w.Sound(p.Mo, "dbopn")).F("E", 7).F("F", 7, (w, p, s) => w.Sound(p.Mo, "dbload"))
                      .F("G", 6).F("H", 6, (w, p, s) => { w.Sound(p.Mo, "dbcls"); w.A_ReFire(p, s); }).F("A", 5, ReFire),
            () => P.Of("SHT2").F("I", 4, Light1, true).F("J", 3, Light2, true).F("J", 0, Light0).End());
        Info[(int)WeaponType.SuperShotgun].AmmoPerShot = 2;
        Def(WeaponType.Chainsaw, AmmoType.NoAmmo, "SAWG", "CD",
            att => att.F("AB", 4, (w, p, s) => w.A_Saw(p)).F("B", 0, ReFire), null);
    }

    static void Def(WeaponType t, AmmoType ammo, string spr, string readyFrames, Func<P, P> attack, Func<PState> flash)
    {
        var info = new WeaponInfo { Type = t, Ammo = ammo };
        info.Ready = P.Of(spr).F(readyFrames, t == WeaponType.Chainsaw ? 4 : 1, Ready).Loop();
        info.Up = P.Of(spr).F(readyFrames.Substring(0, 1), 1, Raise).Loop();
        info.Down = P.Of(spr).F(readyFrames.Substring(0, 1), 1, Lower).Loop();
        info.Attack = attack(P.Of(spr)).Goto(info.Ready);
        info.Flash = flash?.Invoke();
        Info[(int)t] = info;
    }
}
