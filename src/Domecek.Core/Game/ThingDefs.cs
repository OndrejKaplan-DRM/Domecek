namespace Domecek.Game;

/// <summary>
/// Table of every Doom 1 thing type: sprites, animation sequences, sizes and behaviour flags.
/// Sequences are written for this engine; sprite names follow the WAD conventions.
/// </summary>
public static partial class ThingDefs
{
    // Action shorthands (forwarded to World so the table stays pure data).
    static readonly Action<World, Mobj> Look = (w, m) => w.A_Look(m);
    static readonly Action<World, Mobj> Chase = (w, m) => w.A_Chase(m);
    static readonly Action<World, Mobj> Face = (w, m) => w.A_FaceTarget(m);
    static readonly Action<World, Mobj> PosAttack = (w, m) => w.A_PosAttack(m);
    static readonly Action<World, Mobj> SPosAttack = (w, m) => w.A_SPosAttack(m);
    static readonly Action<World, Mobj> TroopAttack = (w, m) => w.A_TroopAttack(m);
    static readonly Action<World, Mobj> SargAttack = (w, m) => w.A_SargAttack(m);
    static readonly Action<World, Mobj> HeadAttack = (w, m) => w.A_HeadAttack(m);
    static readonly Action<World, Mobj> BruisAttack = (w, m) => w.A_BruisAttack(m);
    static readonly Action<World, Mobj> SkullAttack = (w, m) => w.A_SkullAttack(m);
    static readonly Action<World, Mobj> CyberAttack = (w, m) => w.A_CyberAttack(m);
    static readonly Action<World, Mobj> SpidRefire = (w, m) => w.A_SpidRefire(m);
    static readonly Action<World, Mobj> Metal = (w, m) => { w.Sound(m, "metal"); w.A_Chase(m); };
    static readonly Action<World, Mobj> Hoof = (w, m) => { w.Sound(m, "hoof"); w.A_Chase(m); };
    static readonly Action<World, Mobj> Pain = (w, m) => w.A_Pain(m);
    static readonly Action<World, Mobj> Scream = (w, m) => w.A_Scream(m);
    static readonly Action<World, Mobj> XScream = (w, m) => w.Sound(m, "slop");
    static readonly Action<World, Mobj> Fall = (w, m) => m.Flags &= ~MF.Solid;
    static readonly Action<World, Mobj> Explode = (w, m) => w.A_Explode(m);
    static readonly Action<World, Mobj> PlayerScream = (w, m) => w.A_PlayerScream(m);
    static readonly Action<World, Mobj> BossDeath = (w, m) => w.A_BossDeath(m);
    static readonly Action<World, Mobj> BfgSpray = (w, m) => w.A_BFGSpray(m);

    public static readonly Dictionary<int, MobjInfo> ByEdNum = new();
    public static readonly MobjInfo Player, Puff, Blood, TeleportFog, ItemFog;
    public static readonly MobjInfo TroopShot, HeadShot, BruiserShot, Rocket, Plasma, BfgBall, BfgExtra;
    public static readonly MobjInfo ClipDrop, ShotgunDrop, ChaingunDrop;
    public static readonly State Gibs = Seq.Of("POL5").F("A", -1).Stay();

    const MF Monster = MF.Solid | MF.Shootable | MF.CountKill;
    const MF MissileF = MF.NoBlockmap | MF.NoGravity | MF.Dropoff | MF.Missile;

