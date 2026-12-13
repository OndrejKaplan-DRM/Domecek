using CsDoom.Graphics;
using CsDoom.Map;

namespace CsDoom.Render;

/// <summary>Walls, floors, ceilings and sky.</summary>
public sealed partial class Renderer
{
    /// <summary>A drawn wall span, kept for clipping sprites and drawing masked textures.</summary>
    private sealed class DrawSeg
    {
        public int X1, X2;
        public float[] Z;          // depth per column
        public short[] Top, Bottom; // open window after this seg (exclusive bounds)
        public bool Masked;
        public int MaskedTex;
        public float[] U, ScaleCol;
        public double TexTopZ;     // world z of the masked texture's top row
        public int Light, Contrast;
        public double MaxZ, MinZ;

        public DrawSeg(int w)
        {
            Z = new float[w]; Top = new short[w]; Bottom = new short[w];
            U = new float[w]; ScaleCol = new float[w];
        }
    }

    private readonly List<DrawSeg> _drawSegs;
    private int _drawSegCount;
    private const double Near = 1.0;

    private DrawSeg NewDrawSeg()
    {
        if (_drawSegCount == _drawSegs.Count) _drawSegs.Add(new DrawSeg(Width));
        var ds = _drawSegs[_drawSegCount++];
        ds.Masked = false;
        return ds;
    }

