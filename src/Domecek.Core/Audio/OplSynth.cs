namespace Domecek.Audio;

/// <summary>OPL2 register settings for one FM operator, as stored in GENMIDI.</summary>
public struct OplOperator
{
    public byte Char;       // reg 0x20: AM, vibrato, sustain type, KSR, multiplier
    public byte AttackDecay;// reg 0x60
    public byte SustainRelease; // reg 0x80
    public byte Waveform;   // reg 0xE0
    public byte Ksl;        // reg 0x40 high bits
    public byte Level;      // reg 0x40 low 6 bits (total level, 0.75 dB steps)
}

public struct OplVoiceDef
{
    public OplOperator Mod, Car;
    public byte Feedback;   // reg 0xC0: feedback (bits 1-3) and connection (bit 0)
    public short BaseNoteOffset;
}

public sealed class OplInstrument
{
    public bool FixedPitch, DoubleVoice;
    public byte FineTune, FixedNote;
    public readonly OplVoiceDef[] Voices = new OplVoiceDef[2];
    public string Name;
}

/// <summary>The GENMIDI lump: 128 melodic and 47 percussion OPL instruments.</summary>
public sealed class GenMidiBank
{
    public readonly OplInstrument[] Instruments = new OplInstrument[175];

    public static GenMidiBank Load(byte[] d)
    {
        if (d == null || d.Length < 8 + 175 * 36 || System.Text.Encoding.ASCII.GetString(d, 0, 8) != "#OPL_II#") return null;
        var bank = new GenMidiBank();
        for (int i = 0; i < 175; i++)
        {
            int o = 8 + i * 36;
            ushort flags = BitConverter.ToUInt16(d, o);
            var ins = new OplInstrument { FixedPitch = (flags & 1) != 0, DoubleVoice = (flags & 4) != 0, FineTune = d[o + 2], FixedNote = d[o + 3] };
            for (int v = 0; v < 2; v++)
            {
                int vo = o + 4 + v * 16;
                ins.Voices[v] = new OplVoiceDef
                {
                    Mod = new OplOperator { Char = d[vo], AttackDecay = d[vo + 1], SustainRelease = d[vo + 2], Waveform = d[vo + 3], Ksl = d[vo + 4], Level = d[vo + 5] },
                    Feedback = d[vo + 6],
                    Car = new OplOperator { Char = d[vo + 7], AttackDecay = d[vo + 8], SustainRelease = d[vo + 9], Waveform = d[vo + 10], Ksl = d[vo + 11], Level = d[vo + 12] },
                    BaseNoteOffset = BitConverter.ToInt16(d, vo + 14),
                };
            }
            int no = 8 + 175 * 36 + i * 32;
            if (no + 32 <= d.Length) ins.Name = System.Text.Encoding.ASCII.GetString(d, no, 32).TrimEnd('\0', ' ');
            bank.Instruments[i] = ins;
        }
        return bank;
    }
}

/// <summary>
/// Music player: sequences a MusicScore and renders it with a software FM synthesizer
/// modelled on the OPL2 chip (two-operator voices, ADSR envelopes in decibels, the four
/// OPL2 waveforms, operator feedback, vibrato and tremolo), driven by GENMIDI instruments.
/// It is an approximation of the chip, not a cycle-exact emulation.
/// </summary>
public sealed class MusicPlayer
{
    private const int MaxVoices = 18;
    private const int ControlBlock = 32;          // envelope update interval in samples
    private static readonly float[] Sine = BuildSine();
    private static readonly double[] MultTable = { 0.5, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 10, 12, 12, 15, 15 };

    private readonly GenMidiBank _bank;
    private readonly int _rate;
    private MusicScore _score;
    private int _next;
    private double _time;
    private bool _loop;
    private readonly Channel[] _ch = new Channel[16];
    private readonly Voice[] _voices = new Voice[MaxVoices];
    private long _voiceStamp;
    private double _lfoTime;

