using System.Numerics;
using Domecek.Graphics;

namespace Domecek.Voxel;

/// <summary>A pickup, decoration or weapon frame as voxel meshes at several levels of detail.</summary>
public sealed class SpriteModel
{
    public VoxelMesh[] Lods;
    public SpriteShape Kind;
    public static readonly float[] LodCell = { 1f / 6, 0.5f, 1.5f };
}

/// <summary>Chooses how a sprite becomes a solid and builds it (items, decorations, first-person weapons).</summary>
public static class SpriteModels
{
    /// <summary>Weapons lying on the floor: their pictures are side views, so they are laid down flat.</summary>
    private static readonly HashSet<string> FlatSprites = new(StringComparer.OrdinalIgnoreCase) { "SHOT", "MGUN", "LAUN", "PLAS", "BFUG", "CSAW", "SGN2", "CLIP", "SHEL", "ROCK", "CELL" };

    /// <summary>Round things that are turned on a lathe even when they are not solid.</summary>
    private static readonly HashSet<string> RoundSprites = new(StringComparer.OrdinalIgnoreCase)
    {
        "BON1", "BON2", "SOUL", "MEGA", "PINV", "PINS", "BAR1", "CAND", "CBRA", "COLU", "TLMP", "TLP2", "ELEC", "SMRT", "SMBT", "SMGT",
        "TRED", "TBLU", "TGRN", "FCAN", "COL1", "COL2", "COL3", "COL4", "COL5", "COL6", "STIM", "MEDI", "BKEY", "RKEY", "YKEY",
    };

    public static SpriteModel Build(SpriteFrame frame, string sprite, uint[] pal, bool solid, bool bright, bool weapon)
    {
        if (frame?.Patches[0] == null) return null;
        var p = frame.Patches[0];
        bool flip = frame.Flip[0];
        var m = new SpriteModel();
        if (weapon)
        {
            m.Kind = SpriteShape.Relief;
            var vol = new SpriteVolume(p, flip, pal, SpriteShape.Relief, bright, 0.6f, 7);
            // Only faces turned towards the viewer (+X) and the sides can be seen in the weapon view.
            m.Lods = new[] { Voxelizer.Build(vol, Vector3.Zero, 1f / 6, 7, skipDirs: 1 << 1) };
            return m;
        }
        SpriteShape kind;
        if (FlatSprites.Contains(sprite) && p.Width > p.Height * 1.2f) kind = SpriteShape.Flat;
        else if ((solid || RoundSprites.Contains(sprite)) && SpriteVolume.Symmetric(p)) kind = SpriteShape.Lathe;
        else kind = SpriteShape.Relief;
        m.Kind = kind;
        float maxHalf = Math.Clamp(p.Width * 0.3f, 2, 11);
        var v = new SpriteVolume(p, flip, pal, kind, bright, 0.9f, maxHalf);
        m.Lods = new VoxelMesh[SpriteModel.LodCell.Length];
        for (int l = 0; l < m.Lods.Length; l++) m.Lods[l] = Voxelizer.Build(v, Vector3.Zero, SpriteModel.LodCell[l], l);
        return m;
    }
}
