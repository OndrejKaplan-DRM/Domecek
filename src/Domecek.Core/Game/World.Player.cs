namespace Domecek.Game;

/// <summary>Player movement, weapons and item pickups.</summary>
public sealed partial class World
{
    private const double MaxBob = 16;
    private const double BulletSpread = Math.PI * 2 / 16384.0;   // (P_Random()-P_Random())<<18

    // ------------------------------------------------------------------ think

    private void PlayerThink(Player p)
    {
        var mo = p.Mo;
        if (mo == null) return;
        mo.Flags = p.NoClip ? mo.Flags | MF.NoClip : mo.Flags & ~MF.NoClip;

        if (p.Status == PlayerStatus.Dead)
        {
            DeathThink(p);
            return;
        }

        if (mo.ReactionTime > 0) mo.ReactionTime--;
        else MovePlayer(p);
        CalcHeight(p);

        if (mo.Sector.Special != 0) PlayerInSpecialSector(p);

        // Weapon change
        if (p.Cmd.WeaponSlot > 0 || p.Cmd.SelectWeapon.HasValue)
        {
            var nw = p.Cmd.SelectWeapon ?? SlotToWeapon(p, p.Cmd.WeaponSlot);
            if (nw != WeaponType.None && p.Weapons[(int)nw] && nw != p.ReadyWeapon) p.PendingWeapon = nw;
        }

        if (p.Cmd.Use)
        {
            if (!p.UseDown) { UseLines(p); p.UseDown = true; }
        }
        else p.UseDown = false;

        MovePsprites(p);

        // Power-ups
        if (p.Powers[(int)PowerType.Strength] > 0) p.Powers[(int)PowerType.Strength]++;
        if (p.Powers[(int)PowerType.Invulnerability] > 0) p.Powers[(int)PowerType.Invulnerability]--;
        if (p.Powers[(int)PowerType.Invisibility] > 0)
        {
            if (--p.Powers[(int)PowerType.Invisibility] == 0) mo.Flags &= ~MF.Shadow;
        }
        if (p.Powers[(int)PowerType.Infrared] > 0) p.Powers[(int)PowerType.Infrared]--;
        if (p.Powers[(int)PowerType.IronFeet] > 0) p.Powers[(int)PowerType.IronFeet]--;
        if (p.DamageCount > 0) p.DamageCount--;
        if (p.BonusCount > 0) p.BonusCount--;
        if (p.MessageTics > 0 && --p.MessageTics == 0) p.Message = null;
    }

    private static WeaponType SlotToWeapon(Player p, int slot)
    {
        switch (slot)
        {
            case 1:
                if (p.Weapons[(int)WeaponType.Chainsaw] && !(p.ReadyWeapon == WeaponType.Chainsaw && p.Powers[(int)PowerType.Strength] > 0))
                    return p.ReadyWeapon == WeaponType.Chainsaw ? WeaponType.Fist : WeaponType.Chainsaw;
                return WeaponType.Fist;
            case 2: return WeaponType.Pistol;
            case 3:
                if (p.Weapons[(int)WeaponType.SuperShotgun] && p.ReadyWeapon != WeaponType.SuperShotgun) return WeaponType.SuperShotgun;
                return WeaponType.Shotgun;
            case 4: return WeaponType.Chaingun;
            case 5: return WeaponType.Missile;
            case 6: return WeaponType.Plasma;
            case 7: return WeaponType.Bfg;
        }
        return WeaponType.None;
    }