    public bool Playing => _score != null;
    public string CurrentName { get; private set; }

    /// <summary>Domeček's polish: synthesised drums, stereo spread, chorus, reverb and a soft limiter.</summary>
    public bool Enhanced = true;
    private readonly DrumSynth _drums;
    private readonly MusicFx _fx;
    private float[] _dry = Array.Empty<float>();

    private sealed class Channel
    {
        public int Program, Volume = 100, Expression = 127, Pan = 64, Bend = 8192;
        public void Reset() { Program = 0; Volume = 100; Expression = 127; Pan = 64; Bend = 8192; }
    }

    private sealed class Op
    {
        public double Phase, Inc, Mult;
        public int Wave;
        public bool Am, Vib, Sustained;
        public double AttackStep, DecayStep, ReleaseStep;   // dB per control block (attack: fraction)
        public double SustainDb, LevelDb;
        public double Env = 96;   // attenuation in dB
        public int Stage;         // 0 attack, 1 decay, 2 sustain, 3 release, 4 off
        public float Amp;
        public double Prev1, Prev2;
    }

    private sealed class Voice
    {
        public bool Active;
        public int Channel, Note, BaseNote;
        public long Stamp;
        public readonly Op Mod = new(), Car = new();
        public bool Additive;
        public double FeedbackScale;
        public double Freq, Detune;
        public float Gain, PanL, PanR;
        public bool Released;
    }

    public MusicPlayer(GenMidiBank bank, int sampleRate)
    {
        _bank = bank;
        _rate = sampleRate;
        for (int i = 0; i < 16; i++) _ch[i] = new Channel();
        for (int i = 0; i < MaxVoices; i++) _voices[i] = new Voice();
        _drums = new DrumSynth(sampleRate);
        _fx = new MusicFx(sampleRate);
    }

    private static float[] BuildSine()
    {
        var t = new float[1024];
        for (int i = 0; i < 1024; i++) t[i] = (float)Math.Sin(i * Math.PI * 2 / 1024);
        return t;
    }

    public void Play(MusicScore score, string name, bool loop = true)
    {
        Stop();
        _score = score;
        CurrentName = name;
        _loop = loop;
        _next = 0;
        _time = 0;
    }

    public void Stop()
    {
        _score = null;
        CurrentName = null;
        foreach (var v in _voices) v.Active = false;
        foreach (var c in _ch) c.Reset();
    }

    // ------------------------------------------------------------------ events

    private void Dispatch(in MusicEvent e)
    {
        var ch = _ch[e.Channel & 15];
        switch (e.Type)
        {
            case MusicEventType.NoteOn: NoteOn(e.Channel, e.A, e.B); break;
            case MusicEventType.NoteOff: NoteOff(e.Channel, e.A); break;
            case MusicEventType.Program: ch.Program = e.A & 127; break;
            case MusicEventType.PitchBend:
                ch.Bend = (e.A << 7) | e.B;
                foreach (var v in _voices) if (v.Active && v.Channel == e.Channel) SetFrequency(v);
                break;
            case MusicEventType.AllNotesOff:
                foreach (var v in _voices) if (v.Active && v.Channel == e.Channel) Release(v);
                break;
            case MusicEventType.Controller:
                switch (e.A)
                {
                    case 7: ch.Volume = e.B; UpdateGain(e.Channel); break;
                    case 11: ch.Expression = e.B; UpdateGain(e.Channel); break;
                    case 10: ch.Pan = e.B; UpdateGain(e.Channel); break;
                    case 121: ch.Reset(); UpdateGain(e.Channel); break;
                }
                break;
        }
    }