    static ThingDefs()
    {
        // ---- Player -------------------------------------------------------
        {
            var i = Player = new MobjInfo { Name = "Player", SpawnHealth = 100, Radius = 16, Height = 56, PainChance = 255, ReactionTime = 0,
                Flags = MF.Solid | MF.Shootable | MF.Dropoff | MF.Pickup | MF.NotDeathmatch, PainSound = "plpain", DeathSound = "pldeth" };
            i.Spawn = Seq.Of("PLAY").F("A", -1).Stay();
            i.See = Seq.Of("PLAY").F("ABCD", 4).Goto(i.Spawn);
            i.Missile = Seq.Of("PLAY").F("E", 12).F("F", 6, null, true).Goto(i.Spawn);
            i.Pain = Seq.Of("PLAY").F("G", 4).F("G", 4, Pain).Goto(i.Spawn);
            i.Death = Seq.Of("PLAY").F("H", 10).F("I", 10, PlayerScream).F("J", 10, Fall).F("KLM", 10).F("N", -1).Stay();
            i.XDeath = Seq.Of("PLAY").F("O", 5).F("P", 5, XScream).F("Q", 5, Fall).F("RSTUV", 5).F("W", -1).Stay();
        }

        // ---- Effects ------------------------------------------------------
        Puff = Fx("Puff", Seq.Of("PUFF").F("A", 4, null, true).F("BCD", 4).Vanish());
        Blood = Fx("Blood", Seq.Of("BLUD").F("CBA", 8).Vanish());
        TeleportFog = Fx("TeleportFog", Seq.Of("TFOG").F("ABABCDEFGHIJ", 6, null, true).Vanish());
        ItemFog = Fx("ItemFog", Seq.Of("IFOG").F("ABABCDE", 6, null, true).Vanish());
        BfgExtra = Fx("BfgExtra", Seq.Of("BFE2").F("ABCD", 8, null, true).Vanish());

        // ---- Projectiles --------------------------------------------------
        TroopShot = Proj("ImpBall", "BAL1", 10, 6, 3, "firsht", "firxpl");
        HeadShot = Proj("CacoBall", "BAL2", 10, 6, 5, "firsht", "firxpl");
        BruiserShot = Proj("BaronBall", "BAL7", 15, 6, 8, "firsht", "firxpl");
        Rocket = new MobjInfo { Name = "Rocket", Speed = 20, Radius = 11, Height = 8, Damage = 20, Flags = MissileF, SeeSound = "rlaunc", DeathSound = "barexp" };
        Rocket.Spawn = Seq.Of("MISL").F("A", 1, null, true).Loop();
        Rocket.Death = Seq.Of("MISL").F("B", 8, Explode, true).F("C", 6, null, true).F("D", 4, null, true).Vanish();
        Plasma = new MobjInfo { Name = "PlasmaBall", Speed = 25, Radius = 13, Height = 8, Damage = 5, Flags = MissileF, SeeSound = "plasma", DeathSound = "firxpl" };
        Plasma.Spawn = Seq.Of("PLSS").F("AB", 6, null, true).Loop();
        Plasma.Death = Seq.Of("PLSE").F("ABCDE", 4, null, true).Vanish();
        BfgBall = new MobjInfo { Name = "BfgBall", Speed = 25, Radius = 13, Height = 8, Damage = 100, Flags = MissileF, DeathSound = "rxplod" };
        BfgBall.Spawn = Seq.Of("BFS1").F("AB", 4, null, true).Loop();
        BfgBall.Death = Seq.Of("BFE1").F("AB", 8, null, true).F("C", 8, BfgSpray, true).F("DEF", 8, null, true).Vanish();

        // ---- Monsters -----------------------------------------------------
        MobjInfo clip = null, shotgun = null, chaingun = null;

        var zombie = Mon(3004, "Zombieman", "POSS", 20, 8, 20, 56, 100, 200, "posit1", "posact", "popain", "podth1");
        zombie.AttackSound = "pistol";
        zombie.Missile = Seq.Of("POSS").F("E", 10, Face).F("F", 8, PosAttack, true).F("E", 8).Goto(zombie.See);
        HumanDeaths(zombie, "POSS");
        zombie.Raise = Seq.Of("POSS").F("KJIH", 5).Goto(zombie.See);

        var sarge = Mon(9, "ShotgunGuy", "SPOS", 30, 8, 20, 56, 100, 170, "posit2", "posact", "popain", "podth2");
        sarge.Missile = Seq.Of("SPOS").F("E", 10, Face).F("F", 10, SPosAttack, true).F("E", 10).Goto(sarge.See);
        HumanDeaths(sarge, "SPOS");
        sarge.Raise = Seq.Of("SPOS").F("LKJIH", 5).Goto(sarge.See);

        var imp = Mon(3001, "Imp", "TROO", 60, 8, 20, 56, 100, 200, "bgsit1", "bgact", "popain", "bgdth1", seeTics: 3);
        imp.Melee = imp.Missile = Seq.Of("TROO").F("EF", 8, Face).F("G", 6, TroopAttack).Goto(imp.See);
        imp.Pain = Seq.Of("TROO").F("H", 2).F("H", 2, Pain).Goto(imp.See);
        imp.Death = Seq.Of("TROO").F("I", 8).F("J", 8, Scream).F("K", 6).F("L", 6, Fall).F("M", -1).Stay();
        imp.Raise = Seq.Of("TROO").F("MLKJI", 8).Goto(imp.See);
        imp.XDeath = Seq.Of("TROO").F("N", 5).F("O", 5, XScream).F("P", 5).F("Q", 5, Fall).F("RST", 5).F("U", -1).Stay();

        foreach (var (num, name, shadow) in new[] { (3002, "Demon", false), (58, "Spectre", true) })
        {
            var d = Mon(num, name, "SARG", 150, 10, 30, 56, 400, 180, "sgtsit", "dmact", "dmpain", "sgtdth", seeTics: 2);
            if (shadow) d.Flags |= MF.Shadow;
            d.AttackSound = "sgtatk";
            d.Melee = Seq.Of("SARG").F("EF", 8, Face).F("G", 8, SargAttack).Goto(d.See);
            d.Pain = Seq.Of("SARG").F("H", 2).F("H", 2, Pain).Goto(d.See);
            d.Death = Seq.Of("SARG").F("I", 8).F("J", 8, Scream).F("K", 4).F("L", 4, Fall).F("M", 4).F("N", -1).Stay();
            d.Raise = Seq.Of("SARG").F("NMLKJI", 5).Goto(d.See);
        }

        var skull = new MobjInfo { Name = "LostSoul", DoomEdNum = 3006, SpawnHealth = 100, Speed = 8, Radius = 16, Height = 56, Mass = 50, Damage = 3,
            PainChance = 256, Flags = MF.Solid | MF.Shootable | MF.Float | MF.NoGravity, AttackSound = "sklatk", PainSound = "dmpain", DeathSound = "firxpl", ActiveSound = "dmact" };
        skull.Spawn = Seq.Of("SKUL").F("AB", 10, Look, true).Loop();
        skull.See = Seq.Of("SKUL").F("AB", 6, Chase, true).Loop();
        {
            var flyLoop = Seq.Of("SKUL").F("CD", 4, null, true).Loop();
            skull.Missile = Seq.Of("SKUL").F("C", 10, Face, true).F("D", 4, SkullAttack, true).Goto(flyLoop);
        }
        skull.Pain = Seq.Of("SKUL").F("E", 3, null, true).F("E", 3, Pain, true).Goto(skull.See);
        skull.Death = Seq.Of("SKUL").F("F", 6, null, true).F("G", 6, Scream, true).F("H", 6, null, true).F("I", 6, Fall, true).F("JK", 6).Vanish();
        Reg(skull);

        var caco = new MobjInfo { Name = "Cacodemon", DoomEdNum = 3005, SpawnHealth = 400, Speed = 8, Radius = 31, Height = 56, Mass = 400, PainChance = 128,
            Flags = Monster | MF.Float | MF.NoGravity, SeeSound = "cacsit", PainSound = "dmpain", DeathSound = "cacdth", ActiveSound = "dmact" };
        caco.Spawn = Seq.Of("HEAD").F("A", 10, Look).Loop();
        caco.See = Seq.Of("HEAD").F("A", 3, Chase).Loop();
        caco.Missile = Seq.Of("HEAD").F("BC", 5, Face).F("D", 5, HeadAttack, true).Goto(caco.See);
        caco.Pain = Seq.Of("HEAD").F("E", 3).F("E", 3, Pain).F("F", 6).Goto(caco.See);
        caco.Death = Seq.Of("HEAD").F("G", 8).F("H", 8, Scream).F("IJ", 8).F("K", 8, Fall).F("L", -1).Stay();
        caco.Raise = Seq.Of("HEAD").F("LKJIHG", 8).Goto(caco.See);
        Reg(caco);

        var baron = Mon(3003, "Baron", "BOSS", 1000, 8, 24, 64, 1000, 50, "brssit", "dmact", "dmpain", "brsdth");
        baron.Melee = baron.Missile = Seq.Of("BOSS").F("EF", 8, Face).F("G", 8, BruisAttack).Goto(baron.See);
        baron.Pain = Seq.Of("BOSS").F("H", 2).F("H", 2, Pain).Goto(baron.See);
        baron.Death = Seq.Of("BOSS").F("I", 8).F("J", 8, Scream).F("K", 8).F("L", 8, Fall).F("MN", 8).F("O", -1, BossDeath).Stay();
        baron.Raise = Seq.Of("BOSS").F("ONMLKJI", 8).Goto(baron.See);
        baron.Species = "Bruiser";

        var cyber = Mon(16, "Cyberdemon", "CYBR", 4000, 16, 40, 110, 1000, 20, "cybsit", "dmact", "dmpain", "cybdth");
        cyber.See = Seq.Of("CYBR").F("A", 3, Hoof).F("ABBC", 3, Chase).F("C", 3, Metal).F("DD", 3, Chase).Loop();
        cyber.Missile = Seq.Of("CYBR").F("E", 6, Face).F("F", 12, CyberAttack).F("E", 12, Face).F("F", 12, CyberAttack).F("E", 12, Face).F("F", 12, CyberAttack).Goto(cyber.See);
        cyber.Pain = Seq.Of("CYBR").F("G", 10, Pain).Goto(cyber.See);
        cyber.Death = Seq.Of("CYBR").F("H", 10).F("I", 10, Scream).F("JK", 10).F("L", 10, Fall).F("MNO", 10).F("P", 30).F("P", -1, BossDeath).Stay();

        var spider = Mon(7, "SpiderMastermind", "SPID", 3000, 12, 128, 100, 1000, 40, "spisit", "dmact", "dmpain", "spidth");
        spider.AttackSound = "shotgn";
        spider.See = Seq.Of("SPID").F("A", 3, Metal).F("ABBCC", 3, Chase).F("D", 3, Metal).F("DEEFF", 3, Chase).Loop();
        {
            var fire = Seq.Of("SPID").F("G", 4, SPosAttack, true).F("H", 4, SPosAttack, true).F("H", 1, SpidRefire, true);
            var first = fire.Loop();
            spider.Missile = Seq.Of("SPID").F("A", 20, Face, true).Goto(first);
        }
        spider.Pain = Seq.Of("SPID").F("I", 3).F("I", 3, Pain).Goto(spider.See);
        spider.Death = Seq.Of("SPID").F("J", 20, Scream).F("K", 10, Fall).F("LMNOPQR", 10).F("S", 30).F("S", -1, BossDeath).Stay();

        // ---- Barrel -------------------------------------------------------
        var barrel = new MobjInfo { Name = "Barrel", DoomEdNum = 2035, SpawnHealth = 20, Radius = 10, Height = 42, Mass = 100,
            Flags = MF.Solid | MF.Shootable | MF.NoBlood, DeathSound = "barexp" };
        barrel.Spawn = Seq.Of("BAR1").F("AB", 6).Loop();
        barrel.Death = Seq.Of("BEXP").F("A", 5, null, true).F("B", 5, Scream, true).F("C", 5, null, true).F("D", 10, Explode, true).F("E", 10, null, true).Vanish();
        Reg(barrel);

        // ---- Pickups ------------------------------------------------------
        clip = Item(2007, "Clip", "CLIP", ItemKind.Clip);
        Item(2048, "AmmoBox", "AMMO", ItemKind.ClipBox);
        Item(2008, "Shells", "SHEL", ItemKind.Shells);
        Item(2049, "ShellBox", "SBOX", ItemKind.ShellBox);
        Item(2010, "RocketAmmo", "ROCK", ItemKind.Rocket);
        Item(2046, "RocketBox", "BROK", ItemKind.RocketBox);
        Item(2047, "Cell", "CELL", ItemKind.Cell);
        Item(17, "CellPack", "CELP", ItemKind.CellPack);
        Item(8, "Backpack", "BPAK", ItemKind.Backpack, count: true);
        shotgun = Item(2001, "Shotgun", "SHOT", ItemKind.Shotgun);
        chaingun = Item(2002, "Chaingun", "MGUN", ItemKind.Chaingun);
        Item(2003, "RocketLauncher", "LAUN", ItemKind.Launcher);
        Item(2004, "PlasmaRifle", "PLAS", ItemKind.Plasma);
        Item(2005, "Chainsaw", "CSAW", ItemKind.Chainsaw);
        Item(2006, "BFG9000", "BFUG", ItemKind.Bfg);
        Item(2011, "Stimpack", "STIM", ItemKind.Stimpack);
        Item(2012, "Medikit", "MEDI", ItemKind.Medikit);
        Item(2014, "HealthBonus", "BON1", ItemKind.HealthBonus, "ABCDCB", 6, count: true);
        Item(2015, "ArmorBonus", "BON2", ItemKind.ArmorBonus, "ABCDCB", 6, count: true);
        ItemSeq(2018, "GreenArmor", ItemKind.GreenArmor, Seq.Of("ARM1").F("A", 6).F("B", 7, null, true).Loop());
        ItemSeq(2019, "BlueArmor", ItemKind.BlueArmor, Seq.Of("ARM2").F("A", 6).F("B", 6, null, true).Loop());
        Item(2013, "Soulsphere", "SOUL", ItemKind.Soulsphere, "ABCDCB", 6, true, count: true);
        Item(2022, "Invulnerability", "PINV", ItemKind.Invulnerability, "ABCD", 6, true, count: true);
        Item(2023, "Berserk", "PSTR", ItemKind.Berserk, "A", -1, true, count: true);
        Item(2024, "Invisibility", "PINS", ItemKind.Invisibility, "ABCD", 6, true, count: true);
        Item(2025, "RadSuit", "SUIT", ItemKind.RadSuit, "A", -1, true);
        Item(2026, "ComputerMap", "PMAP", ItemKind.AllMap, "ABCDCB", 6, true, count: true);
        ItemSeq(2045, "LightVisor", ItemKind.Visor, Seq.Of("PVIS").F("A", 6, null, true).F("B", 6).Loop(), count: true);
        ItemSeq(5, "BlueCard", ItemKind.BlueCard, Seq.Of("BKEY").F("A", 10).F("B", 10, null, true).Loop());
        ItemSeq(6, "YellowCard", ItemKind.YellowCard, Seq.Of("YKEY").F("A", 10).F("B", 10, null, true).Loop());
        ItemSeq(13, "RedCard", ItemKind.RedCard, Seq.Of("RKEY").F("A", 10).F("B", 10, null, true).Loop());
        ItemSeq(40, "BlueSkull", ItemKind.BlueSkull, Seq.Of("BSKU").F("A", 10).F("B", 10, null, true).Loop());
        ItemSeq(39, "YellowSkull", ItemKind.YellowSkull, Seq.Of("YSKU").F("A", 10).F("B", 10, null, true).Loop());
        ItemSeq(38, "RedSkull", ItemKind.RedSkull, Seq.Of("RSKU").F("A", 10).F("B", 10, null, true).Loop());

        ClipDrop = clip; ShotgunDrop = shotgun; ChaingunDrop = chaingun;
        zombie.DropItem = clip;
        sarge.DropItem = shotgun;

        // ---- Decorations --------------------------------------------------
        Deco(2028, "FloorLamp", "COLU", "A", -1, true, solid: true);
        Deco(30, "TallGreenColumn", "COL1", "A", -1, solid: true);
        Deco(31, "ShortGreenColumn", "COL2", "A", -1, solid: true);
        Deco(32, "TallRedColumn", "COL3", "A", -1, solid: true);
        Deco(33, "ShortRedColumn", "COL4", "A", -1, solid: true);
        Deco(36, "HeartColumn", "COL5", "AB", 14, solid: true);
        Deco(37, "SkullColumn", "COL6", "A", -1, solid: true);
        Deco(41, "EvilEye", "CEYE", "ABCB", 6, true, solid: true);
        Deco(42, "FloatingSkull", "FSKU", "ABC", 6, true, solid: true);
        Deco(43, "BurntTree", "TRE1", "A", -1, solid: true);
        Deco(44, "BlueTorch", "TBLU", "ABCD", 4, true, solid: true);
        Deco(45, "GreenTorch", "TGRN", "ABCD", 4, true, solid: true);
        Deco(46, "RedTorch", "TRED", "ABCD", 4, true, solid: true);
        Deco(55, "ShortBlueTorch", "SMBT", "ABCD", 4, true, solid: true);
        Deco(56, "ShortGreenTorch", "SMGT", "ABCD", 4, true, solid: true);
        Deco(57, "ShortRedTorch", "SMRT", "ABCD", 4, true, solid: true);
        Deco(47, "Stalagmite", "SMIT", "A", -1, solid: true);
        Deco(48, "TechColumn", "ELEC", "A", -1, solid: true);
        Deco(54, "BigTree", "TRE2", "A", -1, solid: true, radius: 32);
        Deco(34, "Candle", "CAND", "A", -1, true);
        Deco(35, "Candelabra", "CBRA", "A", -1, true, solid: true);
        Deco(70, "BurningBarrel", "FCAN", "ABC", 4, true, solid: true);
        Deco(85, "TechLamp", "TLMP", "ABCD", 4, true, solid: true);
        Deco(86, "ShortTechLamp", "TLP2", "ABCD", 4, true, solid: true);
        Deco(25, "ImpaledHuman", "POL1", "A", -1, solid: true);
        Deco(26, "TwitchingImpaled", "POL6", "AB", 6, solid: true);
        Deco(27, "HeadOnStick", "POL4", "A", -1, solid: true);
        Deco(28, "HeadsOnStick", "POL2", "A", -1, solid: true);
        Deco(29, "SkullPile", "POL3", "AB", 6, true, solid: true);
        Deco(24, "PoolOfBlood", "POL5", "A", -1);
        Deco(10, "BloodyMess", "PLAY", "W", -1);
        Deco(12, "BloodyMess2", "PLAY", "W", -1);
        Deco(15, "DeadPlayer", "PLAY", "N", -1);
        Deco(18, "DeadZombieman", "POSS", "L", -1);
        Deco(19, "DeadShotgunGuy", "SPOS", "L", -1);
        Deco(20, "DeadImp", "TROO", "M", -1);
        Deco(21, "DeadDemon", "SARG", "N", -1);
        Deco(22, "DeadCacodemon", "HEAD", "L", -1);
        Deco(23, "DeadLostSoul", "SKUL", "K", -1);
        Hang(49, "HangingTwitching", "GOR1", "ABCB", 10, true, 68);
        Hang(50, "HangingArmsOut", "GOR2", "A", -1, true, 84);
        Hang(51, "HangingOneLeg", "GOR3", "A", -1, true, 84);
        Hang(52, "HangingTorso", "GOR4", "A", -1, true, 68);
        Hang(53, "HangingLeg", "GOR5", "A", -1, true, 52);
        Hang(59, "HangingArmsOut2", "GOR2", "A", -1, false, 84);
        Hang(60, "HangingTorso2", "GOR4", "A", -1, false, 68);
        Hang(61, "HangingOneLeg2", "GOR3", "A", -1, false, 52);
        Hang(62, "HangingLeg2", "GOR5", "A", -1, false, 52);
        Hang(63, "HangingTwitching2", "GOR1", "ABCB", 10, false, 68);

        // Markers (no sprite, never spawned as visible things).
        DefineDoom2(clip, shotgun, chaingun);

        foreach (int n in new[] { 1, 2, 3, 4, 11, 14 }) ByEdNum[n] = new MobjInfo { Name = "Marker" + n, DoomEdNum = n, Flags = MF.NoSector | MF.NoBlockmap };
        ByEdNum[14].Spawn = Seq.Of("TFOG").F("A", -1).Stay();
    }

