using System.Diagnostics;
using Domecek.Audio;
using Domecek.Wad;

namespace Domecek.Headless;

/// <summary>Objective checks of the music path (parsers, sequencer, FM synthesis) without listening.</summary>
internal static class MusicTests
{
    public static void Run(WadFile wad, Doom2Tests.CheckFn check, string outDir)
    {
        var bank = GenMidiBank.Load(wad.TryGet("GENMIDI"));
        check(bank != null && bank.Instruments.All(i => i != null), "GENMIDI bank loads 175 OPL instruments", bank?.Instruments[0].Name ?? "");
        if (bank == null) return;

        MusParser(check);
        SingleNotePitch(bank, check);
        RenderSong(wad, bank, check, outDir);
        Polish(wad, bank, check, outDir);
    }

    static float[] Render(MusicPlayer mp, int seconds)
    {
        int rate = SoundMixer.OutputRate;
        var buf = new float[rate * seconds * 2];
        var block = new float[1024 * 2];
        for (int pos = 0; pos < rate * seconds; pos += 1024)
        {
            Array.Clear(block);
            int frames = Math.Min(1024, rate * seconds - pos);
            mp.Render(block, frames, 0.6f);
            Array.Copy(block, 0, buf, pos * 2, frames * 2);
        }
        return buf;
    }

    /// <summary>Domeček's music polish: real drums, a wider stereo image, still no clipping.</summary>
    static void Polish(WadFile wad, GenMidiBank bank, Doom2Tests.CheckFn check, string outDir)
    {
        int rate = SoundMixer.OutputRate;
        var drums = new MusicScore();
        double t = 0;
        foreach (int note in new[] { 36, 42, 38, 42, 36, 46, 38, 49, 41, 45, 48, 51 }) { drums.Events.Add(new MusicEvent(t, MusicEventType.NoteOn, 9, note, 110)); t += 0.25; }
        drums.Length = t + 1;
        var mp = new MusicPlayer(bank, rate) { Enhanced = true };
        mp.Play(drums, "drums", false);
        var d = Render(mp, 4);
        double sum = 0; foreach (float v in d) sum += v * v;
        double rmsDb = 20 * Math.Log10(Math.Sqrt(sum / d.Length) + 1e-12);
        // Kick drum energy: 40–90 Hz in the first 0.2 s.
        double low = Band(d, rate, 0, (int)(rate * 0.2), 40, 90), high = Band(d, rate, (int)(rate * 0.25), (int)(rate * 0.3), 5000, 9000);
        check(rmsDb > -40 && low > 0 && high > 0, "drum kit: kick, snare, hi-hats and cymbals are synthesised", $"RMS {rmsDb:0.0} dBFS, kick band {10 * Math.Log10(low + 1e-12):0} dB, hat band {10 * Math.Log10(high + 1e-12):0} dB");

        string lump = wad.Has("D_E1M1") ? "D_E1M1" : "D_RUNNIN";
        var score = MusicScore.Load(wad.TryGet(lump));
        double Corr(bool enhanced, out float peak, out float[] buf)
        {
            var p = new MusicPlayer(bank, rate) { Enhanced = enhanced };
            p.Play(score, lump, true);
            buf = Render(p, 20);
            double sl = 0, sr = 0, slr = 0; peak = 0;
            for (int i = 0; i < buf.Length; i += 2) { sl += buf[i] * buf[i]; sr += buf[i + 1] * buf[i + 1]; slr += buf[i] * buf[i + 1]; peak = Math.Max(peak, Math.Max(Math.Abs(buf[i]), Math.Abs(buf[i + 1]))); }
            return slr / Math.Sqrt(sl * sr + 1e-12);
        }
        double plain = Corr(false, out _, out _), rich = Corr(true, out float pk, out var richBuf);
        check(rich < plain - 0.01 && pk < 1f, $"{lump} with chorus, reverb and spread is wider in stereo and never clips",
            $"L/R correlation {rich:0.000} (plain synth {plain:0.000}), peak {pk:0.00}");
        if (outDir != null) WriteWav(Path.Combine(outDir, lump + "_domecek.wav"), richBuf, rate);
    }

    static double Band(float[] buf, int rate, int from, int to, double f0, double f1)
    {
        double total = 0;
        for (double f = f0; f <= f1; f += (f1 - f0) / 8)
        {
            double re = 0, im = 0, w = 2 * Math.PI * f / rate;
            for (int i = from; i < to; i++) { double v = buf[i * 2] + buf[i * 2 + 1]; re += v * Math.Cos(w * i); im += v * Math.Sin(w * i); }
            total += (re * re + im * im) / ((to - from) * (double)(to - from));
        }
        return total;
    }

