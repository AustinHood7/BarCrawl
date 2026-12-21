#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

[InitializeOnLoad]
public sealed class DiveReview : MonoBehaviour
{
    const string Key = "BarCrawl.DiveReview";
    static DiveReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key,false))
            {
                SessionState.SetBool(Key,false);
                new GameObject("DiveReview").AddComponent<DiveReview>();
            }
        };
    }

    [MenuItem("BarCrawl/Test/Dive Review")]
    static void Run()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.isDirty || scene.path != "Assets/Scenes/Night_Greybox.unity") return;
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }

    bool restore;
    bool original;
    ThirdPersonCamera view;
    void OnDisable()
    {
        if (restore && view) view.FirstPerson = original;
    }

    IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(2);
        var nm = NetworkManager.Singleton;
        nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1",7777,"127.0.0.1");
        nm.StartHost();
        float deadline = Time.realtimeSinceStartup + 60;
        while ((!NetworkPlayer.Local || !CityGenerator.Instance || !CityGenerator.Instance.MeetingDoor) && Time.realtimeSinceStartup < deadline) yield return null;
        if (!NetworkPlayer.Local || !CityGenerator.Instance || !CityGenerator.Instance.MeetingDoor)
        {
            Debug.LogError("DiveReview failed to start a local city");
            EditorApplication.ExitPlaymode();
            yield break;
        }
        var night = NightManager.Instance;
        // Inspect the actual host spawn before the fixed-seed review overrides it.
        yield return new WaitForSecondsRealtime(1.5f);
        var opening = CityGenerator.Instance;
        var player = NetworkPlayer.Local.Controller.transform;
        Vector3 delta = opening.MeetingDoor.InverseTransformPoint(player.position);
        float facing = Vector3.Dot(player.forward, -opening.MeetingDoor.forward);
        Debug.Log($"DiveReview opening {opening.MeetingBarName} seed={night.Night.Seed} door offset={delta} facing={facing:F2}");
        if (opening.MeetingBarName != "THE DIVE" || Mathf.Abs(delta.x) > .4f || Mathf.Abs(delta.z-1.25f) > .4f || facing < .9f)
            Debug.LogError("DiveReview host did not spawn facing The Dive on the sidewalk");
        ScreenCapture.CaptureScreenshot("Logs/dive-spawn.png");
        yield return new WaitForSecondsRealtime(.4f);
        var state = (NetworkVariable<NightManager.NightInfo>)typeof(NightManager).GetField("_night",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(night);
        var n = night.Night;
        n.Seed = 12345; n.Theme = 0;
        state.Value = n;
        yield return new WaitForSecondsRealtime(3);
        var city = CityGenerator.Instance;
        var door = city.MeetingDoor;
        var pc = NetworkPlayer.Local.Controller;
        view = FindAnyObjectByType<ThirdPersonCamera>();
        original = view.FirstPerson;
        restore = true;
        var lot = typeof(CityGenerator).GetField("_meetingLot",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(city);
        Debug.Log($"DiveReview {city.Theme.name} {city.MeetingBarName} width={lot.GetType().GetField("w").GetValue(lot)} spots={city.PatronSpots.Count} {Screen.width}x{Screen.height}");
        night.StartRun();
        for (int i=0;i<4;i++)
        {
            view.FirstPerson = i != 2;
            Vector3 pos = door.position - Vector3.up * .92f - door.forward * (i==0 ? 2.3f : i==1 ? 5.5f : i==2 ? 6.6f : 0);
            if (i==3) pos = city.MeetingOrderPoint.position + door.forward * 1.55f - Vector3.up * .92f;
            pc.Teleport(pos, Quaternion.LookRotation(-door.forward));
            yield return new WaitForSecondsRealtime(1.5f);
            ScreenCapture.CaptureScreenshot($"Logs/dive-{i}.png");
            if (i==3) Debug.Log($"DiveReview order in range={BartenderNPC.LocalInRange != null}");
            if (i==0)
            {
                var totals = new Dictionary<string,int>();
                foreach (var sk in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None))
                {
                    if (!sk.isVisible || !sk.sharedMesh) continue;
                    var tag = sk.GetComponentInParent<DivePatron>() ? "guests" : "other";
                    totals.TryGetValue(tag,out int v);
                    totals[tag] = v + sk.sharedMesh.vertexCount;
                }
                foreach(var pair in totals) Debug.Log($"DiveReview visible {pair.Key} vertices={pair.Value}");
            }
            yield return new WaitForSecondsRealtime(.45f);
            var frames = new List<float>(1200);
            double batches=0, tris=0;
            float end = Time.realtimeSinceStartup + 4;
            while (Time.realtimeSinceStartup < end)
            {
                frames.Add(Time.unscaledDeltaTime*1000);
                batches += UnityStats.batches; tris += UnityStats.triangles;
                yield return null;
            }
            frames.Sort();
            int count = frames.Count;
            Debug.Log($"DiveReview {i} median={frames[count/2]:F2} p95={frames[count*95/100]:F2} ms batches={batches/count:F0} triangles={tris/count:F0}");
        }
        var path = new UnityEngine.AI.NavMeshPath();
        var a = door.position - .96f*Vector3.up;
        var b = city.MeetingOrderPoint.position - .96f*Vector3.up + door.forward*1.1f;
        UnityEngine.AI.NavMesh.CalculatePath(a,b,UnityEngine.AI.NavMesh.AllAreas,path);
        Debug.Log($"DiveReview navigation {path.status}");
        view.FirstPerson = true;
        pc.Teleport(b+Vector3.up*.05f,Quaternion.LookRotation(door.forward));
        yield return new WaitForSecondsRealtime(1.5f);
        ScreenCapture.CaptureScreenshot("Logs/dive-reverse.png");
        yield return new WaitForSecondsRealtime(.5f);
        pc.Teleport(a-door.forward*2.65f+door.right*.68f+Vector3.up*.06f,Quaternion.LookRotation(door.forward-door.right*.3f));
        yield return new WaitForSecondsRealtime(1.15f);
        ScreenCapture.CaptureScreenshot("Logs/dive-approach.png");
        yield return new WaitForSecondsRealtime(.3f);
        pc.Teleport(a+door.forward*2.2f+Vector3.up*.06f,Quaternion.LookRotation(-door.forward));
        yield return new WaitForSecondsRealtime(1.1f);
        ScreenCapture.CaptureScreenshot("Logs/dive-door.png");
        yield return new WaitForSecondsRealtime(.35f);
        foreach (int side in new[] { 1, -1 })
        {
            pc.Teleport(a-door.forward*5.19f+door.right*(side*2.26f)+Vector3.up*.06f,
                Quaternion.LookRotation(door.right*(side*.85f)+door.forward));
            yield return new WaitForSecondsRealtime(1.2f);
            ScreenCapture.CaptureScreenshot(side>0 ? "Logs/dive-league.png" : "Logs/dive-blues.png");
            yield return new WaitForSecondsRealtime(.4f);
        }
        pc.Teleport(b+Vector3.up*.06f,Quaternion.LookRotation(-door.forward));
        yield return new WaitForSecondsRealtime(1.1f);
        ScreenCapture.CaptureScreenshot("Logs/dive-close.png");
        yield return new WaitForSecondsRealtime(.3f);
        int sales = 0;
        void Bought(ulong buyer, DrinkType drink, int venue)
        {
            if (venue == NightManager.MeetingVenue) sales++;
        }
        night.Purchased += Bought;
        var shelf = city.DrinkShelf;
        var camera = Camera.main;
        for (int mode = 0; mode < 2; mode++)
        {
            view.FirstPerson = mode == 0;
            yield return new WaitForSecondsRealtime(.5f);
            yield return new WaitForEndOfFrame();
            view.enabled = false;
            Transform lens = camera.transform;
            Vector3 origin = lens.position;
            for (int slot = 0; slot < Drinks.Menu.Length; slot++)
            {
                lens.rotation = Quaternion.LookRotation(shelf.AimPoint(slot) - origin);
                yield return null;
                int hit = shelf.Pick(new Ray(origin,lens.forward),pc.transform,out _);
                if (hit != slot || !pc.OrderPointingAt.HasValue)
                    Debug.LogError($"DiveReview shelf {mode}/{slot} picked {hit}, pointing={pc.OrderPointingAt.HasValue}");
            }
            lens.rotation = Quaternion.LookRotation(shelf.AimPoint(0) - origin);
            yield return new WaitForSecondsRealtime(.65f);
            ScreenCapture.CaptureScreenshot($"Logs/drinks-point-{mode}.png");
            yield return new WaitForSecondsRealtime(.35f);
            if (mode == 1 && UnityEngine.InputSystem.Mouse.current is { } mouse)
            {
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,
                    new UnityEngine.InputSystem.LowLevel.MouseState().WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
                yield return new WaitForSecondsRealtime(.15f);
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,new UnityEngine.InputSystem.LowLevel.MouseState());
                if (pc.GetComponent<PlayerCombat>().FistActive)
                    Debug.LogError("DiveReview ordering click raised a fist");
            }
            view.enabled = true;
        }
        view.FirstPerson = true;
        yield return new WaitForSecondsRealtime(.5f);
        night.Purchased -= Bought;
        Debug.Log($"DiveReview completed orders={sales}");
        if (sales != 1) Debug.LogError("DiveReview expected one shelf purchase");
        pc.Teleport(a-door.forward*7.7f+Vector3.up*.06f,Quaternion.LookRotation(-door.right));
        yield return new WaitForSecondsRealtime(1f);
        ScreenCapture.CaptureScreenshot("Logs/dive-dancing.png");
        yield return new WaitForSecondsRealtime(.7f);
        ScreenCapture.CaptureScreenshot("Logs/dive-dancing2.png");
        yield return new WaitForSecondsRealtime(.5f);
        n.Seed = 7654;
        state.Value = n;
        yield return new WaitForSecondsRealtime(3);
        door = city.MeetingDoor;
        pc.Teleport(door.position - Vector3.up*.92f - door.forward*2.3f,Quaternion.LookRotation(-door.forward));
        yield return new WaitForSecondsRealtime(1.5f);
        ScreenCapture.CaptureScreenshot("Logs/dive-7654.png");
        yield return new WaitForSecondsRealtime(.5f);
        Debug.Log($"DiveReview alternate spots={city.PatronSpots.Count}");
        view.FirstPerson = original;
        restore = false;
        Debug.Log("DiveReview complete");
        EditorApplication.ExitPlaymode();
    }
}

#endif