    private void RenderSeg(Seg seg)
    {
        var side = seg.SideDef;
        if (side == null) return;
        var front = seg.FrontSector;
        var back = seg.BackSector;
        var line = seg.Line;

        // Transform endpoints to camera space: tz = depth, tx = right.
        double dx1 = seg.V1.X - _vx, dy1 = seg.V1.Y - _vy;
        double dx2 = seg.V2.X - _vx, dy2 = seg.V2.Y - _vy;
        double tz1 = dx1 * _cos + dy1 * _sin, tx1 = dx1 * _sin - dy1 * _cos;
        double tz2 = dx2 * _cos + dy2 * _sin, tx2 = dx2 * _sin - dy2 * _cos;
        if (tz1 < Near && tz2 < Near) return;

        // Quick back-face test in camera space (front side faces the viewer when v1 is left of v2).
        if (tx1 * tz2 - tx2 * tz1 >= 0) return;

        double u1 = 0, u2 = seg.Length;
        if (tz1 < Near)
        {
            double t = (Near - tz1) / (tz2 - tz1);
            tx1 += (tx2 - tx1) * t; u1 = t * seg.Length; tz1 = Near;
        }
        else if (tz2 < Near)
        {
            double t = (Near - tz2) / (tz1 - tz2);
            tx2 += (tx1 - tx2) * t; u2 = seg.Length - t * seg.Length; tz2 = Near;
        }

        double sx1 = _cx + tx1 * _focal / tz1;
        double sx2 = _cx + tx2 * _focal / tz2;
        if (sx1 >= sx2) return;
        int x1 = Math.Max((int)Math.Ceiling(sx1 - 0.5), 0);
        int x2 = Math.Min((int)Math.Ceiling(sx2 - 0.5) - 1, Width - 1);
        if (x1 > x2) return;

        // Any open column in range?
        bool anyOpen = false;
        for (int x = x1; x <= x2; x++) if (_ceilClip[x] < _floorClip[x] - 1) { anyOpen = true; break; }
        if (!anyOpen) return;

        line.Flags |= LineFlags.Mapped;

        bool frontSky = front.CeilingPic == _tex.SkyFlat;
        double fc = front.CeilingHeight, ff = front.FloorHeight;
        double bc = 0, bf = 0;
        bool backSky = false;
        if (back != null)
        {
            bc = back.CeilingHeight; bf = back.FloorHeight;
            backSky = back.CeilingPic == _tex.SkyFlat;
            if (frontSky && backSky) fc = bc;   // sky hack: no upper wall between two skies
        }

        bool markCeiling = fc > _vz || frontSky;
        bool markFloor = ff < _vz;

        int contrast = seg.V1.Y == seg.V2.Y ? -1 : seg.V1.X == seg.V2.X ? 1 : 0;
        int light = front.LightLevel;
        double texBase = seg.Offset + side.TextureOffset;

        // Texture vertical anchors (world z of texture row 0).
        int midTex = _tex.WallTranslation[side.MidTexture];
        int topTex = _tex.WallTranslation[side.TopTexture];
        int botTex = _tex.WallTranslation[side.BottomTexture];
        bool pegBottom = (line.Flags & LineFlags.DontPegBottom) != 0;
        bool pegTop = (line.Flags & LineFlags.DontPegTop) != 0;
        double midTopZ = 0, upTopZ = 0, lowTopZ = 0;
        if (back == null)
        {
            midTopZ = pegBottom ? ff + _tex.Walls[midTex].Height : fc;
        }
        else
        {
            upTopZ = pegTop ? fc : bc + _tex.Walls[topTex].Height;
            lowTopZ = pegBottom ? fc : bf;
        }

        bool drawUpper = back != null && bc < fc && topTex != 0;
        bool drawLower = back != null && bf > ff && botTex != 0;
        bool upperExists = back != null && bc < fc;
        bool lowerExists = back != null && bf > ff;

        var ds = NewDrawSeg();
        ds.X1 = x1; ds.X2 = x2;
        ds.MinZ = Math.Min(tz1, tz2); ds.MaxZ = Math.Max(tz1, tz2);
        if (back != null && side.MidTexture != 0)
        {
            ds.Masked = true;
            ds.MaskedTex = side.MidTexture;
            ds.Light = light; ds.Contrast = contrast;
            double tex = _tex.Walls[_tex.WallTranslation[side.MidTexture]].Height;
            ds.TexTopZ = pegBottom ? Math.Max(ff, bf) + tex : Math.Min(fc, bc);
            ds.TexTopZ += side.RowOffset;
        }

        double dtx = tx2 - tx1, dtz = tz2 - tz1;
        int startmapC = PlaneStartMap(front.LightLevel);

        for (int x = x1; x <= x2; x++)
        {
            int cTop = _ceilClip[x] + 1, cBot = _floorClip[x] - 1;
            if (cTop > cBot)
            {
                ds.Z[x] = float.MaxValue; ds.Top[x] = (short)_ceilClip[x]; ds.Bottom[x] = (short)_floorClip[x];
                continue;
            }

            // Where the column ray hits the seg.
            double rx = (x + 0.5 - _cx) / _focal;
            double denom = dtx - rx * dtz;
            double s = Math.Abs(denom) < 1e-12 ? 0 : (rx * tz1 - tx1) / denom;
            s = Math.Clamp(s, 0, 1);
            double z = tz1 + s * dtz;
            double u = texBase + u1 + s * (u2 - u1);
            double scale = _focal / z;
            ds.Z[x] = (float)z;
            ds.U[x] = (float)u;
            ds.ScaleCol[x] = (float)scale;

            double yTop = _cy - (fc - _vz) * scale;
            double yBot = _cy - (ff - _vz) * scale;
            int wTop = Math.Max((int)Math.Ceiling(yTop - 0.5), cTop);
            int wBot = Math.Min((int)Math.Ceiling(yBot - 0.5) - 1, cBot);

            if (markCeiling)
            {
                int b = Math.Min(wTop - 1, cBot);
                if (b >= cTop)
                {
                    if (frontSky) DrawSkyColumn(x, cTop, b);
                    else DrawPlaneColumn(x, cTop, b, front.CeilingHeight, _tex.FlatTranslation[front.CeilingPic], startmapC);
                }
            }
            if (markFloor)
            {
                int a = Math.Max(wBot + 1, cTop);
                if (a <= cBot) DrawPlaneColumn(x, a, cBot, front.FloorHeight, _tex.FlatTranslation[front.FloorPic], startmapC);
            }

            var cmap = WallColormap(light, z, contrast);
            if (back == null)
            {
                if (wTop <= wBot && midTex != 0) DrawWallColumn(x, wTop, wBot, _tex.Walls[midTex], u, midTopZ + side.RowOffset, scale, cmap);
                _ceilClip[x] = ViewHeight;
                _floorClip[x] = -1;
                _openColumns--;
            }
            else
            {
                int newTop = _ceilClip[x], newBot = _floorClip[x];
                if (upperExists)
                {
                    double yb = _cy - (bc - _vz) * scale;
                    int uBot = Math.Min((int)Math.Ceiling(yb - 0.5) - 1, wBot);
                    if (drawUpper && uBot >= wTop) DrawWallColumn(x, wTop, uBot, _tex.Walls[topTex], u, upTopZ + side.RowOffset, scale, cmap);
                    newTop = Math.Max(newTop, Math.Max(uBot, wTop - 1));
                }
                else if (markCeiling) newTop = Math.Max(newTop, wTop - 1);

                if (lowerExists)
                {
                    double yt = _cy - (bf - _vz) * scale;
                    int lTop = Math.Max((int)Math.Ceiling(yt - 0.5), wTop);
                    if (drawLower && lTop <= wBot) DrawWallColumn(x, lTop, wBot, _tex.Walls[botTex], u, lowTopZ + side.RowOffset, scale, cmap);
                    newBot = Math.Min(newBot, Math.Min(lTop, wBot + 1));
                }
                else if (markFloor) newBot = Math.Min(newBot, wBot + 1);

                _ceilClip[x] = newTop;
                _floorClip[x] = newBot;
                if (newTop >= newBot - 1) _openColumns--;
            }
            ds.Top[x] = (short)_ceilClip[x];
            ds.Bottom[x] = (short)_floorClip[x];
        }
    }

