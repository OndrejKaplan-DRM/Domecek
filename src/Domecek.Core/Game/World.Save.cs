using Domecek.Graphics;
using Domecek.Map;

namespace Domecek.Game;

/// <summary>
/// Saving and restoring the complete level state: map changes, every object, every mover,
/// the player and the random generator. A restored world continues exactly as the original.
/// </summary>
public sealed partial class World
{
    private const int WorldFormat = 2;   // 2 = Domeček: free look, crouch, monster tactics

    public void Save(BinaryWriter w)
    {
        w.Write(WorldFormat);
        w.Write(LevelTime);
        w.Write(_rng.State);
        w.Write(TotalKills); w.Write(TotalItems); w.Write(TotalSecrets);
        w.Write(_brainTargetOn); w.Write(_brainEasyToggle);
        w.Write(SmartAI); w.Write(_slotCounter);

        // Index every object so references can be written as numbers.
        var all = Mobjs.Where(m => !m.Removed).ToList();
        var idx = new Dictionary<Mobj, int>();
        for (int i = 0; i < all.Count; i++) idx[all[i]] = i;
        int Ref(Mobj m) => m != null && idx.TryGetValue(m, out int i) ? i : -1;

        // Map state
        w.Write(Level.Sectors.Length);
        foreach (var s in Level.Sectors)
        {
            w.Write(s.FloorHeight); w.Write(s.CeilingHeight);
            w.Write(Textures.FlatNames[s.FloorPic]); w.Write(Textures.FlatNames[s.CeilingPic]);
            w.Write(s.LightLevel); w.Write(s.Special); w.Write(s.Tag);
            w.Write(Ref(s.SoundTarget));
        }
        w.Write(Level.Lines.Length);
        foreach (var l in Level.Lines) { w.Write((int)l.Flags); w.Write(l.Special); w.Write(l.Tag); }
        w.Write(Level.Sides.Length);
        foreach (var sd in Level.Sides)
        {
            w.Write(sd.TextureOffset); w.Write(sd.RowOffset);
            w.Write(Textures.WallName(sd.TopTexture)); w.Write(Textures.WallName(sd.MidTexture)); w.Write(Textures.WallName(sd.BottomTexture));
        }

        // Objects
        w.Write(all.Count);
        foreach (var m in all)
        {
            w.Write(m.Info.Name);
            w.Write(m.X); w.Write(m.Y); w.Write(m.Z); w.Write(m.Angle);
            w.Write(m.MomX); w.Write(m.MomY); w.Write(m.MomZ);
            w.Write(m.Radius); w.Write(m.Height); w.Write(m.FloorZ); w.Write(m.CeilingZ);
            w.Write((uint)m.Flags); w.Write(m.Health);
            w.Write(SaveRegistry.Of(m.State)); w.Write(m.Tics);
            w.Write(Ref(m.Target)); w.Write(Ref(m.Tracer));
            w.Write(m.MoveDir); w.Write(m.MoveCount); w.Write(m.ReactionTime); w.Write(m.Threshold);
            w.Write(m.Player != null);
            w.Write(m.SpawnPoint.X); w.Write(m.SpawnPoint.Y); w.Write(m.SpawnPoint.Angle); w.Write(m.SpawnPoint.Type); w.Write(m.SpawnPoint.Flags);
            w.Write(m.AiSlot); w.Write(m.StrafeDir); w.Write(m.DodgeTics); w.Write(m.SightTic); w.Write(m.SawTarget);
        }

        // Movers and light effects
        var thinkers = Thinkers.Where(t => !t.Removed).ToList();
        w.Write(thinkers.Count);
        foreach (var t in thinkers)
        {
            switch (t)
            {
                case Door d:
                    w.Write((byte)1); w.Write((int)d.Kind); w.Write(d.Sector.Index); w.Write(d.TopHeight); w.Write(d.Speed);
                    w.Write(d.Direction); w.Write(d.TopWait); w.Write(d.TopCountdown);
                    break;
                case FloorMover f:
                    w.Write((byte)2); w.Write((int)f.Kind); w.Write(f.Crush); w.Write(f.Sector.Index); w.Write(f.Direction);
                    w.Write(f.NewSpecial); w.Write(f.Texture >= 0 ? Textures.FlatNames[f.Texture] : ""); w.Write(f.Dest); w.Write(f.Speed);
                    break;
                case CeilingMover c:
                    w.Write((byte)3); w.Write((int)c.Kind); w.Write(c.Sector.Index); w.Write(c.Bottom); w.Write(c.Top); w.Write(c.Speed);
                    w.Write(c.Crush); w.Write(c.Direction); w.Write(c.OldDirection); w.Write(c.Tag); w.Write(c.InStasis);
                    break;
                case Plat p:
                    w.Write((byte)4); w.Write((int)p.Kind); w.Write(p.Sector.Index); w.Write(p.Speed); w.Write(p.Low); w.Write(p.High);
                    w.Write(p.Wait); w.Write(p.Count); w.Write(p.Status); w.Write(p.OldStatus); w.Write(p.Crush); w.Write(p.Tag);
                    break;
                case LightFlash lf:
                    w.Write((byte)5); w.Write(lf.Sector.Index); w.Write(lf.Max); w.Write(lf.Min); w.Write(lf.MaxTime); w.Write(lf.MinTime); w.Write(lf.Count);
                    break;
                case Strobe st:
                    w.Write((byte)6); w.Write(st.Sector.Index); w.Write(st.Max); w.Write(st.Min); w.Write(st.DarkTime); w.Write(st.BrightTime); w.Write(st.Count);
                    break;
                case Glow g:
                    w.Write((byte)7); w.Write(g.Sector.Index); w.Write(g.Max); w.Write(g.Min); w.Write(g.Direction);
                    break;
                case FireFlicker ff:
                    w.Write((byte)8); w.Write(ff.Sector.Index); w.Write(ff.Max); w.Write(ff.Min); w.Write(ff.Count);
                    break;
                default:
                    w.Write((byte)0);
                    break;
            }
        }

        // Switches waiting to flip back
        w.Write(_buttons.Count);
        foreach (var b in _buttons) { w.Write(b.line.Index); w.Write(b.part); w.Write(Textures.WallName(b.texture)); w.Write(b.timer); }

        SavePlayer(w, Ref);
    }

