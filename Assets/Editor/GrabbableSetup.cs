using System.IO;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds <c>Assets/Prefabs/GrabbableProp.prefab</c> (Rigidbody + NetworkObject + owner-authoritative
/// NetworkTransform + NetworkRigidbody + GrabbableProp) and registers it in <c>DefaultNetworkPrefabs</c>.
/// The look is built at runtime from the synced kind, so one prefab covers every grabbable.
/// Runs by itself (edit mode) when the prefab is missing or <see cref="Version"/> changes;
/// menu: BarCrawl → Combat → Build Grabbable Prefab.
/// </summary>
[InitializeOnLoad]
public static class GrabbableSetup
{
    const string Version = "1";
    const string PrefabPath = "Assets/Prefabs/GrabbableProp.prefab";
    const string ListPath = "Assets/DefaultNetworkPrefabs.asset";
    const string Stamp = "Library/GrabbableSetup.version";

    static GrabbableSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            bool current = File.Exists(Stamp) && File.ReadAllText(Stamp) == Version && File.Exists(PrefabPath);
            if (!current) Build();
        };
    }

    [MenuItem("BarCrawl/Combat/Build Grabbable Prefab")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("GrabbableSetup: leave Play mode first."); return; }

        var go = new GameObject("GrabbableProp");
        try
        {
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 2f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var no = go.AddComponent<NetworkObject>();
            no.DontDestroyWithOwner = true;   // a thrower leaving doesn't delete what they threw
            var nt = go.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;   // the holder simulates it
            nt.Interpolate = true;
            var nrb = go.AddComponent<NetworkRigidbody>();
            nrb.AutoUpdateKinematicState = true;   // non-owners see a kinematic copy
            go.AddComponent<GrabbableProp>();

            Directory.CreateDirectory("Assets/Prefabs");
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);

            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(ListPath);
            if (list == null) { Debug.LogError($"GrabbableSetup: {ListPath} not found."); return; }
            if (!list.Contains(prefab))
            {
                list.Add(new NetworkPrefab { Prefab = prefab });
                EditorUtility.SetDirty(list);
            }
            AssetDatabase.SaveAssets();
            File.WriteAllText(Stamp, Version);
            Debug.Log("GrabbableSetup: built and registered " + PrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }
}
