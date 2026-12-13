using Domecek.Game;
using Domecek.Wad;

namespace Domecek.Headless;

/// <summary>Menus: every page can be reached, every text has a Czech translation, values change and come back.</summary>
internal static class UiTests
{
    public static void Run(WadFile wad, Action<bool, string, string> check)
    {
        var s = new GameSession(wad, 1);
        var lang = Lang.Current;
        s.HandleKey(MenuKey.Enter);
        var keys = new HashSet<string>();
        var pages = new List<string>();
        Walk(s, s.Menu.Current, keys, pages, 0);
        while (s.MenuActive) s.HandleKey(MenuKey.Back);
        var missing = Lang.MissingCzech(keys).ToList();
        check(missing.Count == 0 && pages.Count >= 9, "menus are complete and translated", missing.Count == 0 ? $"{pages.Count} pages, {keys.Count} texts: {string.Join(", ", pages)}" : "no Czech for: " + string.Join(" | ", missing));

        // Options change and the change survives a reload of the settings.
        string dir = Path.Combine(Path.GetTempPath(), "domecek-ui-test");
        Directory.CreateDirectory(dir);
        s.SaveDirectory = Path.Combine(dir, "saves");
        int fov = s.FieldOfView;
        s.FieldOfView = 85; s.SurfaceDetail = 1; Lang.Current = Language.En;
        s.SaveSettings();
        s.FieldOfView = fov; s.SurfaceDetail = 2; Lang.Current = Language.Cs;
        var t = typeof(GameSession).GetMethod("LoadSettings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        t.Invoke(s, null);
        check(s.FieldOfView == 85 && s.SurfaceDetail == 1 && Lang.Current == Language.En, "settings are saved and loaded", $"fov {s.FieldOfView}, surface {s.SurfaceDetail}, language {Lang.Current}");
        Lang.Current = lang;

        // Game messages are translated (including the key-door message with its colour).
        Lang.Current = Language.Cs;
        string a = Lang.Message("Picked up a medikit."), b = Lang.Message("You need a blue key to open this door");
        check(a != "Picked up a medikit." && b.Contains("modrý"), "game messages are translated", $"\"{a}\", \"{b}\"");
        Lang.Current = lang;
    }

    private static readonly HashSet<string> DontEnter = new() { "Quit game", "Back", "Resume", "Restart level", "Quit to title", "New game" };

    private static void Walk(GameSession s, Menu.Page page, HashSet<string> keys, List<string> pages, int depth)
    {
        if (page == null || depth > 5) return;
        pages.Add(page.TitleKey ?? "Main");
        if (page.TitleKey != null) keys.Add(page.TitleKey);
        for (int i = 0; i < page.Items.Count; i++)
        {
            var it = page.Items[i];
            if (it.Key != null) keys.Add(it.Key);
            if (it.HintKey != null) keys.Add(it.HintKey);
            if (it.Kind != MenuItemKind.Action || it.Key == null || DontEnter.Contains(it.Key) || page.TitleKey == "Difficulty") continue;
            page.Cursor = i;
            s.HandleKey(MenuKey.Enter);
            var next = s.Menu.Current;
            if (next != null && next != page && !pages.Contains(next.TitleKey ?? "Main")) Walk(s, next, keys, pages, depth + 1);
            if (s.Menu.Current != page) s.HandleKey(MenuKey.Back);
        }
        // New game → episodes → difficulty: look, but do not start.
        int ng = page.Items.FindIndex(x => x.Key == "New game");
        if (ng >= 0)
        {
            page.Cursor = ng;
            s.HandleKey(MenuKey.Enter);
            var p2 = s.Menu.Current;
            if (p2 != page)
            {
                Walk(s, p2, keys, pages, depth + 1);
                if (p2.TitleKey == "Choose episode")
                {
                    p2.Cursor = 0;
                    s.HandleKey(MenuKey.Enter);
                    if (s.Menu.Current != p2) { Walk(s, s.Menu.Current, keys, pages, depth + 2); s.HandleKey(MenuKey.Back); }
                }
                s.HandleKey(MenuKey.Back);
            }
        }
    }
}