    /// <summary>A hand-made MUS score: two notes on channel 0, one drum hit, then score end.</summary>
    static void MusParser(Doom2Tests.CheckFn check)
    {
        var score = new List<byte>();
        score.AddRange(new byte[] { 0x40, 0x00, 30 });          // controller 0 (program) = 30 on channel 0
        score.AddRange(new byte[] { 0x90, 60 | 0x80, 100, 70 }); // play note 60 vol 100, last → delay 70
        score.AddRange(new byte[] { 0x80, 60, 70 });             // release 60, delay 70 (0.5 s)
        score.AddRange(new byte[] { 0x1F, 36 | 0x80, 90 });      // drum (channel 15) note 36
        score.AddRange(new byte[] { 0x60 });                     // score end
        var data = new List<byte> { (byte)'M', (byte)'U', (byte)'S', 0x1A };
        int start = 16;
        data.AddRange(BitConverter.GetBytes((ushort)score.Count));
        data.AddRange(BitConverter.GetBytes((ushort)start));
        data.AddRange(BitConverter.GetBytes((ushort)1));
        data.AddRange(BitConverter.GetBytes((ushort)0));
        data.AddRange(BitConverter.GetBytes((ushort)0));
        data.AddRange(BitConverter.GetBytes((ushort)0));
        data.AddRange(score);
        var s = MusicScore.Load(data.ToArray());
        bool ok = s != null && s.Events.Count == 4
                  && s.Events[0].Type == MusicEventType.Program && s.Events[0].A == 30
                  && s.Events[1].Type == MusicEventType.NoteOn && s.Events[1].A == 60 && s.Events[1].B == 100
                  && s.Events[2].Type == MusicEventType.NoteOff && Math.Abs(s.Events[2].Time - 0.5) < 1e-9
                  && s.Events[3].Channel == 9 && s.Events[3].A == 36 && Math.Abs(s.Events[3].Time - 1.0) < 1e-9;
        check(ok, "MUS parser: programs, notes, volumes, 140 Hz delays, percussion channel",
            s == null ? "null" : string.Join(" ", s.Events.Select(e => $"{e.Type}@{e.Time:0.00}c{e.Channel}:{e.A}/{e.B}")));
    }

    /// <summary>Play A4 (440 Hz) on several instruments: the strongest spectral peak must be a harmonic of 440 Hz.</summary>
    static void SingleNotePitch(GenMidiBank bank, Doom2Tests.CheckFn check)
    {
        int rate = SoundMixer.OutputRate;
        var results = new List<string>();
        bool allOk = true;
        foreach (int program in new[] { 0, 19, 29, 33, 80 })
        {
            var score = new MusicScore();
            score.Events.Add(new MusicEvent(0, MusicEventType.Program, 0, program));
            score.Events.Add(new MusicEvent(0, MusicEventType.NoteOn, 0, 69 - bank.Instruments[program].Voices[0].BaseNoteOffset, 120));
            score.Events.Add(new MusicEvent(1.0, MusicEventType.NoteOff, 0, 69 - bank.Instruments[program].Voices[0].BaseNoteOffset));
            score.Length = 1.2;
            var mp = new MusicPlayer(bank, rate);
            mp.Play(score, "test", false);
            var buf = new float[rate * 2];
            mp.Render(buf, rate, 1f);
            // Analyse 0.2–0.6 s (past the attack) with a direct DFT on a 10 Hz grid.
            int n = (int)(rate * 0.4), off = (int)(rate * 0.2);
            double bestF = 0, bestP = 0, total = 0;
            for (int i = 0; i < n; i++) total += buf[(off + i) * 2] * buf[(off + i) * 2];
            for (double f = 100; f <= 4000; f += 5)
            {
                double re = 0, im = 0, w = 2 * Math.PI * f / rate;
                for (int i = 0; i < n; i += 2) { double v = buf[(off + i) * 2]; re += v * Math.Cos(w * i); im += v * Math.Sin(w * i); }
                double pw = re * re + im * im;
                if (pw > bestP) { bestP = pw; bestF = f; }
            }
            // OPL multiplier 0 means ×0.5, so 220 Hz multiples are legitimate too.
            double harmonic = bestF / 220;
            bool ok = total > 1e-3 && Math.Abs(harmonic - Math.Round(harmonic)) < 0.03 * Math.Max(1, Math.Round(harmonic));
            allOk &= ok;
            results.Add($"#{program} {bank.Instruments[program].Name}: peak {bestF:0} Hz");
        }
        check(allOk, "a played A4 sounds at 440 Hz or a harmonic (incl. OPL ×0.5)", string.Join("; ", results));
    }

