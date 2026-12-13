using System.Numerics;
using static Domecek.Voxel.CreatureBuilder;

namespace Domecek.Voxel;

/// <summary>
/// Procedural 3D designs of the monsters, modelled after the bundled Freedoom roster (BSD licensed
/// art) at ~0.5 cm voxels. Every creature is a skeleton of rigid parts made of smooth SDF
/// primitives, coloured by material with noise, patterns and painted details. Model space:
/// x forward, y left, z up, feet at z = 0, map units.
/// </summary>
public static class Bestiary
{
    private static readonly Dictionary<string, Func<CreatureDef>> Designs = new()
    {
        ["Zombieman"] = Zombie,
        ["ShotgunGuy"] = Shotgunner,
        ["Chaingunner"] = Chaingunner,
        ["WolfensteinSS"] = Officer,
        ["Imp"] = Serpentipede,
        ["Demon"] = FleshWorm,
        ["Spectre"] = FleshWorm,
        ["Cacodemon"] = Trilobite,
        ["LostSoul"] = Deadflare,
        ["Baron"] = () => PainLord("Baron", 0x4CA43C),
        ["HellKnight"] = () => PainLord("HellKnight", 0xB0782C),
        ["PainElemental"] = Matribite,
        ["Revenant"] = Revenant,
        ["Mancubus"] = Mancubus,
        ["Arachnotron"] = Arachnotron,
        ["Archvile"] = Necromancer,
        ["Cyberdemon"] = Cyberdemon,
        ["SpiderMastermind"] = Mastermind,
    };

    public static bool Has(string name) => Designs.ContainsKey(name);
    public static IEnumerable<string> Names => Designs.Keys;

    private static readonly Dictionary<string, CreatureDef> Built = new();

    public static CreatureDef Get(string name)
    {
        lock (Built)
        {
            if (Built.TryGetValue(name, out var d)) return d;
            if (!Designs.TryGetValue(name, out var f)) return null;
            d = f();
            Built[name] = d;
            return d;
        }
    }

    // ------------------------------------------------------------------ humanoid skeleton

    private sealed class Body
    {
        public float K = 1;                 // scale (56-unit person = 1)
        public float Shoulder = 9.5f, Hip = 4.3f, Arm = 2.5f, Leg = 3.5f, Chest = 1f, Belly = 1f;
        public int Skin, Torso, Pants, Boots, Head, Hands;
        public bool Feet = true, Legs = true;
    }

    /// <summary>Bones and basic body of a person-like creature; returns the builder for details.</summary>
    private static void Skeleton(CreatureBuilder b, Body s)
    {
        float k = s.K;
        b.Bone("pelvis", null, 0, 0, 29 * k);
        b.Bone("chest", "pelvis", 0, 0, 35 * k);
        b.Bone("head", "chest", 0, 0, 47 * k);
        b.Both(() =>
        {
            b.Bone("upper*", "chest", 0, s.Shoulder * k, 45 * k);
            b.Bone("fore*", "upper*", 0, (s.Shoulder + 0.8f) * k, 35.5f * k);
            b.Bone("hand*", "fore*", 0, (s.Shoulder + 0.8f) * k, 27 * k);
            b.Bone("thigh*", "pelvis", 0, s.Hip * k, 29 * k);
            b.Bone("shin*", "thigh*", 0.3f * k, s.Hip * k, 16 * k);
            b.Bone("foot*", "shin*", 0, s.Hip * k, 4 * k);
        });
        // Trunk
        b.Ell("pelvis", V(0, 0, 30 * k), V(4.6f, 7.2f, 4.2f) * k, s.Pants, 2f);
        b.Ell("chest", V(0.4f, 0, 34.5f * k), V(4.1f * s.Belly, 6.4f, 4.6f) * k, s.Torso, 2.5f);
        b.Ell("chest", V(0.3f, 0, 40.5f * k), V(4.8f * s.Chest, 8.2f * s.Chest, 6.4f) * k, s.Torso, 3f);
        b.Cap("chest", V(-0.3f, 0, 43 * k), V(-0.2f, 0, 46.5f * k), 3.6f * k, 2.6f * k, s.Torso, 2f);
        b.Cap("head", V(0, 0, 45.5f * k), V(0.4f, 0, 49.5f * k), 2.3f * k, 2.1f * k, s.Skin, 1.2f);
        b.Cap("chest", V(-0.4f, 0, 45 * k), V(-0.6f, 0, 47.2f * k), 2.6f * k, 2.0f * k, s.Skin, 1.5f);
        b.Both(() =>
        {
            b.Sph("upper*", V(-0.3f, (s.Shoulder - 0.4f) * k, 44.6f * k), 2.9f * k * s.Arm / 2.5f, s.Torso, 2.2f);
            b.Cap("upper*", V(0, s.Shoulder * k, 45 * k), V(0, (s.Shoulder + 0.8f) * k, 35.5f * k), s.Arm * 1.05f * k, s.Arm * 0.88f * k, s.Skin, 1.5f);
            b.Cap("fore*", V(0, (s.Shoulder + 0.8f) * k, 35.5f * k), V(0.3f, (s.Shoulder + 0.8f) * k, 27.5f * k), s.Arm * 0.9f * k, s.Arm * 0.72f * k, s.Skin, 1.2f);
            b.Ell("hand*", V(0.5f, (s.Shoulder + 0.8f) * k, 24.8f * k), V(1.9f, 1.5f, 2.6f) * k, s.Hands, 1f);
            b.Cap("hand*", V(1.6f, (s.Shoulder + 0.5f) * k, 25.5f * k), V(2.2f, (s.Shoulder + 0.2f) * k, 23.6f * k), 0.6f * k, 0.5f * k, s.Hands, 0.5f);
            if (s.Legs)
            {
                b.Cap("thigh*", V(0.2f, s.Hip * k, 29 * k), V(0.3f, s.Hip * k, 16 * k), s.Leg * k, s.Leg * 0.85f * k, s.Pants, 1.5f);
                b.Cap("shin*", V(0.3f, s.Hip * k, 16 * k), V(0, s.Hip * k, 4.5f * k), s.Leg * 0.85f * k, s.Leg * 0.62f * k, s.Pants, 1.2f);
            }
            if (s.Feet)
            {
                b.Box("foot*", V(1.6f * k, s.Hip * k, 2.1f * k), V(4.4f, 2.2f, 2.1f) * k, 1.4f * k, s.Boots, 1f);
                b.Cap("shin*", V(0.1f, s.Hip * k, 9 * k), V(0, s.Hip * k, 3 * k), s.Leg * 0.72f * k, s.Leg * 0.7f * k, s.Boots, 0.8f);
            }
        });
    }