    static MobjInfo Mon(int num, string name, string spr, int health, double speed, double radius, double height, int mass, int pain,
        string see, string active, string painS, string death, int seeTics = 4)
    {
        var i = new MobjInfo { Name = name, DoomEdNum = num, SpawnHealth = health, Speed = speed, Radius = radius, Height = height, Mass = mass,
            PainChance = pain, Flags = Monster, SeeSound = see, ActiveSound = active, PainSound = painS, DeathSound = death };
        i.Spawn = Seq.Of(spr).F("AB", 10, Look).Loop();
        i.See = Seq.Of(spr).F("AABBCCDD", seeTics, Chase).Loop();
        i.Pain = Seq.Of(spr).F("G", 3).F("G", 3, Pain).Goto(i.See);
        Reg(i);
        return i;
    }

    static void HumanDeaths(MobjInfo i, string spr)
    {
        i.Death = Seq.Of(spr).F("H", 5).F("I", 5, Scream).F("J", 5, Fall).F("K", 5).F("L", -1).Stay();
        i.XDeath = Seq.Of(spr).F("M", 5).F("N", 5, XScream).F("O", 5, Fall).F("PQRST", 5).F("U", -1).Stay();
    }

    static MobjInfo Fx(string name, State spawn) =>
        new() { Name = name, Radius = 20, Height = 16, Flags = MF.NoBlockmap | MF.NoGravity, Spawn = spawn };