    private void MovePlayer(Player p)
    {
        var mo = p.Mo;
        mo.Angle += p.Cmd.AngleTurn;
        mo.Angle %= Math.PI * 2;
        if (mo.Angle < 0) mo.Angle += Math.PI * 2;
        p.Pitch = p.Cmd.CenterView ? 0 : Math.Clamp(p.Pitch + p.Cmd.PitchTurn, -Player.MaxPitch, Player.MaxPitch);
        bool onGround = mo.Z <= mo.FloorZ;

        // Crouch: shrink the body (so low openings can be passed) and lower the eyes.
        if (p.Cmd.Crouch && !p.Crouched) { p.Crouched = true; mo.Height = Player.CrouchHeight; }
        else if (!p.Cmd.Crouch && p.Crouched && mo.CeilingZ - mo.Z >= Player.StandHeight) { p.Crouched = false; mo.Height = Player.StandHeight; }
        double target = p.Crouched ? 1 : 0;
        p.CrouchFrac += Math.Clamp(target - p.CrouchFrac, -0.125, 0.125);

        // Jump: only from the ground, once per press, not with a low ceiling.
        if (p.Cmd.Jump)
        {
            if (!p.JumpHeld && onGround && !p.Crouched && !p.NoClip && mo.CeilingZ - mo.FloorZ > mo.Height + 8)
            {
                mo.MomZ = Player.JumpSpeed;
                onGround = false;
            }
            p.JumpHeld = true;
        }
        else p.JumpHeld = false;

        // Some air control keeps jumps from feeling like a cannon shot (full control on the ground).
        double control = onGround || p.NoClip ? 1 : 0.15;
        double crouchSlow = p.Crouched ? 0.5 : 1;
        if (p.Cmd.ForwardMove != 0)
        {
            double f = p.Cmd.ForwardMove / 32.0 * control * crouchSlow;
            mo.MomX += f * Math.Cos(mo.Angle);
            mo.MomY += f * Math.Sin(mo.Angle);
        }
        if (p.Cmd.SideMove != 0)
        {
            double s = p.Cmd.SideMove / 32.0 * control * crouchSlow;
            double a = mo.Angle - Math.PI / 2;
            mo.MomX += s * Math.Cos(a);
            mo.MomY += s * Math.Sin(a);
        }
        if ((p.Cmd.ForwardMove != 0 || p.Cmd.SideMove != 0) && mo.State == mo.Info.Spawn)
            SetState(mo, mo.Info.See);
    }

    private void CalcHeight(Player p)
    {
        var mo = p.Mo;
        p.Bob = Math.Min(MaxBob, (mo.MomX * mo.MomX + mo.MomY * mo.MomY) / 4);
        bool onGround = mo.Z <= mo.FloorZ;
        double stand = p.TargetView;
        if (!onGround)
        {
            p.ViewHeight += Math.Clamp(stand - p.ViewHeight, -3, 3);
            p.ViewZ = Math.Min(mo.Z + p.ViewHeight, mo.CeilingZ - 4);
            return;
        }
        double bob = p.Bob / 2 * Math.Sin(Math.PI * 2 * LevelTime / 20.0) * (p.Crouched ? 0.5 : 1);
        if (p.Status == PlayerStatus.Alive)
        {
            if (p.DeltaViewHeight == 0 && Math.Abs(p.ViewHeight - stand) > 0.01)
                p.ViewHeight += Math.Clamp(stand - p.ViewHeight, -2.5, 2.5);
            p.ViewHeight += p.DeltaViewHeight;
            if (p.ViewHeight > stand && p.DeltaViewHeight >= 0) { p.ViewHeight = stand; p.DeltaViewHeight = 0; }
            if (p.ViewHeight < stand / 2) { p.ViewHeight = stand / 2; if (p.DeltaViewHeight <= 0) p.DeltaViewHeight = 1 / 65536.0; }
            if (p.DeltaViewHeight != 0) p.DeltaViewHeight += 0.25;
        }
        p.ViewZ = mo.Z + p.ViewHeight + bob;
        if (p.ViewZ > mo.CeilingZ - 4) p.ViewZ = mo.CeilingZ - 4;
    }

