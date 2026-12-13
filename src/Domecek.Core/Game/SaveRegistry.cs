using System.Reflection;

namespace Domecek.Game;

/// <summary>
/// Stable numbering of every thing type and animation state, so a saved game can refer to them.
/// The numbering is derived from the definition tables; its fingerprint is stored in each save
/// and a save from a build with different tables is refused rather than loaded wrongly.
/// </summary>
public static class SaveRegistry
{
    public static readonly IReadOnlyList<MobjInfo> Infos;
    public static readonly IReadOnlyDictionary<string, MobjInfo> InfoByName;
    public static readonly IReadOnlyList<State> States;
    public static readonly IReadOnlyDictionary<State, int> StateIndex;
    public static readonly IReadOnlyList<PState> PStates;
    public static readonly IReadOnlyDictionary<PState, int> PStateIndex;
    public static readonly uint Fingerprint;

    static SaveRegistry()
    {
        // All MobjInfo values: those placeable from maps plus the named ones (projectiles, effects…).
        var infos = new HashSet<MobjInfo>(ThingDefs.ByEdNum.Values);
        foreach (var f in typeof(ThingDefs).GetFields(BindingFlags.Public | BindingFlags.Static))
            if (f.FieldType == typeof(MobjInfo) && f.GetValue(null) is MobjInfo i) infos.Add(i);
        foreach (var pr in typeof(ThingDefs).GetProperties(BindingFlags.Public | BindingFlags.Static))
            if (pr.PropertyType == typeof(MobjInfo) && pr.GetValue(null) is MobjInfo i) infos.Add(i);
        var ordered = infos.OrderBy(i => i.Name, StringComparer.Ordinal).ThenBy(i => i.DoomEdNum).ToList();
        Infos = ordered;
        var byName = new Dictionary<string, MobjInfo>();
        foreach (var i in ordered) byName.TryAdd(i.Name, i);
        InfoByName = byName;

        var states = new List<State>();
        var index = new Dictionary<State, int>();
        void Walk(State s)
        {
            while (s != null && !index.ContainsKey(s))
            {
                index[s] = states.Count;
                states.Add(s);
                s = s.Next;
            }
        }
        Walk(ThingDefs.Gibs);
        foreach (var i in ordered)
            foreach (var s in new[] { i.Spawn, i.See, i.Pain, i.Melee, i.Missile, i.Death, i.XDeath, i.Raise, i.Heal }) Walk(s);
        States = states;
        StateIndex = index;

        var pstates = new List<PState>();
        var pindex = new Dictionary<PState, int>();
        void WalkP(PState s)
        {
            while (s != null && !pindex.ContainsKey(s))
            {
                pindex[s] = pstates.Count;
                pstates.Add(s);
                s = s.Next;
            }
        }
        foreach (var w in WeaponDefs.Info)
            if (w != null) foreach (var s in new[] { w.Up, w.Down, w.Ready, w.Attack, w.Flash }) WalkP(s);
        PStates = pstates;
        PStateIndex = pindex;

        // FNV-1a over the table shape.
        uint h = 2166136261;
        void Mix(string s) { foreach (char c in s) { h ^= c; h *= 16777619; } h ^= 0xFF; h *= 16777619; }
        foreach (var i in ordered) Mix(i.Name);
        foreach (var s in states) Mix(s.ToString());
        foreach (var s in pstates) Mix($"{s.Sprite}{s.Frame}:{s.Tics}");
        Fingerprint = h;
    }

    public static int Of(State s) => s == null ? -1 : StateIndex.TryGetValue(s, out int i) ? i : -1;
    public static State StateAt(int i) => i < 0 || i >= States.Count ? null : States[i];
    public static int Of(PState s) => s == null ? -1 : PStateIndex.TryGetValue(s, out int i) ? i : -1;
    public static PState PStateAt(int i) => i < 0 || i >= PStates.Count ? null : PStates[i];
}
