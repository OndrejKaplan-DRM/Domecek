using System.Numerics;
using System.Reflection;
using Domecek.Game;
using Raylib_cs;

namespace Domecek.Desktop;

internal enum Face { Display, Text, Bold }

/// <summary>Interface fonts, rasterised by raylib at the exact pixel size needed (no scaled bitmaps).</summary>
internal sealed class UiFonts : IDisposable
{
    private readonly Dictionary<(Face, int), Font> _cache = new();
    private readonly Dictionary<Face, byte[]> _data = new();
    private static readonly int[] Codepoints = BuildCodepoints();

    private static int[] BuildCodepoints()
    {
        var list = new List<int>();
        for (int c = 32; c < 127; c++) list.Add(c);
        for (int c = 160; c < 256; c++) list.Add(c);
        foreach (char c in "ČčĎďĚěŇňŘřŠšŤťŮůŽžĹĺĽľŔŕŐőŰűŁłŚśŹźŻżĆćŃńĄąĘę–—…·•°←↑→↓„“”‘’×‹›") list.Add(c);
        return list.Distinct().ToArray();
    }

    public UiFonts()
    {
        _data[Face.Display] = Load("Anton-Regular.ttf");
        _data[Face.Text] = Load("FiraSans-Regular.ttf");
        _data[Face.Bold] = Load("FiraSans-SemiBold.ttf");
    }

    private static byte[] Load(string name)
    {
        using var st = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (st == null) return null;
        using var ms = new MemoryStream();
        st.CopyTo(ms);
        return ms.ToArray();
    }

    public Font Get(Face f, float px)
    {
        int size = Math.Max(8, (int)MathF.Round(px / 2) * 2);
        if (_cache.TryGetValue((f, size), out var font)) return font;
        var data = _data[f];
        font = data == null ? Raylib.GetFontDefault() : Raylib.LoadFontFromMemory(".ttf", data, size, Codepoints, Codepoints.Length);
        Raylib.SetTextureFilter(font.Texture, TextureFilter.Bilinear);
        _cache[(f, size)] = font;
        return font;
    }

    public void Dispose()
    {
        foreach (var f in _cache.Values) if (f.Texture.Id != Raylib.GetFontDefault().Texture.Id) Raylib.UnloadFont(f);
        _cache.Clear();
    }
}

/// <summary>
/// Menus, options, HUD, messages, automap and the intermission, drawn at the window's own
/// resolution: vector shapes and TrueType text, one colour scheme (warm orange on charcoal).
/// </summary>
internal sealed class Ui : IDisposable
{
    private GameSession _s;
    private readonly UiFonts _f = new();
    public GameSession Session { set => _s = value; }
    public Font Font(Face f, float px) => _f.Get(f, px);
    private int _w, _h;

    public static readonly Color Accent = new(236, 122, 44, 255), Red = new(204, 58, 44, 255), TextC = new(244, 238, 230, 255),
        Dim = new(170, 158, 146, 255), Shadow = new(0, 0, 0, 170), PanelA = new(12, 10, 9, 232), PanelB = new(12, 10, 9, 120);

    /// <summary>Clickable rows of the menu drawn last frame.</summary>
    public readonly List<(Rectangle row, Rectangle bar, Rectangle left, Rectangle right, int index)> Hits = new();

    public Ui(GameSession s) { _s = s; }

    // ------------------------------------------------------------------ text helpers

    private float H(float k) => _h * k;
    private static Color A(Color c, float a) => new(c.R, c.G, c.B, (byte)Math.Clamp(c.A * a, 0, 255));

    private float Spacing(Face f, float px) => f == Face.Display ? px * 0.035f : px * 0.01f;

    public Vector2 Measure(Face f, float px, string s) => Raylib.MeasureTextEx(_f.Get(f, px), s, MathF.Round(px / 2) * 2, Spacing(f, px));