    private void DeathThink(Player p)
    {
        var mo = p.Mo;
        MovePsprites(p);
        if (p.ViewHeight > 6) p.ViewHeight -= 1;
        if (p.ViewHeight < 6) p.ViewHeight = 6;
        p.DeltaViewHeight = 0;
        p.Bob = 0;
        p.ViewZ = mo.Z + p.ViewHeight;
        if (p.Attacker != null && p.Attacker != mo)
        {
            double target = PointToAngle(mo.X, mo.Y, p.Attacker.X, p.Attacker.Y);
            double d = AngleDiff(target, mo.Angle);
            const double ang5 = Math.PI / 36;
            if (Math.Abs(d) < ang5) { mo.Angle = target; if (p.DamageCount > 0) p.DamageCount--; }
            else mo.Angle += Math.Sign(d) * ang5;
        }
        else if (p.DamageCount > 0) p.DamageCount--;
        if (p.Cmd.Use && !p.UseDown) p.Status = PlayerStatus.Reborn;
        p.UseDown = p.Cmd.Use;
    }

    // ------------------------------------------------------------------ psprites

    private void SetPsprite(Player p, PSprite psp, PState st)
    {
        int guard = 0;
        do
        {
            if (st == null) { psp.State = null; return; }
            psp.State = st;
            psp.Tics = st.Tics;
            st.Action?.Invoke(this, p, psp);
            if (psp.State != st) return;
            st = st.Next;
        } while (psp.Tics == 0 && ++guard < 50);
    }

    private void MovePsprites(Player p)
    {
        foreach (var psp in new[] { p.WeaponSprite, p.FlashSprite })
        {
            if (psp.State == null || psp.Tics == -1) continue;
            if (--psp.Tics <= 0) SetPsprite(p, psp, psp.State.Next);
        }
        p.FlashSprite.Sx = p.WeaponSprite.Sx;
        p.FlashSprite.Sy = p.WeaponSprite.Sy;
    }

    public void BringUpWeapon(Player p)
    {
        if (p.PendingWeapon == WeaponType.None) p.PendingWeapon = p.ReadyWeapon;
        if (p.PendingWeapon == WeaponType.Chainsaw) Sound(p.Mo, "sawup");
        var up = WeaponDefs.Info[(int)p.PendingWeapon].Up;
        p.ReadyWeapon = p.PendingWeapon;
        p.PendingWeapon = WeaponType.None;
        p.WeaponSprite.Sy = WeaponDefs.WeaponBottom;
        SetPsprite(p, p.WeaponSprite, up);
    }

    private bool CheckAmmo(Player p)
    {
        var info = WeaponDefs.Info[(int)p.ReadyWeapon];
        if (info.Ammo == AmmoType.NoAmmo || p.Ammo[(int)info.Ammo] >= info.AmmoPerShot) return true;
        // Out of ammo: pick the best weapon that can fire.
        int clip = p.Ammo[(int)AmmoType.Clip], shell = p.Ammo[(int)AmmoType.Shell], cell = p.Ammo[(int)AmmoType.Cell], rock = p.Ammo[(int)AmmoType.Missile];
        if (p.Weapons[(int)WeaponType.Plasma] && cell > 0) p.PendingWeapon = WeaponType.Plasma;
        else if (p.Weapons[(int)WeaponType.SuperShotgun] && shell > 2) p.PendingWeapon = WeaponType.SuperShotgun;
        else if (p.Weapons[(int)WeaponType.Chaingun] && clip > 0) p.PendingWeapon = WeaponType.Chaingun;
        else if (p.Weapons[(int)WeaponType.Shotgun] && shell > 0) p.PendingWeapon = WeaponType.Shotgun;
        else if (clip > 0) p.PendingWeapon = WeaponType.Pistol;
        else if (p.Weapons[(int)WeaponType.Chainsaw]) p.PendingWeapon = WeaponType.Chainsaw;
        else if (p.Weapons[(int)WeaponType.Missile] && rock > 0) p.PendingWeapon = WeaponType.Missile;
        else if (p.Weapons[(int)WeaponType.Bfg] && cell >= 40) p.PendingWeapon = WeaponType.Bfg;
        else p.PendingWeapon = WeaponType.Fist;
        SetPsprite(p, p.WeaponSprite, info.Down);
        return false;
    }

