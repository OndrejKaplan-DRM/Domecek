using Domecek.Game;
using Domecek.Graphics;
using Domecek.Voxel;
using Domecek.Wad;

namespace Domecek.Headless;

/// <summary>Voxel models from sprites: every frame of every thing builds, and a contact sheet shows them from four sides.</summary>
public static class ModelTests
{
    public static void Run(WadFile wad, Action<bool, string, string> check, string outDir)
    {
        var s = new GameSession(wad, 1);
        var pal = s.Palette.Rgba[0];
        int frames = 0, failed = 0, hulls = 0, lathes = 0, faces = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var seen = new HashSet<string>();
        var missing = new List<string>();
        foreach (var info in SaveRegistry.InfoByName.Values)
        {
            foreach (var st0 in new[] { info.Spawn, info.See, info.Missile, info.Melee, info.Pain, info.Death })
                for (var st = st0; st != null && seen.Add(st.Sprite + st.Frame); st = st.Next)
                {
                    var fr = s.Sprites.GetFrame(st.Sprite, st.Frame);
                    if (fr == null) continue;
                    var m = ModelBuilder.Build(fr, pal, 2, info.Flags.HasFlag(MF.Solid) && !info.Flags.HasFlag(MF.Shootable), st.Sprite + st.Frame);
                    frames++;
                    if (m == null) { failed++; if (missing.Count < 10) missing.Add($"{st.Sprite}{(char)('A' + st.Frame)}"); continue; }
                    if (m.Shape == ModelShape.Hull) hulls++;
                    if (m.Shape == ModelShape.Lathe) lathes++;
                    faces += m.Faces.Count;
                }
        }
        check(failed * 20 <= frames && hulls > 20 && lathes > 3, $"voxel models: {frames} sprite frames build ({hulls} carved from 8 views, {lathes} turned on a lathe)",
            $"{failed} empty {string.Join(" ", missing)}; {faces / Math.Max(1, frames)} faces each, {sw.ElapsedMilliseconds} ms");

        var logo = ModelBuilder.Logo(2);
        check(logo != null && logo.Faces.Count > 2000, "title logo DOMEČEK builds from voxels", $"{logo?.Faces.Count} faces");

        if (outDir == null) return;
        var sheet = new List<(VoxelModel m, string name)>();
        void Add(string spr, int frame, bool solid)
        {
            var fr = s.Sprites.GetFrame(spr, frame);
            var m = fr == null ? null : ModelBuilder.Build(fr, pal, 2, solid, spr);
            if (m != null) sheet.Add((m, spr));
        }
        Add("TROO", 0, false); Add("POSS", 0, false); Add("SARG", 0, false); Add("HEAD", 0, false);
        Add("BOSS", 0, false); Add("BAR1", 0, true); Add("COLU", 0, true); Add("MEDI", 0, false);
        Add("SHOT", 0, false); Add("CYBR", 0, false); Add("TROO", 8, false); Add("ELEC", 0, true);
        sheet.Add((logo, "LOGO"));
        ContactSheet(sheet, Path.Combine(outDir, "models.png"));
    }

    /// <summary>Each model from four directions (front, left, back, three-quarter), lit from above.</summary>
    public static void ContactSheet(List<(VoxelModel m, string name)> models, string path)
    {
        const int cellW = 160, cellH = 160;
        int cols = 4, rows = models.Count;
        int W = cols * cellW, H = rows * cellH;
        var img = new uint[W * H];
        Array.Fill(img, 0xFF302820u);
        for (int r = 0; r < rows; r++)
        {
            var m = models[r].m;
            double size = Math.Max(m.Height - m.Z0, Math.Max(m.Nf, m.Nl) * m.Cell) * 1.1;
            double scale = cellH / Math.Max(16, size);
            double[] yaws = { 0, Math.PI / 2, Math.PI, Math.PI / 4 };
            for (int c = 0; c < cols; c++)
                Draw(m, img, W, c * cellW, r * cellH, cellW, cellH, yaws[c], scale);
        }
        PngWriter.Write(path, W, H, (x, y) => { uint c = img[y * W + x]; return ((byte)c, (byte)(c >> 8), (byte)(c >> 16)); });
    }

