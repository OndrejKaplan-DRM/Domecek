using Domecek.Game;
using Domecek.Wad;

namespace Domecek.Audio;

/// <summary>Decoded DMX sound lump (DS*): unsigned 8-bit mono PCM.</summary>
public sealed class SoundSample
{
    public string Name;
    public int Rate;
    public float[] Data;
}

/// <summary>
/// Software mixer producing interleaved 16-bit stereo. Sounds are positioned relative to
/// the listener each tic (distance attenuation and stereo separation like the original).
/// Implements ISoundSink so the world can start sounds directly.
/// </summary>
public sealed class SoundMixer : ISoundSink
{
    public const int OutputRate = 44100;
    private const int Channels = 16;
    private const double ClipDist = 1200, CloseDist = 160;

    private sealed class Channel
    {
        public SoundSample Sample;
        public double Pos, Step;
        public Mobj Origin;
        public double X, Y;
        public bool Positional;
        public float VolL, VolR;
    }

    private readonly WadFile _wad;
    private readonly Dictionary<string, SoundSample> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Channel[] _ch = new Channel[Channels];
    private readonly object _lock = new();
    public float MasterVolume = 0.8f;
    public float MusicVolume = 0.6f;
    public MusicPlayer Music;
    /// <summary>True while recorded music (the Suno folder) plays instead of the synthesiser.</summary>
    public bool SynthMuted;
    private float[] _musicBuf = Array.Empty<float>();
    public Mobj Listener;

    public SoundMixer(WadFile wad)
    {
        _wad = wad;
        for (int i = 0; i < Channels; i++) _ch[i] = new Channel();
    }

    public SoundSample Get(string name)
    {
        if (_cache.TryGetValue(name, out var s)) return s;
        s = Decode(name, _wad.TryGet("DS" + name));
        _cache[name] = s;
        return s;
    }

    public static SoundSample Decode(string name, byte[] d)
    {
        if (d == null || d.Length < 8 || BitConverter.ToUInt16(d, 0) != 3) return null;
        int rate = BitConverter.ToUInt16(d, 2);
        int count = BitConverter.ToInt32(d, 4);
        int start = 8, len = Math.Min(count, d.Length - 8);
        // DMX lumps pad 16 bytes on each side.
        if (len > 32) { start += 16; len -= 32; }
        var data = new float[len];
        for (int i = 0; i < len; i++) data[i] = (d[start + i] - 128) / 128f;
        return new SoundSample { Name = name, Rate = rate == 0 ? 11025 : rate, Data = data };
    }

    public void Start(string sound, Mobj origin, double x, double y)
    {
        var s = Get(sound);
        if (s == null) return;
        lock (_lock)
        {
            Channel c = null;
            // One sound per origin, as in the original.
            if (origin != null)
                foreach (var ch in _ch) if (ch.Sample != null && ch.Origin == origin) { c = ch; break; }
            if (c == null) foreach (var ch in _ch) if (ch.Sample == null) { c = ch; break; }
            if (c == null)
            {
                // Steal the quietest channel.
                c = _ch[0];
                foreach (var ch in _ch) if (ch.VolL + ch.VolR < c.VolL + c.VolR) c = ch;
            }
            c.Sample = s;
            c.Pos = 0;
            c.Step = (double)s.Rate / OutputRate;
            c.Origin = origin;
            c.X = x; c.Y = y;
            c.Positional = !(origin != null && origin == Listener) && !(origin == null && Listener != null && x == Listener.X && y == Listener.Y);
            Spatialize(c);
        }
    }

    private void Spatialize(Channel c)
    {
        if (!c.Positional || Listener == null) { c.VolL = c.VolR = 1f; return; }
        double sx = c.Origin?.X ?? c.X, sy = c.Origin?.Y ?? c.Y;
        double dx = sx - Listener.X, dy = sy - Listener.Y;
        double dist = World.ApproxDist(dx, dy);
        if (dist >= ClipDist) { c.VolL = c.VolR = 0; return; }
        double vol = dist < CloseDist ? 1 : (ClipDist - dist) / (ClipDist - CloseDist);
        double angle = Math.Atan2(dy, dx) - Listener.Angle;
        double sep = -Math.Sin(angle) * 0.75;   // -0.75 (left) .. 0.75 (right)
        if (dist < 1) sep = 0;
        c.VolL = (float)(vol * Math.Min(1, 1 - sep));
        c.VolR = (float)(vol * Math.Min(1, 1 + sep));
    }

    /// <summary>Called once per tic to follow moving sources.</summary>
    public void UpdatePositions()
    {
        lock (_lock)
        {
            foreach (var c in _ch)
            {
                if (c.Sample == null) continue;
                if (c.Origin != null && c.Origin.Removed) { c.X = c.Origin.X; c.Y = c.Origin.Y; c.Origin = null; }
                Spatialize(c);
            }
        }
    }

    public void StopAll()
    {
        lock (_lock) foreach (var c in _ch) { c.Sample = null; c.Origin = null; }
    }

    /// <summary>Mix the next frames into an interleaved stereo 16-bit buffer.</summary>
    public void Mix(short[] buffer, int frames)
    {
        lock (_lock)
        {
            if (_musicBuf.Length < frames * 2) _musicBuf = new float[frames * 2];
            Array.Clear(_musicBuf, 0, frames * 2);
            if (!SynthMuted) Music?.Render(_musicBuf, frames, MusicVolume);
            for (int f = 0; f < frames; f++)
            {
                float l = 0, r = 0;
                foreach (var c in _ch)
                {
                    var s = c.Sample;
                    if (s == null) continue;
                    int i = (int)c.Pos;
                    if (i >= s.Data.Length) { c.Sample = null; c.Origin = null; continue; }
                    float v = s.Data[i];
                    l += v * c.VolL; r += v * c.VolR;
                    c.Pos += c.Step;
                }
                l = l * MasterVolume * 0.6f + _musicBuf[f * 2];
                r = r * MasterVolume * 0.6f + _musicBuf[f * 2 + 1];
                buffer[f * 2] = (short)(MusicFx.Soft(l) * 32767);
                buffer[f * 2 + 1] = (short)(MusicFx.Soft(r) * 32767);
            }
        }
    }
}
