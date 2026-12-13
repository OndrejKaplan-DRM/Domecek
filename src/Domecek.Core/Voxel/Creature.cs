using System.Numerics;
using Domecek.Game;

namespace Domecek.Voxel;

public sealed class Bone
{
    public string Name;
    public int Parent = -1;
    public Vector3 Pivot;               // model space (x forward, y left, z up)
}

public enum RigKind { Humanoid, Serpent, Worm, Floater, Orb, Blob, Spider, Walker }

/// <summary>A procedural creature: bones with rigid voxel parts, built from SDF primitives.</summary>
public sealed class CreatureDef
{
    public string Name;
    public RigKind Rig;
    public float Height;
    public readonly List<Bone> Bones = new();
    public readonly List<Mat> Mats = new();
    public readonly List<Shape> Parts = new();       // one per bone
    public readonly Dictionary<string, int> Index = new();
    /// <summary>Bones that hold the weapon or the attack (muzzle flash, claws).</summary>
    public string AttackBone = "handR";
    public int B(string name) => Index.TryGetValue(name, out int i) ? i : -1;
    /// <summary>Per creature tuning of the animations.</summary>
    public float Stride = 1, Bulk = 1;
    public bool TwoHanded = true;      // holds a gun with both hands (rifles) vs. throws/claws
}

/// <summary>Voxel meshes of every bone at three levels of detail.</summary>
public sealed class CreatureModel
{
    public CreatureDef Def;
    /// <summary>[lod][bone]; lod 0 = 1/6 unit voxels (≈ 0.5 cm), 1 = 1/2 unit, 2 = 3/2 units.</summary>
    public VoxelMesh[][] Lods;
    public static readonly float[] LodCell = { 1f / 6, 0.5f, 1.5f };

    public static CreatureModel Build(CreatureDef def, int lodCount = 3)
    {
        var m = new CreatureModel { Def = def, Lods = new VoxelMesh[lodCount][] };
        for (int l = 0; l < lodCount; l++)
        {
            var arr = new VoxelMesh[def.Bones.Count];
            for (int b = 0; b < def.Bones.Count; b++)
                if (def.Parts[b].Prims.Count > 0) arr[b] = Voxelizer.Build(def.Parts[b], def.Bones[b].Pivot, LodCell[l], b);
            m.Lods[l] = arr;
        }
        return m;
    }

    public int Faces(int lod) => Lods[lod].Sum(p => p?.Faces.Count ?? 0);
}

public enum AnimCat { Idle, Walk, Attack, Melee, Pain, Death, XDeath, Raise, Heal }

public struct AnimInput
{
    public AnimCat Cat;
    public float Phase;        // 0..1 through the state sequence
    public float Seconds;      // since the sequence started
    public float Time;         // global seconds (breathing, hovering)
    public int Seed;
    public bool Bright;        // a firing frame
}

/// <summary>Finds which of a thing's state sequences the current state belongs to.</summary>
public static class StateClassifier
{
    private static readonly Dictionary<MobjInfo, Dictionary<State, (AnimCat cat, int index, int length, int startTics)>> Cache = new();

    public static AnimInput Classify(Mobj mo, double frac, double time)
    {
        var map = Map(mo.Info);
        var st = mo.State;
        var a = new AnimInput { Time = (float)time, Seed = mo.SpawnPoint.GetHashCode() ^ (int)(mo.Info.SpawnHealth * 7), Bright = st?.Bright ?? false };
        if (st == null || !map.TryGetValue(st, out var info)) { a.Cat = AnimCat.Idle; return a; }
        a.Cat = info.cat;
        double inState = st.Tics > 0 ? Math.Clamp(1 - (mo.Tics - frac) / st.Tics, 0, 1) : 1;
        int total = Math.Max(1, info.length);
        // Tic-weighted progress: position of this state in the sequence by time.
        var seq = Sequence(mo.Info, info.cat);
        int ticsBefore = 0, ticsAll = 0;
        for (int i = 0; i < seq.Count; i++)
        {
            int t = Math.Max(1, seq[i].Tics < 0 ? 8 : seq[i].Tics);
            if (i < info.index) ticsBefore += t;
            ticsAll += t;
        }
        int own = Math.Max(1, st.Tics < 0 ? 8 : st.Tics);
        double p = (ticsBefore + inState * own) / Math.Max(1, ticsAll);
        if (st.Tics < 0) p = 1;
        a.Phase = (float)Math.Clamp(p, 0, 1);
        a.Seconds = (float)((ticsBefore + inState * own) / 35.0);
        return a;
    }

    private static readonly Dictionary<(MobjInfo, AnimCat), List<State>> Seqs = new();

