namespace CsDoom.Desktop;

/// <summary>Command-line options in the style of the original executable.</summary>
public sealed class Options
{
    public string Iwad;
    public readonly List<string> Pwads = new();
    public string Warp;
    public int Skill = 3;
    public int Scale = 2;
    public int WindowWidth = 1280, WindowHeight = 960;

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
                case "-window":
                {
                    var p = Next().Split('x', 'X');
                    o.WindowWidth = int.Parse(p[0]); o.WindowHeight = int.Parse(p[1]);
                    break;
                }
            }
        }
        o.Iwad ??= FindIwad();
        if (o.Iwad == null)
            throw new FileNotFoundException(
                "No IWAD found. Put doom1.wad, doom.wad or freedoom1.wad next to CsDoom.exe (or in a 'wad' folder), or use -iwad <file>.");
        return o;
    }

    private static string FindIwad()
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
                if (hit != null) return hit;
            }
        return null;
    }
}
