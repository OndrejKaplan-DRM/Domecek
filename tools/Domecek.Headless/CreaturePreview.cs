using System.Diagnostics;
using System.Numerics;
using Domecek.Voxel;

namespace Domecek.Headless;

/// <summary>CPU splatting of voxel faces: contact sheets of the procedural creatures (front, ¾, side, poses).</summary>
internal static class CreaturePreview
{
    public static void Run(string outDir, string only = null)
    {
        Directory.CreateDirectory(outDir);
        foreach (var name in Bestiary.Names)
        {
            if (only != null && !only.Split(',').Contains(name)) continue;
            var def = Bestiary.Get(name);
            var sw = Stopwatch.StartNew();
            var model = CreatureModel.Build(def, 1);
            double ms = sw.Elapsed.TotalMilliseconds;
            float H = def.Height;
            float scale = Math.Min(6f, 520f / (H * 1.25f));
            int cw = (int)(H * 1.5f * scale), ch = (int)(H * 1.25f * scale);
            var shots = new List<(string, AnimInput, float yaw)>
            {
                ("front", new AnimInput { Cat = AnimCat.Idle }, 0), ("3/4", new AnimInput { Cat = AnimCat.Idle }, 0.7f), ("side", new AnimInput { Cat = AnimCat.Idle }, 1.5708f),
                ("walk", new AnimInput { Cat = AnimCat.Walk, Phase = 0.25f }, 1.2f), ("attack", new AnimInput { Cat = AnimCat.Attack, Phase = 0.6f, Bright = true }, 0.9f),
                ("pain", new AnimInput { Cat = AnimCat.Pain, Phase = 0.5f }, 0.6f), ("death", new AnimInput { Cat = AnimCat.Death, Phase = 1 }, 0.8f),
                ("gibs", new AnimInput { Cat = AnimCat.XDeath, Phase = 1, Seed = 5 }, 0.8f),
            };
            int W = cw * 4, Hh = ch * 2;
            var img = new byte[W * Hh * 3];
            for (int i = 0; i < img.Length; i++) img[i] = 36;
            for (int si = 0; si < shots.Count; si++)
            {
                var (label, a, yaw) = shots[si];
                var pose = new Pose(def.Bones.Count);
                CreatureAnim.Apply(def, pose, a);
                Splat(model, pose, yaw, scale, img, W, Hh, (si % 4) * cw, (si / 4) * ch, cw, ch, H);
            }
            string file = Path.Combine(outDir, $"creature_{name}.png");
            PngWriter.Write(file, W, Hh, (x, y) => { int o = (y * W + x) * 3; return (img[o], img[o + 1], img[o + 2]); });
            Console.WriteLine($"{name}: {model.Faces(0)} faces at 1/6 unit, built in {ms:0} ms → {file}");
        }
    }

    private static readonly Vector3[] N = { new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1) };
    private static readonly Vector3[] U = { new(0, 0, -1), new(0, 0, 1), new(1, 0, 0), new(1, 0, 0), new(1, 0, 0), new(-1, 0, 0) };
    private static readonly Vector3[] Vv = { new(0, 1, 0), new(0, 1, 0), new(0, 0, -1), new(0, 0, 1), new(0, 1, 0), new(0, 1, 0) };

    private static void Splat(CreatureModel m, Pose pose, float yaw, float s, byte[] img, int W, int Hh, int ox, int oy, int cw, int ch, float height)
    {
        var z = new float[cw * ch];
        Array.Fill(z, float.MinValue);
        // Camera looks along −X (render) at the model's front when yaw = 0, slightly from above.
        float pitch = 0.18f;
        var rot = Matrix4x4.CreateRotationY(-yaw) * Matrix4x4.CreateRotationX(pitch);
        var light = Vector3.Normalize(new Vector3(0.6f, 0.8f, 0.3f));
        var mesh = m.Lods[0];
        for (int b = 0; b < mesh.Length; b++)
        {
            var part = mesh[b];
            if (part == null) continue;
            var world = pose.World[b];
            var fb = part.Faces;
            float c = part.Cell;
            for (int f = 0; f < fb.Count; f++)
            {
                int n = fb.N(f);
                var local = part.Origin + new Vector3(fb.X(f) * c + c / 2, fb.Z(f) * c + c / 2, -(fb.Y(f) * c + c / 2)) + N[n] * (c / 2);
                var wp = Vector3.Transform(local, world);
                var wn = Vector3.Normalize(Vector3.TransformNormal(N[n], world));
                var vp = Vector3.Transform(wp, rot);
                var vn = Vector3.TransformNormal(wn, rot);
                if (vn.X < -0.05f) continue;            // facing away from the camera at +X
                int a = fb.A(f), bb = fb.B(f);
                float r = (a & 0xFF) / 255f, g = (a >> 8) / 255f, bl = bb / 255f;
                int aoBits = fb.Data[f * FaceBuffer.Stride + 15];
                float ao = 0;
                for (int q = 0; q < 4; q++) ao += new[] { 0.5f, 0.68f, 0.84f, 1f }[(aoBits >> (q * 2)) & 3];
                ao /= 4;
                float sh = (0.55f + 0.45f * Math.Max(0, Vector3.Dot(wn, light))) * ao;
                if ((fb.Data[f * FaceBuffer.Stride + 14] >> 3 & 1) != 0) sh = 1;
                // Screen: horizontal = −Z (render) ⇒ model left appears on the right like a mirror; use +Z to the right.
                float sx = cw / 2f - vp.Z * s, sy = ch - 8 - (vp.Y) * s;
                float depth = vp.X;
                int r0 = (int)Math.Max(1, c * s * 0.75f + 0.8f);
                for (int dy = 0; dy < r0; dy++)
                    for (int dx = 0; dx < r0; dx++)
                    {
                        int px = (int)(sx + dx - r0 / 2f), py = (int)(sy + dy - r0 / 2f);
                        if (px < 0 || py < 0 || px >= cw || py >= ch) continue;
                        int zi = py * cw + px;
                        if (depth <= z[zi]) continue;
                        z[zi] = depth;
                        int o = ((oy + py) * W + ox + px) * 3;
                        img[o] = (byte)Math.Clamp(r * sh * 255 * 1.15f, 0, 255);
                        img[o + 1] = (byte)Math.Clamp(g * sh * 255 * 1.15f, 0, 255);
                        img[o + 2] = (byte)Math.Clamp(bl * sh * 255 * 1.15f, 0, 255);
                    }
            }
        }
    }
}
