namespace Domecek.Audio;

public enum MusicEventType : byte { NoteOff, NoteOn, Program, Controller, PitchBend, AllNotesOff }

/// <summary>One channel event at an absolute time in seconds. Channel 9 is percussion (MIDI convention).</summary>
public readonly struct MusicEvent
{
    public readonly double Time;
    public readonly MusicEventType Type;
    public readonly byte Channel, A, B;
    public MusicEvent(double time, MusicEventType type, int channel, int a, int b = 0)
    {
        Time = time; Type = type; Channel = (byte)channel; A = (byte)a; B = (byte)b;
    }
}

/// <summary>
/// A song as a flat, time-sorted list of channel events. Reads the original game's MUS
/// format and Standard MIDI Files (format 0 and 1), which many WADs (Freedoom included) use.
/// Controller numbers are MIDI ones: 7 volume, 10 pan, 11 expression, 121 reset, 123 all notes off.
/// </summary>
public sealed class MusicScore
{
    public readonly List<MusicEvent> Events = new();
    public double Length;

    public static MusicScore Load(byte[] data)
    {
        if (data == null || data.Length < 16) return null;
        if (data[0] == 'M' && data[1] == 'U' && data[2] == 'S' && data[3] == 0x1A) return ParseMus(data);
        if (data[0] == 'M' && data[1] == 'T' && data[2] == 'h' && data[3] == 'd') return ParseMidi(data);
        return null;
    }

    // ------------------------------------------------------------------ MUS

    private static readonly int[] MusToMidiController = { 0, 0, 1, 7, 10, 11, 91, 93, 64, 67, 120, 123, 126, 127, 121 };

    public static MusicScore ParseMus(byte[] d)
    {
        var score = new MusicScore();
        int scoreLen = BitConverter.ToUInt16(d, 4);
        int p = BitConverter.ToUInt16(d, 6);
        int end = Math.Min(d.Length, p + scoreLen);
        var lastVolume = new int[16];
        for (int i = 0; i < 16; i++) lastVolume[i] = 100;
        double time = 0;
        const double tick = 1.0 / 140;   // MUS runs at 140 ticks per second
        while (p < end)
        {
            byte desc = d[p++];
            int type = (desc >> 4) & 7;
            int musCh = desc & 15;
            int ch = musCh == 15 ? 9 : musCh >= 9 ? musCh + 1 : musCh;   // MUS 15 = percussion
            switch (type)
            {
                case 0:
                    score.Events.Add(new MusicEvent(time, MusicEventType.NoteOff, ch, d[p++] & 127));
                    break;
                case 1:
                {
                    int note = d[p++];
                    if ((note & 128) != 0) lastVolume[musCh] = d[p++] & 127;
                    score.Events.Add(new MusicEvent(time, MusicEventType.NoteOn, ch, note & 127, lastVolume[musCh]));
                    break;
                }
                case 2:
                    // 0..255, 128 = centre → MIDI 14-bit value in A (high 7 bits) and B (low 7 bits)
                    {
                        int v = d[p++] * 64;
                        score.Events.Add(new MusicEvent(time, MusicEventType.PitchBend, ch, (v >> 7) & 127, v & 127));
                    }
                    break;
                case 3:
                {
                    int sys = d[p++];
                    if (sys is 10 or 11) score.Events.Add(new MusicEvent(time, MusicEventType.AllNotesOff, ch, 0));
                    else if (sys == 14) score.Events.Add(new MusicEvent(time, MusicEventType.Controller, ch, 121, 0));
                    break;
                }
                case 4:
                {
                    int ctrl = d[p++], val = d[p++] & 127;
                    if (ctrl == 0) score.Events.Add(new MusicEvent(time, MusicEventType.Program, ch, val));
                    else if (ctrl < MusToMidiController.Length) score.Events.Add(new MusicEvent(time, MusicEventType.Controller, ch, MusToMidiController[ctrl], val));
                    break;
                }
                case 5: break;            // measure end
                case 6: p = end; break;   // score end
                default: break;
            }
            if ((desc & 0x80) != 0 && p < end)
            {
                int delay = 0;
                byte b;
                do { b = d[p++]; delay = (delay << 7) | (b & 127); } while ((b & 128) != 0 && p < end);
                time += delay * tick;
            }
        }
        score.Length = time;
        return score;
    }

