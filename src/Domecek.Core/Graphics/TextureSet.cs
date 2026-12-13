using Domecek.Wad;

namespace Domecek.Graphics;

/// <summary>Composite wall texture, stored column-major with an opacity mask.</summary>
public sealed class WallTexture
{
    public string Name;
    public int Width, Height;
    public byte[] Pixels;   // [x * Height + y]
    public byte[] Opaque;   // 1 where a patch covered the pixel
    public bool HasHoles;
}

/// <summary>
/// Wall textures (TEXTURE1/2 + PNAMES), flats, and the animation / switch tables.
/// Index 0 of the wall list is a reserved "no texture" entry.
/// </summary>
public sealed class TextureSet
{
    public readonly List<WallTexture> Walls = new();
    public readonly List<byte[]> Flats = new();
    public readonly List<string> FlatNames = new();
    private readonly Dictionary<string, int> _wallIndex = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _flatIndex = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Per-tic remapping used for animated textures and flats.</summary>
    public int[] WallTranslation;
    public int[] FlatTranslation;
    public int SkyFlat = -1;

    private readonly List<(int first, int last, bool flat)> _anims = new();
    private readonly Dictionary<int, int> _switchPair = new();

    public TextureSet(WadFile wad)
    {
        Walls.Add(new WallTexture { Name = "-", Width = 1, Height = 1, Pixels = new byte[1], Opaque = new byte[1] });
        LoadWalls(wad);
        LoadFlats(wad);
        WallTranslation = Enumerable.Range(0, Walls.Count).ToArray();
        FlatTranslation = Enumerable.Range(0, Flats.Count).ToArray();
        SetupAnimations();
        SetupSwitches();
        SkyFlat = FlatNum("F_SKY1");
    }

    private void LoadWalls(WadFile wad)
    {
        byte[] pn = wad.Get("PNAMES");
        int np = BitConverter.ToInt32(pn, 0);
        var patches = new Patch[np];
        for (int i = 0; i < np; i++)
        {
            string name = WadFile.ReadName(pn, 4 + i * 8);
            byte[] d = wad.TryGet(name);
            patches[i] = d == null ? null : Patch.Parse(name, d);
        }
        foreach (var lumpName in new[] { "TEXTURE1", "TEXTURE2" })
        {
            byte[] t = wad.TryGet(lumpName);
            if (t == null) continue;
            int count = BitConverter.ToInt32(t, 0);
            for (int i = 0; i < count; i++)
            {
                int o = BitConverter.ToInt32(t, 4 + i * 4);
                string name = WadFile.ReadName(t, o);
                int w = BitConverter.ToInt16(t, o + 12);
                int h = BitConverter.ToInt16(t, o + 14);
                int pc = BitConverter.ToInt16(t, o + 20);
                var tex = new WallTexture { Name = name, Width = w, Height = h, Pixels = new byte[w * h], Opaque = new byte[w * h] };
                for (int k = 0; k < pc; k++)
                {
                    int po = o + 22 + k * 10;
                    int ox = BitConverter.ToInt16(t, po);
                    int oy = BitConverter.ToInt16(t, po + 2);
                    int pi = BitConverter.ToInt16(t, po + 4);
                    if (pi < 0 || pi >= np || patches[pi] == null) continue;
                    Blit(tex, patches[pi], ox, oy);
                }
                for (int k = 0; k < tex.Opaque.Length; k++) if (tex.Opaque[k] == 0) { tex.HasHoles = true; break; }
                if (!_wallIndex.ContainsKey(name))
                {
                    _wallIndex[name] = Walls.Count;
                    Walls.Add(tex);
                }
            }
        }
    }

    private static void Blit(WallTexture tex, Patch p, int ox, int oy)
    {
        for (int x = 0; x < p.Width; x++)
        {
            int tx = ox + x;
            if (tx < 0 || tx >= tex.Width) continue;
            foreach (var post in p.Columns[x])
            {
                for (int y = 0; y < post.Length; y++)
                {
                    int ty = oy + post.Top + y;
                    if (ty < 0 || ty >= tex.Height) continue;
                    int idx = tx * tex.Height + ty;
                    tex.Pixels[idx] = p.Data[post.DataOffset + y];
                    tex.Opaque[idx] = 1;
                }
            }
        }
    }

