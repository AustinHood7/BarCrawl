using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;

/// <summary>
/// Diagnostics: in play mode, every few seconds logs graphics memory and what holds it (meshes, textures,
/// render textures, materials: count, total size, and the biggest name groups) to Logs/memory_watch.txt.
/// Used to hunt the D3D12 out-of-memory crash. Local only, nothing networked. Toggle with <see cref="Enabled"/>.
/// </summary>
public class MemoryWatch : MonoBehaviour
{
    /// <summary>Off by default (each sample scans every loaded object: a small hitch). MemorySoakTest calls Ensure().</summary>
    public static bool Enabled = false;
    const float Interval = 5f;

    public static MemoryWatch Instance { get; private set; }
    /// <summary>Last graphics-driver memory reading (bytes).</summary>
    public static long LastGfxBytes { get; private set; }
    float _next;
    string _path;
    readonly Dictionary<string, long> _lastGroup = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Enabled) Ensure();
    }

    /// <summary>Start watching now (play mode), if not already.</summary>
    public static void Ensure()
    {
        if (Instance != null || !Application.isPlaying) return;
        var go = new GameObject("MemoryWatch") { hideFlags = HideFlags.HideInHierarchy };
        DontDestroyOnLoad(go);
        go.AddComponent<MemoryWatch>();
    }

    void Awake() => Instance = this;

    void Start()
    {
        _path = Path.Combine(Application.dataPath, "..", "Logs", "memory_watch.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(_path));
        File.WriteAllText(_path, $"MemoryWatch started {System.DateTime.Now}\n");
    }

    void Update()
    {
        if (Time.realtimeSinceStartup < _next) return;
        _next = Time.realtimeSinceStartup + Interval;
        Sample("");
    }

    /// <summary>Write a sample now, tagged (e.g. by a test step).</summary>
    public void Sample(string tag)
    {
        var sb = new StringBuilder();
        LastGfxBytes = Profiler.GetAllocatedMemoryForGraphicsDriver();
        sb.Append($"\n[{Time.realtimeSinceStartup:0}s frame {Time.frameCount}]{(tag.Length > 0 ? " <" + tag + ">" : "")} gfxDriver {Mb(Profiler.GetAllocatedMemoryForGraphicsDriver())} MB, " +
                  $"allocated {Mb(Profiler.GetTotalAllocatedMemoryLong())} MB, reserved {Mb(Profiler.GetTotalReservedMemoryLong())} MB\n");
        Report<Mesh>(sb, "Mesh");
        Report<Texture2D>(sb, "Texture2D");
        Report<RenderTexture>(sb, "RenderTexture");
        Report<Material>(sb, "Material");
        Report<SkinnedMeshRenderer>(sb, "SkinnedMeshRenderer", sizes: false);
        Report<Light>(sb, "Light", sizes: false);
        File.AppendAllText(_path, sb.ToString());
    }

    void Report<T>(StringBuilder sb, string label, bool sizes = true) where T : Object
    {
        var all = Resources.FindObjectsOfTypeAll<T>();
        long total = 0;
        var groups = new Dictionary<string, (int n, long bytes)>();
        foreach (var o in all)
        {
            long b = sizes ? Profiler.GetRuntimeMemorySizeLong(o) : 0;
            total += b;
            string key = Group(o.name);
            groups.TryGetValue(key, out var g);
            groups[key] = (g.n + 1, g.bytes + b);
        }
        sb.Append($"  {label}: {all.Length}{(sizes ? $" ({Mb(total)} MB)" : "")}\n");
        foreach (var kv in groups.OrderByDescending(k => sizes ? k.Value.bytes : k.Value.n).Take(6))
        {
            string id = label + "/" + kv.Key;
            _lastGroup.TryGetValue(id, out long prev);
            long delta = kv.Value.n - prev;
            _lastGroup[id] = kv.Value.n;
            sb.Append($"      {kv.Value.n,6} x '{kv.Key}'{(sizes ? $"  {Mb(kv.Value.bytes)} MB" : "")}{(prev > 0 && delta != 0 ? $"  ({delta:+0;-0})" : "")}\n");
        }
    }

    // Group "Foo (12)" / "Foo Instance" / "Combined Mesh (root: X)" style names together.
    static string Group(string n)
    {
        if (string.IsNullOrEmpty(n)) return "<unnamed>";
        int i = n.IndexOf(" (");
        if (i > 0) n = n.Substring(0, i);
        return n.Replace(" Instance", "");
    }

    static string Mb(long bytes) => (bytes / (1024f * 1024f)).ToString("0.0");
}
