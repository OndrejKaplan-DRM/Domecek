using Raylib_cs;

namespace CsDoom.Desktop;

/// <summary>Start screen that lets the player pick which game (IWAD) to run when several are present.</summary>
internal static class IwadPicker
{
    public static string Choose(IReadOnlyList<string> iwads)
    {
        string chosen = Pick(iwads);
        // Let one frame pass so the key that confirmed the choice doesn't also hit the game menu.
        if (chosen != null) { Raylib.BeginDrawing(); Raylib.ClearBackground(Color.Black); Raylib.EndDrawing(); }
        return chosen;
    }

    private static string Pick(IReadOnlyList<string> iwads)
    {
        int sel = 0;
        while (!Raylib.WindowShouldClose())
        {
            int w = Raylib.GetScreenWidth(), h = Raylib.GetScreenHeight();
            int size = Math.Max(20, h / 22), line = size * 2;
            int top = h / 2 - iwads.Count * line / 2;

            if (Raylib.IsKeyPressed(KeyboardKey.Down) || Raylib.IsKeyPressed(KeyboardKey.S)) sel = (sel + 1) % iwads.Count;
            if (Raylib.IsKeyPressed(KeyboardKey.Up) || Raylib.IsKeyPressed(KeyboardKey.W)) sel = (sel + iwads.Count - 1) % iwads.Count;
            for (int i = 0; i < iwads.Count && i < 9; i++)
                if (Raylib.IsKeyPressed(KeyboardKey.One + i)) return iwads[i];
            var mouse = Raylib.GetMousePosition();
            int hover = (int)((mouse.Y - top + line / 4) / line);
            if (hover >= 0 && hover < iwads.Count && Raylib.GetMouseDelta() != System.Numerics.Vector2.Zero) sel = hover;
            if (Raylib.IsMouseButtonPressed(MouseButton.Left) && hover >= 0 && hover < iwads.Count) return iwads[hover];
            if (Raylib.IsKeyPressed(KeyboardKey.Enter) || Raylib.IsKeyPressed(KeyboardKey.KpEnter) || Raylib.IsKeyPressed(KeyboardKey.Space)) return iwads[sel];
            if (Raylib.IsKeyPressed(KeyboardKey.Escape)) return null;

            Raylib.BeginDrawing();
            Raylib.ClearBackground(new Color(20, 6, 6, 255));
            string title = "CsDoom - choose a game";
            Raylib.DrawText(title, (w - Raylib.MeasureText(title, size + 8)) / 2, top - line * 2, size + 8, new Color(220, 40, 30, 255));
            for (int i = 0; i < iwads.Count; i++)
            {
                string text = $"{i + 1}.  {Options.DisplayName(iwads[i])}";
                var color = i == sel ? Color.Yellow : new Color(200, 200, 200, 255);
                int x = (w - Raylib.MeasureText(text, size)) / 2;
                if (i == sel) Raylib.DrawText(">", x - size * 2, top + i * line, size, Color.Yellow);
                Raylib.DrawText(text, x, top + i * line, size, color);
            }
            string hint = "Up/Down + Enter, mouse, or the number key.  Esc quits.";
            Raylib.DrawText(hint, (w - Raylib.MeasureText(hint, size / 2 + 4)) / 2, h - line, size / 2 + 4, Color.Gray);
            Raylib.EndDrawing();
        }
        return null;
    }
}
