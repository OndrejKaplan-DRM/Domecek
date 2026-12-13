using Domecek.Wad;

namespace Domecek.Graphics;

public sealed class SpriteFrame
{
    public bool Rotates;
    public readonly Patch[] Patches = new Patch[8];
    public readonly bool[] Flip = new bool[8];
}

/// <summary>Sprites between S_START/S_END, grouped by 4-letter name, frame and rotation.</summary>
public sealed class SpriteSet
{
    private readonly Dictionary<string, SpriteFrame[]> _sprites = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Patch> _patchCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly WadFile _wad;

    public SpriteSet(WadFile wad)
    {
        _wad = wad;
        var temp = new Dictionary<string, Dictionary<int, SpriteFrame>>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in wad.Between("S_START", "S_END", "SS_START", "SS_END"))
        {
            if (l.Name.Length < 6) continue;
            string spr = l.Name.Substring(0, 4);
            var patch = Patch.Parse(l.Name, l.Data);
            if (!temp.TryGetValue(spr, out var frames)) temp[spr] = frames = new Dictionary<int, SpriteFrame>();
            Install(frames, l.Name[4] - 'A', l.Name[5] - '0', patch, false);
            if (l.Name.Length >= 8) Install(frames, l.Name[6] - 'A', l.Name[7] - '0', patch, true);
        }
        foreach (var kv in temp)
        {
            int max = kv.Value.Keys.Max();
            var arr = new SpriteFrame[max + 1];
            foreach (var f in kv.Value) arr[f.Key] = f.Value;
            _sprites[kv.Key] = arr;
        }
    }

    private static void Install(Dictionary<int, SpriteFrame> frames, int frame, int rot, Patch p, bool flip)
    {
        if (frame < 0 || frame > 28) return;
        if (!frames.TryGetValue(frame, out var f)) frames[frame] = f = new SpriteFrame();
        if (rot == 0)
        {
            f.Rotates = false;
            for (int r = 0; r < 8; r++) { f.Patches[r] = p; f.Flip[r] = flip; }
        }
        else if (rot >= 1 && rot <= 8)
        {
            f.Rotates = true;
            f.Patches[rot - 1] = p;
            f.Flip[rot - 1] = flip;
        }
    }

    public SpriteFrame GetFrame(string sprite, int frame)
    {
        if (!_sprites.TryGetValue(sprite, out var arr) || frame < 0 || frame >= arr.Length) return null;
        return arr[frame];
    }

    /// <summary>Any named picture lump (HUD graphics, weapon sprites are handled through frames).</summary>
    public Patch GetPatch(string name)
    {
        if (_patchCache.TryGetValue(name, out var p)) return p;
        var d = _wad.TryGet(name);
        p = d == null ? null : Patch.Parse(name, d);
        _patchCache[name] = p;
        return p;
    }
}
