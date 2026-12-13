namespace Domecek.Game;

/// <summary>Doom II things: new monsters, the super shotgun, megasphere, decorations and the Icon of Sin.</summary>
public static partial class ThingDefs
{
    static readonly Action<World, Mobj> CPosAttack = (w, m) => w.A_CPosAttack(m);
    static readonly Action<World, Mobj> CPosRefire = (w, m) => w.A_CPosRefire(m);
    static readonly Action<World, Mobj> SkelWhoosh = (w, m) => { w.A_FaceTarget(m); w.Sound(m, "skeswg"); };
    static readonly Action<World, Mobj> SkelFist = (w, m) => w.A_SkelFist(m);
    static readonly Action<World, Mobj> SkelMissile = (w, m) => w.A_SkelMissile(m);
    static readonly Action<World, Mobj> TracerAct = (w, m) => w.A_Tracer(m);
    static readonly Action<World, Mobj> FatRaise = (w, m) => { w.A_FaceTarget(m); w.Sound(m, "manatk"); };
    static readonly Action<World, Mobj> FatAttack1 = (w, m) => w.A_FatAttack(m, 1);
    static readonly Action<World, Mobj> FatAttack2 = (w, m) => w.A_FatAttack(m, 2);
    static readonly Action<World, Mobj> FatAttack3 = (w, m) => w.A_FatAttack(m, 3);
    static readonly Action<World, Mobj> BspiAttack = (w, m) => w.A_BspiAttack(m);
    static readonly Action<World, Mobj> BabyMetal = (w, m) => { w.Sound(m, "bspwlk"); w.A_Chase(m); };
    static readonly Action<World, Mobj> PainAttack = (w, m) => w.A_PainAttack(m);
    static readonly Action<World, Mobj> PainDie = (w, m) => w.A_PainDie(m);
    static readonly Action<World, Mobj> VileChase = (w, m) => w.A_VileChase(m);
    static readonly Action<World, Mobj> VileStart = (w, m) => w.Sound(m, "vilatk");
    static readonly Action<World, Mobj> VileTarget = (w, m) => w.A_VileTarget(m);
    static readonly Action<World, Mobj> VileAttack = (w, m) => w.A_VileAttack(m);
    static readonly Action<World, Mobj> StartFire = (w, m) => { w.Sound(m, "flamst"); w.A_Fire(m); };
    static readonly Action<World, Mobj> FireAct = (w, m) => w.A_Fire(m);
    static readonly Action<World, Mobj> FireCrackle = (w, m) => { w.Sound(m, "flame"); w.A_Fire(m); };
    static readonly Action<World, Mobj> KeenDie = (w, m) => w.A_KeenDie(m);
    static readonly Action<World, Mobj> BrainAwake = (w, m) => w.A_BrainAwake(m);
    static readonly Action<World, Mobj> BrainSpit = (w, m) => w.A_BrainSpit(m);
    static readonly Action<World, Mobj> BrainPain = (w, m) => w.SoundSink?.Start("bospn", null, w.Player.Mo.X, w.Player.Mo.Y);
    static readonly Action<World, Mobj> BrainScream = (w, m) => w.A_BrainScream(m);
    static readonly Action<World, Mobj> BrainDie = (w, m) => w.ExitRequested = true;
    static readonly Action<World, Mobj> SpawnSound = (w, m) => { w.Sound(m, "boscub"); w.A_SpawnFly(m); };
    static readonly Action<World, Mobj> SpawnFly = (w, m) => w.A_SpawnFly(m);

    public static MobjInfo TracerShot { get; private set; }
    public static MobjInfo FatShot { get; private set; }
    public static MobjInfo ArachPlaz { get; private set; }
    public static MobjInfo Smoke { get; private set; }
    public static MobjInfo VileFire { get; private set; }
    public static MobjInfo SpawnShot { get; private set; }
    public static MobjInfo SpawnFire { get; private set; }
    public static MobjInfo BrainExplosion { get; private set; }
    public static MobjInfo SuperShotgunDrop { get; private set; }

