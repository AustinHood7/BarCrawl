using UnityEngine;

// The shelf behind a bar: drinks, and at crawl bars tonight's goods. Local selection and highlighting only;
// the host still authorizes purchases, and what has been sold comes from its synced list.
public sealed class DiveDrinkShelf : MonoBehaviour
{
    internal struct Slot
    {
        public float x, y; public Vector2 half;
        public DrinkType drink;
        /// <summary>Index into the bar's goods, or -1 for a drink.</summary>
        public int good;
        public Renderer plaque; public GameObject stock; public TMPro.TextMeshPro label;
    }

    Slot[] slots = System.Array.Empty<Slot>();
    readonly RaycastHit[] hits = new RaycastHit[20];
    Material normal, selected;
    int hovered = -1;
    float _next;
    internal int Venue = NightManager.MeetingVenue;

    internal static float Center(int slot) => (1.5f - slot) * .78f;
    internal static float Level(int slot) => .32f;
    public int Count => slots.Length;
    internal Slot At(int slot) => slots[slot];

    internal void SetSlots(Slot[] all, Material idle, Material active) { slots = all; normal = idle; selected = active; }

    /// <summary>The Dive's four fixed drinks.</summary>
    internal void SetPlaque(int slot, Renderer plaque, Material idle, Material active)
    {
        if (slots.Length <= slot) System.Array.Resize(ref slots, slot + 1);
        slots[slot] = new Slot { x = Center(slot), y = Level(slot), half = new Vector2(.326f, .279f), drink = Drinks.Shelf[slot], good = -1, plaque = plaque };
        normal = idle;
        selected = active;
    }

    void Update()
    {
        if (Venue < 0 || Time.time < _next) return;
        _next = Time.time + .25f;
        var night = NightManager.Instance;
        if (night == null || !night.IsSpawned) return;
        foreach (var s in slots)
        {
            if (s.good < 0 || !s.stock) continue;
            bool there = !night.Sold(Venue, s.good);
            if (s.stock.activeSelf == there) continue;
            s.stock.SetActive(there);
            var info = BarGoods.Get(night.Concept(Venue).Goods[s.good]);
            if (s.label) s.label.text = there ? $"{info.Label}  ${info.Price}" : "SOLD";
        }
    }

    internal void Highlight(int slot)
    {
        if (slot == hovered) return;
        if (hovered >= 0 && hovered < slots.Length && slots[hovered].plaque) slots[hovered].plaque.sharedMaterial = normal;
        hovered = slot;
        if (slot >= 0 && slots[slot].plaque) slots[slot].plaque.sharedMaterial = selected;
    }

    internal Vector3 AimPoint(int slot) => transform.TransformPoint(slots[slot].x, slots[slot].y + .03f, .16f);

    internal int Pick(Ray ray, Transform player, out Vector3 point)
    {
        point = default;
        if (Vector3.Dot(ray.direction, transform.forward) >= -.05f) return -1;
        var plane = new Plane(transform.forward, transform.TransformPoint(0f,0f,.16f));
        if (!plane.Raycast(ray, out float distance) || distance > 12f) return -1;
        point = ray.GetPoint(distance);
        Vector3 local = transform.InverseTransformPoint(point);
        int slot = -1;
        for (int i=0; i<slots.Length; i++)
            if (Mathf.Abs(local.x - slots[i].x) <= slots[i].half.x && Mathf.Abs(local.y - slots[i].y) <= slots[i].half.y)
            {
                slot = i;
                break;
            }
        if (slot < 0) return -1;
        int count = Physics.RaycastNonAlloc(ray,hits,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (!hits[i].collider.transform.IsChildOf(player)) return -1;
        return slot;
    }
}
