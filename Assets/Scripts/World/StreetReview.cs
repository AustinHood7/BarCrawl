#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

[InitializeOnLoad]
public sealed class StreetReview : MonoBehaviour
{
    const string Key = "BarCrawl.StreetReview";
    static StreetReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key,false))
            {
                SessionState.SetBool(Key,false);
                new GameObject("StreetReview").AddComponent<StreetReview>();
            }
        };
    }

    [MenuItem("BarCrawl/Test/Street Review")]
    static void Run()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.isDirty || scene.path != "Assets/Scenes/Night_Greybox.unity") return;
        SessionState.SetBool(Key,true);
        PlayTest.Enter();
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
            Debug.LogError("StreetReview failed to start a local city");
            EditorApplication.ExitPlaymode();
            yield break;
        }
        var night = NightManager.Instance;
        view = FindAnyObjectByType<ThirdPersonCamera>();
        original = view.FirstPerson;
        restore = true;
        var state = (NetworkVariable<NightManager.NightInfo>)typeof(NightManager)
            .GetField("_night",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(night);
        var log = new System.Text.StringBuilder();
        var failures = new HashSet<string>();
        for (int theme=0; theme<3; theme++)
        {
            var n = night.Night; n.Kind = NightKind.None; n.Goal = NightGoal.None;
            n.Seed = 12345+theme;
            n.Theme = theme;
            state.Value = n;
            yield return new WaitForSecondsRealtime(2);
            var city = night.City;
            var root = city.MeetingDoor.parent.parent.parent;
            var cars = new List<Transform>();
            foreach (Transform child in root)
                if (child.name.StartsWith("TrafficCar_")) cars.Add(child);
            var people = new List<PedestrianBody>(PedestrianSystem.Instance.Bodies);
            int groups = people.FindAll(p=>p.name.StartsWith("Hangout_")).Count;
            int walkers = people.FindAll(p=>p.name.StartsWith("Walker_")).Count;
            log.AppendLine($"{city.Theme.name} seed {city.Seed}, {cars.Count} cars, {groups} outside regulars, {walkers} walkers, {GrabbableProp.All.Count} props");
            if (cars.Count==0 || walkers==0 || groups==0 || GrabbableProp.All.Count==0) failures.Add("Missing population");
            float travel = 0;
            var start = cars.ConvertAll(t=>t.position);
            for (int frame=0; frame<40; frame++)
            {
                if (frame==0 || frame==20) view.FirstPerson = frame==0;
                if (frame==8 || frame==28) ScreenCapture.CaptureScreenshot($"Logs/street-{theme}-{frame}.png");
                Physics.SyncTransforms();
                foreach (var car in cars)
                {
                    foreach (var col in Physics.OverlapBox(car.position+Vector3.up*.82f,
                        new Vector3(.98f,.66f,2.24f),car.rotation,~0,QueryTriggerInteraction.Ignore))
                        if (col.transform.IsChildOf(root) && !col.transform.IsChildOf(car))
                            failures.Add($"{city.Seed} {car.name} hit {col.name}");
                }
                foreach (var p in people)
                {
                    if (p.name.StartsWith("Patron_") || p.Busy) continue;
                    var at = p.transform.position;
                    foreach (var col in Physics.OverlapCapsule(at+Vector3.up*.32f,at+Vector3.up*1.48f,.27f,~0,QueryTriggerInteraction.Ignore))
                        if (!col.transform.IsChildOf(p.transform))
                            failures.Add($"{city.Seed} {p.name} overlaps {col.name}");
                }
                if (frame==0)
                    foreach (var prop in GrabbableProp.All)
                    foreach (var a in prop.GetComponentsInChildren<Collider>())
                    foreach (var b in Physics.OverlapBox(a.bounds.center,a.bounds.extents,Quaternion.identity,~0,QueryTriggerInteraction.Ignore))
                        if (!b.transform.IsChildOf(prop.transform) && b.bounds.max.y>.2f &&
                            Physics.ComputePenetration(a,a.transform.position,a.transform.rotation,b,b.transform.position,b.transform.rotation,out _,out float depth) && depth>.02f)
                            failures.Add($"{city.Seed} {prop.Kind} overlaps {b.name}");
                yield return new WaitForSecondsRealtime(.15f);
            }
            for (int i=0;i<cars.Count;i++) travel += Vector3.Distance(start[i],cars[i].position);
            log.AppendLine($"Fleet displacement {travel:F1} m");
            if (travel<1f) failures.Add("Stationary fleet");
            System.IO.File.WriteAllText("Logs/StreetReview.txt",log.ToString()+string.Join("\n",failures));
        }
        Debug.Log($"StreetReview done, {failures.Count} conflicts");
        EditorApplication.ExitPlaymode();
    }
}
#endif