    /// <summary>align: 0 left, 1 centre, 2 right. Returns the width.</summary>
    public float Text(Face f, float px, string s, float x, float y, Color c, int align = 0, bool shadow = true)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        var font = _f.Get(f, px);
        float size = MathF.Round(px / 2) * 2;
        var m = Raylib.MeasureTextEx(font, s, size, Spacing(f, px));
        if (align == 1) x -= m.X / 2; else if (align == 2) x -= m.X;
        x = MathF.Round(x); y = MathF.Round(y);
        if (shadow)
        {
            float o = Math.Max(1, size / 18);
            Raylib.DrawTextEx(font, s, new Vector2(x + o, y + o), size, Spacing(f, px), A(Shadow, c.A / 255f));
        }
        Raylib.DrawTextEx(font, s, new Vector2(x, y), size, Spacing(f, px), c);
        return m.X;
    }

    // ------------------------------------------------------------------ frame

    public void Draw(int w, int h)
    {
        _w = w; _h = h;
        Hits.Clear();
        switch (_s.State)
        {
            case SessionState.Title:
                if (!_s.MenuActive && (_s.GameTic / 20) % 2 == 0) Text(Face.Display, H(0.045f), Lang.T("Press Enter").ToUpperInvariant(), w / 2f, H(0.80f), TextC, 1);
                break;
            case SessionState.Finished:
                Raylib.DrawRectangle(0, 0, w, h, new Color(0, 0, 0, 160));
                Text(Face.Display, H(0.07f), Lang.T("The episode is over. Well done.").ToUpperInvariant(), w / 2f, H(0.42f), Accent, 1);
                break;
            case SessionState.Playing:
                DrawPlaying();
                break;
            case SessionState.Intermission:
                DrawIntermission();
                break;
        }
        if (_s.MenuActive) DrawMenu();
    }

    // ------------------------------------------------------------------ menus

    private void DrawMenu()
    {
        var p = _s.Menu.Current;
        if (p == null) return;
        bool title = _s.State == SessionState.Title && p.TitleKey == null;
        if (title) { DrawMainTitle(p); return; }

        float pw = Math.Max(_w * 0.40f, Math.Min(_w, H(0.95f)));
        if (p.Overlay || _s.State != SessionState.Title) Raylib.DrawRectangle(0, 0, _w, _h, new Color(0, 0, 0, 70));
        Raylib.DrawRectangleGradientH(0, 0, (int)pw, _h, PanelA, PanelB);
        Raylib.DrawRectangle((int)pw, 0, Math.Max(2, (int)H(0.003f)), _h, A(Accent, 0.55f));
        float x0 = H(0.085f), x1 = pw - H(0.06f);
        float ty = H(0.085f);
        Text(Face.Display, H(0.075f), (p.Title ?? "").ToUpperInvariant(), x0, ty, Accent);
        Raylib.DrawRectangle((int)x0, (int)(ty + H(0.10f)), (int)H(0.09f), Math.Max(2, (int)H(0.004f)), Accent);

        float rowH = H(p.Info ? 0.052f : 0.064f), px = H(p.Info ? 0.031f : 0.037f);
        float y = H(0.25f);
        for (int i = 0; i < p.Items.Count; i++)
        {
            var it = p.Items[i];
            bool sel = i == p.Cursor && it.Selectable;
            if (it.Kind == MenuItemKind.Action && it.Key == "Back") y += rowH * 0.35f;
            var row = new Rectangle(x0 - H(0.03f), y - rowH * 0.18f, x1 - x0 + H(0.06f), rowH);
            if (sel)
            {
                Raylib.DrawRectangleRec(row, A(Accent, 0.16f));
                Raylib.DrawRectangle((int)row.X, (int)row.Y, Math.Max(3, (int)H(0.005f)), (int)row.Height, Accent);
            }
            var col = !it.Selectable ? Dim : sel ? TextC : A(TextC, 0.82f);
            Text(sel ? Face.Bold : Face.Text, px, it.Text, x0, y, col);
            var bar = new Rectangle(); var left = new Rectangle(); var right = new Rectangle();
            switch (it.Kind)
            {
                case MenuItemKind.Info:
                    Text(Face.Bold, px, it.Detail, x0 + (x1 - x0) * 0.48f, y, A(Accent, 0.95f));
                    break;
                case MenuItemKind.Toggle:
                {
                    bool on = it.Value() == Lang.T("On");
                    float tw = H(0.058f), th = H(0.028f);
                    var r = new Rectangle(x1 - tw, y + (px - th) * 0.55f, tw, th);
                    Raylib.DrawRectangleRounded(r, 1, 12, on ? Accent : new Color(70, 62, 56, 255));
                    float kx = on ? r.X + r.Width - th / 2 : r.X + th / 2;
                    Raylib.DrawCircle((int)kx, (int)(r.Y + th / 2), th * 0.38f, TextC);
                    Text(Face.Text, px * 0.8f, it.Value(), r.X - H(0.015f), y + px * 0.1f, Dim, 2, false);
                    break;
                }
                case MenuItemKind.Slider:
                {
                    string v = it.Value();
                    float vw = Measure(Face.Bold, px, "000 %").X;
                    Text(Face.Bold, px, v, x1, y, sel ? Accent : TextC, 2);
                    float bw = Math.Min(H(0.26f), (x1 - x0) * 0.42f), bh = Math.Max(4, H(0.008f));
                    bar = new Rectangle(x1 - vw - H(0.03f) - bw, y + px * 0.55f - bh / 2, bw, bh);
                    float f = Math.Clamp(it.Fraction(), 0, 1);
                    Raylib.DrawRectangleRounded(bar, 1, 8, new Color(70, 62, 56, 255));
                    Raylib.DrawRectangleRounded(new Rectangle(bar.X, bar.Y, bar.Width * f, bar.Height), 1, 8, Accent);
                    Raylib.DrawCircle((int)(bar.X + bar.Width * f), (int)(bar.Y + bh / 2), bh * 1.4f, sel ? TextC : new Color(220, 210, 200, 255));
                    bar = new Rectangle(bar.X - bh * 2, bar.Y - rowH * 0.3f, bar.Width + bh * 4, rowH * 0.6f + bh);
                    break;
                }
                case MenuItemKind.Choice:
                {
                    string v = it.Value();
                    float vw = Measure(Face.Bold, px, v).X;
                    float arrow = Measure(Face.Bold, px, "‹").X;
                    Text(Face.Bold, px, "›", x1, y, sel ? Accent : Dim, 2);
                    Text(Face.Bold, px, v, x1 - arrow - H(0.015f), y, sel ? TextC : A(TextC, 0.85f), 2);
                    Text(Face.Bold, px, "‹", x1 - arrow - vw - H(0.03f), y, sel ? Accent : Dim, 2);
                    left = new Rectangle(x1 - 2 * arrow - vw - H(0.04f), row.Y, arrow + H(0.02f), row.Height);
                    right = new Rectangle(x1 - arrow - H(0.01f), row.Y, arrow + H(0.03f), row.Height);
                    break;
                }
            }
            if (it.Selectable) Hits.Add((row, bar, left, right, i));
            y += rowH;
        }
        // Hint for the selected item, then the keys.
        var cur = p.Items.Count > 0 ? p.Items[Math.Clamp(p.Cursor, 0, p.Items.Count - 1)] : null;
        if (cur?.Hint != null) Wrap(Face.Text, H(0.028f), cur.Hint, x0, H(0.835f), x1 - x0, Dim);
        Footer(x0, H(0.935f));
    }

    private void Footer(float x, float y)
    {
        string s = $"↑ ↓  {Lang.T("select")}     ← →  {Lang.T("change")}     Enter  {Lang.T("confirm")}     Esc  {Lang.T("back")}";
        Text(Face.Text, H(0.024f), s, x, y, A(Dim, 0.9f), 0, false);
    }

    private void Wrap(Face f, float px, string s, float x, float y, float width, Color c)
    {
        var words = s.Split(' ');
        string line = "";
        foreach (var w in words)
        {
            string t = line.Length == 0 ? w : line + " " + w;
            if (Measure(f, px, t).X > width && line.Length > 0) { Text(f, px, line, x, y, c, 0, false); y += px * 1.3f; line = w; }
            else line = t;
        }
        Text(f, px, line, x, y, c, 0, false);
    }

    /// <summary>Main menu over the attract scene: the 3D logo above, big centred items below.</summary>
    private void DrawMainTitle(Menu.Page p)
    {
        Raylib.DrawRectangleGradientV(0, (int)H(0.45f), _w, (int)H(0.55f), new Color(0, 0, 0, 0), new Color(0, 0, 0, 170));
        float px = H(0.058f), rowH = H(0.082f);
        float y = H(0.47f);
        for (int i = 0; i < p.Items.Count; i++)
        {
            var it = p.Items[i];
            bool sel = i == p.Cursor;
            string t = it.Text.ToUpperInvariant();
            float tw = Measure(Face.Display, px, t).X;
            float cx = _w / 2f;
            Text(Face.Display, px, t, cx, y, sel ? Accent : A(TextC, 0.86f), 1);
            if (sel)
            {
                float bw = H(0.05f), bh = Math.Max(3, H(0.006f));
                Raylib.DrawRectangle((int)(cx - tw / 2 - bw - H(0.025f)), (int)(y + px * 0.55f), (int)bw, (int)bh, Accent);
                Raylib.DrawRectangle((int)(cx + tw / 2 + H(0.025f)), (int)(y + px * 0.55f), (int)bw, (int)bh, Accent);
            }
            Hits.Add((new Rectangle(cx - tw / 2 - H(0.04f), y - rowH * 0.1f, tw + H(0.08f), rowH * 0.95f), new Rectangle(), new Rectangle(), new Rectangle(), i));
            y += rowH;
        }
        Text(Face.Text, H(0.024f), Lang.T("Jump: Space   ·   Crouch: C or left Ctrl"), _w / 2f, H(0.875f), A(Dim, 0.9f), 1, false);
        Footer(_w / 2f - Measure(Face.Text, H(0.024f), $"↑ ↓  {Lang.T("select")}     ← →  {Lang.T("change")}     Enter  {Lang.T("confirm")}     Esc  {Lang.T("back")}").X / 2, H(0.93f));
        Text(Face.Text, H(0.021f), "Domeček 2.0", _w - H(0.03f), _h - H(0.045f), A(Dim, 0.7f), 2, false);
    }

    // ------------------------------------------------------------------ playing

    private void DrawPlaying()
    {
        var w = _s.World;
        var p = _s.Player;
        if (w == null) return;
        if (_s.Automap.Active) DrawAutomap(w, p);
        if (_s.HudMode == HudStyle.Modern && !_s.MenuActive) DrawHud(p);
        if (_s.HudMode != HudStyle.Off && !_s.Automap.Active && !_s.MenuActive) Crosshair();
        if (p.Message != null && p.MessageTics > 0 && _s.ShowMessages)
        {
            float a = Math.Clamp(p.MessageTics / 17f, 0, 1);
            Text(Face.Bold, H(0.032f), Lang.Message(p.Message), H(0.035f), H(0.03f), A(TextC, a));
        }
        if (p.Health <= 0 && !_s.MenuActive)
            Text(Face.Display, H(0.05f), Lang.T("Press use to restart").ToUpperInvariant(), _w / 2f, H(0.40f), TextC, 1);
    }

    private void Crosshair()
    {
        float cx = _w / 2f, cy = _h / 2f;
        float arm = H(0.012f), gap = H(0.006f), t = Math.Max(1.5f, H(0.0022f));
        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            var a = new Vector2(cx + dx * gap, cy + dy * gap);
            var b = new Vector2(cx + dx * (gap + arm), cy + dy * (gap + arm));
            Raylib.DrawLineEx(a, b, t + 2, new Color(0, 0, 0, 120));
            Raylib.DrawLineEx(a, b, t, new Color(255, 255, 255, 210));
        }
    }

    private void DrawHud(Player p)
    {
        float m = H(0.035f), big = H(0.078f);
        float baseY = _h - m - big;
        // Health
        float x = m;
        float ic = H(0.05f);
        HealthIcon(x, baseY + big * 0.5f - ic / 2, ic);
        x += ic + H(0.015f);
        var hc = p.Health <= 25 ? Red : TextC;
        x += Text(Face.Display, big, $"{Math.Max(0, p.Health)}", x, baseY, hc) + H(0.04f);
        // Armour
        if (p.Armor > 0 || true)
        {
            ArmorIcon(x, baseY + big * 0.5f - ic / 2, ic, p.ArmorType == 2 ? new Color(80, 130, 230, 255) : new Color(90, 190, 90, 255), p.Armor > 0);
            x += ic + H(0.015f);
            Text(Face.Display, big, $"{p.Armor}", x, baseY, p.Armor > 0 ? TextC : Dim);
        }
        // Keys above
        float kx = m, ky = baseY - H(0.045f);
        Color[] kc = { new(70, 110, 230, 255), new(230, 200, 60, 255), new(220, 60, 50, 255) };
        for (int k = 0; k < 6; k++)
        {
            if (!p.Cards[k]) continue;
            var c = kc[k % 3];
            if (k < 3) Raylib.DrawRectangleRounded(new Rectangle(kx, ky, H(0.022f), H(0.032f)), 0.3f, 6, c);
            else Raylib.DrawCircle((int)(kx + H(0.011f)), (int)(ky + H(0.016f)), H(0.014f), c);
            kx += H(0.032f);
        }
        // Ammunition of the current weapon, right
        var wi = WeaponDefs.Info[(int)p.ReadyWeapon];
        float rx = _w - m;
        if (wi.Ammo != AmmoType.NoAmmo)
        {
            int a = p.Ammo[(int)wi.Ammo], max = p.MaxAmmo[(int)wi.Ammo];
            float sw = Text(Face.Display, H(0.034f), $"/ {max}", rx, baseY + big - H(0.045f), Dim, 2);
            Text(Face.Display, big, $"{a}", rx - sw - H(0.012f), baseY, a == 0 ? Red : TextC, 2);
        }
        // Owned weapon slots
        float sx = rx, sy = baseY - H(0.05f);
        for (int slot = 7; slot >= 1; slot--)
        {
            bool owned = slot switch
            {
                1 => true,
                2 => p.Weapons[(int)WeaponType.Pistol],
                3 => p.Weapons[(int)WeaponType.Shotgun] || p.Weapons[(int)WeaponType.SuperShotgun],
                4 => p.Weapons[(int)WeaponType.Chaingun],
                5 => p.Weapons[(int)WeaponType.Missile],
                6 => p.Weapons[(int)WeaponType.Plasma],
                _ => p.Weapons[(int)WeaponType.Bfg],
            };
            bool cur = SlotOf(p.ReadyWeapon) == slot;
            float tw = Text(Face.Bold, H(0.03f), $"{slot}", sx, sy, cur ? Accent : owned ? TextC : A(Dim, 0.45f), 2);
            if (cur) Raylib.DrawRectangle((int)(sx - tw), (int)(sy + H(0.036f)), (int)tw, Math.Max(2, (int)H(0.003f)), Accent);
            sx -= tw + H(0.018f);
        }
        // Power-ups with time left
        float py = m;
        void Power(PowerType t, string cs, string en, Color c)
        {
            int left = p.Powers[(int)t];
            if (left <= 0) return;
            string name = Lang.Current == Language.Cs ? cs : en;
            Text(Face.Bold, H(0.028f), $"{name}  {left / World.TicRate} s", _w - m, py, c, 2);
            py += H(0.04f);
        }
        Power(PowerType.Invulnerability, "Nezranitelnost", "Invulnerable", new Color(240, 240, 240, 255));
        Power(PowerType.IronFeet, "Ochranný oblek", "Radiation suit", new Color(110, 220, 110, 255));
        Power(PowerType.Invisibility, "Neviditelnost", "Invisible", new Color(170, 170, 255, 255));
        Power(PowerType.Infrared, "Noční vidění", "Light amp", new Color(255, 230, 140, 255));
    }

    private static int SlotOf(WeaponType w) => w switch
    {
        WeaponType.Fist or WeaponType.Chainsaw => 1, WeaponType.Pistol => 2, WeaponType.Shotgun or WeaponType.SuperShotgun => 3,
        WeaponType.Chaingun => 4, WeaponType.Missile => 5, WeaponType.Plasma => 6, _ => 7,
    };

    private void HealthIcon(float x, float y, float s)
    {
        var r = new Rectangle(x, y, s, s);
        Raylib.DrawRectangleRounded(new Rectangle(x + 2, y + 2, s, s), 0.25f, 8, Shadow);
        Raylib.DrawRectangleRounded(r, 0.25f, 8, new Color(236, 230, 222, 255));
        float t = s * 0.22f;
        Raylib.DrawRectangle((int)(x + s / 2 - t / 2), (int)(y + s * 0.18f), (int)t, (int)(s * 0.64f), Red);
        Raylib.DrawRectangle((int)(x + s * 0.18f), (int)(y + s / 2 - t / 2), (int)(s * 0.64f), (int)t, Red);
    }

    private void ArmorIcon(float x, float y, float s, Color c, bool on)
    {
        var col = on ? c : A(Dim, 0.6f);
        var top = new Vector2(x + s / 2, y);
        Vector2 P(float u, float v) => new(x + u * s, y + v * s);
        // A shield: rounded top, pointed bottom.
        var pts = new[] { P(0.5f, 0), P(0.06f, 0.14f), P(0.1f, 0.55f), P(0.5f, 1), P(0.9f, 0.55f), P(0.94f, 0.14f) };
        for (int i = 1; i + 1 < pts.Length; i++) Tri(pts[0], pts[i], pts[i + 1], col);
        Tri(P(0.5f, 0.18f), P(0.5f, 0.82f), P(0.24f, 0.25f), A(new Color(255, 255, 255, 255), 0.25f));
        _ = top;
    }

    /// <summary>raylib only fills counter-clockwise triangles: draw whichever way round it is given.</summary>
    private static void Tri(Vector2 a, Vector2 b, Vector2 c, Color col)
    {
        float cross = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (cross < 0) Raylib.DrawTriangle(a, b, c, col); else Raylib.DrawTriangle(a, c, b, col);
    }

    // ------------------------------------------------------------------ automap

    private void DrawAutomap(World w, Player p)
    {
        Raylib.DrawRectangle(0, 0, _w, _h, new Color(6, 5, 5, 225));
        double z = _s.Automap.Zoom * _h / 200.0;
        double cx = _w / 2.0, cy = _h / 2.0;
        bool all = p.Powers[(int)PowerType.AllMap] > 0;
        float th = Math.Max(1.5f, H(0.0021f));
        foreach (var l in w.Level.Lines)
        {
            bool seen = (l.Flags & Map.LineFlags.Mapped) != 0;
            if ((l.Flags & Map.LineFlags.DontDraw) != 0) continue;
            if (!seen && !all) continue;
            Color c;
            if (!seen) c = new Color(120, 120, 120, 200);
            else if (l.BackSector == null || (l.Flags & Map.LineFlags.Secret) != 0) c = new Color(222, 80, 56, 255);
            else if (l.FrontSector.FloorHeight != l.BackSector.FloorHeight) c = new Color(196, 140, 74, 255);
            else if (l.FrontSector.CeilingHeight != l.BackSector.CeilingHeight) c = new Color(226, 206, 90, 255);
            else continue;
            var a = new Vector2((float)(cx + (l.V1.X - p.Mo.X) * z), (float)(cy - (l.V1.Y - p.Mo.Y) * z));
            var b = new Vector2((float)(cx + (l.V2.X - p.Mo.X) * z), (float)(cy - (l.V2.Y - p.Mo.Y) * z));
            if (Math.Max(a.X, b.X) < 0 || Math.Min(a.X, b.X) > _w || Math.Max(a.Y, b.Y) < 0 || Math.Min(a.Y, b.Y) > _h) continue;
            Raylib.DrawLineEx(a, b, th, c);
        }
        // Player arrow
        double ang = p.Mo.Angle;
        float s = H(0.022f);
        Vector2 Pt(double fx, double fy) => new((float)(cx + (fx * Math.Cos(ang) - fy * Math.Sin(ang)) * s), (float)(cy - (fx * Math.Sin(ang) + fy * Math.Cos(ang)) * s));
        Tri(Pt(1.2, 0), Pt(-0.8, 0.7), Pt(-0.8, -0.7), Accent);
        float m = H(0.035f);
        Text(Face.Display, H(0.05f), _s.CurrentMap, m, m, Accent);
        int Pc(int a, int b) => b == 0 ? 100 : a * 100 / b;
        string stats = $"{Lang.T("Kills")} {Pc(p.KillCount, w.TotalKills)} %    {Lang.T("Items")} {Pc(p.ItemCount, w.TotalItems)} %    {Lang.T("Secrets")} {Pc(p.SecretCount, w.TotalSecrets)} %    {Lang.T("Time")} {w.LevelTime / 35 / 60}:{w.LevelTime / 35 % 60:D2}";
        Text(Face.Bold, H(0.03f), stats, m, _h - m - H(0.04f) - (_s.HudMode == HudStyle.Modern ? H(0.16f) : 0), TextC);
    }

    // ------------------------------------------------------------------ intermission

    private void DrawIntermission()
    {
        var st = _s.Stats;
        float t = _s.IntermissionTics / 35f;
        Raylib.DrawRectangle(0, 0, _w, _h, new Color(0, 0, 0, 110));
        float pw = Math.Min(_w * 0.8f, H(1.05f)), ph = H(0.66f);
        float px = (_w - pw) / 2, py = H(0.15f);
        Raylib.DrawRectangleRounded(new Rectangle(px, py, pw, ph), 0.04f, 8, PanelA);
        Raylib.DrawRectangle((int)px, (int)py, (int)pw, Math.Max(3, (int)H(0.005f)), Accent);
        Text(Face.Display, H(0.075f), $"{st.map}  {Lang.T("finished")}".ToUpperInvariant(), _w / 2f, py + H(0.045f), Accent, 1);
        int Pc(int a, int b) => b == 0 ? 100 : a * 100 / b;
        var rows = new (string, int, string)[]
        {
            ("Kills", Pc(st.kills, st.totalK), "%"), ("Items", Pc(st.items, st.totalI), "%"), ("Secrets", Pc(st.secrets, st.totalS), "%"),
        };
        float y = py + H(0.19f);
        float lx = px + pw * 0.16f, vx = px + pw * 0.84f;
        for (int i = 0; i < rows.Length; i++)
        {
            float local = t - 0.4f - i * 0.5f;
            if (local < 0) break;
            int shown = (int)Math.Min(rows[i].Item2, local * 140);
            Text(Face.Bold, H(0.042f), Lang.T(rows[i].Item1), lx, y, TextC);
            Text(Face.Display, H(0.05f), $"{shown} {rows[i].Item3}", vx, y - H(0.006f), shown >= 100 ? Accent : TextC, 2);
            y += H(0.075f);
        }
        if (t > 2.0f)
        {
            Text(Face.Bold, H(0.042f), Lang.T("Time"), lx, y, TextC);
            Text(Face.Display, H(0.05f), $"{st.time / 60}:{st.time % 60:D2}", vx, y - H(0.006f), TextC, 2);
        }
        if (_s.NextMapName != null) Text(Face.Bold, H(0.034f), $"{Lang.T("Next")}: {_s.NextMapName}", _w / 2f, py + ph - H(0.095f), Dim, 1);
        if (_s.IntermissionTics > 35 && (_s.IntermissionTics / 16) % 2 == 0)
            Text(Face.Text, H(0.028f), Lang.T("Press fire or Enter"), _w / 2f, py + ph + H(0.03f), TextC, 1);
    }

    // ------------------------------------------------------------------ input

    /// <summary>Mouse over and clicks on the menu (call before the game handles keys).</summary>
    public void Mouse()
    {
        if (!_s.MenuActive || Hits.Count == 0) return;
        var mp = Raylib.GetMousePosition();
        var md = Raylib.GetMouseDelta();
        float wheel = Raylib.GetMouseWheelMove();
        if (wheel > 0.1f) _s.HandleKey(MenuKey.Up);
        else if (wheel < -0.1f) _s.HandleKey(MenuKey.Down);
        foreach (var (row, bar, left, right, index) in Hits)
        {
            if (!Raylib.CheckCollisionPointRec(mp, row)) continue;
            if (md.X != 0 || md.Y != 0) _s.Menu.Hover(index);
            if (Raylib.IsMouseButtonPressed(MouseButton.Left))
            {
                if (bar.Width > 0 && Raylib.CheckCollisionPointRec(mp, bar)) _s.Menu.Click(index, Math.Clamp((mp.X - bar.X) / bar.Width, 0, 1));
                else if (left.Width > 0 && Raylib.CheckCollisionPointRec(mp, left)) _s.Menu.Click(index, side: -1);
                else if (right.Width > 0 && Raylib.CheckCollisionPointRec(mp, right)) _s.Menu.Click(index, side: 1);
                else _s.Menu.Click(index);
            }
            else if (Raylib.IsMouseButtonDown(MouseButton.Left) && bar.Width > 0 && Raylib.CheckCollisionPointRec(mp, bar) && md.X != 0)
                _s.Menu.Click(index, Math.Clamp((mp.X - bar.X) / bar.Width, 0, 1));
            break;
        }
        if (Raylib.IsMouseButtonPressed(MouseButton.Right)) _s.HandleKey(MenuKey.Back);
    }

    /// <summary>A loading screen in the interface style (before the game is ready).</summary>
    public void Loading(string text, int w, int h)
    {
        _w = w; _h = h;
        Raylib.ClearBackground(new Color(14, 11, 9, 255));
        Text(Face.Display, H(0.11f), "DOMEČEK", w / 2f, H(0.36f), Accent, 1);
        Text(Face.Text, H(0.032f), text, w / 2f, H(0.52f), Dim, 1, false);
    }

    public void Dispose() => _f.Dispose();
}
