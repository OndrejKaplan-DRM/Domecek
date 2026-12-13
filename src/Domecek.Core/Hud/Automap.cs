using Domecek.Game;
using Domecek.Map;

namespace Domecek.Hud;

/// <summary>North-up line map of seen walls, toggled with Tab.</summary>
public sealed class Automap
{
    public bool Active;
    public double Zoom = 0.2;   // screen pixels (320 space) per map unit

    public void ZoomIn() => Zoom = Math.Min(2, Zoom * 1.25);
    public void ZoomOut() => Zoom = Math.Max(0.03, Zoom / 1.25);

    public void Draw(Canvas c, World w, int viewHeight)
    {
        var p = w.Player;
        int s = c.Scale;
        // Translucent dark sheet over the 3D view.
        for (int i = 0; i < viewHeight * c.Width; i++) { c.Screen[i] = 0; c.Alpha[i] = 205; }
        double cx = c.Width / 2.0, cy = viewHeight / 2.0;
        double z = Zoom * s;
        bool all = p.Powers[(int)PowerType.AllMap] > 0;
        foreach (var l in w.Level.Lines)
        {
            bool seen = (l.Flags & LineFlags.Mapped) != 0;
            if ((l.Flags & LineFlags.DontDraw) != 0) continue;
            if (!seen && !all) continue;
            byte color;
            if (!seen) color = 99;
            else if (l.BackSector == null || (l.Flags & LineFlags.Secret) != 0) color = 176;
            else if (l.FrontSector.FloorHeight != l.BackSector.FloorHeight) color = 64;
            else if (l.FrontSector.CeilingHeight != l.BackSector.CeilingHeight) color = 231;
            else continue;
            int x0 = (int)(cx + (l.V1.X - p.Mo.X) * z), y0 = (int)(cy - (l.V1.Y - p.Mo.Y) * z);
            int x1 = (int)(cx + (l.V2.X - p.Mo.X) * z), y1 = (int)(cy - (l.V2.Y - p.Mo.Y) * z);
            if (Math.Max(x0, x1) < 0 || Math.Min(x0, x1) >= c.Width || Math.Max(y0, y1) < 0 || Math.Min(y0, y1) >= viewHeight) continue;
            c.Line(x0, y0, x1, y1, color, viewHeight);
        }
        // Player arrow
        double a = p.Mo.Angle;
        double len = 16 * s;
        var pts = new (double x, double y)[] { (len, 0), (-len * 0.6, len * 0.5), (-len * 0.3, 0), (-len * 0.6, -len * 0.5) };
        for (int i = 0; i < pts.Length; i++)
        {
            var (ax, ay) = pts[i]; var (bx, by) = pts[(i + 1) % pts.Length];
            int px0 = (int)(cx + ax * Math.Cos(a) - ay * Math.Sin(a)), py0 = (int)(cy - (ax * Math.Sin(a) + ay * Math.Cos(a)));
            int px1 = (int)(cx + bx * Math.Cos(a) - by * Math.Sin(a)), py1 = (int)(cy - (bx * Math.Sin(a) + by * Math.Cos(a)));
            c.Line(px0, py0, px1, py1, 209, viewHeight);
        }
        c.DrawText(w.Level.Name, 4, viewHeight / s - 14);
    }
}