    static void DefineDoom2(MobjInfo clip, MobjInfo shotgun, MobjInfo chaingun)
    {
        // ---- Effects and projectiles ---------------------------------------
        Smoke = Fx("Smoke", Seq.Of("PUFF").F("BCBCD", 4).Vanish());
        TracerShot = new MobjInfo { Name = "RevenantTracer", Speed = 10, Radius = 11, Height = 8, Damage = 10,
            Flags = MF.NoBlockmap | MF.NoGravity | MF.Dropoff | MF.Missile, SeeSound = "skeatk", DeathSound = "barexp" };
        TracerShot.Spawn = Seq.Of("FATB").F("AB", 2, TracerAct, true).Loop();
        TracerShot.Death = Seq.Of("FBXP").F("A", 8, null, true).F("BC", 6, null, true).Vanish();
        FatShot = new MobjInfo { Name = "FatShot", Speed = 20, Radius = 6, Height = 8, Damage = 8,
            Flags = MF.NoBlockmap | MF.NoGravity | MF.Dropoff | MF.Missile, SeeSound = "firsht", DeathSound = "firxpl" };
        FatShot.Spawn = Seq.Of("MANF").F("AB", 4, null, true).Loop();
        FatShot.Death = Seq.Of("MISL").F("B", 8, null, true).F("C", 6, null, true).F("D", 4, null, true).Vanish();
        ArachPlaz = new MobjInfo { Name = "ArachnotronPlasma", Speed = 25, Radius = 13, Height = 8, Damage = 5,
            Flags = MF.NoBlockmap | MF.NoGravity | MF.Dropoff | MF.Missile, SeeSound = "plasma", DeathSound = "firxpl" };
        ArachPlaz.Spawn = Seq.Of("APLS").F("AB", 5, null, true).Loop();
        ArachPlaz.Death = Seq.Of("APBX").F("ABCDE", 5, null, true).Vanish();
        {
            var s = Seq.Of("FIRE").F("A", 2, StartFire, true).F("BAB", 2, FireAct, true).F("C", 2, FireCrackle, true)
                .F("BCDCDEDEFEF", 2, FireAct, true).F("G", 2, FireCrackle, true).F("HGHGH", 2, FireAct, true);
            VileFire = new MobjInfo { Name = "ArchvileFire", Radius = 20, Height = 16, Flags = MF.NoBlockmap | MF.NoGravity, Spawn = s.Vanish() };
        }
        SpawnFire = Fx("SpawnFire", Seq.Of("FIRE").F("ABCDEFGH", 4, null, true).Vanish());
        SpawnShot = new MobjInfo { Name = "SpawnCube", Speed = 10, Radius = 6, Height = 32,
            Flags = MF.NoBlockmap | MF.Missile | MF.Dropoff | MF.NoGravity | MF.NoClip, SeeSound = "bospit", DeathSound = "firxpl" };
        SpawnShot.Spawn = Seq.Of("BOSF").F("A", 3, SpawnSound, true).F("BCD", 3, SpawnFly, true).Loop();
        BrainExplosion = Fx("BrainExplosion", Seq.Of("MISL").F("BCD", 10, null, true).Vanish());

        // ---- Monsters -------------------------------------------------------
        var cpos = Mon(65, "Chaingunner", "CPOS", 70, 8, 20, 56, 100, 170, "posit2", "posact", "popain", "podth2", seeTics: 3);
        {
            var atk = Seq.Of("CPOS").F("F", 4, CPosAttack, true).F("E", 4, CPosAttack, true).F("F", 1, CPosRefire);
            var first = atk.Loop();
            cpos.Missile = Seq.Of("CPOS").F("E", 10, Face).Goto(first);
        }
        cpos.Death = Seq.Of("CPOS").F("H", 5).F("I", 5, Scream).F("J", 5, Fall).F("KLM", 5).F("N", -1).Stay();
        cpos.XDeath = Seq.Of("CPOS").F("O", 5).F("P", 5, XScream).F("Q", 5, Fall).F("RS", 5).F("T", -1).Stay();
        cpos.Raise = Seq.Of("CPOS").F("NMLKJIH", 5).Goto(cpos.See);
        cpos.DropItem = chaingun;

        var ss = Mon(84, "WolfensteinSS", "SSWV", 50, 8, 20, 56, 100, 170, "sssit", "posact", "popain", "ssdth", seeTics: 3);
        {
            var atk = Seq.Of("SSWV").F("G", 4, CPosAttack, true).F("F", 6, Face).F("G", 4, CPosAttack, true).F("F", 1, CPosRefire);
            var first = atk.Loop();
            ss.Missile = Seq.Of("SSWV").F("EF", 10, Face).Goto(first);
        }
        ss.Pain = Seq.Of("SSWV").F("H", 3).F("H", 3, Pain).Goto(ss.See);
        ss.Death = Seq.Of("SSWV").F("I", 5).F("J", 5, Scream).F("K", 5, Fall).F("L", 5).F("M", -1).Stay();
        ss.XDeath = Seq.Of("SSWV").F("N", 5).F("O", 5, XScream).F("P", 5, Fall).F("QRSTU", 5).F("V", -1).Stay();
        ss.Raise = Seq.Of("SSWV").F("MLKJI", 5).Goto(ss.See);
        ss.DropItem = clip;

        var skel = Mon(66, "Revenant", "SKEL", 300, 10, 20, 56, 500, 100, "skesit", "skeact", "popain", "skedth");
        skel.See = Seq.Of("SKEL").F("AABBCCDDEEFF", 2, Chase).Loop();
        skel.Melee = Seq.Of("SKEL").F("G", 0, Face).F("G", 6, SkelWhoosh).F("H", 6, Face).F("I", 6, SkelFist).Goto(skel.See);
        skel.Missile = Seq.Of("SKEL").F("J", 0, Face, true).F("J", 10, Face, true).F("K", 10, SkelMissile).F("K", 10, Face).Goto(skel.See);
        skel.Pain = Seq.Of("SKEL").F("L", 5).F("L", 5, Pain).Goto(skel.See);
        skel.Death = Seq.Of("SKEL").F("LM", 7).F("N", 7, Scream).F("O", 7, Fall).F("P", 7).F("Q", -1).Stay();
        skel.Raise = Seq.Of("SKEL").F("QPONML", 5).Goto(skel.See);

        var fatt = Mon(67, "Mancubus", "FATT", 600, 8, 48, 64, 1000, 80, "mansit", "posact", "mnpain", "mandth");
        fatt.Spawn = Seq.Of("FATT").F("AB", 15, Look).Loop();
        fatt.See = Seq.Of("FATT").F("AABBCCDDEEFF", 4, Chase).Loop();
        fatt.Missile = Seq.Of("FATT").F("G", 20, FatRaise).F("H", 10, FatAttack1, true).F("IG", 5, Face)
            .F("H", 10, FatAttack2, true).F("IG", 5, Face).F("H", 10, FatAttack3, true).F("IG", 5, Face).Goto(fatt.See);
        fatt.Pain = Seq.Of("FATT").F("J", 3).F("J", 3, Pain).Goto(fatt.See);
        fatt.Death = Seq.Of("FATT").F("K", 6).F("L", 6, Scream).F("M", 6, Fall).F("NOPQRS", 6).F("T", -1, BossDeath).Stay();
        fatt.Raise = Seq.Of("FATT").F("RQPONMLK", 5).Goto(fatt.See);

        var bspi = Mon(68, "Arachnotron", "BSPI", 500, 12, 64, 64, 600, 128, "bspsit", "bspact", "dmpain", "bspdth");
        {
            var walk = Seq.Of("BSPI").F("A", 3, BabyMetal).F("ABBCC", 3, Chase).F("D", 3, BabyMetal).F("DEEFF", 3, Chase);
            var loopStart = walk.Loop();
            bspi.See = Seq.Of("BSPI").F("A", 20).Goto(loopStart);
            var fire = Seq.Of("BSPI").F("G", 4, BspiAttack, true).F("H", 4, null, true).F("H", 1, SpidRefire, true);
            var fireStart = fire.Loop();
            bspi.Missile = Seq.Of("BSPI").F("A", 20, Face, true).Goto(fireStart);
        }
        bspi.Pain = Seq.Of("BSPI").F("I", 3).F("I", 3, Pain).Goto(bspi.See);
        bspi.Death = Seq.Of("BSPI").F("J", 20, Scream).F("K", 7, Fall).F("LMNO", 7).F("P", -1, BossDeath).Stay();
        bspi.Raise = Seq.Of("BSPI").F("PONMLKJ", 5).Goto(bspi.See);

        var knight = Mon(69, "HellKnight", "BOS2", 500, 8, 24, 64, 1000, 50, "kntsit", "dmact", "dmpain", "kntdth");
        knight.Melee = knight.Missile = Seq.Of("BOS2").F("EF", 8, Face).F("G", 8, (w, m) => w.A_BruisAttack(m)).Goto(knight.See);
        knight.Pain = Seq.Of("BOS2").F("H", 2).F("H", 2, Pain).Goto(knight.See);
        knight.Death = Seq.Of("BOS2").F("I", 8).F("J", 8, Scream).F("K", 8).F("L", 8, Fall).F("MN", 8).F("O", -1).Stay();
        knight.Raise = Seq.Of("BOS2").F("ONMLKJI", 8).Goto(knight.See);
        knight.Species = "Bruiser";

        var pain = new MobjInfo { Name = "PainElemental", DoomEdNum = 71, SpawnHealth = 400, Speed = 8, Radius = 31, Height = 56, Mass = 400,
            PainChance = 128, Flags = Monster | MF.Float | MF.NoGravity, SeeSound = "pesit", PainSound = "pepain", DeathSound = "pedth", ActiveSound = "dmact" };
        pain.Spawn = Seq.Of("PAIN").F("A", 10, Look).Loop();
        pain.See = Seq.Of("PAIN").F("AABBCC", 3, Chase).Loop();
        pain.Missile = Seq.Of("PAIN").F("DE", 5, Face).F("F", 5, Face, true).F("F", 0, PainAttack, true).Goto(pain.See);
        pain.Pain = Seq.Of("PAIN").F("G", 6).F("G", 6, Pain).Goto(pain.See);
        pain.Death = Seq.Of("PAIN").F("H", 8, null, true).F("I", 8, Scream, true).F("JK", 8, null, true).F("L", 8, PainDie, true).F("M", 8, null, true).Vanish();
        pain.Raise = Seq.Of("PAIN").F("MLKJIH", 8).Goto(pain.See);
        Reg(pain);

        var vile = Mon(64, "Archvile", "VILE", 700, 15, 20, 56, 500, 10, "vilsit", "vilact", "vipain", "vildth");
        vile.See = Seq.Of("VILE").F("AABBCCDDEEFF", 2, VileChase).Loop();
        vile.Missile = Seq.Of("VILE").F("G", 0, VileStart, true).F("G", 10, Face, true).F("H", 8, VileTarget, true)
            .F("IJKLMN", 8, Face, true).F("O", 8, VileAttack, true).F("P", 20, null, true).Goto(vile.See);
        vile.Heal = Seq.Of("VILE").F("[\\]", 10, null, true).Goto(vile.See);
        vile.Pain = Seq.Of("VILE").F("Q", 5).F("Q", 5, Pain).Goto(vile.See);
        vile.Death = Seq.Of("VILE").F("Q", 7).F("R", 7, Scream).F("S", 7, Fall).F("TUVWXY", 7).F("Z", -1).Stay();

        var keen = new MobjInfo { Name = "CommanderKeen", DoomEdNum = 72, SpawnHealth = 100, Radius = 16, Height = 72, Mass = 10000000, PainChance = 256,
            Flags = MF.Solid | MF.SpawnCeiling | MF.NoGravity | MF.Shootable | MF.CountKill, PainSound = "keenpn", DeathSound = "keendt" };
        keen.Spawn = Seq.Of("KEEN").F("A", -1).Stay();
        keen.Death = Seq.Of("KEEN").F("AB", 6).F("C", 6, Scream).F("DEFGHIJ", 6).F("K", 6, KeenDie).F("L", -1).Stay();
        keen.Pain = Seq.Of("KEEN").F("M", 4).F("M", 8, Pain).Goto(keen.Spawn);
        Reg(keen);

        // ---- Icon of Sin (MAP30) -------------------------------------------
        var brain = new MobjInfo { Name = "BossBrain", DoomEdNum = 88, SpawnHealth = 250, Radius = 16, Height = 16, Mass = 10000000, PainChance = 255,
            Flags = MF.Solid | MF.Shootable, PainSound = "bospn", DeathSound = "bosdth" };
        brain.Spawn = Seq.Of("BBRN").F("A", -1).Stay();
        brain.Pain = Seq.Of("BBRN").F("B", 36, BrainPain).Goto(brain.Spawn);
        brain.Death = Seq.Of("BBRN").F("A", 100, BrainScream).F("AA", 10).F("A", -1, BrainDie).Stay();
        Reg(brain);
        var eye = new MobjInfo { Name = "BossEye", DoomEdNum = 89, Radius = 20, Height = 32, Flags = MF.NoBlockmap | MF.NoSector };
        eye.Spawn = Seq.Of("SSWV").F("A", 10, Look).Loop();
        var spit = Seq.Of("SSWV").F("A", 150, BrainSpit).Loop();
        eye.See = Seq.Of("SSWV").F("A", 181, BrainAwake).Goto(spit);
        Reg(eye);
        Reg(new MobjInfo { Name = "BossTarget", DoomEdNum = 87, Radius = 20, Height = 32, Flags = MF.NoBlockmap | MF.NoSector,
            Spawn = Seq.Of("SSWV").F("A", -1).Stay() });

        // ---- Pickups --------------------------------------------------------
        SuperShotgunDrop = Item(82, "SuperShotgun", "SGN2", ItemKind.SuperShotgun);
        Item(83, "Megasphere", "MEGA", ItemKind.Megasphere, "ABCD", 6, true, count: true);

        // ---- Decorations ----------------------------------------------------
        Hang(73, "HangingNoGuts", "HDB1", "A", -1, true, 88);
        Hang(74, "HangingBrainless", "HDB2", "A", -1, true, 88);
        Hang(75, "HangingLookingDown", "HDB3", "A", -1, true, 64);
        Hang(76, "HangingOpenSkull", "HDB4", "A", -1, true, 64);
        Hang(77, "HangingLookingUp", "HDB5", "A", -1, true, 64);
        Hang(78, "HangingBrainRemoved", "HDB6", "A", -1, true, 64);
        Deco(79, "PoolOfBlood1", "POB1", "A", -1);
        Deco(80, "PoolOfBlood2", "POB2", "A", -1);
        Deco(81, "PoolOfBrains", "BRS1", "A", -1);
    }
}