    private static int Gun(CreatureBuilder b, float k, int metal, float length = 15, float bulk = 1)
    {
        // Held in the right hand, along the forearm: points down in the rest pose, forward when aiming.
        float y = -10.3f * k;
        b.Box("handR", V(1.4f * k, y, 23 * k - length * 0.35f * k), V(1.0f, 0.8f, length * 0.5f) * k * new Vector3(bulk, bulk, 1), 0.4f * k, metal, 0.3f);
        b.Cap("handR", V(1.4f * k, y, 23 * k - length * 0.2f * k), V(1.4f * k, y, 23 * k - length * 0.95f * k), 0.45f * k * bulk, 0.4f * k * bulk, metal, 0.2f);
        b.Box("handR", V(-1.2f * k, y, 24.5f * k), V(1.4f, 0.7f, 2.6f) * k, 0.5f * k, metal, 0.3f);
        return metal;
    }

    private static void Eyes(CreatureBuilder b, string bone, Vector3 at, float spread, float r, int mat)
    {
        b.Both(() => b.Paint(bone, b.Sph(bone, at + V(0, spread, 0), r, mat), mat));
    }

    // ------------------------------------------------------------------ former humans

    private static CreatureDef Zombie()
    {
        var b = new CreatureBuilder("Zombieman", RigKind.Humanoid, 56);
        var s = new Body
        {
            Skin = b.Mat(0xB08A6A, 0.16f), Torso = b.Mat(0xA8805E, 0.18f),
            Pants = b.Mat(new Mat { Color = Mat.Rgb(0x4A5630), Color2 = Mat.Rgb(0x2E3420), Pattern = Pattern.Camo, Duty = 0.55f, Var = 0.12f, Freq = 0.5f }),
            Boots = b.Mat(0x7C7E84, 0.1f), Hands = b.Mat(0x9C7A5C, 0.12f),
        };
        Skeleton(b, s);
        int mask = b.Mat(0x2C3C8E, 0.1f), red = b.Mat(0x9A2018, 0.15f), metal = b.Mat(0x2C2C30, 0.08f), scar = b.Mat(0x7A2418, 0.2f);
        // Head with a blue respirator and a red crest.
        b.Ell("head", V(0.5f, 0, 52), V(4.2f, 3.8f, 4.6f), s.Skin, 1.2f);
        b.Ell("head", V(2.2f, 0, 51.2f), V(2.8f, 3.4f, 3.0f), mask, 0.8f);
        b.Cap("head", V(4.4f, 0, 50.6f), V(5.6f, 0, 50), 1.1f, 0.9f, mask, 0.5f);
        b.Ell("head", V(-0.6f, 0, 55.4f), V(3.0f, 1.6f, 1.6f), red, 1f, 0.3f);
        Eyes(b, "head", V(3.6f, 0, 52.4f), 1.5f, 0.75f, b.Mat(0x101830, 0.05f));
        b.Ell("head", V(3.0f, 0, 54.6f), V(1.8f, 3.6f, 0.9f), s.Skin, 1f);
        b.Both(() => b.Ell("head", V(0, 3.9f, 52.2f), V(1.0f, 0.6f, 1.5f), s.Skin, 0.6f));
        // Ribs and wounds on the bare chest.
        for (int i = 0; i < 3; i++)
            b.Both(() => b.Paint("chest", b.Cap("chest", V(4.6f, 2.0f, 37.5f + i * 2.2f), V(3.8f, 6.5f, 37 + i * 2.2f), 0.45f, 0.4f, scar), scar));
        b.Paint("chest", b.Ell("chest", V(5f, -2, 42), V(1.2f, 2.0f, 1.4f), scar), red);
        // Belt and pouches
        b.Ell("pelvis", V(0.4f, 0, 32.6f), V(4.9f, 7.4f, 1.2f), metal, 0.4f);
        Gun(b, 1, metal);
        b.D.TwoHanded = true;
        return b.D;
    }

    private static CreatureDef Shotgunner()
    {
        var b = new CreatureBuilder("ShotgunGuy", RigKind.Humanoid, 56);
        var s = new Body
        {
            Skin = b.Mat(0x2E2E32, 0.12f), Torso = b.Mat(0x303034, 0.14f),
            Pants = b.Mat(new Mat { Color = Mat.Rgb(0x2C3A26), Color2 = Mat.Rgb(0x1C2418), Pattern = Pattern.Camo, Duty = 0.55f, Var = 0.12f, Freq = 0.5f }),
            Boots = b.Mat(0x1E1E20, 0.08f), Hands = b.Mat(0x262628, 0.1f), Chest = 1.08f,
        };
        Skeleton(b, s);
        int face = b.Mat(0xA07858, 0.12f), mask = b.Mat(0x30449A, 0.1f), hair = b.Mat(0xB82418, 0.2f), metal = b.Mat(0x3A3A3E, 0.08f), wood = b.Mat(0x5A3A22, 0.12f);
        b.Ell("head", V(0.5f, 0, 52), V(4.2f, 3.8f, 4.5f), face, 1.2f);
        b.Ell("head", V(2.4f, 0, 51), V(2.6f, 3.3f, 2.6f), mask, 0.8f);
        b.Box("head", V(-0.2f, 0, 56.4f), V(3.6f, 0.9f, 1.4f), 0.8f, hair, 1f, bump: 0.3f);
        // Armour plates
        b.Both(() => b.Ell("chest", V(2.6f, 4, 41.5f), V(3.0f, 3.6f, 3.6f), s.Torso, 1.2f));
        b.Box("chest", V(3.8f, 0, 35), V(1.6f, 4.5f, 2.4f), 1f, metal, 1f);
        Gun(b, 1, metal, 14, 1.3f);
        b.Box("handR", V(1.4f, -10.3f, 26), V(1.3f, 1.0f, 3.2f), 0.6f, wood, 0.3f);
        return b.D;
    }

