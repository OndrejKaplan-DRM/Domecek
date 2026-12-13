using Domecek.Graphics;

namespace Domecek.Hud;

/// <summary>
/// 2D overlay drawn over the 3D view: palette pixels plus an alpha mask, in a virtual space
/// 200 units tall and as wide as the window's aspect (at least 320). Classic 320×200 content
/// (menus, the classic status bar, intermission pictures) is centred through <see cref="OffsetX"/>.
/// </summary>
public sealed class Canvas
{
    public byte[] Screen = Array.Empty<byte>();
    public byte[] Alpha = Array.Empty<byte>();
    public int Width, Height, Scale;
    /// <summary>Horizontal shift (virtual pixels) applied to all drawing; set to centre 320-wide content.</summary>
    public int OffsetX;
    public int VirtualWidth => Width / Scale;
    public int Center320 => (VirtualWidth - 320) / 2;
    private readonly SpriteSet _pics;
    private readonly Patch[] _font = new Patch[128];
    public bool Dirty = true;

    public Canvas(int scale, SpriteSet pics)
    {
        Scale = scale; _pics = pics;
        for (int c = 33; c < 96; c++) _font[c] = pics.GetPatch($"STCFN{c:D3}");
        Resize(320);
    }

    /// <summary>Sets the virtual width (320 for 4:3, 356 for 16:9, …).</summary>
    public void Resize(int virtualWidth)
    {
        virtualWidth = Math.Max(320, virtualWidth);
        if (virtualWidth * Scale == Width && Screen.Length > 0) return;
        Width = virtualWidth * Scale; Height = 200 * Scale;
        Screen = new byte[Width * Height];
        Alpha = new byte[Width * Height];
    }

    public void Clear()
    {
        Array.Clear(Alpha);
        OffsetX = 0;
        Dirty = true;
    }

    public Patch Pic(string name) => _pics.GetPatch(name);

    /// <summary>Draws a patch with its offsets applied, like the original V_DrawPatch.</summary>
    public void DrawPatch(Patch p, int x, int y, byte[] colormap = null, byte alpha = 255)
    {
        if (p == null) return;
        x -= p.LeftOffset; y -= p.TopOffset;
        x += OffsetX;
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
                            if (xx >= 0 && xx < Width) { Screen[row + xx] = c; Alpha[row + xx] = alpha; }
                        }
                    }
                }
            }
        }
    }

    public void DrawPatch(string name, int x, int y) => DrawPatch(Pic(name), x, y);

    /// <summary>Full-screen 320×200 picture (INTERPIC, VICTORY2…) centred, with black side bars.</summary>
    public void DrawFullscreen(string name)
    {
        var p = Pic(name);
        int keep = OffsetX;
        OffsetX = 0;
        Fill(0, 0, VirtualWidth, 200, 0);
        OffsetX = keep + Center320;
        if (p != null) DrawPatch(p, p.LeftOffset, p.TopOffset);
        OffsetX = keep;
    }

    public void Fill(int x, int y, int w, int h, byte color, byte alpha = 255)
    {
        int s = Scale;
        x += OffsetX;
        for (int yy = Math.Max(0, y * s); yy < Math.Min(Height, (y + h) * s); yy++)
        {
            int row = yy * Width;
            for (int xx = Math.Max(0, x * s); xx < Math.Min(Width, (x + w) * s); xx++)
            {
                Screen[row + xx] = color; Alpha[row + xx] = alpha;
            }
        }
    }

    /// <summary>Dims an area: drawn pixels through a colormap, empty ones become translucent black.</summary>
    public void Darken(int x, int y, int w, int h, byte[] colormap, byte veil = 150)
    {
        int s = Scale;
        x += OffsetX;
        for (int yy = Math.Max(0, y * s); yy < Math.Min(Height, (y + h) * s); yy++)
        {
            int row = yy * Width;
            for (int xx = Math.Max(0, x * s); xx < Math.Min(Width, (x + w) * s); xx++)
            {
                int i = row + xx;
                if (Alpha[i] == 255) Screen[i] = colormap[Screen[i]];
                else { Screen[i] = 0; Alpha[i] = (byte)Math.Max(Alpha[i], veil); }
            }
        }
    }

    public int TextWidth(string text)
    {
        int w = 0;
        foreach (char ch in Fold(text))
        {
            int c = ch;
            if (c < 33 || c >= 96 || _font[c] == null) { w += 4; continue; }
            w += _font[c].Width;
        }
        return w;
    }

    /// <summary>The WAD font has only ASCII capitals: Czech letters lose their accents.</summary>
    public static string Fold(string text)
    {
        var sb = new System.Text.StringBuilder(text.Length);
        foreach (char ch in text.Normalize(System.Text.NormalizationForm.FormD))
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return sb.ToString().ToUpperInvariant();
    }

    public void DrawText(string text, int x, int y, byte[] colormap = null)
    {
        int cx = x;
        foreach (char ch in Fold(text))
        {
            if (ch == '\n') { cx = x; y += 9; continue; }
            int c = ch;
            if (c < 33 || c >= 96 || _font[c] == null) { cx += 4; continue; }
            DrawPatch(_font[c], cx, y, colormap);
            cx += _font[c].Width;
        }
    }

    public void DrawTextCentered(string text, int y, byte[] colormap = null) => DrawText(text, 160 - TextWidth(text) / 2, y, colormap);

    /// <summary>Line in overlay pixels (automap).</summary>
    public void Line(int x0, int y0, int x1, int y1, byte color, int maxY, byte alpha = 255)
    {
        int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
        int err = dx + dy;
        int guard = 0;
        while (guard++ < 8000)
        {
            if (x0 >= 0 && x0 < Width && y0 >= 0 && y0 < maxY) { Screen[y0 * Width + x0] = color; Alpha[y0 * Width + x0] = alpha; }
            if (x0 == x1 && y0 == y1) break;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
        }
    }

    /// <summary>Overlay pixel as 0xAABBGGRR through a palette.</summary>
    public void ToRgba(uint[] pal, uint[] dst)
    {
        for (int i = 0; i < Screen.Length; i++)
        {
            byte a = Alpha[i];
            dst[i] = a == 0 ? 0u : (pal[Screen[i]] & 0x00FFFFFFu) | ((uint)a << 24);
        }
    }
}
