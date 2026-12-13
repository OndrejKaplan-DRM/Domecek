using Domecek.Game;
using Domecek.Graphics;

namespace Domecek.Hud;

/// <summary>
/// Full-screen HUD for the 3D view: face, health and armour bottom-left, ammunition bottom-right,
/// keys top-right, a crosshair in the middle. Uses the WAD's own digits, faces and item sprites.
/// </summary>
public sealed class ModernHud
{
    private readonly Canvas _c;
    private readonly Patch[] _big = new Patch[10], _small = new Patch[10], _grey = new Patch[10], _keys = new Patch[6];
    private readonly Patch _percent, _minus;
    private int _faceIndex, _faceTimer, _lastHealth = 100;
    private int _rngState = 12345;

    public ModernHud(Canvas c)
    {
        _c = c;
        for (int i = 0; i < 10; i++)
        {
            _big[i] = c.Pic($"STTNUM{i}");
            _small[i] = c.Pic($"STYSNUM{i}");
            _grey[i] = c.Pic($"STGNUM{i}");
        }
        for (int i = 0; i < 6; i++) _keys[i] = c.Pic($"STKEYS{i}");
        _percent = c.Pic("STTPRCNT");
        _minus = c.Pic("STTMINUS");
    }

    /// <summary>Draws a patch with its top-left corner at (x, y), ignoring its offsets.</summary>
    private void At(Patch p, int x, int y, byte[] map = null)
    {
        if (p == null) return;
        _c.DrawPatch(p, x + p.LeftOffset, y + p.TopOffset, map);
    }

    /// <summary>Item sprite standing on (x, yBottom), centred horizontally, scaled down to fit maxH.</summary>
    private void Icon(string sprite, int cx, int yBottom)
    {
        var p = _c.Pic(sprite);
        if (p == null) return;
        _c.DrawPatch(p, cx - p.Width / 2 + p.LeftOffset, yBottom - p.Height + p.TopOffset);
    }

    public void Draw(Player p, World w, bool crosshair)
    {
        int vw = _c.VirtualWidth;
        // Left cluster
        _c.Darken(2, 166, 172, 32, Identity, 110);
        DrawFace(p, w.LevelTime, 4, 168);
        Icon("MEDIA0", 44, 195);
        Number(_big, p.Health, 100, 176);
        At(_percent, 100, 176);
        Icon(p.ArmorType == 2 ? "ARM2A0" : "ARM1A0", 128, 195);
        Number(_big, p.Armor, 170, 176);
        At(_percent, 170, 176);

        // Right cluster: current ammo big, the four ammo kinds small above.
        var wi = WeaponDefs.Info[(int)p.ReadyWeapon];
        _c.Darken(vw - 98, 131, 96, 67, Identity, 110);
        if (wi.Ammo != AmmoType.NoAmmo)
        {
            Number(_big, p.Ammo[(int)wi.Ammo], vw - 36, 176);
            Icon(AmmoIcon(wi.Ammo), vw - 18, 194);
        }
        int[] order = { (int)AmmoType.Clip, (int)AmmoType.Shell, (int)AmmoType.Missile, (int)AmmoType.Cell };
        for (int i = 0; i < 4; i++)
        {
            bool cur = wi.Ammo != AmmoType.NoAmmo && (int)wi.Ammo == order[i];
            var font = cur ? _small : _grey;
            Number(font, p.Ammo[order[i]], vw - 54, 143 + i * 7);
            Number(_grey, p.MaxAmmo[order[i]], vw - 28, 143 + i * 7);
        }
        // Owned weapons 1..7
        for (int slot = 1; slot <= 7; slot++)
        {
            bool owned = slot switch
            {
                1 => true,
                2 => p.Weapons[(int)WeaponType.Pistol],
                3 => p.Weapons[(int)WeaponType.Shotgun] || p.Weapons[(int)WeaponType.SuperShotgun],
                4 => p.Weapons[(int)WeaponType.Chaingun],
                5 => p.Weapons[(int)WeaponType.Missile],
                6 => p.Weapons[(int)WeaponType.Plasma],
                _ => p.Weapons[(int)WeaponType.Bfg],
            };
            At(owned ? _small[slot] : _grey[slot], vw - 92 + (slot - 1) * 12, 134);
        }

        // Keys, top right
        int ky = 4;
        for (int k = 0; k < 6; k++)
        {
            if (!p.Cards[k]) continue;
            At(_keys[k], vw - 14, ky);
            ky += 10;
        }
        if (crosshair) DrawCrosshair();
    }

    private static readonly byte[] Identity = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();

    private static string AmmoIcon(AmmoType a) => a switch
    {
        AmmoType.Clip => "CLIPA0",
        AmmoType.Shell => "SHELA0",
        AmmoType.Missile => "ROCKA0",
        _ => "CELLA0",
    };

    /// <summary>A small cross in the middle of the screen (in overlay pixels).</summary>
    public void DrawCrosshair()
    {
        int cx = _c.Width / 2, cy = _c.Height / 2;
        int arm = Math.Max(3, _c.Scale * 3), gap = _c.Scale;
        void Px(int x, int y)
        {
            if (x < 0 || y < 0 || x >= _c.Width || y >= _c.Height) return;
            _c.Screen[y * _c.Width + x] = 4; _c.Alpha[y * _c.Width + x] = 200;
        }
        for (int d = gap; d <= arm; d++) { Px(cx + d, cy); Px(cx - d, cy); Px(cx, cy + d); Px(cx, cy - d); }
    }

    /// <summary>Right-aligned number ending at x.</summary>
    private void Number(Patch[] font, int value, int x, int y)
    {
        if (font[0] == null) return;
        int w = font[0].Width;
        bool neg = value < 0;
        value = Math.Abs(value);
        if (value == 0) { At(font[0], x - w, y); return; }
        int n = 0;
        while (value > 0 && n < 3)
        {
            x -= w;
            At(font[value % 10], x, y);
            value /= 10;
            n++;
        }
        if (neg && _minus != null && font == _big) At(_minus, x - 8, y);
    }

    private int Rand3()
    {
        _rngState = _rngState * 1103515245 + 12345;
        return (int)((uint)_rngState >> 16) % 3;
    }

    private void DrawFace(Player p, int levelTime, int x, int y)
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
            if (--_faceTimer <= 0) { _faceIndex = Rand3(); _faceTimer = 17; }
            name = $"STFST{pain}{_faceIndex}";
        }
        if (p.DamageCount == 0) _lastHealth = p.Health;
        At(_c.Pic(name), x, y);
    }
}