    private static CreatureDef Chaingunner()
    {
        var b = new CreatureBuilder("Chaingunner", RigKind.Humanoid, 56);
        var s = new Body
        {
            Skin = b.Mat(0xA07A5A, 0.14f), Torso = b.Mat(0x84888E, 0.1f), Pants = b.Mat(0x6E7278, 0.1f),
            Boots = b.Mat(0x8E1C18, 0.12f), Hands = b.Mat(0x8E1C18, 0.12f), Chest = 1.15f, Arm = 2.9f, Leg = 3.9f, Shoulder = 10.5f,
        };
        Skeleton(b, s);
        int visor = b.Mat(0xE82818, 0.05f, emissive: true), dark = b.Mat(0x3A3C40, 0.08f), metal = b.Mat(0x2A2A2E, 0.06f);
        b.Box("head", V(0.6f, 0, 52), V(3.8f, 3.8f, 4.4f), 2.4f, s.Torso, 1f);
        b.Box("head", V(3.9f, 0, 52.6f), V(0.8f, 2.8f, 0.9f), 0.4f, visor, 0.3f);
        // Heavy shoulder pads and chest plate
        b.Both(() => b.Ell("upper*", V(0, 11, 47), V(4.2f, 4.0f, 3.0f), s.Torso, 1f));
        b.Box("chest", V(3.6f, 0, 40), V(2.0f, 6.6f, 4.6f), 1.6f, dark, 1f);
        b.Paint("chest", b.Box("chest", V(5.4f, 0, 41), V(0.5f, 2.2f, 1.4f), 0.4f, visor), visor);
        // Chaingun: several barrels around an axis
        float y = -11.3f;
        b.Box("handR", V(1.6f, y, 21), V(2.0f, 1.8f, 6), 0.8f, dark, 0.4f);
        for (int i = 0; i < 4; i++)
        {
            float a = i * MathF.PI / 2;
            b.Cap("handR", V(1.6f + MathF.Cos(a) * 1.1f, y + MathF.Sin(a) * 1.1f, 16), V(1.6f + MathF.Cos(a) * 1.1f, y + MathF.Sin(a) * 1.1f, 6.5f), 0.5f, 0.5f, metal, 0.1f);
        }
        b.D.Bulk = 1.1f;
        return b.D;
    }

    private static CreatureDef Officer()
    {
        var b = new CreatureBuilder("WolfensteinSS", RigKind.Humanoid, 56);
        var s = new Body
        {
            Skin = b.Mat(0xC09070, 0.1f), Torso = b.Mat(0x2C48A8, 0.1f), Pants = b.Mat(0x6E5A38, 0.12f),
            Boots = b.Mat(0x1C1C1C, 0.06f), Hands = b.Mat(0xC09070, 0.1f),
        };
        Skeleton(b, s);
        int beret = b.Mat(0xA81E18, 0.1f), metal = b.Mat(0x2A2A2E, 0.06f), belt = b.Mat(0x3A2A18, 0.1f);
        b.Ell("head", V(0.6f, 0, 52), V(4.0f, 3.6f, 4.4f), s.Skin, 1.2f);
        b.Ell("head", V(-0.2f, 0.6f, 56), V(4.2f, 4.0f, 1.4f), beret, 0.6f);
        Eyes(b, "head", V(3.9f, 0, 52.6f), 1.4f, 0.6f, b.Mat(0x1A1A1A, 0.05f));
        b.Paint("head", b.Box("head", V(4.3f, 0, 49.8f), V(0.6f, 1.4f, 0.25f), 0.2f, belt), belt);
        b.Ell("pelvis", V(0.4f, 0, 32.6f), V(4.8f, 7.3f, 1.1f), belt, 0.4f);
        Gun(b, 1, metal, 13);
        return b.D;
    }

    // ------------------------------------------------------------------ demons

    /// <summary>Imp slot: a segmented serpent-like creature standing on two coiling legs, tentacle arms, red crest.</summary>
    private static CreatureDef Serpentipede()
    {
        var b = new CreatureBuilder("Imp", RigKind.Humanoid, 56);
        int hide = b.Mat(new Mat { Color = Mat.Rgb(0x5A4232), Color2 = Mat.Rgb(0xC8A034), Pattern = Pattern.Bands, Axis = Vector3.UnitZ, Period = 3.2f, Duty = 0.32f, Var = 0.14f, Freq = 0.45f });
        int limb = b.Mat(new Mat { Color = Mat.Rgb(0x4E3828), Color2 = Mat.Rgb(0x3A281C), Pattern = Pattern.Bands, Axis = Vector3.UnitZ, Period = 2.2f, Duty = 0.25f, Var = 0.16f, Freq = 0.5f });
        var s = new Body { Skin = limb, Torso = hide, Pants = limb, Boots = limb, Hands = b.Mat(0x3E2C22, 0.14f), Feet = false, Legs = false, Arm = 1.9f, Shoulder = 8 };
        Skeleton(b, s);
        int crest = b.Mat(0xB8261C, 0.18f), eye = b.Mat(0xF0D040, 0.05f, emissive: true), dark = b.Mat(0x22160E, 0.1f);
        // Tapered, coiling legs (tentacles)
        b.Both(() =>
        {
            b.Cap("thigh*", V(0, 4.3f, 29), V(1.5f, 5.2f, 17), 3.6f, 2.8f, limb, 1.5f);
            b.Cap("shin*", V(1.5f, 5.2f, 17), V(-0.8f, 5.6f, 8), 2.8f, 2.1f, limb, 1.2f);
            b.Cap("shin*", V(-0.8f, 5.6f, 8), V(2.5f, 5.0f, 1.6f), 2.1f, 1.5f, limb, 1f);
            b.Cap("foot*", V(2.5f, 5.0f, 1.6f), V(6.5f, 4.6f, 1.2f), 1.5f, 0.6f, limb, 0.8f);
        });
        // Segmented torso: a column of rings narrowing upwards
        for (int i = 0; i < 6; i++)
        {
            float z = 31 + i * 2.6f;
            b.Ell(i < 2 ? "pelvis" : "chest", V(0.2f, 0, z), V(4.4f - i * 0.15f, 6.0f - i * 0.25f, 1.9f), hide, 1.2f, 0.25f);
        }
        // Head with crest and two glowing eyes; tentacle "beard"
        b.Ell("head", V(1, 0, 52), V(4.0f, 4.4f, 3.8f), hide, 1.5f, 0.3f);
        b.Cap("head", V(-1.5f, 0, 55.5f), V(-4.5f, 0, 57.5f), 2.6f, 0.8f, crest, 1f, 0.35f);
        b.Both(() => b.Cap("head", V(0, 3.6f, 55), V(-2.5f, 6.6f, 57.2f), 1.6f, 0.4f, crest, 0.8f, 0.3f));
        Eyes(b, "head", V(4.4f, 0, 53.2f), 1.8f, 0.9f, eye);
        b.Cut("head", b.Ell("head", V(4.8f, 0, 50.3f), V(1.2f, 2.0f, 0.5f), dark), dark, 0.4f);
        b.Both(() =>
        {
            b.Cap("head", V(3.2f, 1.6f, 49.4f), V(4.0f, 2.6f, 44.5f), 0.9f, 0.4f, hide, 0.5f);
            // Long tentacle arms with claws
            b.Cap("fore*", V(0, 8.8f, 35.5f), V(1.2f, 9.2f, 25.5f), 1.7f, 1.2f, limb, 1f);
            b.Cap("hand*", V(1.0f, 9.2f, 26), V(2.8f, 9.0f, 22.2f), 1.1f, 0.4f, dark, 0.6f);
            b.Cap("hand*", V(1.0f, 9.2f, 26), V(0.2f, 10.4f, 22.0f), 0.9f, 0.3f, dark, 0.6f);
        });
        b.D.TwoHanded = false;
        b.D.AttackBone = "handR";
        return b.D;
    }