    private void NoteOn(int channel, int note, int velocity)
    {
        if (velocity == 0) { NoteOff(channel, note); return; }
        OplInstrument ins;
        int playNote = note;
        if (channel == 9 && Enhanced)
        {
            var c = _ch[9];
            double vol = Math.Sqrt(c.Volume / 127.0 * c.Expression / 127.0);
            // Spread the kit a little: hats and cymbals right, toms across.
            double pan = c.Pan != 64 ? c.Pan / 127.0 : note switch { 42 or 44 or 46 => 0.62, 49 or 57 => 0.4, 51 or 59 => 0.62, 41 => 0.35, 43 => 0.42, 45 => 0.5, 47 => 0.58, 48 or 50 => 0.65, _ => 0.5 };
            _drums.Trigger(note, velocity, (float)vol, (float)(Math.Cos(pan * Math.PI / 2) * 1.41421356), (float)(Math.Sin(pan * Math.PI / 2) * 1.41421356));
            return;
        }
        if (channel == 9)
        {
            if (note < 35 || note > 81) return;
            ins = _bank.Instruments[128 + note - 35];
        }
        else ins = _bank.Instruments[_ch[channel].Program];
        if (ins == null) return;
        if (ins.FixedPitch) playNote = ins.FixedNote;

        StartVoice(channel, note, playNote, velocity, ins, 0);
        if (ins.DoubleVoice) StartVoice(channel, note, playNote, velocity, ins, 1);
    }

    private void StartVoice(int channel, int key, int note, int velocity, OplInstrument ins, int which)
    {
        Voice v = null;
        foreach (var c in _voices) if (!c.Active) { v = c; break; }
        if (v == null)
        {
            // Steal: prefer released voices, then the oldest.
            foreach (var c in _voices) if (c.Released && (v == null || c.Stamp < v.Stamp)) v = c;
            if (v == null) foreach (var c in _voices) if (v == null || c.Stamp < v.Stamp) v = c;
        }
        var def = ins.Voices[which];
        v.Active = true; v.Released = false;
        v.Channel = channel; v.Note = key; v.Stamp = ++_voiceStamp;
        v.BaseNote = note + def.BaseNoteOffset;
        v.Detune = which == 1 ? (ins.FineTune - 128) / 64.0 : 0;   // second voice: fine detune in semitones
        v.Additive = (def.Feedback & 1) != 0;
        int fb = (def.Feedback >> 1) & 7;
        v.FeedbackScale = fb == 0 ? 0 : Math.PI * Math.Pow(2, fb - 5);
        int octave = Math.Clamp(v.BaseNote / 12 - 1, 0, 7);
        SetupOp(v.Mod, def.Mod, octave, v.BaseNote, false);
        SetupOp(v.Car, def.Car, octave, v.BaseNote, true);
        // Velocity scales the carrier (and the modulator too when both are heard).
        double vel = Math.Sqrt(velocity / 127.0);
        v.Car.LevelDb = ScaledLevel(def.Car, vel);
        if (v.Additive) v.Mod.LevelDb = ScaledLevel(def.Mod, vel);
        SetFrequency(v);
        UpdateGain(channel);
    }

    private static double ScaledLevel(OplOperator op, double v)
    {
        int tl = op.Level & 63;
        double eff = 63 - (63 - tl) * v;
        return eff * 0.75;
    }

    private void SetupOp(Op o, OplOperator d, int octave, int note, bool carrier)
    {
        o.Mult = MultTable[d.Char & 15];
        o.Am = (d.Char & 0x80) != 0;
        o.Vib = (d.Char & 0x40) != 0;
        o.Sustained = (d.Char & 0x20) != 0;
        bool ksr = (d.Char & 0x10) != 0;
        o.Wave = d.Waveform & 3;
        int rof = ksr ? octave * 2 : octave / 2;
        int ar = d.AttackDecay >> 4, dr = d.AttackDecay & 15;
        int sl = d.SustainRelease >> 4, rr = d.SustainRelease & 15;
        double block = (double)ControlBlock / _rate;
        o.AttackStep = ar == 0 ? 0 : AttackSeconds(ar * 4 + rof) <= 0 ? 1 : block / AttackSeconds(ar * 4 + rof);
        o.DecayStep = dr == 0 ? 0 : 96 * block / DecaySeconds(dr * 4 + rof);
        o.ReleaseStep = rr == 0 ? 0 : 96 * block / DecaySeconds(rr * 4 + rof);
        o.SustainDb = sl == 15 ? 93 : sl * 3;
        // Key scale level: 0, 3, 1.5, 6 dB per octave above the low range.
        double kslPerOct = (d.Ksl >> 6) switch { 1 => 3, 2 => 1.5, 3 => 6, _ => 0 };
        o.LevelDb = (d.Level & 63) * 0.75 + kslPerOct * Math.Max(0, (note - 48) / 12.0);
        o.Env = 96;
        o.Stage = 0;
        o.Phase = 0;
        o.Prev1 = o.Prev2 = 0;
    }

