using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// About 15 s in an empty play-mode stage: eight people standing in every way, a chatting pair, a stroller and a drunk.
/// Contact sheets of the same people a second apart in Logs/life_*.png, and how much everyone moves in Logs/crowd_life.txt.
/// The scene that was open comes back afterwards.
/// </summary>
[InitializeOnLoad]
static class CrowdLifeTest
{
    const string Key = "CrowdLifeTest.run";
    static readonly List<(string label, Animator anim, CrowdLife life)> people = new();
    static readonly Dictionary<string, (Vector3 min, Vector3 max)>[] travel = new Dictionary<string, (Vector3, Vector3)>[16];
    static readonly StringBuilder log = new();
    static float started; static int shot; static Camera cam;
    static float feet;

    static CrowdLifeTest()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (s == PlayModeStateChange.EnteredPlayMode) { Stage(); EditorApplication.update += Tick; }
            if (s == PlayModeStateChange.EnteredEditMode) { SessionState.EraseBool(Key); EditorSceneManager.playModeStartScene = null; Debug.Log("CrowdLifeTest: done"); }
        };
    }

    [MenuItem("BarCrawl/Test/Crowd Life")]
    static void Run()
    {
        if (EditorApplication.isPlaying) return;
        var empty = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/CrowdStage.unity");
        if (!empty) { Debug.LogError("CrowdLifeTest: missing Assets/Scenes/CrowdStage.unity"); return; }
        EditorSceneManager.playModeStartScene = empty;      // leaves the open scene, saved or not, alone
        SessionState.SetBool(Key, true);
        EditorApplication.isPlaying = true;
    }

    static void Stage()
    {
        people.Clear(); log.Clear(); shot = 0; feet = 0; started = Time.time;
        for (int i = 0; i < travel.Length; i++) travel[i] = new();
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) Object.Destroy(l.gameObject);
        void Lamp(Vector3 e, float p, Color c) { var l = new GameObject("Lamp").AddComponent<Light>(); l.type = LightType.Directional; l.transform.rotation = Quaternion.Euler(e); l.intensity = p; l.color = c; }
        Lamp(new(35, 155, 0), 1.6f, new(1, .93f, .84f)); Lamp(new(10, 225, 0), .8f, new(.8f, .86f, 1)); Lamp(new(20, 20, 0), 1f, new(1, .85f, .7f));
        cam = new GameObject("Shots").AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.34f, .35f, .4f);
        cam.orthographic = true; cam.nearClipPlane = .05f; cam.farClipPlane = 30f;
        cam.orthographicSize = 1.12f; cam.aspect = 9.6f / 2.24f;
        cam.transform.SetPositionAndRotation(new Vector3(0, .98f, 8f), Quaternion.Euler(3f, 180f, 0f));
        cam.transform.position += Vector3.up * .42f;

        string[] models = { "Jock", "Curls", "Varsity", "Regular", "Jock", "Curls", "Varsity", "Regular" };
        var stances = new[] { CrowdLife.Stance.Loose, CrowdLife.Stance.Loose, CrowdLife.Stance.Hip, CrowdLife.Stance.Hip, CrowdLife.Stance.Pocket, CrowdLife.Stance.Pocket, CrowdLife.Stance.Phone, CrowdLife.Stance.Phone };
        for (int i = 0; i < 8; i++)
        {
            var go = Object.Instantiate(Resources.Load<GameObject>("NPC/" + models[i]));
            go.transform.SetPositionAndRotation(new Vector3(4.15f - i * 1.18f, 0, 0), Quaternion.identity);
            var anim = go.GetComponentInChildren<Animator>();
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            PaintedOutfit.DressCrowd(anim, 1000 + i * 977);
            float drunk = i == 5 ? .8f : .1f;
            anim.SetFloat("Drunk", drunk); anim.SetFloat("Speed", 0);
            var life = anim.gameObject.AddComponent<CrowdLife>();
            life.Init(1000 + i * 977, drunk, null); life.Force(stances[i]);
            people.Add((models[i] + " " + stances[i] + (i < 2 ? " talking" : "") + (drunk > .5f ? " drunk" : ""), anim, life));
        }
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
        float t = Time.time - started;
        for (int i = 0; i < people.Count; i++)
        {
            var (_, anim, life) = people[i];
            if (i < 2) life.Chat(true, i == (int)(t / 4f) % 2, t / 4f % 1f);
            if (t < 2f) continue;
            foreach (var bone in new[] { HumanBodyBones.Head, HumanBodyBones.Hips, HumanBodyBones.LeftHand, HumanBodyBones.RightHand, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
            {
                Vector3 p = anim.GetBoneTransform(bone).position; string k = bone.ToString();
                travel[i][k] = travel[i].TryGetValue(k, out var box) ? (Vector3.Min(box.min, p), Vector3.Max(box.max, p)) : (p, p);
            }
        }
        if (t > 2.2f + shot * 1.7f && shot < 6)
        {
            // Two of the shots catch everybody with their eyes shut.
            foreach (var (_, anim, _) in people) if (shot == 5 && anim.TryGetComponent(out PaintedOutfit lids)) lids.Lids(0);   // painted eyes stay open
            Shoot($"Logs/life_{shot}.png", 2400, 560); shot++;
            if (shot == 6)
            {
                cam.orthographicSize = .24f; cam.aspect = 1f;
                for (int i = 0; i < 4; i++)
                {
                    var head = people[i].anim.GetBoneTransform(HumanBodyBones.Head).position + Vector3.up * .07f;
                    cam.transform.SetPositionAndRotation(head + new Vector3(1.4f, .15f, 5f), Quaternion.LookRotation(new Vector3(-1.4f, -.15f, -5f)));
                    Shoot($"Logs/life_shut{i}.png", 420, 420);
                }
            }
        }
        if (t < 13f || shot < 6) return;
        bool ok = true;
        for (int i = 0; i < people.Count; i++)
        {
            log.Append($"{people[i].label,-26}");
            foreach (var kv in travel[i]) log.Append($" {kv.Key} {(kv.Value.max - kv.Value.min).magnitude * 100:F1}cm");
            float hips = (travel[i]["Hips"].max - travel[i]["Hips"].min).magnitude, foot = Mathf.Max((travel[i]["LeftFoot"].max - travel[i]["LeftFoot"].min).magnitude, (travel[i]["RightFoot"].max - travel[i]["RightFoot"].min).magnitude);
            bool good = hips > .015f && (travel[i]["Head"].max - travel[i]["Head"].min).magnitude > .02f && foot < .12f;
            ok &= good; log.AppendLine(good ? "" : "  <-- FAIL");
        }
        log.AppendLine(ok ? "Finished: passed" : "Finished: FAILED");
        File.WriteAllText("Logs/crowd_life.txt", log.ToString());
        EditorApplication.update -= Tick;
        EditorApplication.isPlaying = false;
    }

    static void Shoot(string path, int w, int h)
    {
        var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
        cam.targetTexture = rt; cam.Render();
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        RenderTexture.active = prev; cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt); Object.Destroy(tex);
    }
}
