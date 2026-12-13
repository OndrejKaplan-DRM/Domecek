using CsDoom.Game;
using CsDoom.Graphics;
using CsDoom.Map;

namespace CsDoom.Render;

/// <summary>
/// Software renderer in the spirit of the original: front-to-back BSP walk, walls drawn
/// column by column, floors and ceilings filled per column, then sprites and masked
/// textures back to front, clipped against the walls they are behind.
/// Output is an 8-bit palette-indexed framebuffer.
/// </summary>
public sealed partial class Renderer
{
    public readonly int Width, Height, Scale;
    public readonly byte[] Screen;
    public int ViewHeight { get; private set; }

    private readonly Palette _pal;
    private readonly TextureSet _tex;
    private readonly SpriteSet _sprites;

    // View
    private double _vx, _vy, _vz, _cos, _sin, _viewAngle;
    private double _cx, _cy, _focal;
    private int _extraLight;
    private byte[] _fixedColormap;
    private World _world;

    // Per-column clipping (rows: first open row is ceilClip+1, last open row is floorClip-1)
    private readonly int[] _ceilClip, _floorClip;
    private int _openColumns;
    private readonly double[] _rayX, _rayY;     // world ray direction per column (for floors)
    private readonly double[] _colAngle;        // view-relative angle per column (for sky)
    private double[] _ySlope;                   // focal / |cy - row centre|

    private WallTexture _sky;

    public Renderer(Palette pal, TextureSet tex, SpriteSet sprites, int scale = 1)
    {
        _pal = pal; _tex = tex; _sprites = sprites;
        Scale = Math.Clamp(scale, 1, 6);
        Width = 320 * Scale; Height = 200 * Scale;
        Screen = new byte[Width * Height];
        _ceilClip = new int[Width];
        _floorClip = new int[Width];
        _rayX = new double[Width];
        _rayY = new double[Width];
        _colAngle = new double[Width];
        _drawSegs = new List<DrawSeg>();
        SetViewSize(true);
    }

    /// <summary>With status bar the 3D view is 168 (×scale) rows tall, without it 200.</summary>
    public void SetViewSize(bool statusBar)
    {
        ViewHeight = (statusBar ? 168 : 200) * Scale;
        _cx = Width / 2.0;
        _cy = ViewHeight / 2.0;
        _focal = Width / 2.0;   // 90° horizontal field of view
        _ySlope = new double[ViewHeight];
        for (int y = 0; y < ViewHeight; y++)
        {
            double d = Math.Abs(_cy - (y + 0.5));
            _ySlope[y] = _focal / Math.Max(d, 0.5);
        }
    }

    public void SetSky(string mapName)
    {
        string sky = "SKY1";
        if (mapName.Length == 4 && mapName[0] == 'E') sky = "SKY" + mapName[1];
        else if (mapName.StartsWith("MAP") && int.TryParse(mapName.AsSpan(3), out int n)) sky = n < 12 ? "SKY1" : n < 21 ? "SKY2" : "SKY3";
        int t = _tex.TextureNum(sky);
        _sky = _tex.Walls[t == 0 ? _tex.TextureNum("SKY1") : t];
    }

    // ------------------------------------------------------------------ frame

    public void RenderPlayerView(World world, Player p)
    {
        _world = world;
        var mo = p.Mo;
        _vx = mo.X; _vy = mo.Y; _vz = p.ViewZ;
        _viewAngle = mo.Angle;
        _cos = Math.Cos(_viewAngle); _sin = Math.Sin(_viewAngle);
        _extraLight = p.ExtraLight;
        _fixedColormap = null;
        int inv = p.Powers[(int)PowerType.Invulnerability];
        int ir = p.Powers[(int)PowerType.Infrared];
        if (inv > 4 * 32 || (inv & 8) != 0) _fixedColormap = _pal.Colormaps[32];
        else if (ir > 4 * 32 || (ir & 8) != 0) _fixedColormap = _pal.Colormaps[0];
        if (_sky == null) SetSky(world.Level.Name);

        for (int x = 0; x < Width; x++)
        {
            _ceilClip[x] = -1;
            _floorClip[x] = ViewHeight;
            double rx = (x + 0.5 - _cx) / _focal;
            _rayX[x] = _cos + rx * _sin;
            _rayY[x] = _sin - rx * _cos;
            _colAngle[x] = Math.Atan(-rx);
        }
        _openColumns = Width;
        _drawSegCount = 0;
        _visSprites.Clear();
        world.ValidCount++;
        _frameValid = world.ValidCount;
        BucketThings(world);

        var lv = world.Level;
        if (lv.Nodes.Length == 0) RenderSubsector(lv, 0);
        else RenderNode(lv, lv.Nodes.Length - 1);

        // Anything never covered (holes in the map) gets black.
        for (int x = 0; x < Width; x++)
            for (int y = _ceilClip[x] + 1; y < _floorClip[x]; y++)
                Screen[y * Width + x] = 0;

        DrawMasked(world, p);
        DrawPlayerSprites(p);
    }

