using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// BarCrawl → Test → Get Up Review: solo host on a lit pad above the city, well under a minute. Eight bodies (every rig, every
/// direction, sober to wasted) go limp and get up side by side while the player goes through the real thing: lost balance,
/// a hit from the front, a hit halfway up, a knockout, and once in first person through the game camera. Logs/getup_bodies.png and getup_player.png have one row per fall:
/// lying there, then every 0.2 s until standing. Logs/getup.txt has the fastest any body part moved (a snap shows as a
/// spike), how deep anything went into the floor and how the body ended up. Look for "Finished: passed".
/// </summary>
[InitializeOnLoad]
static class GetUpReview
{
    const string Key = "BarCrawl.GetUp", LogPath = "Logs/getup.txt";
    const int Tile = 230, Columns = 17;
    static readonly Vector3 Pad = new(0f, 300f, 0f);
    static readonly StringBuilder _log = new();
    static IEnumerator _run;
    static double _wait;
    static int _failures;
    static Camera _cam;

    static GetUpReview() => EditorApplication.playModeStateChanged += s =>
    {
        if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false)) Begin();
        if (s == PlayModeStateChange.EnteredEditMode) SessionState.SetBool(Key, false);
    };

    [MenuItem("BarCrawl/Test/Get Up Review")]
    static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        const string street = "Assets/Scenes/Night_Greybox.unity";
        bool clean = !UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty;
        if (clean) EditorSceneManager.OpenScene(street);   // an interrupted session can leave it loaded twice
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static void Begin()
    {
        _log.Clear(); _failures = 0; _wait = 0; _until.Clear();
        Application.runInBackground = true;
        Log($"Get up review {DateTime.Now}");
        _run = Script();
        EditorApplication.update += Tick;
    }

    static void Log(string s) { _log.AppendLine(s); File.WriteAllText(LogPath, _log.ToString()); }
    static void Expect(bool ok, string s) { if (!ok) _failures++; Log((ok ? "ok    " : "FAIL  ") + s); }

    static int _frame;
    static void Tick()
    {
        if (!EditorApplication.isPlaying) { Finish("left Play mode early"); return; }
        if (Time.frameCount == _frame || Time.timeAsDouble < _wait) return;
        _frame = Time.frameCount;
        try
        {
            if (!_run.MoveNext()) { Finish(_failures == 0 ? "passed" : $"{_failures} failed"); return; }
            if (_run.Current is float s) _wait = Time.timeAsDouble + s;
        }
        catch (Exception e) { Finish("exception: " + e); }
    }

    static void Finish(string why)
    {
        EditorApplication.update -= Tick;
        Log("Finished: " + why);
        SessionState.SetBool(Key, false);
        PedestrianNet.Calm = false;
        Debug.Log("GetUpReview " + why);
        if (EditorApplication.isPlaying) EditorApplication.delayCall += EditorApplication.ExitPlaymode;
    }

    static readonly HumanBodyBones[] Watched =
    {
        HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
        HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
    };

    // One fall being filmed: a row on a sheet and the numbers under it.
    class Take
    {
        public string Name; public Texture2D Sheet; public int Row; public Animator Anim; public Vector3 Side; public float Floor; public Camera Eyes;
        int _column = 2;
        float _next, _began = -1f, _fell = Time.time, _fast, _spin, _deep, _limpDeep;
        string _who = "", _spinAt = "";
        readonly Vector3[] _last = new Vector3[Watched.Length];
        Quaternion _hips;
        bool _primed, _back;
        string _deepest = "";
        public void Again() { _began = -1f; _primed = false; _column = Mathf.Min(_column, 8); }

        public void Film(bool rising)
        {
            float now = Time.time, dt = Mathf.Max(Time.deltaTime, 1f / 60f);
            if (_began < 0f && !rising)
            {
                if (now >= _next) { Shoot(this, _next == 0f ? 0 : 1); _next = now + 0.3f; }
                _limpDeep = 0f;
                foreach (var b in Watched) _limpDeep = Mathf.Max(_limpDeep, Floor - At(b).y);
                _back = (Turn(HumanBodyBones.Hips) * Vector3.forward).y > 0f;
                Remember(); _primed = true;       // the step out of the limp pose counts too
                return;
            }
            if (_began < 0f) { _began = _next = now; }
            if (now >= _next && _column < Columns) { _next += 0.2f; Shoot(this, _column++); }
            if (_primed)
            {
                for (int i = 0; i < Watched.Length; i++)
                {
                    float v = (At(Watched[i]) - _last[i]).magnitude / dt;
                    if (v > _fast) { _fast = v; _who = $"{Watched[i]} at {now - _began:0.00}"; }
                    if (now - _began > 0.5f && Floor - At(Watched[i]).y > _deep) { _deep = Floor - At(Watched[i]).y; _deepest = $"{Watched[i]} at {now - _began:0.00}"; }
                }
                float s = Quaternion.Angle(_hips, Anim.GetBoneTransform(HumanBodyBones.Hips).rotation) / dt;
                if (s > _spin) { _spin = s; _spinAt = $"{now - _began:0.00}"; }
            }
            Remember(); _primed = true;
        }
        Quaternion Turn(HumanBodyBones b) => Quaternion.LookRotation(Vector3.Cross(At(HumanBodyBones.RightUpperLeg) - At(HumanBodyBones.LeftUpperLeg), At(HumanBodyBones.Head) - At(b)), Vector3.up);
        Vector3 At(HumanBodyBones b) => Anim.GetBoneTransform(b).position;
        void Remember() { for (int i = 0; i < Watched.Length; i++) _last[i] = At(Watched[i]); _hips = Anim.GetBoneTransform(HumanBodyBones.Hips).rotation; }

        public void Judge(Transform root)
        {
            float head = At(HumanBodyBones.Head).y - Floor, off = Vector3.ProjectOnPlane(At(HumanBodyBones.Hips) - root.position, Vector3.up).magnitude;
            Expect(_began > 0f && _fast < 5f && _spin < 480f && _deep < 0.06f && head > 1.1f && off < 0.3f,
                $"{Name,-30} on their {(_back ? "back " : "front")} down {_began - _fell:0.0} s, up in {Time.time - _began:0.00} s, fastest {_fast:0.0} m/s ({_who}), hips {_spin:0}°/s at {_spinAt}, floor {_deep * 100f:0.0} cm {_deepest}(limp {_limpDeep * 100f:0}), head {head:0.00} m, off root {off * 100f:0} cm");
        }
    }

    static Vector3 SideOf(Vector3 dir) => (Vector3.Cross(Vector3.up, dir).normalized * 2.2f + Vector3.up * 0.75f + dir * 0.5f).normalized;

    static IEnumerator Script()
    {
        yield return 2f;
        var nm = NetworkManager.Singleton;
        if (nm.IsListening) throw new InvalidOperationException("Another test is already using this Play session");
        nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 7795, "127.0.0.1");
        nm.StartHost();
        while (!NetworkPlayer.Local || !PedestrianSystem.Instance || !PedestrianSystem.Instance.Bodies.Any()) yield return null;
        yield return 1f;
        PedestrianNet.Calm = true;
        var me = NetworkPlayer.Local;

        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.transform.position = Pad - Vector3.up * 0.5f;
        pad.transform.localScale = new Vector3(80f, 1f, 80f);
        void Lamp(Vector3 e, float p) { var l = new GameObject("Lamp").AddComponent<Light>(); l.type = LightType.Directional; l.transform.rotation = Quaternion.Euler(e); l.intensity = p; }
        Lamp(new(45, 200, 0), 1.6f); Lamp(new(15, 60, 0), 0.7f);
        _cam = new GameObject("Shots").AddComponent<Camera>();
        _cam.enabled = false;
        _cam.clearFlags = CameraClearFlags.SolidColor; _cam.backgroundColor = new Color(.34f, .35f, .4f);
        _cam.orthographic = true; _cam.orthographicSize = 1.15f; _cam.nearClipPlane = 0.05f; _cam.farClipPlane = 7f;
        RenderSettings.fog = false;
        me.GetComponentsInChildren<TMPro.TextMeshPro>(true).ToList().ForEach(t => t.enabled = false);

        var bodies = Sheet(Bodies.Length);
        var player = Sheet(6);
        var jobs = new List<IEnumerator> { Player(me, player) };
        for (int i = 0; i < Bodies.Length; i++) jobs.Add(Body(i, bodies, me.GetComponentInChildren<Animator>().runtimeAnimatorController));
        while (jobs.Count > 0) { jobs.RemoveAll(j => !Step(j)); yield return null; }
        File.WriteAllBytes("Logs/getup_bodies.png", bodies.EncodeToPNG());
        File.WriteAllBytes("Logs/getup_player.png", player.EncodeToPNG());
    }

    // Jobs run side by side, so they wait for themselves.
    static readonly Dictionary<IEnumerator, float> _until = new();
    static bool Step(IEnumerator job)
    {
        if (_until.TryGetValue(job, out float t) && Time.time < t) return true;
        if (!job.MoveNext()) return false;
        _until[job] = job.Current is float s ? Time.time + s : 0f;
        return true;
    }

    static Texture2D Sheet(int rows) => new(Tile * Columns, Tile * rows, TextureFormat.RGB24, false);

    // rig, fall direction from where they face, drunkenness
    static readonly (string rig, float turn, float drunk)[] Bodies =
    {
        ("Jock", 0f, 0f), ("Jock", 180f, 0f), ("Jock", 180f, 1f), ("Curls", 90f, .5f),
        ("Curls", 180f, .5f), ("Varsity", 0f, 1f), ("Varsity", 180f, 0f), ("Regular", -90f, 1f),
    };

    static IEnumerator Body(int i, Texture2D sheet, RuntimeAnimatorController controller)
    {
        var (rig, turn, drunk) = Bodies[i];
        var prefab = rig == "Frat21" ? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Frat21/Frat21.prefab") : Resources.Load<GameObject>("NPC/" + rig);
        var go = Object.Instantiate(prefab, Pad + new Vector3(-21f + 6f * i, 0f, 15f), Quaternion.Euler(0f, 40f * i, 0f));
        var anim = go.GetComponentInChildren<Animator>();
        anim.runtimeAnimatorController = controller;
        anim.applyRootMotion = false; anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        anim.SetFloat("Drunk", drunk);
        var doll = anim.GetComponent<CharacterRagdoll>() ? anim.GetComponent<CharacterRagdoll>() : anim.gameObject.AddComponent<CharacterRagdoll>();
        yield return 0.4f;
        Vector3 dir = Quaternion.Euler(0f, turn, 0f) * go.transform.forward;
        var take = new Take { Name = $"{rig} {turn:0}° drunk {drunk:0.0}", Sheet = sheet, Row = Bodies.Length - 1 - i, Anim = anim, Side = SideOf(dir), Floor = Pad.y };
        doll.Limp(dir * 2.5f, dir);
        float fell = Time.time, still = 0f;
        while (still < 0.4f && Time.time - fell < 6f)
        {
            still = Time.time - fell > 1.2f && doll.HipsVelocity.magnitude < 0.35f ? still + Time.deltaTime : 0f;
            take.Film(false);
            yield return null;
        }
        Vector3 at = doll.HipsPosition, way = doll.StandDirection;
        at.y = Pad.y;
        doll.GetUp(1.8f * Mathf.Lerp(1f, 1.6f, drunk), drunk);
        go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(way));
        anim.CrossFadeInFixedTime("Locomotion", 0.1f);
        yield return null;
        while (doll.Rising) { take.Film(true); yield return null; }
        for (float t = Time.time + 0.25f; Time.time < t;) { take.Film(true); yield return null; }
        take.Judge(go.transform);
        Object.Destroy(go);
    }

    static IEnumerator Player(NetworkPlayer me, Texture2D sheet)
    {
        var pc = me.Controller;
        var drunk = me.GetComponent<DrunkPhysics>();
        var anim = me.GetComponentInChildren<Animator>();
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        // Lying there longer shows nothing new. The body still has to come to rest first, and the knockout keeps its real length.
        void Set(string field, float value) => typeof(PlayerController).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(pc, value);
        Set("ragdollMinDownTime", 1.2f); Set("ragdollMinDownTimeWasted", 1.2f); Set("ragdollStillTime", 0.4f);
        bool wasFirst = pc.CameraRig.FirstPerson;
        pc.CameraRig.FirstPerson = false;
        var cases = new (string name, string kind, float sobriety, float turn)[]
        {
            ("player lost balance, sober", "balance", 1f, 180f), ("player lost balance, wasted", "balance", 0f, 90f), ("player hit from the front", "hard", .5f, 180f),
            ("player floored halfway up", "again", .7f, 0f), ("player knocked out", "out", .7f, 180f), ("player, their own view", "eyes", .6f, 180f),
        };
        for (int r = 0; r < cases.Length; r++)
        {
            var c = cases[r];
            me.ServerResetHealth();
            pc.CameraRig.FirstPerson = c.kind == "eyes";
            pc.Teleport(Pad + new Vector3(0f, 1.05f, -15f), Quaternion.identity);
            drunk.SetSobriety(c.sobriety);
            yield return 0.3f;
            while (drunk.InGrace || pc.IsFallen) yield return null;
            Vector3 dir = Quaternion.Euler(0f, c.turn, 0f) * pc.transform.forward;
            var take = new Take { Name = c.name, Sheet = sheet, Row = cases.Length - 1 - r, Anim = anim, Side = SideOf(dir), Floor = Pad.y, Eyes = c.kind == "eyes" ? pc.CameraRig.GetComponent<Camera>() : null };
            if (c.kind == "out") for (int i = 0; i < 3; i++) { me.TakeDamage(60f); yield return null; }
            else drunk.ForceFall(dir, c.kind != "balance");
            yield return null;
            float fell = Time.time, up = -1f, stood = -1f;
            bool again = c.kind == "again";
            while (Time.time - fell < 16f && (stood < 0f || Time.time - stood < 0.25f))
            {
                if (pc.IsGettingUp && up < 0f) up = Time.time;
                if (again && up > 0f && Time.time - up > 0.9f)
                {
                    again = false; up = -1f;
                    typeof(PlayerController).GetMethod("StayDown", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(pc, new object[] { 0.6f });
                    yield return null;
                    take.Again();
                    continue;
                }
                take.Film(up > 0f);
                if (!pc.IsFallen && stood < 0f) stood = Time.time;
                yield return null;
            }
            take.Judge(pc.transform);
        }
        // Sent somewhere else halfway up: the body goes along at once instead of gliding after you.
        me.ServerResetHealth();
        while (drunk.InGrace) yield return null;
        pc.CameraRig.FirstPerson = false;
        drunk.ForceFall(pc.transform.forward, true);
        while (!pc.IsGettingUp) yield return null;
        yield return 0.5f;
        pc.Teleport(Pad + new Vector3(12f, 1.05f, -15f), Quaternion.identity);
        yield return 0.1f;
        float gap = Vector3.ProjectOnPlane(anim.GetBoneTransform(HumanBodyBones.Hips).position - pc.transform.position, Vector3.up).magnitude;
        Expect(gap < 0.3f, $"teleported halfway up: body {gap:0.00} m from the player");
        pc.CameraRig.FirstPerson = wasFirst;
    }

    static void Shoot(Take take, int column)
    {
        Vector3 at = take.Anim.GetBoneTransform(HumanBodyBones.Hips).position;
        at.y = take.Floor + 0.85f;
        _cam.transform.SetPositionAndRotation(at + take.Side * 3f, Quaternion.LookRotation(-take.Side));
        _cam.aspect = 1f;
        var lens = take.Eyes ? take.Eyes : _cam;
        var rt = RenderTexture.GetTemporary(Tile, Tile, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
        lens.targetTexture = rt; lens.Render();
        var prev = RenderTexture.active; RenderTexture.active = rt;
        take.Sheet.ReadPixels(new Rect(0, 0, Tile, Tile), column * Tile, take.Row * Tile);
        RenderTexture.active = prev; lens.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
    }
}
