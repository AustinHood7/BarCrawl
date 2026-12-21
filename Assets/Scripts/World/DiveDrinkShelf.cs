using UnityEngine;

// Local selection and highlighting. The host still authorizes purchases at the bar.
public sealed class DiveDrinkShelf : MonoBehaviour
{
    readonly Renderer[] plaques = new Renderer[Drinks.Menu.Length];
    readonly RaycastHit[] hits = new RaycastHit[20];
    Material normal, selected;
    int hovered = -1;

    internal static float Center(int slot) => (1.5f - slot) * .56f;

    internal void SetPlaque(int slot, Renderer plaque, Material idle, Material active)
    {
        plaques[slot] = plaque;
        normal = idle;
        selected = active;
    }

    internal void Highlight(int slot)
    {
        if (slot == hovered) return;
        if (hovered >= 0 && plaques[hovered]) plaques[hovered].sharedMaterial = normal;
        hovered = slot;
        if (slot >= 0 && plaques[slot]) plaques[slot].sharedMaterial = selected;
    }

    internal Vector3 AimPoint(int slot) => transform.TransformPoint(Center(slot), .03f, .16f);

    internal int Pick(Ray ray, Transform player, out Vector3 point)
    {
        point = default;
        if (Vector3.Dot(ray.direction, transform.forward) >= -.05f) return -1;
        var plane = new Plane(transform.forward, transform.TransformPoint(0f,0f,.16f));
        if (!plane.Raycast(ray, out float distance) || distance > 12f) return -1;
        point = ray.GetPoint(distance);
        Vector3 local = transform.InverseTransformPoint(point);
        if (local.y < -.29f || local.y > .30f) return -1;
        int slot = Mathf.RoundToInt(1.5f - local.x / .56f);
        if (slot < 0 || slot >= plaques.Length || Mathf.Abs(local.x - Center(slot)) > .27f) return -1;
        int count = Physics.RaycastNonAlloc(ray,hits,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (!hits[i].collider.transform.IsChildOf(player)) return -1;
        return slot;
    }
}