    /// <summary>Demon slot: a fleshy pink worm shaped like a boot, with a star of jaws on top.</summary>
    private static CreatureDef FleshWorm()
    {
        var b = new CreatureBuilder("Demon", RigKind.Worm, 56);
        int flesh = b.Mat(new Mat { Color = Mat.Rgb(0xC87870), Color2 = Mat.Rgb(0x8A4440), Pattern = Pattern.Bands, Axis = Vector3.Normalize(new Vector3(0.25f, 0, 1)), Period = 5.5f, Duty = 0.16f, Var = 0.16f, Freq = 0.3f });
        int dark = b.Mat(0x6A1A16, 0.2f), vein = b.Mat(0x9A3A36, 0.18f), tooth = b.Mat(0xE0D0B0, 0.06f), lip = b.Mat(0xB05A54, 0.14f);
        b.Bone("base", null, 0, 0, 6);
        b.Bone("mid", "base", -1, 0, 20);
        b.Bone("top", "mid", 0, 0, 34);
        for (int i = 0; i < 5; i++) b.Bone("petal" + i, "top", 0, 0, 46);
        b.Both(() => b.Bone("tent*", "top", 1, 7, 42));
        // The "boot": a broad foot pad and the curving tube
        b.Ell("base", V(4, 0, 6), V(13, 9.5f, 6.5f), flesh, 3f, 0.6f);
        b.Ell("base", V(12, 0, 4), V(6, 7.5f, 4), flesh, 3f, 0.5f);
        b.Cap("mid", V(-1, 0, 12), V(-0.5f, 0, 32), 9.5f, 8f, flesh, 3f, 0.7f);
        b.Cap("top", V(-0.5f, 0, 32), V(1, 0, 44), 8f, 8.6f, flesh, 3f, 0.6f);
        b.Cut("top", b.Ell("top", V(1, 0, 47.5f), V(5.5f, 5.5f, 4f), dark), dark, 1.2f);
        // Veins
        for (int i = 0; i < 4; i++)
        {
            float a = i * 1.57f + 0.4f;
            b.Paint("mid", b.Cap("mid", V(MathF.Cos(a) * 9.5f - 1, MathF.Sin(a) * 9.5f, 14), V(MathF.Cos(a + 0.4f) * 8.5f - 0.5f, MathF.Sin(a + 0.4f) * 8.5f, 30), 0.7f, 0.5f, vein), vein);
        }
        // Jaw petals: five toothed flaps around the mouth
        for (int i = 0; i < 5; i++)
        {
            float a = i * MathF.Tau / 5;
            var dir = V(MathF.Cos(a), MathF.Sin(a), 0);
            string bn = "petal" + i;
            b.Ell(bn, V(1, 0, 46) + dir * 6.2f + V(0, 0, 2.4f), V(4.6f, 4.0f, 1.8f), lip, 1f, 0.3f, Quaternion.CreateFromAxisAngle(V(-dir.Y, dir.X, 0), 0.7f));
            b.Cap(bn, V(1, 0, 46) + dir * 4.2f + V(0, 0, 2.6f), V(1, 0, 46) + dir * 2.6f + V(0, 0, 4.4f), 0.6f, 0.2f, tooth, 0.2f);
            b.Cap(bn, V(1, 0, 46) + dir * 6.2f + V(0, 0, 2.2f), V(1, 0, 46) + dir * 4.6f + V(0, 0, 4.6f), 0.55f, 0.2f, tooth, 0.2f);
        }
        b.Both(() =>
        {
            b.Cap("tent*", V(1, 7, 42), V(4, 11, 36), 1.6f, 1.1f, flesh, 1f);
            b.Cap("tent*", V(4, 11, 36), V(7, 12, 30), 1.1f, 0.5f, vein, 0.8f);
        });
        return b.D;
    }

