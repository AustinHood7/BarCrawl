using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// About 50 s in the empty play-mode stage: the alien next to a Jock for size, at each height, walking, running,
/// turning on the spot, going under a 2.15 m beam, reaching for somebody, and one skin suit splitting and unfolding.
/// Pictures in Logs/alien_*.png (walk, run and unfold are filmstrips), numbers in Logs/alien_review.txt: how tall it
/// stands, how far a planted foot moves, how far a leg is asked to overreach, and what goes through the floor.
/// Look for "Finished: passed". The scene that was open comes back afterwards.
/// </summary>
[InitializeOnLoad]
static class AlienReview
{
    const string Key = "AlienReview.run";
    static readonly StringBuilder log = new();
    static readonly List<Texture2D> strip = new();
    static readonly List<Transform> tips = new();
    static readonly Vector3[] stood = new Vector3[2];
    static readonly bool[] was = new bool[2];
    static Camera cam; static AlienBody body; static Transform jock; static AlienStalker stalker;
    static float started, slip, lowest, under, turned;
    static int stage, frames, steps, errors;
    static bool ok;

    static AlienReview()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (s == PlayModeStateChange.EnteredPlayMode) { Stage(); EditorApplication.update += Tick; }
            if (s == PlayModeStateChange.EnteredEditMode) { SessionState.EraseBool(Key); EditorSceneManager.playModeStartScene = null; Debug.Log("AlienReview: done"); }
        };
    }

    [MenuItem("BarCrawl/Test/Alien Review")]
    static void Run()
    {
        if (EditorApplication.isPlaying) return;
        var empty = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/CrowdStage.unity");
        if (!empty) { Debug.LogError("AlienReview: missing Assets/Scenes/CrowdStage.unity"); return; }
        EditorSceneManager.playModeStartScene = empty;
        SessionState.SetBool(Key, true);
        EditorApplication.isPlaying = true;
    }

    static void OnLog(string m, string s, LogType t)
    {
        if (t is LogType.Error or LogType.Exception && ++errors < 20) log.AppendLine("ERROR " + m + " " + s.Split('\n').FirstOrDefault());
    }

    static void Stage()
    {
        log.Clear(); strip.Clear(); done.Clear(); stage = 0; errors = 0; ok = true; started = Time.time; stalker = null; body = null;
        Application.logMessageReceived += OnLog;
        Application.runInBackground = true;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) Object.Destroy(l.gameObject);
        void Lamp(Vector3 e, float p, Color c) { var l = new GameObject("Lamp").AddComponent<Light>(); l.type = LightType.Directional; l.transform.rotation = Quaternion.Euler(e); l.intensity = p; l.color = c; l.shadows = LightShadows.Soft; }
        Lamp(new(38, 150, 0), 1.5f, new(1, .93f, .84f)); Lamp(new(12, 235, 0), .7f, new(.75f, .86f, 1)); Lamp(new(20, 20, 0), .9f, new(1, .85f, .7f));
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.transform.localScale = new Vector3(12, 1, 12);
        floor.GetComponent<Renderer>().sharedMaterial = PaintedLook.Make("AlienStageFloor", new Color(.36f, .37f, .4f), .1f);
        var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
        beam.transform.SetPositionAndRotation(new Vector3(20f, 2.3f, -4f), Quaternion.identity);
        beam.transform.localScale = new Vector3(4f, .3f, 3f);
        beam.GetComponent<Renderer>().sharedMaterial = PaintedLook.Make("AlienStageBeam", new Color(.5f, .3f, .2f), .1f);
        cam = new GameObject("Shots").AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.3f, .31f, .36f);
        cam.nearClipPlane = .05f; cam.farClipPlane = 60f;

        var person = Object.Instantiate(Resources.Load<GameObject>("NPC/Jock"));
        person.transform.SetPositionAndRotation(new Vector3(1.4f, 0, .3f), Quaternion.identity);
        var anim = person.GetComponentInChildren<Animator>();
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; anim.SetFloat("Speed", 0); anim.SetFloat("Drunk", .1f);
        PaintedOutfit.DressCrowd(anim, 2024);
        jock = person.transform;
        Physics.SyncTransforms();       // or the first feet find the beam where it was made
        Time.captureFramerate = 60;     // pictures take time, and a long frame is a long stride
        Spawn(Vector3.zero, 0f);
    }

    static void Spawn(Vector3 at, float yaw)
    {
        if (body) Object.Destroy(body.gameObject);
        body = Object.Instantiate(Resources.Load<GameObject>("Monsters/Alien")).GetComponent<AlienBody>();
        body.Place(at, yaw);
        body.Stepped += (_, _) => steps++;
        tips.Clear();
        foreach (var t in body.GetComponentsInChildren<Transform>()) if (t.name.EndsWith("Tip") || t.name.EndsWith("ToesEnd")) tips.Add(t);
        Measure(true);
    }

    static void Measure(bool reset)
    {
        if (reset) { slip = 0; lowest = 9; steps = 0; was[0] = was[1] = false; body.Faults(); return; }
        for (int i = 0; i < 2; i++)
        {
            bool on = body.Standing(i == 0);
            Vector3 p = body.Ball(i == 0);
            if (on && !was[i]) stood[i] = p;
            if (on) { Vector3 d = p - stood[i]; d.y = 0; slip = Mathf.Max(slip, d.magnitude); }
            was[i] = on;
        }
        foreach (var t in tips) lowest = Mathf.Min(lowest, t.position.y);
    }

    static void Report(string what, float slipLimit)
    {
        var (inner, stretch) = body.Faults();
        bool good = slip <= slipLimit && stretch <= .03f && lowest > -.09f;
        ok &= good;
        log.AppendLine($"{what,-10} steps {steps,2}  planted foot moved {slip * 100:F1} cm (off its mark {inner * 100:F1})  leg overreach {stretch * 100:F1} cm  lowest claw {lowest * 100:F1} cm{(good ? "" : "   <-- FAIL")}");
        Measure(true);
    }

    static void Check(bool good, string what) { ok &= good; log.AppendLine((good ? "ok   " : "FAIL ") + what); }

    static void Front(Vector3 from, Vector3 at, float fov = 42f)
    {
        cam.orthographic = false; cam.fieldOfView = fov; cam.aspect = 1f;
        cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
    }

    static void Side(float x, float size = 2.05f)
    {
        cam.orthographic = true; cam.orthographicSize = size; cam.aspect = 480f / 560f; cam.farClipPlane = 13f;
        cam.transform.SetPositionAndRotation(new Vector3(x, size - .12f, -15f), Quaternion.identity);
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
        float t = Time.time - started, dt = Time.deltaTime;
        if (frames == Time.frameCount) return;
        frames = Time.frameCount;
        Vector3 eye = new(2.6f, 1.9f, 7.2f);
        switch (stage)
        {
            case 0:   // standing, three heights
                body.Look = eye;
                body.Tall = t < 3f ? .8f : t < 5.2f ? 1f : t < 7.4f ? .5f : 0f;
                if (Once(2.7f)) { Front(eye, new Vector3(.5f, 1.75f, 0)); Shoot("Logs/alien_stand.png", 900, 900); Check(body.Height > 2.9f && body.Height < 3.35f, $"stalking it stands {body.Height:F2} m"); }
                if (Once(5f)) { Shoot("Logs/alien_tall.png", 900, 900); Check(body.Height > 3.4f && body.Height < 3.7f, $"drawn up it stands {body.Height:F2} m"); }
                if (Once(7.2f)) { Shoot("Logs/alien_crawl.png", 900, 900); Check(body.Height > 1.7f && body.Height < 2.3f, $"crawling it stands {body.Height:F2} m"); }
                if (Once(9.4f)) { Shoot("Logs/alien_curl.png", 900, 900); Check(body.Height < 1.75f, $"curled up it is {body.Height:F2} m"); Next(); body.Tall = .8f; body.Look = null; body.Place(new Vector3(-5, 0, -4), 90); Measure(true); }
                break;
            case 1:   // walking
                if (t > 1f) Measure(false);
                body.transform.position += Vector3.right * (1.6f * dt);
                Film(t, 1.6f, .26f, 8);
                if (t > 6f) { Sheet("Logs/alien_walk.png", 8); Report("walk", .02f); Next(); body.Place(new Vector3(-10, 0, -4), 90); Measure(true); }
                break;
            case 2:   // running
                if (t > 1.4f) Measure(false);
                body.transform.position += Vector3.right * (Mathf.Min(5.4f, 5.4f * t / .8f) * dt);
                Film(t, 1.9f, .11f, 8);
                if (t > 4.2f) { Sheet("Logs/alien_run.png", 8); Report("run", .05f); Next(); body.Place(new Vector3(0, 0, -4), 90); turned = 90; Measure(true); }
                break;
            case 3:   // turning on the spot
                Measure(false);
                if (t > .6f && turned < 270f) { turned += 120f * dt; body.transform.rotation = Quaternion.Euler(0, turned, 0); }
                if (t > 3.2f) { Check(steps >= 2, $"turned round on the spot in {steps} steps"); Report("turn", .02f); Next(); body.Place(new Vector3(15.5f, 0, -4), 90); under = 0; Measure(true); }
                break;
            case 4:   // under the beam
                Measure(false);
                body.transform.position += Vector3.right * (1.4f * dt);
                float x = body.transform.position.x;
                if (x > 18.4f && x < 21.6f) under = Mathf.Max(under, body.Height);
                if (Once(3.3f)) { Side(19.4f, 2.05f); cam.aspect = 1.5f; Shoot("Logs/alien_stoop.png", 1080, 720); }
                if (t > 6.6f)
                {
                    Check(under > 1f && under < 2.15f, $"under a 2.15 m beam its head stayed below {under:F2} m");
                    Check(body.Height > 2.8f, $"and it stood up again afterwards ({body.Height:F2} m)");
                    Report("stoop", .02f); Next();
                    body.Place(new Vector3(1.4f, 0, 2.7f), 180);
                }
                break;
            case 5:   // reaching for somebody
                body.Tall = 1f; body.Reach = 1f; body.Grab = jock.position + Vector3.up * 1.25f; body.Look = jock.position + Vector3.up * 1.6f;
                if (Once(2.4f))
                {
                    Front(new Vector3(6.2f, 2.1f, 4.6f), new Vector3(1.4f, 1.7f, 1.6f), 48f); Shoot("Logs/alien_reach.png", 900, 900);
                    Vector3 head = jock.position + Vector3.up * 1.62f;
                    // His own cap brim would be in the picture.
                    var own = jock.GetComponentsInChildren<Renderer>();
                    foreach (var r in own) r.enabled = false;
                    Front(head, body.Eyes - Vector3.up * .25f, 62f); Shoot("Logs/alien_face.png", 900, 900);
                    foreach (var r in own) r.enabled = true;
                    float hands = Mathf.Min((body.Hand(true) - body.Grab.Value).magnitude, (body.Hand(false) - body.Grab.Value).magnitude);
                    Check(hands < .75f, $"its nearer hand is {hands:F2} m from the chest it reaches for");
                    Object.Destroy(body.gameObject); body = null;
                    stalker = AlienStalker.Unleash(jock, new Vector3(1.4f, 0, 6.6f), 180f, .7f, "Varsity");
                    Next();
                }
                break;
            case 6:   // a skin suit comes apart
                Front(new Vector3(7.6f, 2f, 9.4f), new Vector3(1.6f, 1.75f, 5.2f), 50f);
                Film(t, .45f, .5f, 10);
                if (Once(1.9f)) { Front(new Vector3(3.6f, 1.4f, 3.6f), new Vector3(1.4f, 1.05f, 6.6f), 38f); Shoot("Logs/alien_tell.png", 700, 900); TellNote(); }
                if (Once(5.6f)) Sheet("Logs/alien_unfold.png", 5);
                if (t > 12f)
                {
                    Front(new Vector3(6.6f, 1.7f, 4.4f), new Vector3(1.4f, 1.9f, 1.6f), 52f); Shoot("Logs/alien_loom.png", 900, 900);
                    Check(stalker.Now == AlienStalker.Phase.Hunting && stalker.Body != null, "the skin suit split and the alien is hunting");
                    Check(stalker.Husk != null, "it left its skin behind");
                    if (stalker.Body != null)
                    {
                        float far = (stalker.Body.transform.position - jock.position).magnitude;
                        Check(far > 1.5f && far < 3f, $"it stopped {far:F2} m from its prey, {stalker.Body.Height:F2} m tall");
                    }
                    Finish();
                }
                break;
        }
    }

    // ─────────────── in a real street ───────────────

    const string StreetKey = "AlienReview.street";
    static CityLayout layout;
    static double clock;
    static int scene; static bool streetOn;
    static readonly StringBuilder notes = new();

    [InitializeOnLoadMethod]
    static void StreetHook()
    {
        CityLayout.Built += l => { if (SessionState.GetBool(StreetKey, false)) layout = l; };
        EditorApplication.playModeStateChanged += s =>
        {
            if (s != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(StreetKey, false) || streetOn) return;
            streetOn = true; scene = 0; errors = 0; notes.Clear(); stalker = null; clock = EditorApplication.timeSinceStartup;
            Application.logMessageReceived += StreetLog;
            EditorApplication.update += StreetTick;
        };
    }

    /// <summary>Solo host, about 40 s: one skin suit follows the player down a generated street at night, splits and
    /// stands over them. Logs/alien_street_*.png (what the game's own camera and lighting make of it) and
    /// Logs/alien_street.txt, look for "Finished: passed".</summary>
    [MenuItem("BarCrawl/Test/Alien Street Review")]
    static void RunStreet()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        SessionState.SetBool(StreetKey, true);
        EditorApplication.EnterPlaymode();
    }

    static void StreetLog(string m, string s, LogType t)
    {
        if (t is LogType.Error or LogType.Exception && ++errors < 20) notes.AppendLine("ERROR " + m + " " + s.Split('\n').FirstOrDefault());
    }

    static double Since => EditorApplication.timeSinceStartup - clock;
    static void Then() { scene++; clock = EditorApplication.timeSinceStartup; }

    static void StreetTick()
    {
        if (!EditorApplication.isPlaying) { StreetEnd("left Play mode"); return; }
        var nm = Unity.Netcode.NetworkManager.Singleton;
        var me = NetworkPlayer.Local;
        switch (scene)
        {
            case 0:
                if (Since < 2 || nm == null) return;
                nm.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>().SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
                nm.StartHost();
                Then();
                break;
            case 1:
                if (layout == null || me == null || !CityNavMesh.Ready || Since < 7) { if (Since > 50) StreetEnd("no city"); return; }
                NightManager.Instance.StartRun();
                Then();
                break;
            case 2:
                if (Since < 1.5) return;
                stalker = AlienStalker.Unleash(me.transform, 3f);
                notes.AppendLine($"{CityGenerator.Instance.LastReport}  weather {WeatherSystem.Now}; it appeared {(stalker.transform.position - me.transform.position).magnitude:F1} m from the player");
                Then();
                break;
            case 3:
                if (Since > 2.2 && Once2(1)) Watch("alien_street_1_somebody", 0f, 0f, 30f);
                if (stalker.Now == AlienStalker.Phase.Splitting && Since > 3.9 && Once2(2)) Watch("alien_street_2_tell", 0f, 0f, 16f);
                if (stalker.Now == AlienStalker.Phase.Unfolding) Then();
                if (Since > 25) StreetEnd("it never split");
                break;
            case 4:
                if (Since > .9 && Once2(3)) Watch("alien_street_3_unfolding", 6f, 1.5f);
                if (Since > 2.1 && Once2(4)) Watch("alien_street_4_risen", 7.5f, 1.9f);
                if (stalker.Now == AlienStalker.Phase.Hunting) Then();
                break;
            case 5:
            {
                float far = (stalker.Body.transform.position - me.transform.position).magnitude;
                if (Since > 1.6 && Once2(5)) Watch("alien_street_5_coming", 0f, 0f);
                if (far > 3.2f && Since < 30) return;
                if (Since < 3.5 && far > 2.8f) return;
                Then();
                break;
            }
            case 6:
                if (Since < 2.5) return;
                Watch("alien_street_6_over_you", 0f, 0f);
                Watch("alien_street_7_from_the_side", 7f, 2f);
                float end = (stalker.Body.transform.position - me.transform.position).magnitude;
                var (_, stretch) = stalker.Body.Faults();
                notes.AppendLine($"it stands {end:F2} m from the player, {stalker.Body.Height:F2} m tall, leg overreach {stretch * 100:F1} cm, {1f / Time.smoothDeltaTime:F0} fps");
                StreetEnd(errors == 0 && end < 3.4f ? "passed" : "FAILED");
                break;
        }
    }

    static readonly HashSet<int> done2 = new();
    static bool Once2(int k) => done2.Add(k);

    /// <summary>From the player's own eyes (back = 0), or from this far to one side of the two of them.</summary>
    static void Watch(string name, float back, float up, float zoom = 74f)
    {
        var me = NetworkPlayer.Local.transform;
        Vector3 it = stalker.Body != null ? stalker.Body.transform.position : stalker.transform.position;
        Vector3 look = stalker.Body != null ? Vector3.Lerp(it + Vector3.up * 1.2f, stalker.Body.Eyes, .85f) : it + Vector3.up * 1.2f;
        Vector3 from = me.position + Vector3.up * 1.62f;
        if (back > 0f)
        {
            Vector3 to = it - me.position; to.y = 0;
            Vector3 mid = Vector3.Lerp(me.position, it, .5f);
            // Whichever side of the pair is open.
            Vector3 side = Vector3.Cross(Vector3.up, to.normalized);
            float best = 0f;
            foreach (float sign in new[] { 1f, -1f })
                foreach (float lean in new[] { -.5f, 0f, .5f })
                {
                    Vector3 d = (side * sign - to.normalized * lean).normalized;
                    float room = Physics.SphereCast(mid + Vector3.up * 1.5f, .3f, d, out var hit, back, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : back;
                    if (room > best) { best = room; from = mid + Vector3.up * up + d * (room - .3f); }
                }
            look = Vector3.Lerp(me.position, it, .6f) + Vector3.up * (stalker.Body != null ? 1.7f : 1.1f);
        }
        var go = new GameObject("ReviewCam");
        var c = go.AddComponent<Camera>();
        c.CopyFrom(Camera.main);
        c.transform.SetPositionAndRotation(from, Quaternion.LookRotation(look - from));
        c.fieldOfView = back > 0f ? 62f : zoom; c.farClipPlane = 600f; c.cullingMask = ~0;
        UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(c).renderPostProcessing = true;
        foreach (var an in Object.FindObjectsByType<Animator>(FindObjectsSortMode.None)) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var rt = new RenderTexture(1120, 630, 24);
        c.targetTexture = rt; c.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1120, 630, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1120, 630), 0, 0); tex.Apply();
        File.WriteAllBytes($"Logs/{name}.png", tex.EncodeToPNG());
        RenderTexture.active = null; c.targetTexture = null;
        Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
    }

    static void StreetEnd(string why)
    {
        EditorApplication.update -= StreetTick;
        Application.logMessageReceived -= StreetLog;
        SessionState.EraseBool(StreetKey);
        streetOn = false; layout = null; done2.Clear();
        notes.AppendLine("Finished: " + why);
        File.WriteAllText("Logs/alien_street.txt", notes.ToString());
        Debug.Log("AlienReview street Finished: " + why);
        if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
    }

    static void TellNote()
    {
        var an = stalker.GetComponentInChildren<Animator>();
        var lo = an.GetBoneTransform(HumanBodyBones.LeftLowerArm); var hand = an.GetBoneTransform(HumanBodyBones.LeftHand);
        var up = an.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        var smr = an.GetComponentsInChildren<SkinnedMeshRenderer>();
        log.AppendLine($"tell: phase {stalker.Now}  arm {(hand.position - up.position).magnitude:F3} m  forearm local {lo.localPosition.magnitude:F3}  hand scale {hand.lossyScale.x:F2}  " +
                       $"skinned to it {smr.Count(m => m.bones.Contains(lo))}/{smr.Length}  path {lo.parent.parent.name}/{lo.parent.name}/{lo.name}");
    }

    static readonly HashSet<int> done = new();
    static bool Once(float at)
    {
        float t = Time.time - started;
        int k = stage * 1000 + Mathf.RoundToInt(at * 10);
        return t >= at && done.Add(k);
    }

    static void Next() { stage++; started = Time.time; }

    /// <summary>Frames of a filmstrip: the first at 'from', then every 'gap' seconds.</summary>
    static void Film(float t, float from, float gap, int count)
    {
        if (strip.Count >= count || t < from + strip.Count * gap) return;
        if (stage is 1 or 2) Side(body.transform.position.x);
        strip.Add(Grab(480, 560));
    }

    static void Sheet(string path, int columns)
    {
        if (strip.Count == 0) return;
        int w = strip[0].width, h = strip[0].height, rows = (strip.Count + columns - 1) / columns;
        var sheet = new Texture2D(w * columns, h * rows, TextureFormat.RGB24, false);
        for (int i = 0; i < strip.Count; i++)
        {
            sheet.SetPixels(i % columns * w, (rows - 1 - i / columns) * h, w, h, strip[i].GetPixels());
            Object.Destroy(strip[i]);
        }
        sheet.Apply();
        File.WriteAllBytes(path, sheet.EncodeToPNG());
        Object.Destroy(sheet); strip.Clear();
    }

    static Texture2D Grab(int w, int h)
    {
        var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
        cam.targetTexture = rt; cam.Render();
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
        RenderTexture.active = prev; cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
        return tex;
    }

    static void Shoot(string path, int w, int h)
    {
        var tex = Grab(w, h);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.Destroy(tex);
    }

    static void Finish()
    {
        if (errors > 0) ok = false;
        log.AppendLine(ok ? "Finished: passed" : "Finished: FAILED");
        File.WriteAllText("Logs/alien_review.txt", log.ToString());
        Application.logMessageReceived -= OnLog;
        done.Clear();
        Time.captureFramerate = 0;
        EditorApplication.update -= Tick;
        EditorApplication.isPlaying = false;
    }
}