    // OPL2 envelope timings: rate index 4..63, every +4 halves the time.
    private static double AttackSeconds(int idx) => idx >= 60 ? 0 : 2.826 / Math.Pow(2, (idx - 4) / 4.0);
    private static double DecaySeconds(int idx) => Math.Max(0.0024, 39.28 / Math.Pow(2, (Math.Min(idx, 60) - 4) / 4.0));

    private void SetFrequency(Voice v)
    {
        double bend = (_ch[v.Channel].Bend - 8192) / 8192.0 * 2;   // ±2 semitones
        double n = v.BaseNote + v.Detune + bend;
        v.Freq = 440 * Math.Pow(2, (n - 69) / 12.0);
        v.Mod.Inc = v.Freq * v.Mod.Mult / _rate;
        v.Car.Inc = v.Freq * v.Car.Mult / _rate;
    }

    private void UpdateGain(int channel)
    {
        var c = _ch[channel];
        double vol = Math.Sqrt(c.Volume / 127.0 * c.Expression / 127.0);
        double pan = c.Pan / 127.0;
        // Most scores leave every channel in the centre: fan them out for a wider image.
        if (Enhanced && c.Pan == 64) pan = 0.5 + ((channel * 5) % 7 - 3) * 0.06;
        float l = (float)(vol * Math.Cos(pan * Math.PI / 2) * 1.41421356);
        float r = (float)(vol * Math.Sin(pan * Math.PI / 2) * 1.41421356);
        foreach (var v in _voices)
            if (v.Active && v.Channel == channel) { v.Gain = 1f; v.PanL = l; v.PanR = r; }
    }

    private void NoteOff(int channel, int note)
    {
        foreach (var v in _voices)
            if (v.Active && !v.Released && v.Channel == channel && v.Note == note) Release(v);
    }

    private static void Release(Voice v)
    {
        v.Released = true;
        if (v.Mod.Stage < 3) v.Mod.Stage = 3;
        if (v.Car.Stage < 3) v.Car.Stage = 3;
    }

    // ------------------------------------------------------------------ rendering

    private static void StepEnvelope(Op o)
    {
        switch (o.Stage)
        {
            case 0:
                if (o.AttackStep >= 1) { o.Env = 0; o.Stage = 1; break; }
                if (o.AttackStep <= 0) break;
                // Exponential-looking rise: faster when quiet.
                o.Env -= Math.Max(0.05, o.Env) * o.AttackStep * 6;
                if (o.Env <= 0.01) { o.Env = 0; o.Stage = 1; }
                break;
            case 1:
                o.Env += o.DecayStep;
                if (o.Env >= o.SustainDb) { o.Env = o.SustainDb; o.Stage = 2; }
                break;
            case 2:
                if (!o.Sustained) o.Env += o.ReleaseStep;   // percussive: keeps fading while held
                break;
            case 3:
                o.Env += o.ReleaseStep;
                break;
        }
        if (o.Env >= 96) { o.Env = 96; if (o.Stage >= 2) o.Stage = 4; }
    }