    /// <summary>Cacodemon slot: a floating armoured trilobite with a single eye, side horns and red tentacles.</summary>
    private static CreatureDef Trilobite()
    {
        var b = new CreatureBuilder("Cacodemon", RigKind.Floater, 56);
        int shell = b.Mat(new Mat { Color = Mat.Rgb(0x8A6038), Color2 = Mat.Rgb(0x4A3020), Pattern = Pattern.Bands, Axis = Vector3.UnitX, Period = 4.2f, Duty = 0.2f, Var = 0.14f });
        int belly = b.Mat(0x5A3A26, 0.16f), horn = b.Mat(0x2A3C9A, 0.12f), tent = b.Mat(0xB83A34, 0.16f), eye = b.Mat(0xF0D838, 0.04f, emissive: true),
            pupil = b.Mat(0x3A1A08, 0.05f), mouth = b.Mat(0x3A0A08, 0.1f), tooth = b.Mat(0xE2D4B4, 0.05f), face = b.Mat(0xC89070, 0.14f);
        b.Bone("body", null, 0, 0, 30);
        b.Bone("jaw", "body", 6, 0, 26);
        for (int i = 0; i < 6; i++) { b.Bone("tent" + i, "body", 0, 0, 22); b.Bone("tip" + i, "tent" + i, 0, 0, 12); }
        // Shell: wide flattened oval, ridged segments across
        b.Ell("body", V(-1, 0, 33), V(22, 26, 12), shell, 3f, 0.4f);
        b.Ell("body", V(-2, 0, 24), V(19, 22, 9), belly, 3f, 0.5f);
        b.Cap("body", V(-18, 0, 38), V(14, 0, 40), 3.5f, 3.5f, shell, 2f);
        // The face at the front: a fleshy plate, the eye and the mouth
        b.Ell("body", V(14, 0, 30), V(8, 14, 9), face, 2.5f, 0.3f);
        b.Sph("body", V(19.5f, 0, 32.5f), 4.4f, eye, 0.8f);
        b.Paint("body", b.Ell("body", V(23.4f, 0, 32.5f), V(1.2f, 1.0f, 2.6f), pupil), pupil);
        b.Cut("body", b.Ell("body", V(19, 0, 25), V(5, 9, 3), mouth), mouth, 1f);
        b.Ell("jaw", V(15, 0, 22.5f), V(6, 10, 3), face, 1.5f, 0.3f);
        for (int i = -3; i <= 3; i++)
        {
            b.Cap("body", V(20.3f, i * 2.2f, 27.5f), V(20.6f, i * 2.2f, 25.5f), 0.7f, 0.2f, tooth, 0.2f);
            b.Cap("jaw", V(19.6f, i * 2.2f + 1.1f, 23.4f), V(19.9f, i * 2.2f + 1.1f, 25.4f), 0.6f, 0.2f, tooth, 0.2f);
        }
        // Blue side horns sweeping back
        b.Both(() =>
        {
            b.Cap("body", V(2, 22, 34), V(-6, 31, 38), 4f, 2.6f, horn, 2f);
            b.Cap("body", V(-6, 31, 38), V(-16, 33, 33), 2.6f, 0.8f, horn, 1.5f);
        });
        for (int i = 0; i < 6; i++)
        {
            float a = (i + 0.5f) * MathF.Tau / 6;
            var c = V(MathF.Cos(a) * 10 - 2, MathF.Sin(a) * 12, 0);
            b.Cap("tent" + i, c + V(0, 0, 22), c * 1.1f + V(0, 0, 12), 2.2f, 1.5f, tent, 1.2f);
            b.Cap("tip" + i, c * 1.1f + V(0, 0, 12), c * 1.05f + V(2, 0, 3), 1.5f, 0.5f, tent, 1f);
        }
        return b.D;
    }

    /// <summary>Lost soul slot: a fleshy orb with a burning core.</summary>
    private static CreatureDef Deadflare()
    {
        var b = new CreatureBuilder("LostSoul", RigKind.Orb, 56);
        int flesh = b.Mat(0xD0A080, 0.18f, 0.35f), vein = b.Mat(0xA05038, 0.2f), core = b.Mat(0xFFB030, 0.08f, emissive: true), hot = b.Mat(0xFFF0A0, 0.04f, emissive: true);
        b.Bone("body", null, 0, 0, 30);
        b.Both(() => b.Bone("leg*", "body", -2, 6, 20));
        b.Sph("body", V(0, 0, 30), 11.5f, flesh, 1f, 0.8f);
        b.Cut("body", b.Sph("body", V(9.5f, 0, 30), 5.6f, core), core, 1.5f);
        b.Sph("body", V(6.5f, 0, 30), 4.2f, core, 1f);
        b.Sph("body", V(8.2f, 0, 30), 1.8f, hot, 0.5f);
        for (int i = 0; i < 6; i++)
        {
            float a = i * 1.05f;
            b.Paint("body", b.Cap("body", V(-10, MathF.Cos(a) * 3, 30 + MathF.Sin(a) * 3), V(MathF.Cos(a) * 3, MathF.Cos(a) * 11.5f, 30 + MathF.Sin(a) * 11.5f), 0.8f, 0.5f, vein), vein);
        }
        b.Both(() => b.Cap("leg*", V(-2, 6, 20), V(-1, 8, 12), 1.8f, 0.6f, flesh, 1.5f));
        return b.D;
    }

    /// <summary>Baron / knight slot: a big armoured humanoid with a long skull-like helm.</summary>
    private static CreatureDef PainLord(string name, uint trim)
    {
        var b = new CreatureBuilder(name, RigKind.Humanoid, 64);
        int armor = b.Mat(0xB4B8BE, 0.08f), tr = b.Mat(trim, 0.14f), dark = b.Mat(0x40444A, 0.08f), claw = b.Mat(0xE0C040, 0.06f), eye = b.Mat(0x30E040, 0.04f, emissive: true);
        var s = new Body { K = 64f / 56, Skin = armor, Torso = armor, Pants = armor, Boots = dark, Hands = armor, Chest = 1.25f, Arm = 3.3f, Leg = 4.2f, Shoulder = 10.5f };
        Skeleton(b, s);
        float k = 64f / 56;
        // Helm: elongated skull shape with a crest
        b.Ell("head", V(1.5f, 0, 52) * k, V(5.4f, 3.8f, 4.4f) * k, armor, 1.5f);
        b.Cap("head", V(-1, 0, 55) * k, V(4.5f, 0, 50) * k, 2.2f * k, 1.4f * k, armor, 1.2f);
        Eyes(b, "head", V(4.6f, 0, 52.4f) * k, 1.6f * k, 0.6f * k, eye);
        b.Cut("head", b.Box("head", V(6.2f, 0, 49.2f) * k, V(1.2f, 1.6f, 0.5f) * k, 0.3f, dark), dark, 0.4f);
        // Trim colour: shoulder guards, thighs and arm plates
        b.Both(() =>
        {
            b.Ell("upper*", V(0, 11.6f, 46.5f) * k, V(4.6f, 4.2f, 3.4f) * k, tr, 1.2f);
            b.Ell("thigh*", V(1.2f, 4.6f, 23) * k, V(3.4f, 3.2f, 5) * k, tr, 1f);
            b.Ell("fore*", V(0.8f, 11.3f, 31) * k, V(2.8f, 2.6f, 4) * k, tr, 1f);
            for (int c = -1; c <= 1; c++)
                b.Cap("hand*", V(1.2f, 11.3f + c * 0.9f, 24) * k, V(3.0f, 11.3f + c * 1.2f, 21.2f) * k, 0.55f * k, 0.15f * k, claw, 0.3f);
            b.Cap("foot*", V(4.5f, 4.3f, 1.6f) * k, V(7.2f, 4.3f, 0.8f) * k, 0.8f * k, 0.25f * k, claw, 0.3f);
        });
        b.Box("chest", V(4.6f, 0, 39.5f) * k, V(1.6f, 4.6f, 4.0f) * k, 1.6f * k, tr, 1.2f);
        b.Ell("chest", V(-3, 0, 42) * k, V(3.6f, 7, 5) * k, armor, 2f, 0.2f);
        b.D.TwoHanded = false;
        b.D.Bulk = 1.25f;
        return b.D;
    }