    private void FireWeapon(Player p)
    {
        if (!CheckAmmo(p)) return;
        SetState(p.Mo, p.Mo.Info.Missile);
        SetPsprite(p, p.WeaponSprite, WeaponDefs.Info[(int)p.ReadyWeapon].Attack);
        NoiseAlert(p.Mo);
    }

    public void DropWeapon(Player p) => SetPsprite(p, p.WeaponSprite, WeaponDefs.Info[(int)p.ReadyWeapon].Down);

    public void A_WeaponReady(Player p, PSprite psp)
    {
        var mo = p.Mo;
        if (mo.State == mo.Info.Missile || mo.State == mo.Info.Missile.Next) SetState(mo, mo.Info.Spawn);
        if (p.ReadyWeapon == WeaponType.Chainsaw && psp.State == WeaponDefs.Info[(int)WeaponType.Chainsaw].Ready) Sound(mo, "sawidl");

        if (p.PendingWeapon != WeaponType.None || p.Health <= 0)
        {
            SetPsprite(p, psp, WeaponDefs.Info[(int)p.ReadyWeapon].Down);
            return;
        }
        if (p.Cmd.Attack)
        {
            if (!p.AttackDown || (p.ReadyWeapon != WeaponType.Missile && p.ReadyWeapon != WeaponType.Bfg))
            {
                p.AttackDown = true;
                FireWeapon(p);
                return;
            }
        }
        else p.AttackDown = false;

        double angle = Math.PI * 2 * ((128 * LevelTime) & 8191) / 8192.0;
        psp.Sx = 1 + p.Bob * Math.Cos(angle);
        psp.Sy = WeaponDefs.WeaponTop + p.Bob * Math.Abs(Math.Sin(angle));
    }

    public void A_ReFire(Player p, PSprite psp)
    {
        if (p.Cmd.Attack && p.PendingWeapon == WeaponType.None && p.Health > 0)
        {
            p.Refire++;
            FireWeapon(p);
        }
        else
        {
            p.Refire = 0;
            CheckAmmo(p);
        }
    }

    public void A_Lower(Player p, PSprite psp)
    {
        psp.Sy += WeaponDefs.LowerSpeed;
        if (psp.Sy < WeaponDefs.WeaponBottom) return;
        if (p.Status == PlayerStatus.Dead) { psp.Sy = WeaponDefs.WeaponBottom; return; }
        if (p.Health <= 0) { SetPsprite(p, psp, null); return; }
        p.ReadyWeapon = p.PendingWeapon;
        BringUpWeapon(p);
    }

    public void A_Raise(Player p, PSprite psp)
    {
        psp.Sy -= WeaponDefs.RaiseSpeed;
        if (psp.Sy > WeaponDefs.WeaponTop) return;
        psp.Sy = WeaponDefs.WeaponTop;
        SetPsprite(p, psp, WeaponDefs.Info[(int)p.ReadyWeapon].Ready);
    }

    public void A_GunFlash(Player p)
    {
        SetState(p.Mo, p.Mo.Info.Missile.Next);
        SetPsprite(p, p.FlashSprite, WeaponDefs.Info[(int)p.ReadyWeapon].Flash);
    }

    private double _bulletSlope;

    /// <summary>
    /// Slope (dz per unit of horizontal distance) the player shoots at: where the crosshair
    /// points, nudged onto a target that is within a narrow cone around it (a light aim assist,
    /// as the original's vertical autoaim would fight free look).
    /// </summary>
    private void BulletSlope(Mobj mo)
    {
        _bulletSlope = PlayerAimSlope(mo, 1024, out _);
    }

