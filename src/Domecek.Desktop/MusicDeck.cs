using Raylib_cs;

namespace Domecek.Desktop;

/// <summary>
/// Recorded soundtrack (e.g. tracks made with Suno): put files into a "music" folder next to the
/// game, named after the original music lump — D_E1M1.ogg, D_RUNNIN.mp3, D_INTRO.ogg … (the
/// "D_" may be left out; ogg, mp3, wav, flac and qoa work). When a track exists it plays instead
/// of the synthesiser, looping; missing tracks fall back to the synthesiser.
/// </summary>
public sealed class MusicDeck : IDisposable
{
    private readonly GameSession _s;
    private readonly string _dir;
    private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);
    private Music _music;
    private bool _loaded;
    private string _for;
    private static readonly string[] Ext = { ".ogg", ".mp3", ".wav", ".flac", ".qoa" };

    public MusicDeck(GameSession s, string dir)
    {
        _s = s; _dir = dir;
        Rescan();
    }

    public static string DefaultFolder() => Path.Combine(AppContext.BaseDirectory, "music");

    public int TrackCount => _files.Count;

    public void Rescan()
    {
        _files.Clear();
        foreach (var d in new[] { _dir, Path.Combine(Directory.GetCurrentDirectory(), "music") }.Distinct())
        {
            if (!Directory.Exists(d)) continue;
            foreach (var f in Directory.EnumerateFiles(d))
            {
                if (!Ext.Contains(Path.GetExtension(f).ToLowerInvariant())) continue;
                string n = Path.GetFileNameWithoutExtension(f).ToUpperInvariant();
                if (!n.StartsWith("D_")) n = "D_" + n;
                _files.TryAdd(n, f);
            }
        }
    }

    public void Update()
    {
        var synth = _s.Sound.Music;
        string want = synth?.Playing == true ? synth.CurrentName : null;
        if (want != _for)
        {
            Stop();
            _for = want;
            if (want != null && _files.TryGetValue(want, out var path))
            {
                try
                {
                    _music = Raylib.LoadMusicStream(path);
                    _loaded = _music.FrameCount > 0;
                    if (_loaded) { _music.Looping = true; Raylib.PlayMusicStream(_music); }
                }
                catch { _loaded = false; }
            }
        }
        _s.Sound.SynthMuted = _loaded;
        if (_loaded)
        {
            Raylib.SetMusicVolume(_music, _s.Sound.MusicVolume);
            Raylib.UpdateMusicStream(_music);
        }
    }

    private void Stop()
    {
        if (!_loaded) return;
        Raylib.StopMusicStream(_music);
        Raylib.UnloadMusicStream(_music);
        _loaded = false;
        _s.Sound.SynthMuted = false;
    }

    public void Dispose() => Stop();
}
