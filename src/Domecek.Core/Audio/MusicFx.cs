namespace Domecek.Audio;

/// <summary>
/// Drum kit synthesised from scratch (General MIDI percussion keys 35–81) — punchier than the
/// FM percussion of the original sound card.
/// </summary>
public sealed class DrumSynth
{
    private enum Kind { Kick, Snare, Clap, HatClosed, HatPedal, HatOpen, Tom, Crash, Ride, Cowbell, Tambourine, Stick, Blip }

    private sealed class Hit
    {
        public bool Active;
        public Kind Kind;
        public double T, Phase, Phase2, Freq;
        public float Gain, PanL, PanR;
        public double Lp, Hp, Bp1, Bp2, PrevIn;
        public double Length;
    }

    private readonly Hit[] _hits = new Hit[24];
    private readonly double _dt;
    private uint _noise = 0x1234567;
    private readonly double[] _metal = { 205.3, 304.4, 369.6, 522.7, 540.0, 800.0 };

    public DrumSynth(int rate)
    {
        _dt = 1.0 / rate;
        for (int i = 0; i < _hits.Length; i++) _hits[i] = new Hit();
    }

    private float Noise()
    {
        uint x = _noise; x ^= x << 13; x ^= x >> 17; x ^= x << 5; _noise = x;
        return (int)x / 2147483648f;
    }

    public void Trigger(int note, int velocity, float volume, float panL, float panR)
    {
        var (kind, freq, len) = note switch
        {
            35 or 36 => (Kind.Kick, 52.0, 0.45),
            37 => (Kind.Stick, 900.0, 0.05),
            38 or 40 => (Kind.Snare, 185.0, 0.28),
            39 => (Kind.Clap, 0.0, 0.3),
            42 => (Kind.HatClosed, 0.0, 0.07),
            44 => (Kind.HatPedal, 0.0, 0.09),
            46 => (Kind.HatOpen, 0.0, 0.45),
            41 => (Kind.Tom, 82.0, 0.42),
            43 => (Kind.Tom, 98.0, 0.4),
            45 => (Kind.Tom, 112.0, 0.38),
            47 => (Kind.Tom, 132.0, 0.35),
            48 => (Kind.Tom, 152.0, 0.33),
            50 => (Kind.Tom, 176.0, 0.3),
            49 or 52 or 55 or 57 => (Kind.Crash, 0.0, note == 55 ? 0.7 : 1.6),
            51 or 53 or 59 => (Kind.Ride, 0.0, 1.1),
            56 => (Kind.Cowbell, 0.0, 0.28),
            54 or 69 or 70 => (Kind.Tambourine, 0.0, 0.18),
            _ => (Kind.Blip, 600.0 + (note % 12) * 60, 0.1),
        };
        Hit h = null;
        foreach (var x in _hits) if (!x.Active) { h = x; break; }
        if (h == null) { h = _hits[0]; foreach (var x in _hits) if (x.T > h.T) h = x; }
        // A new closed/pedal hi-hat chokes an open one.
        if (kind is Kind.HatClosed or Kind.HatPedal) foreach (var x in _hits) if (x.Active && x.Kind == Kind.HatOpen) x.Length = Math.Min(x.Length, x.T + 0.02);
        h.Active = true; h.Kind = kind; h.T = 0; h.Phase = h.Phase2 = 0; h.Freq = freq; h.Length = len;
        h.Gain = volume * (float)Math.Pow(velocity / 127.0, 1.2);
        h.PanL = panL; h.PanR = panR;
        h.Lp = h.Hp = h.Bp1 = h.Bp2 = h.PrevIn = 0;
    }

    public void Render(float[] buf, int frames, float volume)
    {
        foreach (var h in _hits)
        {
            if (!h.Active) continue;
            for (int s = 0; s < frames; s++)
            {
                double t = h.T;
                if (t >= h.Length) { h.Active = false; break; }
                double v = Sample(h, t);
                // Short fade at the end of the voice so cut-offs never click.
                double fade = Math.Min(1, (h.Length - t) / 0.01);
                float o = (float)(v * fade) * h.Gain * volume;
                buf[s * 2] += o * h.PanL;
                buf[s * 2 + 1] += o * h.PanR;
                h.T += _dt;
            }
        }
    }

