using System.Diagnostics;
using System.Numerics;
using Domecek.Game;
using Domecek.Graphics;
using Domecek.Voxel;
using Domecek.Wad;

namespace Domecek.Headless;

/// <summary>Procedural creatures, their animation, and items/decorations voxelised from sprites.</summary>
internal static class ModelTests
{
    public static void Run(WadFile wad, Action<bool, string, string> check, string outDir)
    {
        var s = new GameSession(wad, 1);
        var pal = s.Palette.Rgba[0];
        Creatures(check);
        Animation(check, s);
        SpriteModelsTest(check, s, pal);
    }

    private static void Creatures(Action<bool, string, string> check)
    {
        // Every monster type of both games has a design, and every design builds into a sensible solid.
        var monsters = ThingDefs.ByEdNum.Values.Where(i => i.Flags.HasFlag(MF.CountKill)).Select(i => i.Name).Distinct().ToList();
        var missing = monsters.Where(n => !Bestiary.Has(n)).ToList();
        check(missing.All(n => n is "CommanderKeen" or "BossBrain"), "every monster has a 3D design", missing.Count == 0 ? $"{monsters.Count} types" : $"without: {string.Join(", ", missing)}");

        var sw = Stopwatch.StartNew();
        int bad = 0, deadBad = 0; string detail = "", deadDetail = "";
        long faces0 = 0;
        foreach (var name in Bestiary.Names)
        {
            var def = Bestiary.Get(name);
            var m = CreatureModel.Build(def);
            faces0 += m.Faces(0);
            // Height of the rest pose matches the game's height (feet on the floor, head near the top).
            var pose = new Pose(def.Bones.Count);
            CreatureAnim.Apply(def, pose, new AnimInput { Cat = AnimCat.Idle });
            var (lo, hi) = Extent(m, pose, 1);
            float h = hi.Y - lo.Y;
            // Floating creatures hover above their base like the original sprites.
            bool ok = def.Rig == RigKind.Orb ? lo.Y > 0 && hi.Y < def.Height * 1.2f
                : lo.Y > -2.5f && lo.Y < 4 && h > def.Height * 0.75f && h < def.Height * 1.35f;
            // Coarser levels have far fewer faces.
            ok &= m.Faces(1) < m.Faces(0) / 4 && m.Faces(2) < m.Faces(1) / 4;
            if (!ok) { bad++; detail += $"{name}: feet {lo.Y:0.0}, height {h:0.0}/{def.Height}, faces {m.Faces(0)}/{m.Faces(1)}/{m.Faces(2)}; "; }
            // Corpses lie on the floor, not in it.
            CreatureAnim.Apply(def, pose, new AnimInput { Cat = AnimCat.Death, Phase = 1, Seed = 8 });
            var (dlo, dhi) = Extent(m, pose, 1);
            if (dlo.Y < -5 || dhi.Y > def.Height * 0.8f)
            {
                string hiBone = "", loBone = ""; float hy = -1e9f, ly = 1e9f;
                for (int bb = 0; bb < def.Bones.Count; bb++)
                {
                    if (m.Lods[1][bb] == null) continue;
                    var one = new CreatureModel { Def = def, Lods = new[] { m.Lods[0], m.Lods[1].Select((x, i) => i == bb ? x : null).ToArray() } };
                    var (l3, h3) = Extent(one, pose, 1, 1);
                    if (h3.Y > hy) { hy = h3.Y; hiBone = def.Bones[bb].Name; }
                    if (l3.Y < ly) { ly = l3.Y; loBone = def.Bones[bb].Name; }
                }
                deadBad++; deadDetail += $"{name}: {dlo.Y:0.0} ({loBone}) … {dhi.Y:0.0} ({hiBone}); ";
            }
        }
        check(deadBad == 0, "every corpse lies on the floor", deadBad == 0 ? "18 death poses" : deadDetail);
        check(bad == 0, "creature models stand on the floor at their game height, with coarser LODs", bad == 0 ? $"{Bestiary.Names.Count()} designs, {faces0 / 1000}k faces at 0.5 cm, {sw.Elapsed.TotalSeconds:0.0} s" : detail);
    }

    /// <summary>World-space bounds (render space) of a posed model's faces (every n-th face).</summary>
    private static (Vector3 lo, Vector3 hi) Extent(CreatureModel m, Pose pose, int lod, int step = 3)
    {
        var lo = new Vector3(1e9f); var hi = new Vector3(-1e9f);
        var mesh = m.Lods[lod];
        for (int b = 0; b < mesh.Length; b++)
        {
            var part = mesh[b];
            if (part == null) continue;
            float c = part.Cell;
            for (int f = 0; f < part.Faces.Count; f += step)
            {
                var local = part.Origin + new Vector3(part.Faces.X(f) * c, part.Faces.Z(f) * c, -(part.Faces.Y(f) * c));
                var w = Vector3.Transform(local, pose.World[b]);
                lo = Vector3.Min(lo, w); hi = Vector3.Max(hi, w);
            }
        }
        return (lo, hi);
    }

