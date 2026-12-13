using CsDoom.Game;
using CsDoom.Graphics;
using CsDoom.Map;

namespace CsDoom.Render;

/// <summary>Things, masked mid-textures and the player's weapon.</summary>
public sealed partial class Renderer
{
    private struct VisSprite
    {
        public double Z, Left, XScale, YTop;
        public int X1, X2;
        public Patch Patch;
        public bool Flip, Shadow;
        public byte[] Cmap;
    }

    private readonly List<VisSprite> _visSprites = new(256);
    private readonly List<(double z, int kind, int index)> _masked = new(512);
    private List<Mobj>[] _sectorThings;
    private int[] _spriteTop, _spriteBottom;
    private int _fuzzPos;
    private static readonly int[] FuzzTable = BuildFuzz();

    private static int[] BuildFuzz()
    {
        var r = new Random(1993);
        var t = new int[64];
        for (int i = 0; i < t.Length; i++) t[i] = r.Next(2) == 0 ? -1 : 1;
        return t;
    }

    private void BucketThings(World w)
    {
        int n = w.Level.Sectors.Length;
        if (_sectorThings == null || _sectorThings.Length != n)
        {
            _sectorThings = new List<Mobj>[n];
            for (int i = 0; i < n; i++) _sectorThings[i] = new List<Mobj>();
        }
        else foreach (var l in _sectorThings) l.Clear();
        foreach (var mo in w.Mobjs)
            if (!mo.Removed && !mo.Is(MF.NoSector)) _sectorThings[mo.Sector.Index].Add(mo);
    }

    private void AddSectorSprites(Sector sec)
    {
        foreach (var mo in _sectorThings[sec.Index]) ProjectSprite(mo, sec);
    }

    private void ProjectSprite(Mobj mo, Sector sec)
    {
        if (mo.Player != null || mo.State == null) return;
        double dx = mo.X - _vx, dy = mo.Y - _vy;
        double tz = dx * _cos + dy * _sin;
        if (tz < 4) return;
        double tx = dx * _sin - dy * _cos;
        if (Math.Abs(tx) > tz * 4) return;

        var frame = _sprites.GetFrame(mo.State.Sprite, mo.State.Frame);
        if (frame == null) return;
        int rot = 0;
        if (frame.Rotates)
        {
            double ang = Math.Atan2(mo.Y - _vy, mo.X - _vx);
            rot = (int)(Norm2Pi(ang - mo.Angle + Math.PI + Math.PI / 8) / (Math.PI / 4)) & 7;
        }
        var patch = frame.Patches[rot];
        bool flip = frame.Flip[rot];
        if (patch == null) return;

        double xscale = _focal / tz;
        double left = _cx + (tx - patch.LeftOffset) * xscale;
        double right = left + patch.Width * xscale;
        int x1 = Math.Max((int)Math.Ceiling(left - 0.5), 0);
        int x2 = Math.Min((int)Math.Ceiling(right - 0.5) - 1, Width - 1);
        if (x1 > x2) return;

        double gzt = mo.Z + patch.TopOffset;
        var vs = new VisSprite
        {
            Z = tz, Left = left, XScale = xscale, X1 = x1, X2 = x2,
            YTop = _cy - (gzt - _vz) * xscale, Patch = patch, Flip = flip,
            Shadow = mo.Is(MF.Shadow),
        };
        if (_fixedColormap != null) vs.Cmap = _fixedColormap;
        else if (mo.State.Bright) vs.Cmap = _pal.Colormaps[0];
        else vs.Cmap = WallColormap(sec.LightLevel, tz, 0);
        _visSprites.Add(vs);
    }

    private void DrawMasked(World w, Player p)
    {
        _masked.Clear();
        for (int i = 0; i < _visSprites.Count; i++) _masked.Add((_visSprites[i].Z, 0, i));
        for (int i = 0; i < _drawSegCount; i++)
            if (_drawSegs[i].Masked) _masked.Add(((_drawSegs[i].MinZ + _drawSegs[i].MaxZ) / 2, 1, i));
        _masked.Sort((a, b) => b.z.CompareTo(a.z));
        if (_spriteTop == null || _spriteTop.Length != Width) { _spriteTop = new int[Width]; _spriteBottom = new int[Width]; }
        foreach (var (z, kind, index) in _masked)
        {
            if (kind == 0) DrawVisSprite(_visSprites[index]);
            else DrawMaskedSeg(_drawSegs[index]);
        }
    }