    private void SavePlayer(BinaryWriter w, Func<Mobj, int> refOf)
    {
        var p = Player;
        w.Write((int)p.Status);
        w.Write(p.Health); w.Write(p.Armor); w.Write(p.ArmorType);
        foreach (var b in p.Weapons) w.Write(b);
        foreach (var a in p.Ammo) w.Write(a);
        foreach (var a in p.MaxAmmo) w.Write(a);
        foreach (var c in p.Cards) w.Write(c);
        foreach (var pw in p.Powers) w.Write(pw);
        w.Write(p.Backpack);
        w.Write((int)p.ReadyWeapon); w.Write((int)p.PendingWeapon);
        foreach (var psp in new[] { p.WeaponSprite, p.FlashSprite }) { w.Write(SaveRegistry.Of(psp.State)); w.Write(psp.Tics); w.Write(psp.Sx); w.Write(psp.Sy); }
        w.Write(p.AttackDown); w.Write(p.UseDown); w.Write(p.Refire);
        w.Write(p.ViewZ); w.Write(p.ViewHeight); w.Write(p.DeltaViewHeight); w.Write(p.Bob);
        w.Write(p.DamageCount); w.Write(p.BonusCount); w.Write(p.ExtraLight);
        w.Write(refOf(p.Attacker));
        w.Write(p.KillCount); w.Write(p.ItemCount); w.Write(p.SecretCount);
        w.Write(p.God); w.Write(p.NoClip);
        w.Write(p.Pitch); w.Write(p.Crouched); w.Write(p.CrouchFrac); w.Write(p.JumpHeld);
    }

