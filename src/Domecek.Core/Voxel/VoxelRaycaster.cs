using Domecek.Game;
using Domecek.Graphics;

namespace Domecek.Voxel;

/// <summary>
/// CPU ray marcher over the voxel volume. Not used by the game (the GPU draws the meshes); it
/// lets the headless tool and the CI make pictures of the voxel world without a graphics card,
/// using exactly the same face rules, materials and Doom-style light as the meshes.
/// </summary>
public sealed class VoxelRaycaster
{
    private readonly VoxelWorld W;
    private readonly WorldMesher M;
    private readonly MaterialAtlas A;
    private readonly TextureSet T;
    private readonly Palette P;
    private readonly SpriteSet Sprites;
    public string SkyTexture = "SKY1";

    public VoxelRaycaster(VoxelWorld w, WorldMesher m, MaterialAtlas a, TextureSet t, Palette p, SpriteSet sprites)
    {
        W = w; M = m; A = a; T = t; P = p; Sprites = sprites;
    }

    /// <summary>Brightness 0..1 for a sector light level at a distance, like Doom's colormaps.</summary>
    public static double DoomLight(double level, double dist)
    {
        double startmap = 60 - level * 60 / 255.0;
        double idx = Math.Clamp(startmap - 1280 / Math.Max(1, dist), 0, 31);
        return 1 - idx / 32.0;
    }

    public uint[] Render(World world, double x, double y, double z, double yaw, double pitch, int w, int h, double hfovDeg, out float[] depth)
    {
        var img = new uint[w * h];
        var dep = new float[w * h];
        depth = dep;
        double aspect = (double)w / h;
        double tanH = Math.Tan(hfovDeg * Math.PI / 360);
        double tanV = tanH / aspect;
        double cy = Math.Cos(yaw), sy = Math.Sin(yaw), cp = Math.Cos(pitch), sp = Math.Sin(pitch);
        // Forward, right, up in map space.
        double fx = cy * cp, fy = sy * cp, fz = sp;
        double rx = sy, ry = -cy, rz = 0;
        double ux = ry * fz - rz * fy, uy = rz * fx - rx * fz, uz = rx * fy - ry * fx;
        var sky = T.Walls[Math.Max(0, T.TextureNum(SkyTexture))];
        var pal = P.Rgba[0];
        Parallel.For(0, h, py =>
        {
            for (int px = 0; px < w; px++)
            {
                double sxn = (2.0 * (px + 0.5) / w - 1) * tanH, syn = (1 - 2.0 * (py + 0.5) / h) * tanV;
                double dx = fx + rx * sxn + ux * syn, dy = fy + ry * sxn + uy * syn, dz = fz + rz * sxn + uz * syn;
                double len = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                dx /= len; dy /= len; dz /= len;
                uint col = March(world, x, y, z, dx, dy, dz, out double dist, out bool isSky);
                if (isSky)
                {
                    double ang = Math.Atan2(dy, dx);
                    int u = (int)Math.Floor(-ang / (Math.PI / 2) * 256) % sky.Width; if (u < 0) u += sky.Width;
                    double el = Math.Asin(Math.Clamp(dz, -1, 1));
                    int v = Math.Clamp((int)(sky.Height * 0.75 - el * 180 / Math.PI * 2), 0, sky.Height - 1);
                    col = pal[sky.Pixels[u * sky.Height + v]];
                }
                img[py * w + px] = col | 0xFF000000u;
                dep[py * w + px] = (float)(isSky ? 1e9 : dist);
            }
        });
        if (world != null && Sprites != null) DrawThings(world, img, dep, w, h, x, y, z, fx, fy, fz, rx, ry, ux, uy, uz, tanH, tanV);
        return img;
    }

    private uint March(World world, double ox, double oy, double oz, double dx, double dy, double dz, out double dist, out bool isSky) => March(ox, oy, oz, dx, dy, dz, out dist, out isSky, out _);

