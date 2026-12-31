// Setup Instructions:
// 1. Place this script on StreetEndFar in the Hierarchy or a new empty GameObject at the end of the street.
// 2. A SphereCollider is auto-added via RequireComponent — check "Is Trigger" in the Inspector.
// 3. Players are detected by their NetworkPlayer component; the host counts who made it home.
// 4. Adjust the SphereCollider radius in the Inspector to cover the desired trigger area.

using UnityEngine;

[RequireComponent(typeof(SphereCollider))]
public class RunFinishTrigger : MonoBehaviour
{
    [SerializeField] private Color zoneColor = new Color(0f, 1f, 0f, 0.3f);

    private void Start()
    {
        SphereCollider sphere = GetComponent<SphereCollider>();
        float diameter = sphere.radius * 2f;

        GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        visual.name = "ZoneVisual";
        visual.transform.SetParent(transform, false);
        visual.transform.localPosition = sphere.center;
        visual.transform.localScale = Vector3.one * diameter;

        Destroy(visual.GetComponent<Collider>());

        Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetFloat("_Surface", 1f); // Transparent
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_AlphaClip", 0f);
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.color = zoneColor;

        visual.GetComponent<Renderer>().material = mat;
    }

    private void OnTriggerEnter(Collider other)
    {
        // Host decides; it sees every player's body (remote ones move as kinematic rigidbodies).
        var nm = Unity.Netcode.NetworkManager.Singleton;
        if (nm == null || !nm.IsServer) return;

        if (other.GetComponentInParent<GrabbableProp>() is GrabbableProp prop && NightManager.Instance != null) { NightManager.Instance.ServerTrophyHome(prop); return; }
        var player = other.GetComponentInParent<NetworkPlayer>();
        if (player == null || !player.IsSpawned) return;

        if (NightManager.Instance == null)
        {
            Debug.LogWarning("RunFinishTrigger: no NightManager in the scene.");
            return;
        }
        NightManager.Instance.ServerPlayerReachedHome(player.OwnerClientId);
    }

    private void OnDrawGizmos()
    {
        SphereCollider sphere = GetComponent<SphereCollider>();
        if (sphere == null)
            return;

        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, sphere.radius);
    }
}