    /// <summary>Rebuild a world from a save. The level geometry is loaded fresh from the WAD first.</summary>
    public static World Load(BinaryReader r, Level level, TextureSet textures, Skill skill, Player player)
    {
        if (r.ReadInt32() != WorldFormat) throw new InvalidDataException("Unsupported save format");
        var w = new World(level, textures, skill, player, 1, false);
        w.LevelTime = r.ReadInt32();
        w._rng.State = r.ReadUInt32();
        w.TotalKills = r.ReadInt32(); w.TotalItems = r.ReadInt32(); w.TotalSecrets = r.ReadInt32();
        w._brainTargetOn = r.ReadInt32(); w._brainEasyToggle = r.ReadBoolean();
        w.SmartAI = r.ReadBoolean(); w._slotCounter = r.ReadInt32();

        int ns = r.ReadInt32();
        if (ns != level.Sectors.Length) throw new InvalidDataException("Save does not match this map (sector count)");
        var soundTargets = new int[ns];
        foreach (var s in level.Sectors)
        {
            s.FloorHeight = r.ReadDouble(); s.CeilingHeight = r.ReadDouble();
            s.FloorPic = textures.FlatNum(r.ReadString()); s.CeilingPic = textures.FlatNum(r.ReadString());
            s.LightLevel = r.ReadInt32(); s.Special = r.ReadInt32(); s.Tag = r.ReadInt32();
            soundTargets[s.Index] = r.ReadInt32();
            s.SpecialData = null;
        }
        int nl = r.ReadInt32();
        if (nl != level.Lines.Length) throw new InvalidDataException("Save does not match this map (line count)");
        foreach (var l in level.Lines) { l.Flags = (LineFlags)r.ReadInt32(); l.Special = r.ReadInt32(); l.Tag = r.ReadInt32(); }
        int nsd = r.ReadInt32();
        if (nsd != level.Sides.Length) throw new InvalidDataException("Save does not match this map (side count)");
        foreach (var sd in level.Sides)
        {
            sd.TextureOffset = r.ReadDouble(); sd.RowOffset = r.ReadDouble();
            sd.TopTexture = textures.TextureNum(r.ReadString()); sd.MidTexture = textures.TextureNum(r.ReadString()); sd.BottomTexture = textures.TextureNum(r.ReadString());
        }

        int nm = r.ReadInt32();
        var mobjs = new Mobj[nm];
        var targets = new int[nm]; var tracers = new int[nm];
        for (int i = 0; i < nm; i++)
        {
            string name = r.ReadString();
            if (!SaveRegistry.InfoByName.TryGetValue(name, out var info)) throw new InvalidDataException($"Unknown thing '{name}' in save");
            var m = new Mobj { Info = info };
            m.X = r.ReadDouble(); m.Y = r.ReadDouble(); m.Z = r.ReadDouble(); m.Angle = r.ReadDouble();
            m.MomX = r.ReadDouble(); m.MomY = r.ReadDouble(); m.MomZ = r.ReadDouble();
            m.Radius = r.ReadDouble(); m.Height = r.ReadDouble(); m.FloorZ = r.ReadDouble(); m.CeilingZ = r.ReadDouble();
            m.Flags = (MF)r.ReadUInt32(); m.Health = r.ReadInt32();
            m.State = SaveRegistry.StateAt(r.ReadInt32()); m.Tics = r.ReadInt32();
            targets[i] = r.ReadInt32(); tracers[i] = r.ReadInt32();
            m.MoveDir = r.ReadInt32(); m.MoveCount = r.ReadInt32(); m.ReactionTime = r.ReadInt32(); m.Threshold = r.ReadInt32();
            bool isPlayer = r.ReadBoolean();
            m.SpawnPoint = new MapThing { X = r.ReadDouble(), Y = r.ReadDouble(), Angle = r.ReadInt32(), Type = r.ReadInt32(), Flags = r.ReadInt32() };
            m.AiSlot = r.ReadInt32(); m.StrafeDir = r.ReadInt32(); m.DodgeTics = r.ReadInt32(); m.SightTic = r.ReadInt32(); m.SawTarget = r.ReadBoolean();
            m.Subsector = level.PointInSubsector(m.X, m.Y);
            if (isPlayer) { m.Player = player; player.Mo = m; }
            mobjs[i] = m;
            w.Mobjs.Add(m);
        }
        for (int i = 0; i < nm; i++)
        {
            mobjs[i].Target = targets[i] >= 0 ? mobjs[targets[i]] : null;
            mobjs[i].Tracer = tracers[i] >= 0 ? mobjs[tracers[i]] : null;
        }
        foreach (var s in level.Sectors) s.SoundTarget = soundTargets[s.Index] >= 0 ? mobjs[soundTargets[s.Index]] : null;

        int nt = r.ReadInt32();
        for (int i = 0; i < nt; i++)
        {
            byte kind = r.ReadByte();
            Thinker t = kind switch
            {
                1 => new Door { Kind = (DoorKind)r.ReadInt32(), Sector = level.Sectors[r.ReadInt32()], TopHeight = r.ReadDouble(), Speed = r.ReadDouble(),
                                Direction = r.ReadInt32(), TopWait = r.ReadInt32(), TopCountdown = r.ReadInt32() },
                2 => ReadFloor(r, level, textures),
                3 => new CeilingMover { Kind = (CeilingKind)r.ReadInt32(), Sector = level.Sectors[r.ReadInt32()], Bottom = r.ReadDouble(), Top = r.ReadDouble(),
                                        Speed = r.ReadDouble(), Crush = r.ReadBoolean(), Direction = r.ReadInt32(), OldDirection = r.ReadInt32(),
                                        Tag = r.ReadInt32(), InStasis = r.ReadBoolean() },
                4 => new Plat { Kind = (PlatKind)r.ReadInt32(), Sector = level.Sectors[r.ReadInt32()], Speed = r.ReadDouble(), Low = r.ReadDouble(),
                                High = r.ReadDouble(), Wait = r.ReadInt32(), Count = r.ReadInt32(), Status = r.ReadInt32(), OldStatus = r.ReadInt32(),
                                Crush = r.ReadBoolean(), Tag = r.ReadInt32() },
                5 => new LightFlash { Sector = level.Sectors[r.ReadInt32()], Max = r.ReadInt32(), Min = r.ReadInt32(), MaxTime = r.ReadInt32(), MinTime = r.ReadInt32(), Count = r.ReadInt32() },
                6 => new Strobe { Sector = level.Sectors[r.ReadInt32()], Max = r.ReadInt32(), Min = r.ReadInt32(), DarkTime = r.ReadInt32(), BrightTime = r.ReadInt32(), Count = r.ReadInt32() },
                7 => new Glow { Sector = level.Sectors[r.ReadInt32()], Max = r.ReadInt32(), Min = r.ReadInt32(), Direction = r.ReadInt32() },
                8 => new FireFlicker { Sector = level.Sectors[r.ReadInt32()], Max = r.ReadInt32(), Min = r.ReadInt32(), Count = r.ReadInt32() },
                _ => null,
            };
            if (t == null) continue;
            switch (t)
            {
                case Door d: d.Sector.SpecialData = d; break;
                case FloorMover f: f.Sector.SpecialData = f; break;
                case CeilingMover c: c.Sector.SpecialData = c; break;
                case Plat p: p.Sector.SpecialData = p; break;
            }
            w.Thinkers.Add(t);
        }

        int nb = r.ReadInt32();
        for (int i = 0; i < nb; i++)
            w._buttons.Add((level.Lines[r.ReadInt32()], r.ReadInt32(), textures.TextureNum(r.ReadString()), r.ReadInt32()));

        foreach (var l in level.Lines) if (l.Special == 48) w._scrollers.Add(l);
        foreach (var m in w.Mobjs) if (m.Info.DoomEdNum == 87) w._brainTargets.Add(m);

        w.LoadPlayer(r, mobjs);
        return w;
    }