    private uint March(double ox, double oy, double oz, double dx, double dy, double dz, out double dist, out bool isSky, out int light)
    {
        light = -1;
        int S = VoxelWorld.S;
        double gx = (ox - W.Ox) / S, gy = (oy - W.Oy) / S, gz = (oz - W.Oz) / S;
        int i = (int)Math.Floor(gx), j = (int)Math.Floor(gy), k = (int)Math.Floor(gz);
        int si = Math.Sign(dx), sj = Math.Sign(dy), sk = Math.Sign(dz);
        double tdx = dx == 0 ? 1e30 : Math.Abs(1 / dx), tdy = dy == 0 ? 1e30 : Math.Abs(1 / dy), tdz = dz == 0 ? 1e30 : Math.Abs(1 / dz);
        double tx = dx == 0 ? 1e30 : (si > 0 ? i + 1 - gx : gx - i) * tdx;
        double ty = dy == 0 ? 1e30 : (sj > 0 ? j + 1 - gy : gy - j) * tdy;
        double tz = dz == 0 ? 1e30 : (sk > 0 ? k + 1 - gz : gz - k) * tdz;
        int pi = i, pj = j, pk = k;
        double t = 0;
        isSky = false;
        for (int step = 0; step < 2000; step++)
        {
            pi = i; pj = j; pk = k;
            if (tx < ty && tx < tz) { i += si; t = tx; tx += tdx; }
            else if (ty < tz) { j += sj; t = ty; ty += tdy; }
            else { k += sk; t = tz; tz += tdz; }
            ushort v = W.Get(i, j, k);
            bool slab = false;
            if (!VoxelWorld.IsSolid(v))
            {
                // Moving sectors: solid where the current floor / ceiling slab is.
                int s = W.Sector(i, j);
                if (s < 0 || W.Movers[s] == null) continue;
                var sec = W.Level.Sectors[s];
                double zc = W.CellZ(k);
                if (zc > sec.FloorHeight && zc < sec.CeilingHeight) continue;
                slab = true;
            }
            dist = t * S;
            int n = NormalIndex(pi - i, pj - j, pk - k);
            ushort nv = W.Get(pi, pj, pk);
            WorldMesher.FaceInfo f;
            if (slab)
            {
                var sec = W.Level.Sectors[W.Sector(i, j)];
                f = new WorldMesher.FaceInfo { Emit = true, Light = sec.Index };
                if (n == 2) { var m = W.Materials.Flats[sec.FloorPic]; int idx = m.Index(W.CellX(i), -W.CellY(j)); f.Material = m.Id; f.CellU = idx % m.W; f.CellV = idx / m.W; }
                else if (n == 3) { if (sec.CeilingPic == T.SkyFlat) f.Sky = true; else { var m = W.Materials.Flats[sec.CeilingPic]; int idx = m.Index(W.CellX(i), -W.CellY(j)); f.Material = m.Id; f.CellU = idx % m.W; f.CellV = idx / m.W; } }
                else
                {
                    var hit = W.WallAt(i, j, pi, pj, k);
                    if (hit.Material == null) continue;
                    var m = hit.Material; int idx = m.Index(hit.U, hit.V);
                    f.Material = m.Id; f.CellU = idx % m.W; f.CellV = idx / m.W; f.Light = Math.Max(0, hit.LightSector);
                }
            }
            else f = M.Describe(i, j, k, v, pi, pj, pk, nv, n);
            if (!f.Emit) continue;
            light = f.Light;
            if (f.Sky) { isSky = true; return 0; }
            uint c = A.Sample(f.Material, f.CellU, f.CellV, T.WallTranslation, T.FlatTranslation);
            double level = W.Level.Sectors[f.Light].LightLevel;
            if (n == 0 || n == 1) level += 16; else if (n == 4 || n == 5) level -= 16;
            if ((c >> 24) == 200) level = 255;
            double b = DoomLight(Math.Clamp(level, 0, 255), dist);
            uint r = (uint)((c & 0xFF) * b), g = (uint)(((c >> 8) & 0xFF) * b), bl = (uint)(((c >> 16) & 0xFF) * b);
            return r | (g << 8) | (bl << 16);
        }
        dist = 1e9;
        return 0;
    }

