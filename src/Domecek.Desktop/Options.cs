namespace Domecek.Desktop;

/// <summary>Command-line options in the style of the original executable.</summary>
public sealed class Options
{
    public string Iwad;
    public readonly List<string> FoundIwads = new();
    public readonly List<string> Pwads = new();
    public string Warp;
    public int Skill = 3;
    public int Scale = 2;
    public int WindowWidth = 1600, WindowHeight = 900;
    public bool ShowFps;
    /// <summary>Testing: take a scripted series of screenshots into this folder and quit.</summary>
    public string AutoShots;

    private static readonly string[] IwadNames = { "doom.wad", "doomu.wad", "doom1.wad", "freedoom1.wad", "doom2.wad", "freedoom2.wad" };

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i].ToLowerInvariant();
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{a} needs a value");
            switch (a)
            {
                case "-iwad": o.Iwad = Next(); break;
                case "-file": o.Pwads.Add(Next()); break;
                case "-warp":
                {
                    string v = Next();
                    // "-warp 1 3" or "-warp E1M3"
                    if (v.Length == 1 && i + 1 < args.Length && args[i + 1].Length == 1) o.Warp = $"E{v}M{args[++i]}";
                    else o.Warp = v.ToUpperInvariant();
                    break;
                }
                case "-skill": o.Skill = Math.Clamp(int.Parse(Next()), 1, 5); break;
                case "-scale": o.Scale = Math.Clamp(int.Parse(Next()), 1, 4); break;
                case "-fps": o.ShowFps = true; break;
                case "-autoshots": o.AutoShots = Next(); break;
                case "-window":
                {
                    var p = Next().Split('x', 'X');
                    o.WindowWidth = int.Parse(p[0]); o.WindowHeight = int.Parse(p[1]);
                    break;
                }
            }
        }
        if (o.Iwad == null)
        {
            o.FoundIwads.AddRange(FindIwads());
            if (o.FoundIwads.Count == 0)
                throw new FileNotFoundException(
                    "No IWAD found. Put doom1.wad, doom.wad, doom2.wad or freedoom1.wad next to Domecek.exe (or in a 'wad' folder), or use -iwad <file>.");
            // With several games available the window lets the player choose.
            if (o.FoundIwads.Count == 1 || o.Warp != null) o.Iwad = o.FoundIwads[0];
        }
        return o;
    }

    /// <summary>Every known IWAD in the usual places, best first, one per file name.</summary>
    private static IEnumerable<string> FindIwads()
    {
        var dirs = new List<string> { AppContext.BaseDirectory, Directory.GetCurrentDirectory() };
        dirs.AddRange(dirs.Select(d => Path.Combine(d, "wad")).ToList());
        var env = Environment.GetEnvironmentVariable("DOOMWADDIR");
        if (!string.IsNullOrEmpty(env)) dirs.Insert(0, env);
        foreach (var name in IwadNames)
            foreach (var d in dirs)
            {
                if (!Directory.Exists(d)) continue;
                // Case-insensitive match (Linux file systems).
                var hit = Directory.EnumerateFiles(d).FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
                if (hit != null) { yield return hit; break; }
            }
    }

    public static string DisplayName(string path) => Path.GetFileName(path).ToLowerInvariant() switch
    {
        "doom.wad" => "DOOM",
        "doomu.wad" => "The Ultimate DOOM",
        "doom1.wad" => "DOOM (shareware)",
        "freedoom1.wad" => "Freedoom: Phase 1",
        "doom2.wad" => "DOOM II: Hell on Earth",
        "freedoom2.wad" => "Freedoom: Phase 2",
        var n => n,
    };
}
