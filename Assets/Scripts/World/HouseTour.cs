#if UNITY_EDITOR
using System.Collections;
using UnityEditor;
using UnityEngine;

/// <summary>Solo host, about 30 s: every room of the crew's house from fixed cameras, and what a frame costs in there. Logs/tour_*.png, Logs/house_tour.txt.</summary>
public sealed class HouseTour : ReviewStage
{
    protected override string LogName => "house_tour";
    [MenuItem("BarCrawl/Test/House Tour")]
    static void Run() => Begin<HouseTour>();

    protected override IEnumerator Body()
    {
        yield return Until(() => _night.House && _night.House.Contains(_me.transform.position), 5f);
        yield return Wait(2f);
        Vector3 h = _night.House.transform.position;
        (string name, Vector3 from, Vector3 at)[] shots =
        {
            ("living", new(5.2f, 2.3f, -3.6f), new(-2f, .9f, 3f)),
            ("fireplace", new(0f, 1.7f, -2.6f), new(0f, 1.4f, 5f)),
            ("front", new(.6f, 1.7f, 1.6f), new(0f, 1.3f, -5f)),
            ("kitchen", new(-1.2f, 1.7f, .4f), new(-6f, 1f, 4.4f)),
            ("wardrobe", new(.2f, 1.7f, -1.2f), new(4.2f, 1.2f, -5f)),
            ("map", new(-2.4f, 1.7f, -.6f), new(-7f, 1.6f, -1.2f)),
            ("machine", new(2.6f, 1.7f, .6f), new(7f, 1.1f, 2.6f)),
            ("garage", new(8f, 2.2f, -3.4f), new(11.3f, 1f, 3.5f)),
            ("whole", new(7.4f, 3.0f, -1.4f), new(-4f, .6f, 1.6f)),
            ("whole2", new(-7.4f, 3.0f, -3.4f), new(3f, .6f, 1.6f)),
            ("kitchen2", new(-2.4f, 1.75f, 1.2f), new(-6.2f, 1.1f, 5.4f)),
            ("wardrobe2", new(5.6f, 1.75f, -1.2f), new(5.4f, 1.1f, -5.8f)),
            ("shop", new(3.4f, 1.75f, 1.9f), new(8f, 1.4f, 4.1f)),
        };
        foreach (var (name, from, at) in shots) View("tour_" + name, h + from, h + at, 74f);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
        {
            _pc.Teleport(h + new Vector3(-1f, 1.05f, -1.5f), Quaternion.Euler(0f, yaw, 0f));
            if (_pc.CameraRig) _pc.CameraRig.FirstPerson = true;
            yield return Wait(.8f);
            float t = Time.realtimeSinceStartup; int n = 0;
            while (Time.realtimeSinceStartup - t < 2.5f) { n++; yield return null; }
            Note($"looking {yaw:0}: {(Time.realtimeSinceStartup - t) * 1000f / n:0.00} ms a frame");
        }
        int tris = 0, renderers = 0;
        foreach (var f in _night.House.GetComponentsInChildren<MeshFilter>()) if (f.sharedMesh) { renderers++; for (int i = 0; i < f.sharedMesh.subMeshCount; i++) tris += (int)f.sharedMesh.GetIndexCount(i) / 3; }
        Note($"{renderers} meshes, {tris} triangles, {_night.House.GetComponentsInChildren<Light>().Length} lights");
    }
}
#endif