    /// <summary>Sectors whose faces are seen from a viewpoint (low-resolution ray cast; for culling tests).</summary>
    public HashSet<int> SeenSectors(double x, double y, double z, double yaw, double pitch, int w, int h, double hfovDeg)
    {
        var set = new HashSet<int>();
        double aspect = (double)w / h, tanH = Math.Tan(hfovDeg * Math.PI / 360), tanV = tanH / aspect;
        double cy = Math.Cos(yaw), sy = Math.Sin(yaw), cp = Math.Cos(pitch), sp = Math.Sin(pitch);
        double fx = cy * cp, fy = sy * cp, fz = sp, rx = sy, ry = -cy;
        double ux = ry * fz, uy = -rx * fz, uz = rx * fy - ry * fx;
        for (int py = 0; py < h; py++)
            for (int px = 0; px < w; px++)
            {
                double sxn = (2.0 * (px + 0.5) / w - 1) * tanH, syn = (1 - 2.0 * (py + 0.5) / h) * tanV;
                double dx = fx + rx * sxn + ux * syn, dy = fy + ry * sxn + uy * syn, dz = fz + uz * syn;
                double len = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                March(x, y, z, dx / len, dy / len, dz / len, out _, out _, out int light);
                if (light >= 0) set.Add(light);
            }
        return set;
    }

    /// <summary>Render-space face index of a map-space offset from the solid cell to the open one.</summary>
    public static int NormalIndex(int di, int dj, int dk)
    {
        if (di > 0) return 0;
        if (di < 0) return 1;
        if (dk > 0) return 2;
        if (dk < 0) return 3;
        if (dj > 0) return 5;
        return 4;
    }

    /// <summary>Things as flat sprites with depth test (enough to check placement in previews).</summary>
    private void DrawThings(World world, uint[] img, float[] depth, int w, int h, double x, double y, double z,
                            double fx, double fy, double fz, double rx, double ry, double ux, double uy, double uz, double tanH, double tanV)
    {
        var pal = P.Rgba[0];
        foreach (var mo in world.Mobjs)
        {
            if (mo.Removed || mo.State == null || mo.Player != null && mo == world.Player.Mo) continue;
            var fr = Sprites.GetFrame(mo.State.Sprite, mo.State.Frame & 0x7FFF);
            if (fr == null) continue;
            double ang = Math.Atan2(mo.Y - y, mo.X - x);
            int rot = fr.Rotates ? (int)(((ang - mo.Angle + Math.PI + Math.PI / 8 + Math.PI * 4) % (Math.PI * 2)) / (Math.PI / 4)) & 7 : 0;
            var patch = fr.Patches[rot];
            if (patch == null) continue;
            bool flip = fr.Flip[rot];
            double vx = mo.X - x, vy = mo.Y - y, vz = mo.Z - z;
            double depthF = vx * fx + vy * fy + vz * fz;
            if (depthF < 8) continue;
            for (int col = 0; col < patch.Width; col++)
            {
                double off = (flip ? patch.Width - 1 - col : col) - patch.LeftOffset + 0.5;
                foreach (var post in patch.Columns[flip ? patch.Width - 1 - col : col])
                    for (int r = 0; r < post.Length; r++)
                    {
                        double wz = mo.Z + patch.TopOffset - (post.Top + r) - 0.5;
                        double px3 = mo.X + rx * (col - patch.LeftOffset + 0.5) - x;
                        double py3 = mo.Y + ry * (col - patch.LeftOffset + 0.5) - y;
                        double pz3 = wz - z;
                        double d = px3 * fx + py3 * fy + pz3 * fz;
                        if (d < 1) continue;
                        double sx = (px3 * rx + py3 * ry) / d / tanH, syy = (px3 * ux + py3 * uy + pz3 * uz) / d / tanV;
                        int ix = (int)((sx + 1) / 2 * w), iy = (int)((1 - syy) / 2 * h);
                        int sz = Math.Max(1, (int)Math.Ceiling(w / (2 * tanH * d)));
                        uint c = pal[patch.Data[post.DataOffset + r]];
                        for (int yy = iy; yy < iy + sz; yy++)
                            for (int xx = ix; xx < ix + sz; xx++)
                            {
                                if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                                int k = yy * w + xx;
                                if (depth[k] <= d) continue;
                                depth[k] = (float)d;
                                img[k] = c | 0xFF000000u;
                            }
                    }
                _ = off;
            }
        }
    }
}