    private double HighPass(Hit h, double x, double k)
    {
        h.Hp = k * (h.Hp + x - h.PrevIn);
        h.PrevIn = x;
        return h.Hp;
    }

    private static double Band(Hit h, double x, double f, double q, double dt)
    {
        // State-variable filter.
        double w = 2 * Math.Sin(Math.PI * Math.Min(f * dt, 0.24));
        h.Bp1 += w * (x - h.Bp1 - q * h.Bp2);
        h.Bp2 += w * h.Bp1;
        return h.Bp1;
    }

    private double Sample(Hit h, double t)
    {
        double env;
        switch (h.Kind)
        {
            case Kind.Kick:
            {
                double f = h.Freq + 110 * Math.Exp(-t * 32);
                h.Phase += f * _dt;
                env = Math.Exp(-t * 7.5);
                double click = t < 0.004 ? Noise() * 0.5 * (1 - t / 0.004) : 0;
                return (Math.Sin(h.Phase * 2 * Math.PI) * 1.15 + click) * env;
            }
            case Kind.Snare:
            {
                h.Phase += h.Freq * _dt; h.Phase2 += 330 * _dt;
                double tone = (Math.Sin(h.Phase * 2 * Math.PI) * 0.6 + Math.Sin(h.Phase2 * 2 * Math.PI) * 0.35) * Math.Exp(-t * 28);
                double n = HighPass(h, Noise(), 0.9) * Math.Exp(-t * 14);
                return tone * 0.8 + n * 0.75;
            }
            case Kind.Clap:
            {
                double burst = (t % 0.011) < 0.004 && t < 0.035 ? 1 : 0;
                env = t < 0.035 ? burst : Math.Exp(-(t - 0.035) * 16);
                return Band(h, Noise(), 1200, 0.6, _dt) * env * 1.6;
            }
            case Kind.HatClosed: env = Math.Exp(-t * 70); return HighPass(h, Noise(), 0.75) * env * 0.45;
            case Kind.HatPedal: env = Math.Exp(-t * 48); return HighPass(h, Noise(), 0.78) * env * 0.35;
            case Kind.HatOpen: env = Math.Exp(-t * 7); return HighPass(h, Noise(), 0.75) * env * 0.38;
            case Kind.Tom:
            {
                double f = h.Freq * (1 + 0.5 * Math.Exp(-t * 20));
                h.Phase += f * _dt;
                env = Math.Exp(-t * 8);
                return (Math.Sin(h.Phase * 2 * Math.PI) + Noise() * 0.08 * Math.Exp(-t * 40)) * env * 0.9;
            }
            case Kind.Crash:
            {
                env = Math.Exp(-t * 2.6) * Math.Min(1, t / 0.002);
                return HighPass(h, Noise(), 0.6) * env * 0.42;
            }
            case Kind.Ride:
            {
                double m = 0;
                for (int i = 0; i < _metal.Length; i++) m += Math.Sign(Math.Sin(t * _metal[i] * 2 * Math.PI * 1.7));
                env = Math.Exp(-t * 3.4);
                return (HighPass(h, m / _metal.Length, 0.5) * 0.5 + HighPass(h, Noise(), 0.7) * 0.2) * env * 0.5;
            }
            case Kind.Cowbell:
            {
                double sq = Math.Sign(Math.Sin(t * 540 * 2 * Math.PI)) + Math.Sign(Math.Sin(t * 800 * 2 * Math.PI));
                return Band(h, sq, 700, 0.4, _dt) * Math.Exp(-t * 14) * 0.5;
            }
            case Kind.Tambourine: return HighPass(h, Noise(), 0.6) * Math.Exp(-t * 22) * (0.6 + 0.4 * Math.Sin(t * 180)) * 0.4;
            case Kind.Stick: h.Phase += h.Freq * _dt; return (Math.Sin(h.Phase * 2 * Math.PI) + Noise() * 0.5) * Math.Exp(-t * 90) * 0.6;
            default: h.Phase += h.Freq * _dt; return Math.Sin(h.Phase * 2 * Math.PI) * Math.Exp(-t * 30) * 0.5;
        }
    }
}

