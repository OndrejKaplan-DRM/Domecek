using System.IO.Compression;

namespace Domecek.Headless;

/// <summary>Minimal RGB PNG encoder (no external dependencies).</summary>
public static class PngWriter
{
    public static void Write(string path, int w, int h, Func<int, int, (byte r, byte g, byte b)> pixel)
    {
        using var fs = File.Create(path);
        fs.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var ihdr = new byte[13];
        BE(ihdr, 0, w); BE(ihdr, 4, h);
        ihdr[8] = 8; ihdr[9] = 2;   // 8-bit RGB
        Chunk(fs, "IHDR", ihdr);
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Fastest, true))
        {
            var row = new byte[1 + w * 3];
            for (int y = 0; y < h; y++)
            {
                row[0] = 0;
                for (int x = 0; x < w; x++)
                {
                    var (r, g, b) = pixel(x, y);
                    row[1 + x * 3] = r; row[2 + x * 3] = g; row[3 + x * 3] = b;
                }
                z.Write(row);
            }
        }
        Chunk(fs, "IDAT", raw.ToArray());
        Chunk(fs, "IEND", Array.Empty<byte>());
    }

    private static void BE(byte[] b, int o, int v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; BE(len, 0, data.Length);
        s.Write(len);
        var t = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(t); s.Write(data);
        uint crc = Crc(t, 0xFFFFFFFF);
        crc = Crc(data, crc) ^ 0xFFFFFFFF;
        var c = new byte[4]; BE(c, 0, (int)crc);
        s.Write(c);
    }

    private static uint[] _table;
    private static uint Crc(byte[] data, uint crc)
    {
        if (_table == null)
        {
            _table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                _table[n] = c;
            }
        }
        foreach (byte b in data) crc = _table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }
}
