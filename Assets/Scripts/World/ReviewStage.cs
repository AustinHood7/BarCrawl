#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

/// <summary>What every solo Core Mode review needs: a host in play mode with a throwaway house, checks, pictures, places to stand.</summary>
public abstract class ReviewStage : MonoBehaviour
{
    protected const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
    const string Key = "BarCrawl.ReviewStage";
    readonly StringBuilder _log = new();
    int _errors;
    protected NightManager _night; protected NetworkPlayer _me; protected PlayerController _pc; protected PlayerInputReader _in;
    protected abstract string LogName { get; }
    protected abstract IEnumerator Body();

    [InitializeOnLoadMethod]
    static void Hook() => EditorApplication.playModeStateChanged += s =>
    {
        string type = SessionState.GetString(Key, "");
        if (s != PlayModeStateChange.EnteredPlayMode || type == "") return;
        SessionState.EraseString(Key);
        new GameObject(type).AddComponent(System.Type.GetType(type));
    };

    protected static void Begin<T>() where T : ReviewStage
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.isDirty || scene.path != "Assets/Scenes/Night_Greybox.unity") return;
        SessionState.SetString(Key, typeof(T).AssemblyQualifiedName);
        PlayTest.Enter();
    }

    void OnEnable() => Application.logMessageReceived += OnLog;
    void OnDisable() => Application.logMessageReceived -= OnLog;
    void OnLog(string m, string s, LogType t) { if (t is LogType.Error or LogType.Exception) Bad(m + " " + s.Split('\n')[0]); }
    protected void Bad(string what) { if (++_errors < 40) _log.AppendLine("PROBLEM " + what); }
    protected void Note(string what) => _log.AppendLine($"{Time.realtimeSinceStartup:0.0} {what}");
    protected void Expect(bool good, string what) { if (good) Note("ok  " + what); else Bad(what); }
    protected static WaitForSeconds Wait(float s) => new(s);
    protected NetworkVariable<T> Var<T>(string field) => (NetworkVariable<T>)typeof(NightManager).GetField(field, Hidden).GetValue(_night);

    IEnumerator Start()
    {
        Application.runInBackground = true;
        var stack = new System.Collections.Generic.Stack<IEnumerator>();
        stack.Push(Stage());
        while (stack.Count > 0)
        {
            object now;
            try { if (!stack.Peek().MoveNext()) { stack.Pop(); continue; } now = stack.Peek().Current; }
            catch (System.Exception e) { Bad(e.ToString()); break; }
            if (now is IEnumerator inner) { stack.Push(inner); continue; }
            yield return now;
        }
        PedestrianNet.Calm = false;
        Time.timeScale = 1f;
        _log.AppendLine($"Finished: {(_errors == 0 ? "passed" : _errors + " problems")}");
        File.WriteAllText($"Logs/{LogName}.txt", _log.ToString());
        EditorApplication.ExitPlaymode();
    }

    IEnumerator Stage()
    {
        yield return new WaitForSecondsRealtime(1.5f);
        var nm = NetworkManager.Singleton;
        nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
        NightManager.ThrowawayHouse = true;
        PedestrianNet.Calm = true;
        nm.StartHost();
        yield return Until(() => NightManager.Instance && NightManager.Instance.City && NightManager.Instance.City.HasCity && NetworkPlayer.Local, 40f);
        yield return new WaitForSecondsRealtime(1f);
        _night = NightManager.Instance; _me = NetworkPlayer.Local; _pc = _me.Controller; _in = _me.GetComponent<PlayerInputReader>();
        _me.SkipProfileSave = true;
        _in.LookDegreesOverride = Vector2.zero; _in.MoveOverride = Vector2.zero;
        if (_pc.CameraRig) _pc.CameraRig.FirstPerson = true;
        _night.SetCoreMode(true);
        yield return new WaitForSecondsRealtime(1f);
        yield return Body();
        NetworkManager.Singleton.Shutdown();
        yield return Wait(.5f);
    }

    protected IEnumerator Until(System.Func<bool> done, float seconds)
    {
        float limit = Time.realtimeSinceStartup + seconds;
        while (!done() && Time.realtimeSinceStartup < limit) yield return null;
    }

    /// <summary>Tonight's city, whatever was dealt.</summary>
    protected IEnumerator Go(int theme, int seed, Twist twist = Twist.None, NightKind kind = NightKind.None, NightGoal goal = NightGoal.None, Loot find = Loot.None)
    {
        var n = _night.Night;
        n.Theme = theme; n.Seed = seed; n.Twist = twist; n.Kind = kind; n.Goal = goal; n.GoalItem = find;
        Var<NightManager.NightInfo>("_night").Value = n;
        yield return Until(() => _night.City.Seed == n.Seed && CityNavMesh.Ready && _night.Planned && _night.LootSpotsNow.Count > 0, 20f);
        yield return Wait(.6f);
    }

    protected int ThemeOf(System.Func<CityTheme, bool> which)
    {
        for (int i = 0; i < _night.City.ThemeCount; i++) if (which(_night.City.GetTheme(i))) return i;
        return 0;
    }

    protected static void Save(Camera cam, string name)
    {
        var rt = new RenderTexture(1600, 900, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
        RenderTexture.active = null; cam.targetTexture = null;
        File.WriteAllBytes($"Logs/{name}.png", tex.EncodeToPNG());
        Destroy(tex); Destroy(rt);
    }

    /// <summary>What the player sees, HUD and all. The game draws its overlay after the colour grade, so the HUD goes
    /// over the finished picture on a camera without one: on the main camera it would come out nearly black.</summary>
    public static void Shot(string name)
    {
        var cam = Camera.main;
        var world = new RenderTexture(1600, 900, 24);
        cam.targetTexture = world;
        cam.Render();
        cam.targetTexture = null;

        var over = FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay).ToList();
        var flat = new GameObject("ReviewHudCam").AddComponent<Camera>();   // URP cameras start without post-processing
        flat.enabled = false;
        flat.transform.position = Vector3.down * 5000f;
        flat.clearFlags = CameraClearFlags.SolidColor; flat.backgroundColor = Color.black;
        flat.cullingMask = 1 << 5; flat.nearClipPlane = .1f; flat.farClipPlane = 10f;

        var back = new GameObject("ReviewWorld", typeof(RectTransform)) { layer = 5 };
        var sheet = back.AddComponent<Canvas>();
        sheet.renderMode = RenderMode.ScreenSpaceCamera; sheet.worldCamera = flat; sheet.planeDistance = 2f; sheet.sortingOrder = short.MinValue;
        var picture = new GameObject("Picture", typeof(RectTransform)) { layer = 5 }.AddComponent<UnityEngine.UI.RawImage>();
        picture.transform.SetParent(back.transform, false);
        picture.texture = world;
        var r = picture.rectTransform;
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;

        foreach (var c in over) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = flat; c.planeDistance = 1f; }
        var size = new RenderTexture(1600, 900, 24);
        flat.targetTexture = size;   // before the layout, or the canvases take the window's shape
        Canvas.ForceUpdateCanvases();
        Save(flat, name);
        foreach (var c in over) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
        Destroy(back); Destroy(flat.gameObject); Destroy(world); Destroy(size);
    }

    protected static void View(string name, Vector3 from, Vector3 at, float fov = 60f)
    {
        var cam = new GameObject("ReviewCam").AddComponent<Camera>();
        cam.CopyFrom(Camera.main);
        cam.transform.position = from; cam.transform.LookAt(at); cam.fieldOfView = fov; cam.nearClipPlane = .05f;
        Save(cam, name);
        Destroy(cam.gameObject);
    }

    protected void Clock(float seconds) => Var<double>("_runStart").Value = NetworkManager.Singleton.ServerTime.Time - seconds;
    protected static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    /// <summary>On your feet at a place on the ground, looking at something.</summary>
    protected void Stand(Vector3 ground, Vector3 look)
    {
        _pc.Teleport(ground + Vector3.up * 1.05f, Quaternion.LookRotation(Flat(look - ground) + Vector3.forward * .001f));
        if (_pc.CameraRig) _pc.CameraRig.Snap();
    }

    /// <summary>A clear straight run of sidewalk: ground points a and b.</summary>
    protected static bool Lane(Vector3 near, float length, out Vector3 a, out Vector3 b)
    {
        for (float r = 0f; r < 30f; r += 2.5f)
            for (int i = 0; i < 12; i++)
            {
                b = default;
                if (!CityNavMesh.Sample(near + Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * r, 1f, out a)) continue;
                for (int k = 0; k < 12; k++)
                {
                    if (!CityNavMesh.Sample(a + Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward * length, .5f, out b)) continue;
                    if (!UnityEngine.AI.NavMesh.Raycast(a, b, out _, UnityEngine.AI.NavMesh.AllAreas) && NetworkPlayer.Clear(a + Vector3.up * 1.6f, b + Vector3.up * 1.6f)) return true;
                }
            }
        a = b = default;
        return false;
    }

    /// <summary>One press of the use-item button.</summary>
    protected IEnumerator Use()
    {
        _in.CoverOverride = true; yield return Wait(.12f); _in.CoverOverride = false;
        yield return Wait(.05f);
    }

    /// <summary>Walk up to something in the house and press Interact.</summary>
    protected IEnumerator House(HouseSpot spot, Vector3 look)
    {
        _pc.Teleport(_night.House.At(spot) + Vector3.up * 1.05f, Quaternion.LookRotation(look));
        yield return Wait(.5f);
        yield return Press();
        yield return Wait(.3f);
    }

    protected IEnumerator Press() { _in.InteractOverride = true; yield return null; _in.InteractOverride = false; }
}
#endif