    private static List<State> Sequence(MobjInfo info, AnimCat cat)
    {
        lock (Seqs)
        {
            if (Seqs.TryGetValue((info, cat), out var l)) return l;
            return new List<State>();
        }
    }

    private static Dictionary<State, (AnimCat cat, int index, int length, int startTics)> Map(MobjInfo info)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(info, out var m)) return m;
            m = new Dictionary<State, (AnimCat cat, int index, int length, int startTics)>();
            void Walk(State s, AnimCat c, bool loopBack)
            {
                if (s == null) return;
                var list = new List<State>();
                var seen = new HashSet<State>();
                for (var x = s; x != null && seen.Add(x) && list.Count < 40; x = x.Next)
                {
                    if (m.ContainsKey(x) && x != s) break;
                    list.Add(x);
                    if (x.Tics < 0) break;
                }
                for (int i = 0; i < list.Count; i++) if (!m.ContainsKey(list[i])) m[list[i]] = (c, i, list.Count, 0);
                lock (Seqs) Seqs[(info, c)] = list;
            }
            // Loops first: the other sequences end by jumping back into them.
            Walk(info.See, AnimCat.Walk, true);
            Walk(info.Spawn, AnimCat.Idle, true);
            Walk(info.Death, AnimCat.Death, false);
            Walk(info.XDeath, AnimCat.XDeath, false);
            Walk(info.Raise, AnimCat.Raise, false);
            Walk(info.Pain, AnimCat.Pain, false);
            Walk(info.Melee, AnimCat.Melee, false);
            Walk(info.Missile, AnimCat.Attack, false);
            Walk(info.Heal, AnimCat.Heal, false);
            Cache[info] = m;
            return m;
        }
    }
}

/// <summary>Bone rotations (render space, relative to the parent) and offsets for one frame.</summary>
public sealed class Pose
{
    public Quaternion[] Rot;
    public Vector3[] Shift;          // render space, in the parent's frame
    public Vector3[] Scale;          // per bone (render axes), applied before the rotation
    public Matrix4x4[] World;        // part → model (render space, row vectors)
    public bool Detached;            // gibs: World set directly
    public float Blood;              // 0..1 red tint of a corpse

    public Pose(int n)
    {
        Rot = new Quaternion[n];
        Shift = new Vector3[n];
        Scale = new Vector3[n];
        World = new Matrix4x4[n];
        Reset();
    }

    public void Reset()
    {
        for (int i = 0; i < Rot.Length; i++) { Rot[i] = Quaternion.Identity; Shift[i] = Vector3.Zero; Scale[i] = Vector3.One; }
        Detached = false;
        Blood = 0;
    }

    /// <summary>Model space (x fwd, y left, z up) → render space (x, z, −y).</summary>
    public static Vector3 R(Vector3 v) => new(v.X, v.Z, -v.Y);
    public static Vector3 R(float x, float y, float z) => new(x, z, -y);

    /// <summary>Rotation about a model-space axis.</summary>
    public static Quaternion Q(Vector3 modelAxis, float angle) => Quaternion.CreateFromAxisAngle(Vector3.Normalize(R(modelAxis)), angle);

    /// <summary>Pitch (+ = top forward), roll (+ = top to the left), yaw (+ = turn left) in model terms.</summary>
    public static Quaternion Euler(float pitch, float roll = 0, float yaw = 0)
    {
        var q = Quaternion.Identity;
        if (yaw != 0) q = Q(Vector3.UnitZ, yaw);
        if (pitch != 0) q *= Q(Vector3.UnitY, pitch);
        if (roll != 0) q *= Q(Vector3.UnitX, -roll);
        return q;
    }

    public void Add(int b, Quaternion q) { if (b >= 0) Rot[b] *= q; }
    public void Move(int b, float x, float y, float z) { if (b >= 0) Shift[b] += R(x, y, z); }

    public void Solve(CreatureDef def)
    {
        if (Detached) return;
        int n = def.Bones.Count;
        var qw = new Quaternion[n];
        var o = new Vector3[n];
        for (int b = 0; b < n; b++)
        {
            var bone = def.Bones[b];
            var piv = R(bone.Pivot);
            if (bone.Parent < 0)
            {
                qw[b] = Rot[b];
                o[b] = piv + Shift[b];
            }
            else
            {
                int p = bone.Parent;
                qw[b] = qw[p] * Rot[b];
                o[b] = o[p] + Vector3.Transform(piv - R(def.Bones[p].Pivot) + Shift[b], qw[p]);
            }
            var sc = Scale[b];
            World[b] = (sc == Vector3.One ? Matrix4x4.Identity : Matrix4x4.CreateScale(sc)) * Matrix4x4.CreateFromQuaternion(qw[b]) * Matrix4x4.CreateTranslation(o[b]);
        }
    }
}
