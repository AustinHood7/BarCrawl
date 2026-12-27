using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Keeps furnished shop and bar rooms cheap. A room is only drawn for a camera on the street side of its window, and its
/// furniture and people only within <see cref="Detail"/>; farther away the lit shell (walls, floor, lamps) stands in.
/// Decided per camera just before it culls. Local and per machine, nothing synced; play mode only.
/// </summary>
public class RoomCuller : MonoBehaviour
{
    public static float Detail = 50f;
    /// <summary>For measurements: draw every room in full.</summary>
    public static bool Bypass;
    public static int Rooms { get; private set; }

    class Room { public Vector3 front, outward; public readonly List<Renderer> shell = new(), props = new(); public bool shellOn = true, propsOn = true; }
    readonly List<Room> _rooms = new();

    public static void Watch(Transform root)
    {
        if (root != null && Application.isPlaying) root.gameObject.AddComponent<RoomCuller>();
    }

    void Start()   // after the city has been merged and batched
    {
        var byFront = new Dictionary<Vector3, Room>();
        foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
        {
            var m = r.sharedMaterial;
            if (m == null || m.shader.name != "BarCrawl/RoomPaint") continue;
            Vector3 front = m.GetVector("_Front"), lamp = (m.GetVector("_LampA") + m.GetVector("_LampB")) * .5f;
            if (!byFront.TryGetValue(front, out var room))
            {
                Vector3 outward = front - lamp; outward.y = 0f;
                byFront[front] = room = new Room { front = front, outward = outward.normalized };
                _rooms.Add(room);
            }
            (r.name == "Kit_Room" ? room.props : room.shell).Add(r);
        }
        Rooms = _rooms.Count;
    }

    void OnEnable() => RenderPipelineManager.beginCameraRendering += Pick;
    void OnDisable() => RenderPipelineManager.beginCameraRendering -= Pick;

    void Pick(ScriptableRenderContext _, Camera cam)
    {
        Vector3 at = cam.transform.position;
        foreach (var room in _rooms)
        {
            Vector3 to = at - room.front;
            float reach = Detail + (room.propsOn ? 2f : 0f);   // no flicker while swaying on the line
            bool shell = Bypass || Vector3.Dot(to, room.outward) > -1f, props = Bypass || shell && to.sqrMagnitude < reach * reach;
            if (shell != room.shellOn) { room.shellOn = shell; Set(room.shell, shell); }
            if (props != room.propsOn) { room.propsOn = props; Set(room.props, props); }
        }
    }

    static void Set(List<Renderer> list, bool on) { foreach (var r in list) if (r != null) r.forceRenderingOff = !on; }
}
