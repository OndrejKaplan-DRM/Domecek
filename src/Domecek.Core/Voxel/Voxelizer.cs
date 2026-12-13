using System.Numerics;

namespace Domecek.Voxel;

/// <summary>Faces of one voxelised part, ready for the instanced face shader.</summary>
public sealed class VoxelMesh
{
    public FaceBuffer Faces = new();
    public float Cell;
    /// <summary>Render-space position of cell (0,0,0)'s corner relative to the part's pivot (see the face shader).</summary>
    public Vector3 Origin;
    public Vector3 Min, Max;           // model-space bounds relative to the pivot
}

/// <summary>
/// Turns a signed-distance shape into voxel faces. The volume is split into blocks of 6³ cells;
/// a block far from the surface is all inside or all outside and costs one evaluation, so only
/// the thin shell around the surface is sampled at full resolution (1/6 of a map unit ≈ 0.5 cm).
/// Cells sit on one lattice anchored at the model origin, so neighbouring parts line up.
/// </summary>
public static class Voxelizer
{
    private const int B = 6;

    public static VoxelMesh Build(IVolume shape, Vector3 pivot, float h, int seed = 0, int skipDirs = 0)
    {
        var (bmin, bmax) = shape.Bounds();
        int ix0 = (int)MathF.Floor(bmin.X / h) - 1, iy0 = (int)MathF.Floor(bmin.Y / h) - 1, iz0 = (int)MathF.Floor(bmin.Z / h) - 1;
        int nx = (int)MathF.Ceiling(bmax.X / h) + 1 - ix0, ny = (int)MathF.Ceiling(bmax.Y / h) + 1 - iy0, nz = (int)MathF.Ceiling(bmax.Z / h) + 1 - iz0;
        int bx = (nx + B - 1) / B, by = (ny + B - 1) / B, bz = (nz + B - 1) / B;
        var state = new byte[bx * by * bz];          // 0 out, 1 in, 2 shell
        var cells = new byte[bx * by * bz][];        // shell blocks: 0 empty, else material + 1
        float r = B * h * 0.866f * 1.2f + h;
        Vector3 Center(int x, int y, int z) => new((ix0 + x + 0.5f) * h, (iy0 + y + 0.5f) * h, (iz0 + z + 0.5f) * h);

        Parallel.For(0, bz, kb =>
        {
            for (int jb = 0; jb < by; jb++)
                for (int ib = 0; ib < bx; ib++)
                {
                    int bi = ib + jb * bx + kb * bx * by;
                    var c = new Vector3((ix0 + ib * B + B / 2f) * h, (iy0 + jb * B + B / 2f) * h, (iz0 + kb * B + B / 2f) * h);
                    float d = shape.Eval(c, out _);
                    if (d > r) continue;
                    if (d < -r) { state[bi] = 1; continue; }
                    var blk = new byte[B * B * B];
                    bool any = false;
                    for (int z = 0; z < B; z++)
                        for (int y = 0; y < B; y++)
                            for (int x = 0; x < B; x++)
                            {
                                int gx = ib * B + x, gy = jb * B + y, gz = kb * B + z;
                                if (gx >= nx || gy >= ny || gz >= nz) continue;
                                float dv = shape.Eval(Center(gx, gy, gz), out int m);
                                if (dv < 0) { blk[x + y * B + z * B * B] = (byte)(m + 1); any = true; }
                            }
                    if (any) { state[bi] = 2; cells[bi] = blk; }
                }
        });

        bool Filled(int x, int y, int z)
        {
            if (x < 0 || y < 0 || z < 0 || x >= nx || y >= ny || z >= nz) return false;
            int bi = x / B + (y / B) * bx + (z / B) * bx * by;
            byte s = state[bi];
            if (s != 2) return s == 1;
            return cells[bi][x % B + (y % B) * B + (z % B) * B * B] != 0;
        }

        // Faces: map-space cell (x, y, z) with render direction n (+X −X +Y −Y +Z −Z = fwd, back, up, down, right, left).
        var dirs = new (int x, int y, int z)[6];
        var us = new (int x, int y, int z)[6];
        var vs = new (int x, int y, int z)[6];
        for (int n = 0; n < 6; n++)
        {
            dirs[n] = FaceBuffer.ToMap(FaceBuffer.Dir[n].x, FaceBuffer.Dir[n].y, FaceBuffer.Dir[n].z);
            us[n] = FaceBuffer.ToMap(FaceBuffer.U[n].x, FaceBuffer.U[n].y, FaceBuffer.U[n].z);
            vs[n] = FaceBuffer.ToMap(FaceBuffer.V[n].x, FaceBuffer.V[n].y, FaceBuffer.V[n].z);
        }
        var parts = new FaceBuffer[bz];
        Parallel.For(0, bz, kb =>
        {
            var fb = new FaceBuffer();
            for (int jb = 0; jb < by; jb++)
                for (int ib = 0; ib < bx; ib++)
                {
                    int bi = ib + jb * bx + kb * bx * by;
                    if (state[bi] != 2) continue;
                    var blk = cells[bi];
                    for (int z = 0; z < B; z++)
                        for (int y = 0; y < B; y++)
                            for (int x = 0; x < B; x++)
                            {
                                byte mv = blk[x + y * B + z * B * B];
                                if (mv == 0) continue;
                                int gx = ib * B + x, gy = jb * B + y, gz = kb * B + z;
                                uint col = 0; bool haveCol = false;
                                for (int n = 0; n < 6; n++)
                                {
                                    if ((skipDirs >> n & 1) != 0) continue;
                                    var d = dirs[n];
                                    if (Filled(gx + d.x, gy + d.y, gz + d.z)) continue;
                                    if (!haveCol)
                                    {
                                        var p = Center(gx, gy, gz);
                                        col = shape.ColorAt(p, mv - 1, gx + ix0, gy + iy0, gz + iz0, seed);
                                        haveCol = true;
                                    }
                                    int ax = gx + d.x, ay = gy + d.y, az = gz + d.z;
                                    var u = us[n]; var v = vs[n];
                                    int Ao(int su, int sv)
                                    {
                                        bool s1 = Filled(ax + u.x * su, ay + u.y * su, az + u.z * su);
                                        bool s2 = Filled(ax + v.x * sv, ay + v.y * sv, az + v.z * sv);
                                        bool c = Filled(ax + u.x * su + v.x * sv, ay + u.y * su + v.y * sv, az + u.z * su + v.z * sv);
                                        if (s1 && s2) return 0;
                                        return 3 - ((s1 ? 1 : 0) + (s2 ? 1 : 0) + (c ? 1 : 0));
                                    }
                                    int flags = (int)((col >> 24) & 1);
                                    fb.Add(gx, gy, gz, (int)(col & 0xFFFF), (int)((col >> 16) & 0xFF), 0, 0, n | (int)(flags << 3),
                                           Ao(-1, -1), Ao(1, -1), Ao(1, 1), Ao(-1, 1));
                                }
                            }
                }
            parts[kb] = fb;
        });
        var mesh = new VoxelMesh { Cell = h };
        int total = parts.Sum(p => p.Count);
        mesh.Faces.Data = new byte[Math.Max(1, total) * FaceBuffer.Stride];
        int o = 0;
        foreach (var p in parts)
        {
            Buffer.BlockCopy(p.Data, 0, mesh.Faces.Data, o * FaceBuffer.Stride, p.Count * FaceBuffer.Stride);
            o += p.Count;
        }
        mesh.Faces.Count = total;
        var corner = new Vector3(ix0 * h, iy0 * h, iz0 * h) - pivot;
        // Face shader: cell (x, y, z) → render (origin.x + x·c, origin.y + z·c, origin.z − (y + 1)·c).
        mesh.Origin = new Vector3(corner.X, corner.Z, -corner.Y);
        mesh.Min = corner;
        mesh.Max = corner + new Vector3(nx * h, ny * h, nz * h);
        return mesh;
    }