    static MobjInfo Proj(string name, string spr, double speed, double radius, int damage, string see, string death)
    {
        var i = new MobjInfo { Name = name, Speed = speed, Radius = radius, Height = 8, Damage = damage, Flags = MissileF, SeeSound = see, DeathSound = death };
        i.Spawn = Seq.Of(spr).F("AB", 4, null, true).Loop();
        i.Death = Seq.Of(spr).F("CDE", 6, null, true).Vanish();
        return i;
    }

    static MobjInfo Item(int num, string name, string spr, ItemKind kind, string frames = "A", int tics = -1, bool bright = false, bool count = false)
    {
        var s = Seq.Of(spr).F(frames, tics, null, bright);
        return ItemSeq(num, name, kind, tics < 0 ? s.Stay() : s.Loop(), count);
    }

    static MobjInfo ItemSeq(int num, string name, ItemKind kind, State spawn, bool count = false)
    {
        var i = new MobjInfo { Name = name, DoomEdNum = num, Radius = 20, Height = 16, Flags = MF.Special | (count ? MF.CountItem : 0), Spawn = spawn, Item = kind };
        Reg(i);
        return i;
    }

    static void Deco(int num, string name, string spr, string frames, int tics, bool bright = false, bool solid = false, double radius = 16)
    {
        var s = Seq.Of(spr).F(frames, tics, null, bright);
        var i = new MobjInfo { Name = name, DoomEdNum = num, Radius = radius, Height = 16, Flags = solid ? MF.Solid : 0, Spawn = tics < 0 ? s.Stay() : s.Loop() };
        Reg(i);
    }

    static void Hang(int num, string name, string spr, string frames, int tics, bool solid, double height)
    {
        var s = Seq.Of(spr).F(frames, tics);
        var i = new MobjInfo { Name = name, DoomEdNum = num, Radius = 16, Height = height,
            Flags = MF.SpawnCeiling | MF.NoGravity | (solid ? MF.Solid : 0), Spawn = tics < 0 ? s.Stay() : s.Loop() };
        Reg(i);
    }

    static void Reg(MobjInfo i) { if (i.DoomEdNum >= 0) ByEdNum[i.DoomEdNum] = i; }
}