    private void LoadFlats(WadFile wad)
    {
        foreach (var l in wad.Between("F_START", "F_END", "FF_START", "FF_END"))
        {
            if (l.Size < 4096) continue;
            if (_flatIndex.ContainsKey(l.Name)) { Flats[_flatIndex[l.Name]] = l.Data; continue; }
            _flatIndex[l.Name] = Flats.Count;
            Flats.Add(l.Data);
            FlatNames.Add(l.Name);
        }
    }

    public int TextureNum(string name)
    {
        if (string.IsNullOrEmpty(name) || name == "-") return 0;
        return _wallIndex.TryGetValue(name, out int i) ? i : 0;
    }

    public int FlatNum(string name) => _flatIndex.TryGetValue(name, out int i) ? i : 0;
    public string WallName(int i) => Walls[i].Name;

    // Classic animated surface sequences (first, last), cycled every 8 tics.
    private static readonly (string a, string b, bool flat)[] AnimDefs =
    {
        ("NUKAGE1","NUKAGE3",true), ("FWATER1","FWATER4",true), ("SWATER1","SWATER4",true),
        ("LAVA1","LAVA4",true), ("BLOOD1","BLOOD3",true), ("RROCK05","RROCK08",true),
        ("SLIME01","SLIME04",true), ("SLIME05","SLIME08",true), ("SLIME09","SLIME12",true),
        ("BLODGR1","BLODGR4",false), ("SLADRIP1","SLADRIP3",false), ("BLODRIP1","BLODRIP4",false),
        ("FIREWALA","FIREWALL",false), ("GSTFONT1","GSTFONT3",false), ("FIRELAVA","FIRELAV3",false),
        ("FIREMAG1","FIREMAG3",false), ("FIREBLU1","FIREBLU2",false), ("ROCKRED1","ROCKRED3",false),
        ("BFALL1","BFALL4",false), ("SFALL1","SFALL4",false), ("WFALL1","WFALL4",false), ("DBRAIN1","DBRAIN4",false),
    };

    private void SetupAnimations()
    {
        foreach (var (a, b, flat) in AnimDefs)
        {
            if (flat)
            {
                if (!_flatIndex.TryGetValue(a, out int f) || !_flatIndex.TryGetValue(b, out int l) || l <= f) continue;
                _anims.Add((f, l, true));
            }
            else
            {
                if (!_wallIndex.TryGetValue(a, out int f) || !_wallIndex.TryGetValue(b, out int l) || l <= f) continue;
                _anims.Add((f, l, false));
            }
        }
    }

    public void Animate(int levelTime)
    {
        foreach (var (first, last, flat) in _anims)
        {
            int n = last - first + 1;
            for (int i = first; i <= last; i++)
            {
                int pic = first + ((levelTime / 8) + i) % n;
                if (flat) FlatTranslation[i] = pic; else WallTranslation[i] = pic;
            }
        }
    }

    /// <summary>All frames of the animation that contains this wall texture or flat (empty if none).</summary>
    public IEnumerable<int> AnimationFrames(int id, bool flat)
    {
        foreach (var (first, last, fl) in _anims)
            if (fl == flat && id >= first && id <= last)
                for (int i = first; i <= last; i++) yield return i;
    }

    private void SetupSwitches()
    {
        foreach (var kv in _wallIndex)
        {
            if (!kv.Key.StartsWith("SW1", StringComparison.OrdinalIgnoreCase)) continue;
            if (_wallIndex.TryGetValue("SW2" + kv.Key.Substring(3), out int on))
            {
                _switchPair[kv.Value] = on;
                _switchPair[on] = kv.Value;
            }
        }
    }

    /// <summary>Returns the other state of a switch texture, or -1 if it is not a switch.</summary>
    public int SwitchPartner(int tex) => _switchPair.TryGetValue(tex, out int o) ? o : -1;
}