    /// <summary>Pain elemental slot: a round brown body that is mostly a toothed mouth, red horns, grey limbs.</summary>
    private static CreatureDef Matribite()
    {
        var b = new CreatureBuilder("PainElemental", RigKind.Floater, 56);
        int hide = b.Mat(0x7A5434, 0.16f, 0.4f), inside = b.Mat(0x5A0C0A, 0.14f), tooth = b.Mat(0xE4D6B4, 0.06f), horn = b.Mat(0xB02A24, 0.16f), limb = b.Mat(0x6E7074, 0.1f), eye = b.Mat(0xF0C030, 0.05f, emissive: true);
        b.Bone("body", null, 0, 0, 30);
        b.Bone("jaw", "body", 8, 0, 26);
        for (int i = 0; i < 4; i++) { b.Bone("tent" + i, "body", 0, 0, 20); b.Bone("tip" + i, "tent" + i, 0, 0, 10); }
        b.Ell("body", V(0, 0, 32), V(19, 22, 17), hide, 3f, 0.8f);
        b.Cut("body", b.Ell("body", V(14, 0, 29), V(9, 15, 7), inside), inside, 2f);
        b.Ell("jaw", V(10, 0, 22), V(10, 15, 5), hide, 2f, 0.5f);
        for (int i = -4; i <= 4; i++)
        {
            float y = i * 2.8f;
            float x = 19f - 0.08f * y * y;
            b.Cap("body", V(x - 1, y, 34.5f), V(x - 0.5f, y, 30.5f), 1.0f, 0.2f, tooth, 0.2f);
            b.Cap("jaw", V(x - 2.5f, y + 1.4f, 24.2f), V(x - 2, y + 1.4f, 28), 0.9f, 0.2f, tooth, 0.2f);
        }
        Eyes(b, "body", V(15.5f, 0, 41), 6.5f, 1.4f, eye);
        b.Both(() =>
        {
            b.Cap("body", V(-2, 12, 44), V(-6, 17, 54), 4, 2.2f, horn, 2f);
            b.Cap("body", V(-6, 17, 54), V(-13, 15, 58), 2.2f, 0.5f, horn, 1.5f);
        });
        for (int i = 0; i < 4; i++)
        {
            float a = (i + 0.5f) * MathF.Tau / 4;
            var c = V(MathF.Cos(a) * 9, MathF.Sin(a) * 10, 0);
            b.Cap("tent" + i, c + V(0, 0, 20), c * 1.2f + V(0, 0, 10), 2.4f, 1.6f, limb, 1.5f);
            b.Cap("tip" + i, c * 1.2f + V(0, 0, 10), c * 1.1f + V(1, 0, 2), 1.6f, 0.5f, limb, 1f);
        }
        return b.D;
    }

    private static CreatureDef Revenant()
    {
        var b = new CreatureBuilder("Revenant", RigKind.Humanoid, 64);
        int armor = b.Mat(new Mat { Color = Mat.Rgb(0x4E6A3E), Color2 = Mat.Rgb(0x2E4024), Pattern = Pattern.Scales, Axis = Vector3.UnitZ, Period = 2.6f, Var = 0.12f });
        int flesh = b.Mat(0xD8A070, 0.14f), red = b.Mat(0xE02818, 0.06f, emissive: true), dark = b.Mat(0x2A3420, 0.1f);
        var s = new Body { K = 64f / 56, Skin = armor, Torso = armor, Pants = flesh, Boots = flesh, Hands = flesh, Feet = false, Legs = false, Chest = 1.15f, Arm = 3.0f };
        Skeleton(b, s);
        float k = 64f / 56;
        b.Ell("head", V(0.8f, 0, 52) * k, V(4.0f, 4.2f, 4.0f) * k, armor, 1.5f);
        b.Sph("head", V(4.2f, 0, 52.5f) * k, 1.4f * k, red, 0.5f);
        b.Paint("chest", b.Sph("chest", V(5.2f, 0, 41) * k, 1.6f * k, red), red);
        b.Both(() =>
        {
            b.Box("upper*", V(-2.5f, 11, 47) * k, V(2, 2, 2.4f) * k, 0.6f * k, dark, 1f);   // shoulder launchers
            b.Cap("upper*", V(-2.5f, 11, 48.5f) * k, V(-1.5f, 11, 52) * k, 0.9f * k, 0.9f * k, dark, 0.3f);
            // S-shaped flesh tentacles as legs
            b.Cap("thigh*", V(0, 4.3f, 29) * k, V(-2.5f, 5.5f, 21) * k, 3.2f * k, 2.6f * k, flesh, 1.5f);
            b.Cap("thigh*", V(-2.5f, 5.5f, 21) * k, V(1.5f, 5.5f, 16) * k, 2.6f * k, 2.4f * k, flesh, 1.2f);
            b.Cap("shin*", V(1.5f, 5.5f, 16) * k, V(-1.5f, 5.2f, 8) * k, 2.4f * k, 2.0f * k, flesh, 1.2f);
            b.Cap("foot*", V(-1.5f, 5.2f, 8) * k, V(2.5f, 4.8f, 2) * k, 2.0f * k, 1.2f * k, flesh, 1f);
            b.Cap("foot*", V(2.5f, 4.8f, 2) * k, V(6.5f, 4.6f, 1.2f) * k, 1.2f * k, 0.5f * k, flesh, 0.8f);
        });
        b.D.TwoHanded = false;
        return b.D;
    }

