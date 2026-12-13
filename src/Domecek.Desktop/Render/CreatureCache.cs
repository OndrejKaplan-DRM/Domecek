using System.Collections.Concurrent;
using Domecek.Voxel;

namespace Domecek.Desktop.Render;

/// <summary>GPU parts of one creature at three levels of detail.</summary>
internal sealed class GpuCreature : IDisposable
{
    public CreatureModel Model;
    public FaceVao[][] Lods;
    public Pose Pose;

    public void Dispose()
    {
        foreach (var lod in Lods) foreach (var v in lod) v?.Dispose();
    }
}

/// <summary>Builds creature models on a background thread (they take ~0.3–2 s each) and uploads them when ready.</summary>
internal sealed class CreatureCache : IDisposable
{
    private readonly ConcurrentQueue<string> _queue = new();
    private readonly ConcurrentQueue<CreatureModel> _built = new();
    private readonly HashSet<string> _requested = new();
    private readonly Dictionary<string, GpuCreature> _ready = new();
    private readonly Thread _worker;
    private readonly AutoResetEvent _signal = new(false);
    private volatile bool _stop;

    public CreatureCache()
    {
        _worker = new Thread(Work) { IsBackground = true, Name = "creature builder", Priority = ThreadPriority.BelowNormal };
        _worker.Start();
    }

    public int Pending => _queue.Count + _built.Count + (_busy ? 1 : 0);
    private volatile bool _busy;

    public bool Known(string name) => Bestiary.Has(name);

    public GpuCreature Get(string name)
    {
        if (_ready.TryGetValue(name, out var g)) return g;
        if (_requested.Add(name)) { _queue.Enqueue(name); _signal.Set(); }
        return null;
    }

    private void Work()
    {
        while (!_stop)
        {
            if (!_queue.TryDequeue(out var name)) { _signal.WaitOne(200); continue; }
            _busy = true;
            try
            {
                var def = Bestiary.Get(name);
                if (def != null) _built.Enqueue(CreatureModel.Build(def));
            }
            catch (Exception e) { Console.WriteLine($"creature {name}: {e.Message}"); }
            _busy = false;
        }
    }

    /// <summary>Uploads finished models (main thread).</summary>
    public void Upload()
    {
        while (_built.TryDequeue(out var m))
        {
            var g = new GpuCreature { Model = m, Pose = new Pose(m.Def.Bones.Count), Lods = new FaceVao[m.Lods.Length][] };
            for (int l = 0; l < m.Lods.Length; l++)
            {
                g.Lods[l] = new FaceVao[m.Lods[l].Length];
                for (int b = 0; b < m.Lods[l].Length; b++)
                    if (m.Lods[l][b] != null) g.Lods[l][b] = new FaceVao(m.Lods[l][b].Faces);
            }
            _ready[m.Def.Name] = g;
        }
    }

    public void Dispose()
    {
        _stop = true;
        _signal.Set();
        foreach (var g in _ready.Values) g.Dispose();
    }
}