    private int _frameValid;

    private void RenderNode(Level lv, int n)
    {
        while (true)
        {
            if (_openColumns <= 0) return;
            if ((n & Node.SubsectorFlag) != 0)
            {
                RenderSubsector(lv, n & ~Node.SubsectorFlag);
                return;
            }
            var node = lv.Nodes[n];
            int side = node.PointSide(_vx, _vy);
            RenderNode(lv, node.Children[side]);
            if (!CheckBBox(node, side ^ 1)) return;
            n = node.Children[side ^ 1];
        }
    }

    private static readonly int[,] CheckCoord =
    {
        { 3, 0, 2, 1 }, { 3, 0, 2, 0 }, { 3, 1, 2, 0 }, { 0, 0, 0, 0 },
        { 2, 0, 2, 1 }, { 0, 0, 0, 0 }, { 3, 1, 3, 0 }, { 0, 0, 0, 0 },
        { 2, 0, 3, 1 }, { 2, 1, 3, 1 }, { 2, 1, 3, 0 }, { 0, 0, 0, 0 },
    };

    /// <summary>Could anything inside the child's bounding box still be visible?</summary>
    private bool CheckBBox(Node node, int child)
    {
        double top = node.BBox[child, 0], bottom = node.BBox[child, 1], left = node.BBox[child, 2], right = node.BBox[child, 3];
        int bx = _vx <= left ? 0 : _vx < right ? 1 : 2;
        int by = _vy >= top ? 0 : _vy > bottom ? 1 : 2;
        int pos = by * 4 + bx;
        if (pos == 5) return true;
        double[] box = { top, bottom, left, right };
        double x1 = box[CheckCoord[pos, 0]], y1 = box[CheckCoord[pos, 1]];
        double x2 = box[CheckCoord[pos, 2]], y2 = box[CheckCoord[pos, 3]];
        double a1 = NormSigned(Math.Atan2(y1 - _vy, x1 - _vx) - _viewAngle);
        double a2 = NormSigned(Math.Atan2(y2 - _vy, x2 - _vx) - _viewAngle);
        double span = Norm2Pi(a1 - a2);
        if (span >= Math.PI) return true;
        const double clip = Math.PI / 4 + 0.02;
        double t = Norm2Pi(a1 + clip);
        if (t > 2 * clip)
        {
            if (t - 2 * clip >= span) return false;
            a1 = clip;
        }
        t = Norm2Pi(clip - a2);
        if (t > 2 * clip)
        {
            if (t - 2 * clip >= span) return false;
            a2 = -clip;
        }
        int sx1 = (int)Math.Floor(_cx - Math.Tan(Math.Min(a1, Math.PI / 4)) * _focal);
        int sx2 = (int)Math.Ceiling(_cx - Math.Tan(Math.Max(a2, -Math.PI / 4)) * _focal);
        sx1 = Math.Clamp(sx1 - 1, 0, Width - 1);
        sx2 = Math.Clamp(sx2 + 1, 0, Width - 1);
        for (int x = sx1; x <= sx2; x++)
            if (_ceilClip[x] < _floorClip[x] - 1) return true;
        return false;
    }

    private static double Norm2Pi(double a)
    {
        a %= Math.PI * 2;
        return a < 0 ? a + Math.PI * 2 : a;
    }

    private static double NormSigned(double a)
    {
        a = Norm2Pi(a);
        return a > Math.PI ? a - Math.PI * 2 : a;
    }

    private void RenderSubsector(Level lv, int index)
    {
        var sub = lv.Subsectors[index];
        // Collect things in this subsector's sector once per frame.
        var sec = sub.Sector;
        if (sec.ValidCount != _frameValid)
        {
            sec.ValidCount = _frameValid;
            AddSectorSprites(sec);
        }
        for (int i = 0; i < sub.NumSegs; i++) RenderSeg(lv.Segs[sub.FirstSeg + i]);
    }

    // ------------------------------------------------------------------ lighting

    private const double LightNear = 1280;

    private byte[] WallColormap(int sectorLight, double z, int contrast)
    {
        if (_fixedColormap != null) return _fixedColormap;
        int lightnum = Math.Clamp((sectorLight >> 4) + _extraLight + contrast, 0, 15);
        int startmap = (15 - lightnum) * 4;
        double index = Math.Min(LightNear / Math.Max(z, 1), 23.5);
        int level = Math.Clamp((int)(startmap - index), 0, 31);
        return _pal.Colormaps[level];
    }

    private int PlaneStartMap(int sectorLight)
    {
        int lightnum = Math.Clamp((sectorLight >> 4) + _extraLight, 0, 15);
        return (15 - lightnum) * 4;
    }

    private byte[] PlaneColormap(int startmap, double dist)
    {
        if (_fixedColormap != null) return _fixedColormap;
        int level = Math.Clamp((int)(startmap - LightNear / (dist + 16)), 0, 31);
        return _pal.Colormaps[level];
    }
}
