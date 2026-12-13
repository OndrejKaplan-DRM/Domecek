using Domecek.Map;
using Domecek.Voxel;

namespace Domecek.Headless;

/// <summary>Pictures of the voxel world from the player's eyes, ray-marched on the CPU, with the HUD on top.</summary>
public static class Preview
{
    private static Level _level;
    private static VoxelWorld _vw;
    private static WorldMesher _mesher;
    private static VoxelRaycaster _rc;
    private static MaterialLibrary _lib;
    private static MaterialAtlas _atlas;
    public static double LastBuildMs;

    public static VoxelWorld WorldFor(GameSession s, Level level)
    {
        if (_lib != s.Materials) { _lib = s.Materials; _atlas = new MaterialAtlas(_lib); _level = null; }
        if (_level != level)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            _vw = new VoxelWorld(level, s.Textures, s.Materials);
            LastBuildMs = sw.Elapsed.TotalMilliseconds;
            _mesher = new WorldMesher(_vw);
            _rc = new VoxelRaycaster(_vw, _mesher, _atlas, s.Textures, s.Palette, s.Sprites);
            _level = level;
        }
        return _vw;
    }

    public static MaterialAtlas Atlas(GameSession s) { if (_lib != s.Materials) WorldFor(s, s.World.Level); return _atlas; }

    public static void Write(GameSession s, string path, int w = 480, int h = 270)
    {
        var v = s.GetView(1);
        uint[] img;
        if (v.World != null)
        {
            WorldFor(s, v.World.Level);
            _rc.SkyTexture = SkyFor(s.CurrentMap ?? "E1M1");
            img = _rc.Render(v.World, v.X, v.Y, v.Z, v.Yaw, v.Pitch, w, h, s.FieldOfView, out _);
        }
        else img = new uint[w * h];
        // HUD overlay, scaled to the picture.
        s.Draw((int)Math.Round(200.0 * w / h));
        var c = s.Canvas; var pal = s.Palette.Rgba[0];
        PngWriter.Write(path, w, h, (x, y) =>
        {
            uint col = img[y * w + x];
            int ox = x * c.Width / w, oy = y * c.Height / h;
            int a = c.Alpha[oy * c.Width + ox];
            if (a > 0)
            {
                uint o = pal[c.Screen[oy * c.Width + ox]];
                byte Mix(int sh) => (byte)((((col >> sh) & 0xFF) * (255 - a) + ((o >> sh) & 0xFF) * a) / 255);
                return (Mix(0), Mix(8), Mix(16));
            }
            return ((byte)col, (byte)(col >> 8), (byte)(col >> 16));
        });
    }

    public static string SkyFor(string map)
    {
        if (map.StartsWith("MAP") && int.TryParse(map.AsSpan(3), out int n)) return n < 12 ? "SKY1" : n < 21 ? "SKY2" : "SKY3";
        return map.Length == 4 ? $"SKY{map[1]}" : "SKY1";
    }
}