    /// <summary>Colour of the voxel at p: material colour, noise, pattern and a little grain per voxel. Bit 24 = glows.</summary>
    public static uint ColorAt(Mat m, Vector3 p, int gx, int gy, int gz, int seed)
    {
        float n = Noise.Fbm(p * m.Freq, 11 + seed);
        var c = m.Color * (1 + m.Var * (n - 0.5f) * 2);
        switch (m.Pattern)
        {
            case Pattern.Bands:
            {
                float t = Vector3.Dot(p, m.Axis) / m.Period;
                t -= MathF.Floor(t);
                float edge = Math.Clamp((m.Duty - t) * m.Period * 1.5f, 0, 1) * Math.Clamp(t * m.Period * 1.5f, 0, 1);
                c = Vector3.Lerp(c, m.Color2 * (1 + m.Var * (n - 0.5f) * 2), edge);
                break;
            }
            case Pattern.Camo:
                if (Noise.Value3(p * (m.Freq * 0.45f), 31 + seed) > m.Duty) c = m.Color2 * (1 + m.Var * (n - 0.5f) * 2);
                break;
            case Pattern.Spots:
                if (Noise.Value3(p * (m.Freq * 1.4f), 41 + seed) > m.Duty) c = Vector3.Lerp(c, m.Color2, 0.85f);
                break;
            case Pattern.Scales:
            {
                // Overlapping scale rows: darker rims every Period along the axis, staggered sideways.
                float t = Vector3.Dot(p, m.Axis) / m.Period;
                float side = (p.X + p.Y) / m.Period + (MathF.Floor(t) % 2) * 0.5f;
                float ft = t - MathF.Floor(t), fs = side - MathF.Floor(side);
                float rim = MathF.Max(ft, MathF.Abs(fs - 0.5f) * 1.6f);
                if (rim > 0.82f) c = Vector3.Lerp(c, m.Color2, 0.7f);
                break;
            }
        }
        c *= 0.95f + 0.1f * Noise.Hash01(gx, gy, gz, 3 + seed);
        c = Vector3.Clamp(c, Vector3.Zero, Vector3.One);
        uint rgb = (uint)(c.X * 255) | (uint)(c.Y * 255) << 8 | (uint)(c.Z * 255) << 16;
        return rgb | (m.Emissive ? 1u << 24 : 0);
    }
}