    private static void Draw(VoxelModel m, uint[] img, int W, int ox, int oy, int cw, int ch, double yaw, double scale)
    {
        var zb = new float[cw * ch];
        Array.Fill(zb, float.MaxValue);
        // Camera looks at the model's front (+f) from direction yaw (CCW from the front), slightly from above.
        double cy = Math.Cos(yaw), sy = Math.Sin(yaw);
        double pitch = 0.25, cp = Math.Cos(pitch), sp = Math.Sin(pitch);
        double midZ = (m.Z0 + m.Height) / 2;
        (double sx, double syy, double d) Project(double f, double l, double z)
        {
            // Rotate so the viewer is on +x: viewer direction (cos yaw, sin yaw) in (f,l).
            double x = f * cy + l * sy, yv = -f * sy + l * cy, zz = z - midZ;
            double depth = x * cp + zz * sp;          // toward the viewer = larger
            double up = -x * sp + zz * cp;
            return (cw / 2 + yv * scale, ch / 2 - up * scale, -depth);
        }
        var buf = m.Faces;
        for (int i = 0; i < buf.Count; i++)
        {
            int x = buf.X(i), y = buf.Y(i), z = buf.Z(i), n = buf.N(i);
            // Cube min corner in local (f, l, z); render-space face corners converted back to local.
            var (nx, ny, nz) = FaceBuffer.Dir[n]; var (ux, uy, uz) = FaceBuffer.U[n]; var (vx, vy, vz) = FaceBuffer.V[n];
            double s = m.Cell;
            double rx = m.F0 + x * s, ry = m.Z0 + z * s, rz = -(m.L0 + (y + 1) * s);
            double cxr = rx + s * (0.5 + nx * 0.5), cyr = ry + s * (0.5 + ny * 0.5), czr = rz + s * (0.5 + nz * 0.5);
            var pts = new (double sx, double sy, double d)[4];
            for (int k = 0; k < 4; k++)
            {
                double a = (k == 1 || k == 2) ? 0.5 : -0.5, b = k >= 2 ? 0.5 : -0.5;
                double px = cxr + s * (a * ux + b * vx), py = cyr + s * (a * uy + b * vy), pz = czr + s * (a * uz + b * vz);
                pts[k] = Project(px, -pz, py);
            }
            uint col = (uint)(buf.A(i) & 0xFF) | (uint)((buf.A(i) >> 8) & 0xFF) << 8 | (uint)(buf.B(i) & 0xFF) << 16;
            double light = n == 2 ? 1.0 : n == 3 ? 0.55 : n is 0 or 1 ? 0.85 : 0.72;
            int ao = buf.Data[i * FaceBuffer.Stride + 15];
            light *= 0.75 + 0.25 * ((ao & 3) + ((ao >> 2) & 3) + ((ao >> 4) & 3) + ((ao >> 6) & 3)) / 12.0;
            uint shaded = (uint)Math.Min(255, (col & 0xFF) * light) | (uint)Math.Min(255, ((col >> 8) & 0xFF) * light) << 8 | (uint)Math.Min(255, ((col >> 16) & 0xFF) * light) << 16 | 0xFF000000u;
            Tri(pts[0], pts[1], pts[2], shaded, img, W, ox, oy, cw, ch, zb);
            Tri(pts[0], pts[2], pts[3], shaded, img, W, ox, oy, cw, ch, zb);
        }
    }

    private static void Tri((double x, double y, double d) a, (double x, double y, double d) b, (double x, double y, double d) c, uint col,
                            uint[] img, int W, int ox, int oy, int cw, int ch, float[] zb)
    {
        int x0 = (int)Math.Max(0, Math.Floor(Math.Min(a.x, Math.Min(b.x, c.x)))), x1 = (int)Math.Min(cw - 1, Math.Ceiling(Math.Max(a.x, Math.Max(b.x, c.x))));
        int y0 = (int)Math.Max(0, Math.Floor(Math.Min(a.y, Math.Min(b.y, c.y)))), y1 = (int)Math.Min(ch - 1, Math.Ceiling(Math.Max(a.y, Math.Max(b.y, c.y))));
        double area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
        if (Math.Abs(area) < 1e-9) return;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                double px = x + 0.5, py = y + 0.5;
                double w0 = ((b.x - px) * (c.y - py) - (c.x - px) * (b.y - py)) / area;
                double w1 = ((c.x - px) * (a.y - py) - (a.x - px) * (c.y - py)) / area;
                double w2 = 1 - w0 - w1;
                if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                float d = (float)(w0 * a.d + w1 * b.d + w2 * c.d);
                int k = y * cw + x;
                if (d >= zb[k]) continue;
                zb[k] = d;
                img[(oy + y) * W + ox + x] = col;
            }
    }
}