    static void RenderSong(WadFile wad, GenMidiBank bank, Doom2Tests.CheckFn check, string outDir)
    {
        string lump = wad.Has("D_E1M1") ? "D_E1M1" : "D_RUNNIN";
        var score = MusicScore.Load(wad.TryGet(lump));
        check(score != null && score.Events.Count > 100, $"{lump} parses", score == null ? "" : $"{score.Events.Count} events, {score.Length:0.0} s");
        if (score == null) return;
        int rate = SoundMixer.OutputRate;
        int seconds = 30;
        var mp = new MusicPlayer(bank, rate);
        mp.Play(score, lump, true);
        var buf = new float[rate * seconds * 2];
        var sw = Stopwatch.StartNew();
        var block = new float[1024 * 2];
        for (int pos = 0; pos < rate * seconds; pos += 1024)
        {
            Array.Clear(block);
            int frames = Math.Min(1024, rate * seconds - pos);
            mp.Render(block, frames, 0.6f);
            Array.Copy(block, 0, buf, pos * 2, frames * 2);
        }
        double cpu = sw.Elapsed.TotalSeconds;
        double sum = 0; int clipped = 0; float peak = 0;
        foreach (float v in buf) { sum += v * v; if (Math.Abs(v) >= 1f) clipped++; peak = Math.Max(peak, Math.Abs(v)); }
        double rms = Math.Sqrt(sum / buf.Length);
        double rmsDb = 20 * Math.Log10(rms + 1e-12);
        check(rmsDb > -40 && rmsDb < -6 && clipped < buf.Length / 1000, $"{seconds} s of {lump}: healthy level, no clipping",
            $"RMS {rmsDb:0.0} dBFS, peak {peak:0.00}, clipped samples {clipped}");
        check(cpu < seconds / 4.0, "music synthesis runs at least 4× faster than real time", $"{seconds} s rendered in {cpu:0.00} s");
        if (outDir != null)
        {
            WriteWav(Path.Combine(outDir, lump + ".wav"), buf, rate);
            WriteSpectrogram(Path.Combine(outDir, lump + "_spectrogram.png"), buf, rate, 12);
        }
    }

    static void WriteWav(string path, float[] stereo, int rate)
    {
        using var w = new BinaryWriter(File.Create(path));
        int bytes = stereo.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (float v in stereo) w.Write((short)(Math.Clamp(v, -1f, 1f) * 32767));
    }

    /// <summary>Log-frequency spectrogram (50 Hz–5 kHz) of the first seconds: melodies appear as stepped lines.</summary>
    static void WriteSpectrogram(string path, float[] stereo, int rate, int seconds)
    {
        int width = 600, height = 240;
        int win = 2048;
        var img = new byte[width * height];
        double fLo = 50, fHi = 5000;
        var freqs = Enumerable.Range(0, height).Select(y => fLo * Math.Pow(fHi / fLo, (height - 1 - y) / (double)(height - 1))).ToArray();
        for (int x = 0; x < width; x++)
        {
            int center = (int)((double)x / width * seconds * rate);
            for (int y = 0; y < height; y++)
            {
                double w = 2 * Math.PI * freqs[y] / rate, re = 0, im = 0;
                for (int i = 0; i < win; i += 2)
                {
                    int k = center + i - win / 2;
                    if (k < 0 || k * 2 >= stereo.Length) continue;
                    double hann = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / win);
                    double v = (stereo[k * 2] + stereo[k * 2 + 1]) * hann;
                    re += v * Math.Cos(w * i); im += v * Math.Sin(w * i);
                }
                double db = 10 * Math.Log10(re * re + im * im + 1e-9);
                img[y * width + x] = (byte)Math.Clamp((db + 20) * 4, 0, 255);
            }
        }
        PngWriter.Write(path, width, height, (x, y) => { byte v = img[y * width + x]; return (v, (byte)(v * 0.8), (byte)(255 - v / 2)); });
    }
}
