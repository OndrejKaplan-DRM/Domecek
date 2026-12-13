using Domecek.Game;
using Domecek.Graphics;

namespace Domecek.Hud;

/// <summary>The classic bottom status bar: ammo, health, arms, face, armor, keys, ammo table.</summary>
public sealed class StatusBar
{
    private readonly Canvas _c;
    private readonly Graphics.Patch[] _big = new Graphics.Patch[10], _small = new Graphics.Patch[10], _grey = new Graphics.Patch[10], _keys = new Graphics.Patch[6];
    private readonly Graphics.Patch _bar, _arms, _percent, _minus;
    private int _faceIndex, _faceTimer, _lastHealth = 100;
    private readonly Random _rng = new(7);

    public StatusBar(Canvas c)
    {
        _c = c;
        for (int i = 0; i < 10; i++)
        {
            _big[i] = c.Pic($"STTNUM{i}");
            _small[i] = c.Pic($"STYSNUM{i}");
            _grey[i] = c.Pic($"STGNUM{i}");
        }
        for (int i = 0; i < 6; i++) _keys[i] = c.Pic($"STKEYS{i}");
        _bar = c.Pic("STBAR");
        _arms = c.Pic("STARMS");
        _percent = c.Pic("STTPRCNT");
        _minus = c.Pic("STTMINUS");
    }

    public void Draw(Player p, int levelTime)
    {
        _c.DrawPatch(_bar, 0, 168);
        if (_arms != null) _c.DrawPatch(_arms, 104, 168);

        var wi = WeaponDefs.Info[(int)p.ReadyWeapon];
        if (wi.Ammo != AmmoType.NoAmmo) Number(_big, p.Ammo[(int)wi.Ammo], 44, 171, 3);
        Number(_big, p.Health, 90, 171, 3);
        _c.DrawPatch(_percent, 90, 171);
        Number(_big, p.Armor, 221, 171, 3);
        _c.DrawPatch(_percent, 221, 171);

        // Arms 2..7
        for (int i = 0; i < 6; i++)
        {
            int wslot = i + 2;
            bool owned = wslot switch
            {
                2 => p.Weapons[(int)WeaponType.Pistol],
                3 => p.Weapons[(int)WeaponType.Shotgun] || p.Weapons[(int)WeaponType.SuperShotgun],
                4 => p.Weapons[(int)WeaponType.Chaingun],
                5 => p.Weapons[(int)WeaponType.Missile],
                6 => p.Weapons[(int)WeaponType.Plasma],
                _ => p.Weapons[(int)WeaponType.Bfg],
            };
            _c.DrawPatch(owned ? _small[wslot] : _grey[wslot], 111 + (i % 3) * 12, 172 + (i / 3) * 10);
        }

        DrawFace(p, levelTime);

        // Keys: skull keys replace cards in the same slot.
        for (int k = 0; k < 3; k++)
        {
            int idx = p.Cards[k + 3] ? k + 3 : p.Cards[k] ? k : -1;
            if (idx >= 0) _c.DrawPatch(_keys[idx], 239, 171 + k * 10);
        }

        // Ammo table: bullets, shells, rockets, cells
        int[] order = { (int)AmmoType.Clip, (int)AmmoType.Shell, (int)AmmoType.Missile, (int)AmmoType.Cell };
        for (int i = 0; i < 4; i++)
        {
            Number(_small, p.Ammo[order[i]], 288, 173 + i * 6, 3);
            Number(_small, p.MaxAmmo[order[i]], 314, 173 + i * 6, 3);
        }
    }

    /// <summary>Right-aligned number ending at x.</summary>
    private void Number(Graphics.Patch[] font, int value, int x, int y, int digits)
    {
        if (font[0] == null) return;
        int w = font[0].Width;
        bool neg = value < 0;
        value = Math.Abs(value);
        if (value == 0) { _c.DrawPatch(font[0], x - w, y); return; }
        int n = 0;
        while (value > 0 && n < digits)
        {
            x -= w;
            _c.DrawPatch(font[value % 10], x, y);
            value /= 10;
            n++;
        }
        if (neg && _minus != null && font == _big) _c.DrawPatch(_minus, x - 8, y);
    }

    private void DrawFace(Player p, int levelTime)
    {
        string name;
        int pain = 4 - Math.Clamp(p.Health, 0, 100) * 5 / 101;
        if (pain < 0) pain = 0;
        if (p.Health <= 0) name = "STFDEAD0";
        else if (p.God || p.Powers[(int)PowerType.Invulnerability] > 0) name = "STFGOD0";
        else if (p.DamageCount > 0 && p.Attacker != null && p.Attacker != p.Mo)
        {
            double a = World.AngleDiff(World.PointToAngle(p.Mo.X, p.Mo.Y, p.Attacker.X, p.Attacker.Y), p.Mo.Angle);
            if (_lastHealth - p.Health > 20) name = $"STFOUCH{pain}";
            else if (Math.Abs(a) < Math.PI / 4) name = $"STFKILL{pain}";
            else name = a > 0 ? $"STFTL{pain}0" : $"STFTR{pain}0";
        }
        else if (p.AttackDown && p.Refire > 20) name = $"STFKILL{pain}";
        else
        {
            if (--_faceTimer <= 0) { _faceIndex = _rng.Next(3); _faceTimer = 17; }
            name = $"STFST{pain}{_faceIndex}";
        }
        if (p.DamageCount == 0) _lastHealth = p.Health;
        _c.DrawPatch(name, 143, 168);
    }
}
