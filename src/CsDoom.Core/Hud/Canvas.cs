using CsDoom.Graphics;

namespace CsDoom.Hud;

/// <summary>2D drawing on the palette framebuffer in 320×200 virtual coordinates.</summary>
public sealed class Canvas
{
    public readonly byte[] Screen;
    public readonly int Width, Height, Scale;
    private readonly SpriteSet _pics;
    private readonly Patch[] _font = new Patch[128];

    public Canvas(byte[] screen, int width, int height, int scale, SpriteSet pics)
    {
        Screen = screen; Width = width; Height = height; Scale = scale; _pics = pics;
        for (int c = 33; c < 96; c++) _font[c] = pics.GetPatch($"STCFN{c:D3}");
    }

    public Patch Pic(string name) => _pics.GetPatch(name);

    /// <summary>Draws a patch with its offsets applied, like the original V_DrawPatch.</summary>
    public void DrawPatch(Patch p, int x, int y, byte[] colormap = null)
    {
        if (p == null) return;
        x -= p.LeftOffset; y -= p.TopOffset;
        int s = Scale;
        for (int col = 0; col < p.Width; col++)
        {
            int sx0 = (x + col) * s;
            if (sx0 + s <= 0 || sx0 >= Width) continue;
            foreach (var post in p.Columns[col])
            {
                for (int r = 0; r < post.Length; r++)
                {
                    int sy0 = (y + post.Top + r) * s;
                    if (sy0 + s <= 0 || sy0 >= Height) continue;
                    byte c = p.Data[post.DataOffset + r];
                    if (colormap != null) c = colormap[c];
                    for (int dy = 0; dy < s; dy++)
                    {
                        int yy = sy0 + dy;
                        if (yy < 0 || yy >= Height) continue;
                        int row = yy * Width;
                        for (int dx = 0; dx < s; dx++)
                        {
                            int xx = sx0 + dx;
                            if (xx >= 0 && xx < Width) Screen[row + xx] = c;
                        }
                    }
                }
            }
        }
    }

    public void DrawPatch(string name, int x, int y) => DrawPatch(Pic(name), x, y);

    /// <summary>Full-screen 320×200 picture (TITLEPIC, INTERPIC…), ignoring offsets.</summary>
    public void DrawFullscreen(string name)
    {
        var p = Pic(name);
        if (p == null) { Fill(0, 0, 320, 200, 0); return; }
        DrawPatch(p, p.LeftOffset, p.TopOffset);
    }

    public void Fill(int x, int y, int w, int h, byte color)
    {
        int s = Scale;
        for (int yy = y * s; yy < (y + h) * s && yy < Height; yy++)
        {
            if (yy < 0) continue;
            int row = yy * Width;
            for (int xx = x * s; xx < (x + w) * s && xx < Width; xx++)
                if (xx >= 0) Screen[row + xx] = color;
        }
    }

    /// <summary>Dims an area (used behind menus).</summary>
    public void Darken(int x, int y, int w, int h, byte[] colormap)
    {
        int s = Scale;
        for (int yy = Math.Max(0, y * s); yy < Math.Min(Height, (y + h) * s); yy++)
        {
            int row = yy * Width;
            for (int xx = Math.Max(0, x * s); xx < Math.Min(Width, (x + w) * s); xx++)
                Screen[row + xx] = colormap[Screen[row + xx]];
        }
    }

    public int TextWidth(string text)
    {
        int w = 0;
        foreach (char ch in text.ToUpperInvariant())
        {
            int c = ch;
            if (c < 33 || c >= 96 || _font[c] == null) { w += 4; continue; }
            w += _font[c].Width;
        }
        return w;
    }

    public void DrawText(string text, int x, int y, byte[] colormap = null)
    {
        int cx = x;
        foreach (char ch in text.ToUpperInvariant())
        {
            if (ch == '\n') { cx = x; y += 9; continue; }
            int c = ch;
            if (c < 33 || c >= 96 || _font[c] == null) { cx += 4; continue; }
            DrawPatch(_font[c], cx, y, colormap);
            cx += _font[c].Width;
        }
    }

    public void DrawTextCentered(string text, int y, byte[] colormap = null) => DrawText(text, 160 - TextWidth(text) / 2, y, colormap);

    /// <summary>Line in screen pixels (automap).</summary>
    public void Line(int x0, int y0, int x1, int y1, byte color, int maxY)
    {
        int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
        int err = dx + dy;
        int guard = 0;
        while (guard++ < 4000)
        {
            if (x0 >= 0 && x0 < Width && y0 >= 0 && y0 < maxY) Screen[y0 * Width + x0] = color;
            if (x0 == x1 && y0 == y1) break;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
        }
    }
}