    public double PlayerAimSlope(Mobj mo, double range, out double angleNudge)
    {
        angleNudge = 0;
        var p = mo.Player;
        double pitch = p?.Pitch ?? 0;
        double slope = Math.Tan(pitch);
        const double assist = 0.07;   // ±4° vertically
        double s = AimLineAttack(mo, mo.Angle, range, slope + assist, slope - assist);
        if (LineTarget != null) return s;
        const double nudge = Math.PI * 2 / 128;   // 2.8° sideways
        s = AimLineAttack(mo, mo.Angle + nudge, range, slope + assist, slope - assist);
        if (LineTarget != null) { angleNudge = nudge; return s; }
        s = AimLineAttack(mo, mo.Angle - nudge, range, slope + assist, slope - assist);
        if (LineTarget != null) { angleNudge = -nudge; return s; }
        LineTarget = null;
        return slope;
    }

    private void GunShot(Mobj mo, bool accurate)
    {
        int damage = 5 * (P_Random() % 3 + 1);
        double an = mo.Angle;
        if (!accurate) an += (P_Random() - P_Random()) * BulletSpread;
        LineAttack(mo, an, MissileRange, _bulletSlope, damage);
    }

    private void UseAmmo(Player p, int n = 1)
    {
        var a = WeaponDefs.Info[(int)p.ReadyWeapon].Ammo;
        if (a != AmmoType.NoAmmo) p.Ammo[(int)a] = Math.Max(0, p.Ammo[(int)a] - n);
    }

    public void A_FirePistol(Player p)
    {
        Sound(p.Mo, "pistol");
        SetState(p.Mo, p.Mo.Info.Missile.Next);
        UseAmmo(p);
        SetPsprite(p, p.FlashSprite, WeaponDefs.Info[(int)p.ReadyWeapon].Flash);
        BulletSlope(p.Mo);
        GunShot(p.Mo, p.Refire == 0);
    }

    public void A_FireShotgun(Player p)
    {
        Sound(p.Mo, "shotgn");
        SetState(p.Mo, p.Mo.Info.Missile.Next);
        UseAmmo(p);
        SetPsprite(p, p.FlashSprite, WeaponDefs.Info[(int)p.ReadyWeapon].Flash);
        BulletSlope(p.Mo);
        for (int i = 0; i < 7; i++) GunShot(p.Mo, false);
    }

    public void A_FireShotgun2(Player p)
    {
        Sound(p.Mo, "dshtgn");
        SetState(p.Mo, p.Mo.Info.Missile.Next);
        UseAmmo(p, 2);
        SetPsprite(p, p.FlashSprite, WeaponDefs.Info[(int)p.ReadyWeapon].Flash);
        BulletSlope(p.Mo);
        for (int i = 0; i < 20; i++)
        {
            int damage = 5 * (P_Random() % 3 + 1);
            double an = p.Mo.Angle + (P_Random() - P_Random()) * (Math.PI * 2 / 8192.0);
            double slope = _bulletSlope + (P_Random() - P_Random()) / 2048.0;
            LineAttack(p.Mo, an, MissileRange, slope, damage);
        }
    }

    public void A_CheckReload(Player p) => CheckAmmo(p);

    public void A_FireCGun(Player p, PSprite psp)
    {
        Sound(p.Mo, "pistol");
        if (p.Ammo[(int)AmmoType.Clip] == 0) return;
        SetState(p.Mo, p.Mo.Info.Missile.Next);
        UseAmmo(p);
        SetPsprite(p, p.FlashSprite, WeaponDefs.Info[(int)p.ReadyWeapon].Flash);
        BulletSlope(p.Mo);
        GunShot(p.Mo, p.Refire == 0);
    }

    public void A_FireMissile(Player p)
    {
        UseAmmo(p);
        SpawnPlayerMissile(p.Mo, ThingDefs.Rocket);
    }

