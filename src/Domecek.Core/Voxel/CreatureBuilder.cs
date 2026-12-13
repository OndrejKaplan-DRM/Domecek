using System.Numerics;

namespace Domecek.Voxel;

/// <summary>Short-hand for defining creatures: bones, materials and primitives in model space.</summary>
public sealed class CreatureBuilder
{
    public readonly CreatureDef D;
    /// <summary>Mirroring: +1 builds the left side (names ending in L), −1 the right side (R).</summary>
    public int Side = 1;

    public CreatureBuilder(string name, RigKind rig, float height)
    {
        D = new CreatureDef { Name = name, Rig = rig, Height = height };
    }

    private string N(string name) => name.EndsWith('*') ? name.TrimEnd('*') + (Side > 0 ? "L" : "R") : name;
    private Vector3 M(Vector3 v) => new(v.X, v.Y * Side, v.Z);
    private Quaternion MQ(Quaternion q) => Side > 0 ? q : new Quaternion(-q.X, q.Y, -q.Z, q.W);

    public int Bone(string name, string parent, float x, float y, float z)
    {
        string n = N(name);
        var b = new Bone { Name = n, Parent = parent == null ? -1 : D.B(N(parent)), Pivot = M(new Vector3(x, y, z)) };
        if (parent != null && b.Parent < 0) throw new ArgumentException($"{D.Name}: unknown parent {parent} of {name}");
        D.Index[n] = D.Bones.Count;
        D.Bones.Add(b);
        D.Parts.Add(new Shape(D.Mats));
        return D.Bones.Count - 1;
    }

    public int Mat(Mat m) { D.Mats.Add(m); return D.Mats.Count - 1; }

    public int Mat(uint rgb, float var = 0.12f, float freq = 0.35f, bool emissive = false)
        => Mat(new Mat { Color = Voxel.Mat.Rgb(rgb), Var = var, Freq = freq, Emissive = emissive });

    private Prim Add(string bone, Prim p)
    {
        int b = D.B(N(bone));
        if (b < 0) throw new ArgumentException($"{D.Name}: unknown bone {bone}");
        p.Prepare();
        D.Parts[b].Prims.Add(p);
        return p;
    }

    public Prim Sph(string bone, Vector3 c, float r, int mat, float blend = 1.5f, float bump = 0)
        => Add(bone, new Prim { Kind = PrimKind.Sphere, A = M(c), R1 = r, Mat = mat, Blend = blend, Bump = bump });

    public Prim Ell(string bone, Vector3 c, Vector3 r, int mat, float blend = 1.5f, float bump = 0, Quaternion? rot = null)
        => Add(bone, new Prim { Kind = PrimKind.Ellipsoid, A = M(c), Radii = r, Mat = mat, Blend = blend, Bump = bump, Rot = MQ(rot ?? Quaternion.Identity) });

    public Prim Cap(string bone, Vector3 a, Vector3 b, float r1, float r2, int mat, float blend = 1.5f, float bump = 0)
        => Add(bone, new Prim { Kind = PrimKind.Capsule, A = M(a), B = M(b), R1 = r1, R2 = r2, Mat = mat, Blend = blend, Bump = bump });

    public Prim Box(string bone, Vector3 c, Vector3 half, float round, int mat, float blend = 0.6f, Quaternion? rot = null, float bump = 0)
        => Add(bone, new Prim { Kind = PrimKind.Box, A = M(c), Radii = half, R1 = Math.Min(round, Math.Min(half.X, Math.Min(half.Y, half.Z)) * 0.95f), Mat = mat, Blend = blend, Rot = MQ(rot ?? Quaternion.Identity), Bump = bump });

    /// <summary>Carves the shape away (mouths, sockets, grooves).</summary>
    public Prim Cut(string bone, Prim shape, int mat, float blend = 0.8f)
    {
        var p = shape;
        p.Subtract = true; p.Mat = mat; p.Blend = blend;
        int b = D.B(N(bone));
        // Remove it from wherever the helper put it and add as subtractive.
        foreach (var part in D.Parts) part.Prims.Remove(p);
        p.Prepare();
        D.Parts[b].Prims.Add(p);
        return p;
    }

    /// <summary>Recolours the surface inside the shape (eyes, markings, stripes).</summary>
    public Prim Paint(string bone, Prim shape, int mat)
    {
        foreach (var part in D.Parts) part.Prims.Remove(shape);
        shape.Prepare();
        var p = new Prim { Kind = PrimKind.Paint, PaintShape = shape, Mat = mat };
        p.Prepare();
        D.Parts[D.B(N(bone))].Prims.Add(p);
        return p;
    }

    /// <summary>Runs the builder twice, for the left and the right side.</summary>
    public void Both(Action body)
    {
        Side = 1; body();
        Side = -1; body();
        Side = 1;
    }

    public static Vector3 V(float x, float y, float z) => new(x, y, z);
}