    private void DrawVisSprite(in VisSprite vs)
    {
        int x1 = vs.X1, x2 = vs.X2;
        for (int x = x1; x <= x2; x++) { _spriteTop[x] = -1; _spriteBottom[x] = ViewHeight; }
        for (int i = 0; i < _drawSegCount; i++)
        {
            var ds = _drawSegs[i];
            if (ds.X2 < x1 || ds.X1 > x2 || ds.MinZ >= vs.Z) continue;
            int a = Math.Max(ds.X1, x1), b = Math.Min(ds.X2, x2);
            for (int x = a; x <= b; x++)
            {
                if (ds.Z[x] >= vs.Z) continue;
                if (ds.Top[x] > _spriteTop[x]) _spriteTop[x] = ds.Top[x];
                if (ds.Bottom[x] < _spriteBottom[x]) _spriteBottom[x] = ds.Bottom[x];
            }
        }

        var patch = vs.Patch;
        double inv = 1.0 / vs.XScale;
        for (int x = x1; x <= x2; x++)
        {
            int top = _spriteTop[x] + 1, bot = _spriteBottom[x] - 1;
            if (top > bot) continue;
            int col = (int)((x + 0.5 - vs.Left) * inv);
            if (col < 0 || col >= patch.Width) continue;
            if (vs.Flip) col = patch.Width - 1 - col;
            DrawPatchColumn(patch, col, x, vs.YTop, vs.XScale, top, bot, vs.Cmap, vs.Shadow);
        }
    }

    private void DrawPatchColumn(Patch patch, int col, int x, double yTop, double scale, int clipTop, int clipBot, byte[] cmap, bool shadow)
    {
        double inv = 1.0 / scale;
        var data = patch.Data;
        foreach (var post in patch.Columns[col])
        {
            double py1 = yTop + post.Top * scale;
            double py2 = py1 + post.Length * scale;
            int y1 = Math.Max((int)Math.Ceiling(py1 - 0.5), clipTop);
            int y2 = Math.Min((int)Math.Ceiling(py2 - 0.5) - 1, clipBot);
            for (int y = y1; y <= y2; y++)
            {
                int r = (int)((y + 0.5 - py1) * inv);
                if (r >= post.Length) r = post.Length - 1;
                if (r < 0) r = 0;
                if (shadow)
                {
                    int sy = Math.Clamp(y + FuzzTable[_fuzzPos++ & 63], 0, ViewHeight - 1);
                    Screen[y * Width + x] = _pal.Colormaps[6][Screen[sy * Width + x]];
                }
                else Screen[y * Width + x] = cmap[data[post.DataOffset + r]];
            }
        }
    }

    private void DrawMaskedSeg(DrawSeg ds)
    {
        var tex = _tex.Walls[_tex.WallTranslation[ds.MaskedTex]];
        int h = tex.Height;
        for (int x = ds.X1; x <= ds.X2; x++)
        {
            if (ds.Z[x] == float.MaxValue) continue;
            int top = ds.Top[x] + 1, bot = ds.Bottom[x] - 1;
            if (top > bot) continue;
            double scale = ds.ScaleCol[x];
            int col = (int)Math.Floor(ds.U[x]) % tex.Width;
            if (col < 0) col += tex.Width;
            // Masked textures are drawn once, not tiled vertically.
            double yStart = _cy - (ds.TexTopZ - _vz) * scale;
            int y1 = Math.Max((int)Math.Ceiling(yStart - 0.5), top);
            int y2 = Math.Min((int)Math.Ceiling(yStart + h * scale - 0.5) - 1, bot);
            var cmap = WallColormap(ds.Light, ds.Z[x], ds.Contrast);
            double inv = 1.0 / scale;
            int baseIdx = col * h;
            for (int y = y1; y <= y2; y++)
            {
                int r = (int)((y + 0.5 - yStart) * inv);
                if (r < 0 || r >= h) continue;
                if (tex.Opaque[baseIdx + r] == 0) continue;
                Screen[y * Width + x] = cmap[tex.Pixels[baseIdx + r]];
            }
        }
    }

    private void DrawPlayerSprites(Player p)
    {
        int light = p.Mo.Sector.LightLevel;
        foreach (var psp in new[] { p.WeaponSprite, p.FlashSprite })
        {
            if (psp.State == null) continue;
            var frame = _sprites.GetFrame(psp.State.Sprite, psp.State.Frame);
            var patch = frame?.Patches[0];
            if (patch == null) continue;
            double left = _cx + (psp.Sx - 160 - patch.LeftOffset) * Scale;
            double yTop = _cy - (100.5 - (psp.Sy - patch.TopOffset)) * Scale;
            byte[] cmap = _fixedColormap ?? (psp.State.Bright ? _pal.Colormaps[0] : WallColormap(light, 1, 0));
            bool shadow = p.Powers[(int)PowerType.Invisibility] > 4 * 32 || (p.Powers[(int)PowerType.Invisibility] & 8) != 0;
            int x1 = Math.Max((int)Math.Ceiling(left - 0.5), 0);
            int x2 = Math.Min((int)Math.Ceiling(left + patch.Width * Scale - 0.5) - 1, Width - 1);
            for (int x = x1; x <= x2; x++)
            {
                int col = (int)((x + 0.5 - left) / Scale);
                if (col < 0 || col >= patch.Width) continue;
                DrawPatchColumn(patch, col, x, yTop, Scale, 0, ViewHeight - 1, cmap, shadow);
            }
        }
    }
}