    public void A_FirePlasma(Player p)
    {
        UseAmmo(p);
        SetPsprite(p, p.FlashSprite, WeaponDefs.Info[(int)p.ReadyWeapon].Flash);
        SpawnPlayerMissile(p.Mo, ThingDefs.Plasma);
    }

    public void A_FireBFG(Player p)
    {
        UseAmmo(p, 40);
        SpawnPlayerMissile(p.Mo, ThingDefs.BfgBall);
    }

    public void A_Punch(Player p)
    {
        var mo = p.Mo;
        int damage = (P_Random() % 10 + 1) << 1;
        if (p.Powers[(int)PowerType.Strength] > 0) damage *= 10;
        double an = mo.Angle + (P_Random() - P_Random()) * BulletSpread;
        double slope = AimLineAttack(mo, an, MeleeRange);
        var target = LineTarget;
        LineAttack(mo, an, MeleeRange, slope, damage);
        if (target != null)
        {
            Sound(mo, "punch");
            mo.Angle = PointToAngle(mo.X, mo.Y, target.X, target.Y);
        }
    }

    public void A_Saw(Player p)
    {
        var mo = p.Mo;
        int damage = 2 * (P_Random() % 10 + 1);
        double an = mo.Angle + (P_Random() - P_Random()) * BulletSpread;
        double slope = AimLineAttack(mo, an, MeleeRange + 1);
        var target = LineTarget;
        LineAttack(mo, an, MeleeRange + 1, slope, damage);
        if (target == null) { Sound(mo, "sawful"); return; }
        Sound(mo, "sawhit");
        double want = PointToAngle(mo.X, mo.Y, target.X, target.Y);
        double d = AngleDiff(want, mo.Angle);
        const double step = Math.PI * 2 / 90;
        mo.Angle = Math.Abs(d) < step ? want : mo.Angle + Math.Sign(d) * step;
        mo.Flags |= MF.JustAttacked;
    }

    // ------------------------------------------------------------------ pickups

    private static readonly int[] ClipAmmo = { 10, 4, 20, 1 };

    private bool GiveAmmo(Player p, AmmoType a, int clips)
    {
        if (a == AmmoType.NoAmmo) return false;
        int i = (int)a;
        if (p.Ammo[i] == p.MaxAmmo[i]) return false;
        int num = clips == 0 ? ClipAmmo[i] / 2 : clips * ClipAmmo[i];
        if (Skill is Skill.Baby or Skill.Nightmare) num <<= 1;
        int old = p.Ammo[i];
        p.Ammo[i] = Math.Min(p.MaxAmmo[i], p.Ammo[i] + num);
        if (old != 0) return true;
        switch (a)
        {
            case AmmoType.Clip:
                if (p.ReadyWeapon == WeaponType.Fist)
                    p.PendingWeapon = p.Weapons[(int)WeaponType.Chaingun] ? WeaponType.Chaingun : WeaponType.Pistol;
                break;
            case AmmoType.Shell:
                if ((p.ReadyWeapon is WeaponType.Fist or WeaponType.Pistol) && p.Weapons[(int)WeaponType.Shotgun]) p.PendingWeapon = WeaponType.Shotgun;
                break;
            case AmmoType.Cell:
                if ((p.ReadyWeapon is WeaponType.Fist or WeaponType.Pistol) && p.Weapons[(int)WeaponType.Plasma]) p.PendingWeapon = WeaponType.Plasma;
                break;
            case AmmoType.Missile:
                if (p.ReadyWeapon == WeaponType.Fist && p.Weapons[(int)WeaponType.Missile]) p.PendingWeapon = WeaponType.Missile;
                break;
        }
        return true;
    }

    private bool GiveWeapon(Player p, WeaponType w, bool dropped)
    {
        var info = WeaponDefs.Info[(int)w];
        bool gaveAmmo = info.Ammo != AmmoType.NoAmmo && GiveAmmo(p, info.Ammo, dropped ? 1 : 2);
        bool gaveWeapon = false;
        if (!p.Weapons[(int)w]) { p.Weapons[(int)w] = true; p.PendingWeapon = w; gaveWeapon = true; }
        return gaveWeapon || gaveAmmo;
    }

