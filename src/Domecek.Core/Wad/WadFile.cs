using System.Text;

namespace Domecek.Wad;

/// <summary>One directory entry of a WAD file.</summary>
public sealed class Lump
{
    public string Name;
    public int Offset;
    public int Size;
    public byte[] Data;
}

/// <summary>
/// Reads IWAD/PWAD files. Later files override earlier ones by lump name,
/// as in the original engine.
/// </summary>
public sealed class WadFile
{
    private readonly List<Lump> _lumps = new();
    private readonly Dictionary<string, int> _lastIndex = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<Lump> Lumps => _lumps;
    public bool IsIwad { get; private set; }

    public static WadFile Open(params string[] paths)
    {
        var wad = new WadFile();
        foreach (var p in paths) wad.Add(p);
        return wad;
    }

    public void Add(string path)
    {
        byte[] file = File.ReadAllBytes(path);
        if (file.Length < 12) throw new InvalidDataException($"{path}: file too short for a WAD");
        string id = Encoding.ASCII.GetString(file, 0, 4);
        if (id != "IWAD" && id != "PWAD") throw new InvalidDataException($"{path}: not a WAD (id '{id}')");
        if (id == "IWAD") IsIwad = true;
        int count = BitConverter.ToInt32(file, 4);
        int dir = BitConverter.ToInt32(file, 8);
        for (int i = 0; i < count; i++)
        {
            int e = dir + i * 16;
            int pos = BitConverter.ToInt32(file, e);
            int size = BitConverter.ToInt32(file, e + 4);
            string name = ReadName(file, e + 8);
            var data = new byte[size];
            if (size > 0) Buffer.BlockCopy(file, pos, data, 0, size);
            _lastIndex[name] = _lumps.Count;
            _lumps.Add(new Lump { Name = name, Offset = pos, Size = size, Data = data });
        }
    }

    public static string ReadName(byte[] b, int offset)
    {
        int len = 0;
        while (len < 8 && b[offset + len] != 0) len++;
        return Encoding.ASCII.GetString(b, offset, len).ToUpperInvariant();
    }

    public int IndexOf(string name) => _lastIndex.TryGetValue(name, out int i) ? i : -1;
    public bool Has(string name) => _lastIndex.ContainsKey(name);

    public byte[] Get(string name)
    {
        int i = IndexOf(name);
        if (i < 0) throw new KeyNotFoundException($"Lump '{name}' not found");
        return _lumps[i].Data;
    }

    public byte[] TryGet(string name)
    {
        int i = IndexOf(name);
        return i < 0 ? null : _lumps[i].Data;
    }

    /// <summary>Lumps between start and end markers (e.g. S_START/S_END, also SS_START etc.).</summary>
    public IEnumerable<Lump> Between(string start, string end, string altStart = null, string altEnd = null)
    {
        bool inside = false;
        foreach (var l in _lumps)
        {
            if (l.Name == start || (altStart != null && l.Name == altStart)) { inside = true; continue; }
            if (l.Name == end || (altEnd != null && l.Name == altEnd)) { inside = false; continue; }
            if (inside && l.Size > 0) yield return l;
        }
    }
}