/// <summary>
/// The music bus: a gentle low-pass to soften FM edges, a stereo chorus for width, a small
/// hall reverb (Freeverb-style combs and all-passes) and a soft limiter.
/// </summary>
public sealed class MusicFx
{
    private readonly int _rate;
    private readonly float[] _chorus;
    private int _cw;
    private double _lfo;
    private float _lpL, _lpR;
    private readonly Comb[] _combL, _combR;
    private readonly AllPass[] _apL, _apR;
    public float Wet = 0.20f, Chorus = 0.32f;

    private sealed class Comb
    {
        private readonly float[] _b; private int _i; private float _store;
        public Comb(int n) { _b = new float[n]; }
        public float Run(float x, float fb, float damp)
        {
            float y = _b[_i];
            _store = y * (1 - damp) + _store * damp;
            _b[_i] = x + _store * fb;
            if (++_i >= _b.Length) _i = 0;
            return y;
        }
    }

    private sealed class AllPass
    {
        private readonly float[] _b; private int _i;
        public AllPass(int n) { _b = new float[n]; }
        public float Run(float x)
        {
            float y = _b[_i];
            _b[_i] = x + y * 0.5f;
            if (++_i >= _b.Length) _i = 0;
            return y - x;
        }
    }

    public MusicFx(int rate)
    {
        _rate = rate;
        _chorus = new float[(int)(rate * 0.05) * 2];
        double k = rate / 44100.0;
        int[] combs = { 1116, 1188, 1277, 1356 };
        int[] aps = { 556, 441 };
        _combL = combs.Select(c => new Comb((int)(c * k))).ToArray();
        _combR = combs.Select(c => new Comb((int)((c + 23) * k))).ToArray();
        _apL = aps.Select(a => new AllPass((int)(a * k))).ToArray();
        _apR = aps.Select(a => new AllPass((int)((a + 23) * k))).ToArray();
    }

    /// <summary>Processes an interleaved stereo buffer in place.</summary>
    public void Process(float[] buf, int frames)
    {
        int len = _chorus.Length / 2;
        const float lpK = 0.72f;    // ≈ 9 kHz one-pole at 44.1 kHz
        for (int f = 0; f < frames; f++)
        {
            float l = buf[f * 2], r = buf[f * 2 + 1];
            _lpL += (l - _lpL) * lpK; _lpR += (r - _lpR) * lpK;
            l = _lpL; r = _lpR;

            // Chorus: two taps of a slowly swept delay, opposite phase per side.
            _chorus[_cw * 2] = l; _chorus[_cw * 2 + 1] = r;
            _lfo += 0.31 / _rate;
            double m = Math.Sin(_lfo * 2 * Math.PI);
            double dL = (0.014 + 0.004 * m) * _rate, dR = (0.014 - 0.004 * m) * _rate;
            float cl = Tap(dL, 1, len), cr = Tap(dR, 0, len);
            _cw = (_cw + 1) % len;
            l = l * (1 - Chorus * 0.5f) + cl * Chorus;
            r = r * (1 - Chorus * 0.5f) + cr * Chorus;

            // Reverb
            float input = (l + r) * 0.015f;
            float rl = 0, rr = 0;
            for (int i = 0; i < _combL.Length; i++) { rl += _combL[i].Run(input, 0.82f, 0.3f); rr += _combR[i].Run(input, 0.82f, 0.3f); }
            foreach (var a in _apL) rl = a.Run(rl);
            foreach (var a in _apR) rr = a.Run(rr);
            l += rl * Wet * 3; r += rr * Wet * 3;

            buf[f * 2] = Soft(l); buf[f * 2 + 1] = Soft(r);
        }
    }

    private float Tap(double delay, int side, int len)
    {
        double pos = _cw - delay;
        while (pos < 0) pos += len;
        int i0 = (int)pos, i1 = (i0 + 1) % len;
        double fr = pos - i0;
        return (float)(_chorus[i0 * 2 + side] * (1 - fr) + _chorus[i1 * 2 + side] * fr);
    }

    /// <summary>Linear up to 0.6, then rounds off smoothly toward ±1.</summary>
    public static float Soft(float x)
    {
        float a = Math.Abs(x);
        if (a <= 0.6f) return x;
        float y = 0.6f + 0.4f * (float)Math.Tanh((a - 0.6f) / 0.4f);
        return x < 0 ? -y : y;
    }
}