    // ------------------------------------------------------------------ MIDI

    public static MusicScore ParseMidi(byte[] d)
    {
        int Be16(int o) => (d[o] << 8) | d[o + 1];
        int Be32(int o) => (d[o] << 24) | (d[o + 1] << 16) | (d[o + 2] << 8) | d[o + 3];

        int headerLen = Be32(4);
        int ntracks = Be16(10);
        int division = Be16(12);
        if ((division & 0x8000) != 0) division = 96;   // SMPTE timing: rare, approximate
        var raw = new List<(long tick, int order, MusicEventType type, int ch, int a, int b, int tempo)>();
        int p = 8 + headerLen;
        int order = 0;
        for (int t = 0; t < ntracks && p + 8 <= d.Length; t++)
        {
            if (d[p] != 'M' || d[p + 1] != 'T' || d[p + 2] != 'r' || d[p + 3] != 'k') break;
            int len = Be32(p + 4);
            int q = p + 8, end = Math.Min(d.Length, q + len);
            long tick = 0;
            int status = 0;
            while (q < end)
            {
                int delta = 0; byte b;
                do { b = d[q++]; delta = (delta << 7) | (b & 127); } while ((b & 128) != 0 && q < end);
                tick += delta;
                if (q >= end) break;
                int st = d[q];
                if (st >= 0x80) { q++; if (st < 0xF0) status = st; } else st = status;   // running status
                int kind = st & 0xF0, ch = st & 15;
                switch (kind)
                {
                    case 0x80: raw.Add((tick, order++, MusicEventType.NoteOff, ch, d[q], 0, 0)); q += 2; break;
                    case 0x90:
                        raw.Add((tick, order++, d[q + 1] == 0 ? MusicEventType.NoteOff : MusicEventType.NoteOn, ch, d[q], d[q + 1], 0));
                        q += 2; break;
                    case 0xA0: q += 2; break;
                    case 0xB0:
                        raw.Add((tick, order++, d[q] == 123 || d[q] == 120 ? MusicEventType.AllNotesOff : MusicEventType.Controller, ch, d[q], d[q + 1], 0));
                        q += 2; break;
                    case 0xC0: raw.Add((tick, order++, MusicEventType.Program, ch, d[q], 0, 0)); q += 1; break;
                    case 0xD0: q += 1; break;
                    case 0xE0: raw.Add((tick, order++, MusicEventType.PitchBend, ch, d[q + 1], d[q], 0)); q += 2; break;
                    default:
                        if (st == 0xFF)
                        {
                            int meta = d[q++];
                            int ml = 0;
                            do { b = d[q++]; ml = (ml << 7) | (b & 127); } while ((b & 128) != 0 && q < end);
                            if (meta == 0x51 && ml == 3) raw.Add((tick, order++, MusicEventType.Controller, -1, 0, 0, (d[q] << 16) | (d[q + 1] << 8) | d[q + 2]));
                            if (meta == 0x2F) q = end;
                            else q += ml;
                        }
                        else if (st is 0xF0 or 0xF7)
                        {
                            int sl = 0;
                            do { b = d[q++]; sl = (sl << 7) | (b & 127); } while ((b & 128) != 0 && q < end);
                            q += sl;
                        }
                        else q = end;   // corrupt
                        break;
                }
            }
            p += 8 + len;   // next track chunk
        }

        raw.Sort((x, y) => x.tick != y.tick ? x.tick.CompareTo(y.tick) : x.order.CompareTo(y.order));
        var score = new MusicScore();
        double tempo = 500000;   // microseconds per quarter note
        long lastTick = 0;
        double time = 0;
        foreach (var e in raw)
        {
            time += (e.tick - lastTick) * tempo / 1e6 / division;
            lastTick = e.tick;
            if (e.ch < 0) { tempo = e.tempo; continue; }
            score.Events.Add(new MusicEvent(time, e.type, e.ch, e.a, e.b));
        }
        score.Length = time;
        return score;
    }
}