    private bool GiveBody(Player p, int num)
    {
        if (p.Health >= 100) return false;
        p.Health = Math.Min(100, p.Health + num);
        p.Mo.Health = p.Health;
        return true;
    }

    private bool GiveArmor(Player p, int type)
    {
        int hits = type * 100;
        if (p.Armor >= hits) return false;
        p.ArmorType = type; p.Armor = hits;
        return true;
    }

    private void GiveCard(Player p, CardType c) => p.Cards[(int)c] = true;

    public void TouchSpecialThing(Mobj special, Mobj toucher)
    {
        var p = toucher.Player;
        if (p == null || toucher.Health <= 0) return;
        double delta = special.Z - toucher.Z;
        if (delta > toucher.Height || delta < -8) return;
        string sound = "itemup";
        string msg;
        bool dropped = special.Is(MF.Dropped);

        switch (special.Info.Item)
        {
            case ItemKind.GreenArmor: if (!GiveArmor(p, 1)) return; msg = "Picked up the armor."; break;
            case ItemKind.BlueArmor: if (!GiveArmor(p, 2)) return; msg = "Picked up the MegaArmor!"; break;
            case ItemKind.HealthBonus:
                p.Health = Math.Min(200, p.Health + 1); toucher.Health = p.Health; msg = "Picked up a health bonus."; break;
            case ItemKind.ArmorBonus:
                p.Armor = Math.Min(200, p.Armor + 1); if (p.ArmorType == 0) p.ArmorType = 1; msg = "Picked up an armor bonus."; break;
            case ItemKind.Soulsphere:
                p.Health = Math.Min(200, p.Health + 100); toucher.Health = p.Health; msg = "Supercharge!"; sound = "getpow"; break;
            case ItemKind.Stimpack: if (!GiveBody(p, 10)) return; msg = "Picked up a stimpack."; break;
            case ItemKind.Medikit:
            {
                bool need = p.Health < 25;
                if (!GiveBody(p, 25)) return;
                msg = need ? "Picked up a medikit that you REALLY need!" : "Picked up a medikit.";
                break;
            }
            case ItemKind.BlueCard: GiveCard(p, CardType.BlueCard); msg = "Picked up a blue keycard."; break;
            case ItemKind.YellowCard: GiveCard(p, CardType.YellowCard); msg = "Picked up a yellow keycard."; break;
            case ItemKind.RedCard: GiveCard(p, CardType.RedCard); msg = "Picked up a red keycard."; break;
            case ItemKind.BlueSkull: GiveCard(p, CardType.BlueSkull); msg = "Picked up a blue skull key."; break;
            case ItemKind.YellowSkull: GiveCard(p, CardType.YellowSkull); msg = "Picked up a yellow skull key."; break;
            case ItemKind.RedSkull: GiveCard(p, CardType.RedSkull); msg = "Picked up a red skull key."; break;
            case ItemKind.Invulnerability: p.Powers[(int)PowerType.Invulnerability] = 30 * TicRate; msg = "Invulnerability!"; sound = "getpow"; break;
            case ItemKind.Berserk:
                if (p.Powers[(int)PowerType.Strength] == 0) p.Powers[(int)PowerType.Strength] = 1;
                GiveBody(p, 100);
                if (p.ReadyWeapon != WeaponType.Fist) p.PendingWeapon = WeaponType.Fist;
                msg = "Berserk!"; sound = "getpow"; break;
            case ItemKind.Invisibility:
                p.Powers[(int)PowerType.Invisibility] = 60 * TicRate; toucher.Flags |= MF.Shadow; msg = "Partial Invisibility"; sound = "getpow"; break;
            case ItemKind.RadSuit: p.Powers[(int)PowerType.IronFeet] = 60 * TicRate; msg = "Radiation Shielding Suit"; sound = "getpow"; break;
            case ItemKind.AllMap: p.Powers[(int)PowerType.AllMap] = 1; msg = "Computer Area Map"; sound = "getpow"; break;
            case ItemKind.Visor: p.Powers[(int)PowerType.Infrared] = 120 * TicRate; msg = "Light Amplification Visor"; sound = "getpow"; break;

            case ItemKind.Clip: if (!GiveAmmo(p, AmmoType.Clip, dropped ? 0 : 1)) return; msg = "Picked up a clip."; break;
            case ItemKind.ClipBox: if (!GiveAmmo(p, AmmoType.Clip, 5)) return; msg = "Picked up a box of bullets."; break;
            case ItemKind.Rocket: if (!GiveAmmo(p, AmmoType.Missile, 1)) return; msg = "Picked up a rocket."; break;
            case ItemKind.RocketBox: if (!GiveAmmo(p, AmmoType.Missile, 5)) return; msg = "Picked up a box of rockets."; break;
            case ItemKind.Cell: if (!GiveAmmo(p, AmmoType.Cell, 1)) return; msg = "Picked up an energy cell."; break;
            case ItemKind.CellPack: if (!GiveAmmo(p, AmmoType.Cell, 5)) return; msg = "Picked up an energy cell pack."; break;
            case ItemKind.Shells: if (!GiveAmmo(p, AmmoType.Shell, 1)) return; msg = "Picked up 4 shotgun shells."; break;
            case ItemKind.ShellBox: if (!GiveAmmo(p, AmmoType.Shell, 5)) return; msg = "Picked up a box of shotgun shells."; break;
            case ItemKind.Backpack:
                if (!p.Backpack)
                {
                    for (int i = 0; i < 4; i++) p.MaxAmmo[i] *= 2;
                    p.Backpack = true;
                }
                for (int i = 0; i < 4; i++) GiveAmmo(p, (AmmoType)i, 1);
                msg = "Picked up a backpack full of ammo!";
                break;

            case ItemKind.Bfg: if (!GiveWeapon(p, WeaponType.Bfg, false)) return; msg = "You got the BFG9000!  Oh, yes."; sound = "wpnup"; break;
            case ItemKind.Chaingun: if (!GiveWeapon(p, WeaponType.Chaingun, dropped)) return; msg = "You got the chaingun!"; sound = "wpnup"; break;
            case ItemKind.Chainsaw: if (!GiveWeapon(p, WeaponType.Chainsaw, false)) return; msg = "A chainsaw!  Find some meat!"; sound = "wpnup"; break;
            case ItemKind.Launcher: if (!GiveWeapon(p, WeaponType.Missile, false)) return; msg = "You got the rocket launcher!"; sound = "wpnup"; break;
            case ItemKind.Plasma: if (!GiveWeapon(p, WeaponType.Plasma, false)) return; msg = "You got the plasma gun!"; sound = "wpnup"; break;
            case ItemKind.Shotgun: if (!GiveWeapon(p, WeaponType.Shotgun, dropped)) return; msg = "You got the shotgun!"; sound = "wpnup"; break;
            case ItemKind.SuperShotgun: if (!GiveWeapon(p, WeaponType.SuperShotgun, dropped)) return; msg = "You got the super shotgun!"; sound = "wpnup"; break;
            case ItemKind.Megasphere:
                p.Health = 200; toucher.Health = 200; p.Armor = 200; p.ArmorType = 2;
                msg = "MegaSphere!"; sound = "getpow"; break;
            default: return;
        }
        if (special.Is(MF.CountItem)) p.ItemCount++;
        Remove(special);
        p.BonusCount = Math.Min(p.BonusCount + 6, 100);
        SetMessage(msg);
        Sound(toucher, sound);
    }
}