    private static void Animation(Action<bool, string, string> check, GameSession s)
    {
        // Walking moves the feet; dying ends lying on the floor; gibs end scattered and low.
        var def = Bestiary.Get("Zombieman");
        var m = CreatureModel.Build(def, 2);
        var pose = new Pose(def.Bones.Count);
        int foot = def.B("footL");
        CreatureAnim.Apply(def, pose, new AnimInput { Cat = AnimCat.Walk, Phase = 0.25f });
        var a = pose.World[foot].Translation;
        CreatureAnim.Apply(def, pose, new AnimInput { Cat = AnimCat.Walk, Phase = 0.75f });
        var b = pose.World[foot].Translation;
        check(Vector3.Distance(a, b) > 6, "walk cycle swings the legs", $"left foot moves {Vector3.Distance(a, b):0.0} units over half a cycle");

        CreatureAnim.Apply(def, pose, new AnimInput { Cat = AnimCat.Death, Phase = 1 });
        var (lo, hi) = Extent(m, pose, 1);
        string lowest = "";
        float lowY = 1e9f;
        for (int bb = 0; bb < def.Bones.Count; bb++)
        {
            var single = new CreatureModel { Def = def, Lods = new[] { m.Lods[0], m.Lods[1].Select((x, i) => i == bb ? x : null).ToArray() } };
            if (single.Lods[1][bb] == null) continue;
            var (l2, _) = Extent(single, pose, 1, 1);
            if (l2.Y < lowY) { lowY = l2.Y; lowest = def.Bones[bb].Name; }
        }
        check(hi.Y < 20 && lo.Y > -4, "death ends lying on the floor", $"corpse spans height {lo.Y:0.0} … {hi.Y:0.0} (lowest: {lowest})");

        CreatureAnim.Apply(def, pose, new AnimInput { Cat = AnimCat.XDeath, Phase = 1, Seed = 3 });
        (lo, hi) = Extent(m, pose, 1);
        check(hi.Y < 22 && (hi.X - lo.X) + (hi.Z - lo.Z) > 30, "gibs scatter and come to rest", $"pieces within height {hi.Y:0.0}, spread {(hi.X - lo.X):0} × {(hi.Z - lo.Z):0}");

        // States of the real game map to the right animation.
        var w = s.World ?? Start(s);
        var zombie = w.Mobjs.FirstOrDefault(mo => mo.Info.Name == "Zombieman") ?? w.Mobjs.First(mo => mo.Info.Flags.HasFlag(MF.CountKill));
        var cats = new List<AnimCat>();
        foreach (var st in new[] { zombie.Info.Spawn, zombie.Info.See, zombie.Info.Missile ?? zombie.Info.Melee, zombie.Info.Pain, zombie.Info.Death })
        {
            zombie.State = st; zombie.Tics = st.Tics;
            cats.Add(StateClassifier.Classify(zombie, 0, 0).Cat);
        }
        var expect = new[] { AnimCat.Idle, AnimCat.Walk, zombie.Info.Missile != null ? AnimCat.Attack : AnimCat.Melee, AnimCat.Pain, AnimCat.Death };
        check(cats.SequenceEqual(expect), "game states map to animations", string.Join(", ", cats));
    }

    private static World Start(GameSession s)
    {
        s.NewGame(s.Episodes[0], Skill.Medium);
        return s.World;
    }

    private static void SpriteModelsTest(Action<bool, string, string> check, GameSession s, uint[] pal)
    {
        // Every pickup and decoration of the first map builds; round ones are turned, weapons lie flat.
        var w = s.World ?? Start(s);
        var seen = new HashSet<string>();
        int built = 0, failed = 0, lathe = 0, flat = 0, relief = 0;
        string fails = "";
        foreach (var mo in w.Mobjs)
        {
            if (mo.State == null || mo.Info.Flags.HasFlag(MF.CountKill) || mo.Info.Flags.HasFlag(MF.Missile) || mo == w.Player.Mo) continue;
            string key = mo.State.Sprite + mo.State.Frame;
            if (!seen.Add(key)) continue;
            var fr = s.Sprites.GetFrame(mo.State.Sprite, mo.State.Frame);
            if (fr == null) continue;
            bool solid = mo.Info.Flags.HasFlag(MF.Solid) && !mo.Info.Flags.HasFlag(MF.Shootable);
            var m = SpriteModels.Build(fr, mo.State.Sprite, pal, solid, mo.State.Bright, false);
            if (m == null || m.Lods[0].Faces.Count == 0) { failed++; fails += key + " "; continue; }
            built++;
            if (m.Kind == SpriteShape.Lathe) lathe++; else if (m.Kind == SpriteShape.Flat) flat++; else relief++;
        }
        check(failed == 0 && built > 5, "items and decorations become micro-voxel solids", $"{built} built ({lathe} turned, {flat} lying, {relief} relief){(failed > 0 ? ", failed: " + fails : "")}");

        // A weapon frame has a front relief at 1/6 pixel.
        var pistol = s.Sprites.GetFrame("PISG", 0);
        var wm = SpriteModels.Build(pistol, "PISG", pal, false, false, true);
        var mesh = wm?.Lods[0];
        float depth = mesh == null ? 0 : mesh.Max.X - mesh.Min.X;
        check(mesh != null && mesh.Faces.Count > 20000 && depth > 3, "first-person weapon is a fine relief", mesh == null ? "missing" : $"{mesh.Faces.Count} faces, {depth:0.0} units deep");
    }
}