    private static FloorMover ReadFloor(BinaryReader r, Level level, TextureSet textures)
    {
        var f = new FloorMover
        {
            Kind = (FloorKind)r.ReadInt32(), Crush = r.ReadBoolean(), Sector = level.Sectors[r.ReadInt32()], Direction = r.ReadInt32(),
            NewSpecial = r.ReadInt32(),
        };
        string tex = r.ReadString();
        f.Texture = tex.Length == 0 ? -1 : textures.FlatNum(tex);
        f.Dest = r.ReadDouble(); f.Speed = r.ReadDouble();
        return f;
    }

    private void LoadPlayer(BinaryReader r, Mobj[] mobjs)
    {
        var p = Player;
        p.Status = (PlayerStatus)r.ReadInt32();
        p.Health = r.ReadInt32(); p.Armor = r.ReadInt32(); p.ArmorType = r.ReadInt32();
        for (int i = 0; i < p.Weapons.Length; i++) p.Weapons[i] = r.ReadBoolean();
        for (int i = 0; i < p.Ammo.Length; i++) p.Ammo[i] = r.ReadInt32();
        for (int i = 0; i < p.MaxAmmo.Length; i++) p.MaxAmmo[i] = r.ReadInt32();
        for (int i = 0; i < p.Cards.Length; i++) p.Cards[i] = r.ReadBoolean();
        for (int i = 0; i < p.Powers.Length; i++) p.Powers[i] = r.ReadInt32();
        p.Backpack = r.ReadBoolean();
        p.ReadyWeapon = (WeaponType)r.ReadInt32(); p.PendingWeapon = (WeaponType)r.ReadInt32();
        foreach (var psp in new[] { p.WeaponSprite, p.FlashSprite })
        {
            psp.State = SaveRegistry.PStateAt(r.ReadInt32()); psp.Tics = r.ReadInt32(); psp.Sx = r.ReadDouble(); psp.Sy = r.ReadDouble();
        }
        p.AttackDown = r.ReadBoolean(); p.UseDown = r.ReadBoolean(); p.Refire = r.ReadInt32();
        p.ViewZ = r.ReadDouble(); p.ViewHeight = r.ReadDouble(); p.DeltaViewHeight = r.ReadDouble(); p.Bob = r.ReadDouble();
        p.DamageCount = r.ReadInt32(); p.BonusCount = r.ReadInt32(); p.ExtraLight = r.ReadInt32();
        int att = r.ReadInt32();
        p.Attacker = att >= 0 ? mobjs[att] : null;
        p.KillCount = r.ReadInt32(); p.ItemCount = r.ReadInt32(); p.SecretCount = r.ReadInt32();
        p.God = r.ReadBoolean(); p.NoClip = r.ReadBoolean();
        p.Pitch = r.ReadDouble(); p.Crouched = r.ReadBoolean(); p.CrouchFrac = r.ReadDouble(); p.JumpHeld = r.ReadBoolean();
        p.Message = null; p.MessageTics = 0;
    }
}