    private static CreatureDef Mancubus()
    {
        var b = new CreatureBuilder("Mancubus", RigKind.Blob, 64);
        int flesh = b.Mat(0xB07A4E, 0.14f, 0.3f), fold = b.Mat(0x7A4E30, 0.16f), inside = b.Mat(0x6A0E0A, 0.12f), tooth = b.Mat(0xE6E0D0, 0.04f),
            metal = b.Mat(0x2A2A2E, 0.06f), rim = b.Mat(0x55565A, 0.08f);
        b.Bone("body", null, 0, 0, 14);
        b.Bone("jaw", "body", 12, 0, 22);
        b.Both(() => b.Bone("gun*", "body", -4, 16, 46));
        // A wide fleshy mound
        b.Ell("body", V(0, 0, 22), V(28, 34, 22), flesh, 4f, 0.9f);
        b.Ell("body", V(-2, 0, 42), V(18, 22, 14), flesh, 4f, 0.8f);
        for (int i = 0; i < 3; i++) b.Paint("body", b.Ell("body", V(6 - i * 4, 0, 14 + i * 9), V(28.6f - i * 3, 34.5f - i * 4, 0.9f), fold), fold);
        b.Cut("body", b.Ell("body", V(22, 0, 30), V(7, 9, 5), inside), inside, 1.5f);
        b.Ell("jaw", V(20, 0, 22), V(7, 10, 3), flesh, 2f, 0.4f);
        for (int i = -3; i <= 3; i++)
        {
            b.Cap("body", V(27, i * 2.4f, 34), V(27.5f, i * 2.4f, 31.5f), 0.9f, 0.25f, tooth, 0.2f);
            b.Cap("jaw", V(25.2f, i * 2.4f + 1.2f, 24.6f), V(25.6f, i * 2.4f + 1.2f, 27.5f), 0.8f, 0.25f, tooth, 0.2f);
        }
        // Two cannons on the shoulders
        b.Both(() =>
        {
            b.Box("gun*", V(-4, 18, 52), V(5, 4.2f, 4.2f), 1.5f, metal, 1f, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -0.35f));
            b.Cap("gun*", V(2, 18.5f, 54.5f), V(8, 19, 56.5f), 2.6f, 2.6f, rim, 0.4f);
            b.Cut("gun*", b.Cap("gun*", V(6, 19, 55.8f), V(10, 19, 57), 1.6f, 1.6f, metal), metal, 0.3f);
        });
        b.D.Bulk = 1.6f;
        return b.D;
    }

    private static CreatureDef Arachnotron()
    {
        var b = new CreatureBuilder("Arachnotron", RigKind.Spider, 64);
        int brain = b.Mat(0x9A7050, 0.18f, 0.6f), crest = b.Mat(0xB82A22, 0.14f), eye = b.Mat(0x40E040, 0.04f, emissive: true), metal = b.Mat(0x7A7C80, 0.1f),
            dark = b.Mat(0x34363A, 0.08f), plasma = b.Mat(0x40A0FF, 0.05f, emissive: true);
        b.Bone("body", null, 0, 0, 30);
        for (int i = 0; i < 4; i++)
        {
            int side = i < 2 ? 1 : -1;
            float fx = i % 2 == 0 ? 10 : -10;
            b.Bone("hip" + i, "body", fx, 14 * side, 26);
            b.Bone("knee" + i, "hip" + i, fx * 1.6f, 34 * side, 34);
        }
        b.Ell("body", V(-2, 0, 34), V(20, 17, 14), brain, 3f, 1.1f);
        b.Ell("body", V(10, 0, 27), V(10, 12, 9), dark, 2f);
        b.Cap("body", V(2, 0, 47), V(-14, 0, 46), 3.5f, 2.5f, crest, 2f, 0.4f);
        b.Cap("body", V(2, 0, 47), V(9, 0, 40), 3.5f, 2.6f, crest, 2f, 0.4f);
        Eyes(b, "body", V(18.5f, 0, 30), 3.5f, 1.6f, eye);
        b.Box("body", V(21, 0, 22), V(6, 2.8f, 2.4f), 1f, metal, 1f);
        b.Sph("body", V(27, 0, 22), 1.8f, plasma, 0.4f);
        for (int i = 0; i < 4; i++)
        {
            int side = i < 2 ? 1 : -1;
            float fx = i % 2 == 0 ? 10 : -10;
            b.Sph("hip" + i, V(fx, 14 * side, 26), 3.6f, dark, 1f);
            b.Cap("hip" + i, V(fx, 14 * side, 26), V(fx * 1.6f, 34 * side, 34), 2.4f, 1.8f, metal, 1f);
            b.Sph("knee" + i, V(fx * 1.6f, 34 * side, 34), 2.4f, dark, 0.8f);
            b.Cap("knee" + i, V(fx * 1.6f, 34 * side, 34), V(fx * 1.9f, 42 * side, 1.5f), 1.8f, 0.8f, metal, 0.8f);
        }
        return b.D;
    }

    /// <summary>Arch-vile slot: a tall gaunt figure with a white orb for a head.</summary>
    private static CreatureDef Necromancer()
    {
        var b = new CreatureBuilder("Archvile", RigKind.Humanoid, 56);
        int skin = b.Mat(0x8E6A4C, 0.16f), orb = b.Mat(0xD8D8E0, 0.06f), rim = b.Mat(0xA02820, 0.14f), dark = b.Mat(0x3A2A1E, 0.12f);
        var s = new Body { K = 1.14f, Skin = skin, Torso = skin, Pants = skin, Boots = dark, Hands = skin, Chest = 0.8f, Belly = 0.7f, Arm = 1.8f, Leg = 2.4f, Shoulder = 8.5f, Feet = false };
        Skeleton(b, s);
        float k = 1.14f;
        b.Sph("head", V(0.5f, 0, 52) * k, 4.4f * k, orb, 1f);
        b.Paint("head", b.Ell("head", V(-2.6f, 0, 52) * k, V(2.2f, 5f, 5f) * k, rim), rim);
        b.Sph("head", V(1.8f, 0, 52.4f) * k, 3.8f * k, orb, 0.5f);
        b.Both(() =>
        {
            b.Cap("foot*", V(0, 4.3f, 4.5f) * k, V(5, 4.3f, 0.8f) * k, 1.5f * k, 0.5f * k, skin, 1f);
            b.Cap("hand*", V(0.4f, 9.3f, 25) * k, V(1.6f, 9.0f, 20.5f) * k, 0.6f * k, 0.2f * k, dark, 0.4f);
            b.Cap("hand*", V(0.4f, 9.3f, 25) * k, V(-0.6f, 9.6f, 20.5f) * k, 0.55f * k, 0.2f * k, dark, 0.4f);
        });
        for (int i = 0; i < 4; i++) b.Paint("chest", b.Cap("chest", V(3.5f, -4, 36 + i * 2) * k, V(3.5f, 4, 36 + i * 2) * k, 0.35f * k, 0.35f * k, dark), dark);
        b.D.TwoHanded = false;
        b.D.Stride = 1.2f;
        return b.D;
    }

    private static CreatureDef Cyberdemon()
    {
        var b = new CreatureBuilder("Cyberdemon", RigKind.Humanoid, 110);
        float k = 110f / 56;
        int hide = b.Mat(new Mat { Color = Mat.Rgb(0x3C4C30), Color2 = Mat.Rgb(0x243020), Pattern = Pattern.Scales, Axis = Vector3.UnitZ, Period = 3.4f, Var = 0.14f });
        int bone = b.Mat(0xB8B090, 0.1f), red = b.Mat(0xE03820, 0.06f, emissive: true), metal = b.Mat(0x4A4C50, 0.08f), dark = b.Mat(0x1E2618, 0.1f);
        var s = new Body { K = k, Skin = hide, Torso = hide, Pants = hide, Boots = dark, Hands = hide, Chest = 1.3f, Arm = 3.0f, Leg = 4.0f, Shoulder = 10.5f };
        Skeleton(b, s);
        b.Ell("head", V(1.5f, 0, 52) * k, V(4.6f, 3.6f, 4.0f) * k, hide, 1.5f);
        b.Paint("head", b.Ell("head", V(5.4f, 0, 52) * k, V(1.2f, 2.2f, 1.6f) * k, red), red);
        b.Both(() =>
        {
            b.Cap("head", V(2, 2.6f, 50) * k, V(6.5f, 3.2f, 47.5f) * k, 0.9f * k, 0.3f * k, bone, 0.6f);     // mandibles
            b.Cap("head", V(-1, 3, 55) * k, V(-5, 5, 60) * k, 1.1f * k, 0.3f * k, bone, 0.8f);          // horns
            for (int i = 0; i < 3; i++)
                b.Cap("chest", V(-4.5f, 2 + i * 2.2f, 40 + i * 2) * k, V(-8, 2.5f + i * 2.5f, 43 + i * 2.5f) * k, 0.9f * k, 0.2f * k, bone, 0.5f);   // back spikes
        });
        // Rocket arm (right): a heavy launcher instead of a forearm
        b.Box("foreR", V(0.6f, -11.3f, 30) * k, V(2.6f, 2.4f, 5) * k, 1.2f * k, metal, 1f);
        b.Cap("handR", V(0.8f, -11.3f, 26) * k, V(0.8f, -11.3f, 22) * k, 1.6f * k, 1.6f * k, metal, 0.5f);
        b.Cut("handR", b.Cap("handR", V(0.8f, -11.3f, 23.5f) * k, V(0.8f, -11.3f, 20.5f) * k, 1.0f * k, 1.0f * k, dark), dark, 0.3f);
        b.Bone("tail", "pelvis", -4 * k, 0, 27 * k);
        b.Cap("tail", V(-4, 0, 27) * k, V(-12, 0, 18) * k, 2.4f * k, 1.4f * k, hide, 1.5f);
        b.Cap("tail", V(-12, 0, 18) * k, V(-16, 0, 8) * k, 1.4f * k, 0.4f * k, hide, 1f);
        b.D.TwoHanded = false;
        b.D.Bulk = 1.4f;
        return b.D;
    }

    private static CreatureDef Mastermind()
    {
        var b = new CreatureBuilder("SpiderMastermind", RigKind.Spider, 100);
        int shell = b.Mat(0x5A4E40, 0.12f), brain = b.Mat(0xB08A6A, 0.18f, 0.5f), leg = b.Mat(0x2E3A26, 0.12f), metal = b.Mat(0x6E6E72, 0.08f),
            vent = b.Mat(0xFF8A20, 0.08f, emissive: true), dark = b.Mat(0x26262A, 0.06f);
        b.Bone("body", null, 0, 0, 55);
        for (int i = 0; i < 4; i++)
        {
            int side = i < 2 ? 1 : -1;
            float fx = i % 2 == 0 ? 34 : -34;
            b.Bone("hip" + i, "body", fx, 50 * side, 50);
            b.Bone("knee" + i, "hip" + i, fx * 1.7f, 100 * side, 72);
        }
        b.Ell("body", V(0, 0, 52), V(56, 48, 15), shell, 4f, 0.6f);
        b.Box("body", V(0, 0, 44), V(42, 36, 6), 4, metal, 3f);
        b.Ell("body", V(-6, 0, 70), V(34, 30, 18), brain, 5f, 1.4f);
        b.Box("body", V(46, 0, 44), V(14, 10, 7), 3, metal, 2f);
        for (int i = -2; i <= 2; i++) b.Cap("body", V(58, i * 3.2f, 44), V(76, i * 3.2f, 44), 1.4f, 1.4f, dark, 0.4f);
        b.Both(() => b.Paint("body", b.Ell("body", V(30, 40, 46), V(10, 4, 4), vent), vent));
        for (int i = 0; i < 4; i++)
        {
            int side = i < 2 ? 1 : -1;
            float fx = i % 2 == 0 ? 34 : -34;
            b.Sph("hip" + i, V(fx, 50 * side, 50), 9, dark, 2f);
            b.Cap("hip" + i, V(fx, 50 * side, 50), V(fx * 1.7f, 100 * side, 72), 7, 5.5f, leg, 2f);
            b.Sph("knee" + i, V(fx * 1.7f, 100 * side, 72), 6, dark, 1.5f);
            b.Cap("knee" + i, V(fx * 1.7f, 100 * side, 72), V(fx * 2.0f, 118 * side, 2), 5.5f, 2.2f, leg, 1.5f);
        }
        b.D.Bulk = 2.5f;
        return b.D;
    }
}