    private static float Wave(int wave, double phase)
    {
        int i = (int)(phase * 1024) & 1023;
        switch (wave)
        {
            case 1: return i < 512 ? Sine[i] : 0f;                  // half sine
            case 2: return Math.Abs(Sine[i]);                        // absolute sine
            case 3: return (i & 511) < 256 ? Math.Abs(Sine[i]) : 0f; // quarter sine pulses
            default: return Sine[i];
        }
    }

    /// <summary>Adds the next frames into an interleaved stereo float buffer.</summary>
    public void Render(float[] buf, int frames, float volume)
    {
        if (_score == null) return;
        if (_dry.Length < frames * 2) _dry = new float[frames * 2];
        Array.Clear(_dry, 0, frames * 2);
        RenderDry(_dry, frames, volume);
        if (Enhanced)
        {
            _drums.Render(_dry, frames, volume * 0.36f);
            _fx.Process(_dry, frames);
        }
        for (int i = 0; i < frames * 2; i++) buf[i] += _dry[i];
    }

    private void RenderDry(float[] buf, int frames, float volume)
    {
        int done = 0;
        while (done < frames)
        {
            int n = Math.Min(ControlBlock, frames - done);

            // Events due in this block.
            var ev = _score.Events;
            while (_next < ev.Count && ev[_next].Time <= _time) Dispatch(ev[_next++]);
            if (_next >= ev.Count && _time >= _score.Length)
            {
                if (!_loop) { Stop(); return; }
                foreach (var v in _voices) v.Active = false;
                foreach (var c in _ch) c.Reset();
                _next = 0; _time = 0;
            }

            // Envelopes and LFOs at control rate.
            double vib = 1 + 0.004 * Math.Sin(_lfoTime * 2 * Math.PI * 6.1);   // ~7 cents
            double tremDb = 0.5 * (1 + Math.Sin(_lfoTime * 2 * Math.PI * 3.7)); // 0..1 dB
            foreach (var v in _voices)
            {
                if (!v.Active) continue;
                StepEnvelope(v.Mod);
                StepEnvelope(v.Car);
                v.Mod.Amp = (float)Math.Pow(10, -(v.Mod.Env + v.Mod.LevelDb + (v.Mod.Am ? tremDb : 0)) / 20);
                v.Car.Amp = (float)Math.Pow(10, -(v.Car.Env + v.Car.LevelDb + (v.Car.Am ? tremDb : 0)) / 20);
                if (v.Car.Stage == 4 && (!v.Additive || v.Mod.Stage == 4)) v.Active = false;
            }

            for (int s = 0; s < n; s++)
            {
                float l = 0, r = 0;
                foreach (var v in _voices)
                {
                    if (!v.Active) continue;
                    var m = v.Mod; var c = v.Car;
                    double fbIn = (m.Prev1 + m.Prev2) * 0.5 * v.FeedbackScale;
                    float mo = Wave(m.Wave, m.Phase + fbIn / (2 * Math.PI)) * m.Amp;
                    m.Prev2 = m.Prev1; m.Prev1 = mo;
                    double cPhase = v.Additive ? c.Phase : c.Phase + mo * 4;   // full-scale modulation ≈ 4 periods
                    float co = Wave(c.Wave, cPhase) * c.Amp;
                    float outv = v.Additive ? co + mo : co;
                    outv *= v.Gain;
                    l += outv * v.PanL; r += outv * v.PanR;
                    m.Phase += m.Inc * (m.Vib ? vib : 1); if (m.Phase >= 1) m.Phase -= 1;
                    c.Phase += c.Inc * (c.Vib ? vib : 1); if (c.Phase >= 1) c.Phase -= 1;
                }
                int k = (done + s) * 2;
                buf[k] += l * volume * 0.18f;
                buf[k + 1] += r * volume * 0.18f;
            }
            done += n;
            _time += (double)n / _rate;
            _lfoTime += (double)n / _rate;
        }
    }
}