    private void DrawWallColumn(int x, int y1, int y2, WallTexture tex, double u, double texTopZ, double scale, byte[] cmap)
    {
        int h = tex.Height;
        int col = (int)Math.Floor(u) % tex.Width;
        if (col < 0) col += tex.Width;
        int baseIdx = col * h;
        double step = 1.0 / scale;
        double row = (texTopZ - _vz) - (_cy - (y1 + 0.5)) * step;
        var px = tex.Pixels;
        var scr = Screen;
        int w = Width;
        bool pow2 = (h & (h - 1)) == 0;
        int mask = h - 1;
        for (int y = y1; y <= y2; y++)
        {
            int r = (int)Math.Floor(row);
            r = pow2 ? r & mask : ((r % h) + h) % h;
            scr[y * w + x] = cmap[px[baseIdx + r]];
            row += step;
        }
    }

    private void DrawPlaneColumn(int x, int y1, int y2, double height, int flat, int startmap)
    {
        var data = _tex.Flats[flat];
        double dh = Math.Abs(height - _vz);
        double rx = _rayX[x], ry = _rayY[x];
        var scr = Screen;
        int w = Width;
        for (int y = y1; y <= y2; y++)
        {
            double dist = dh * _ySlope[y];
            double wx = _vx + dist * rx, wy = _vy + dist * ry;
            int u = (int)Math.Floor(wx) & 63, v = (int)Math.Floor(-wy) & 63;
            var cmap = PlaneColormap(startmap, dist);
            scr[y * w + x] = cmap[data[v * 64 + u]];
        }
    }

    private void DrawSkyColumn(int x, int y1, int y2)
    {
        var sky = _sky;
        if (sky == null) return;
        double ang = _viewAngle + _colAngle[x];
        int u = (int)Math.Floor(ang * 1024 / (Math.PI * 2)) & 255;
        u %= sky.Width;
        var cmap = _fixedColormap ?? _pal.Colormaps[0];
        int h = sky.Height;
        int baseIdx = u * h;
        var scr = Screen;
        for (int y = y1; y <= y2; y++)
        {
            int r = (int)Math.Floor(100 + (y + 0.5 - _cy) / Scale);
            r = ((r % h) + h) % h;
            scr[y * Width + x] = cmap[sky.Pixels[baseIdx + r]];
        }
    }
}
