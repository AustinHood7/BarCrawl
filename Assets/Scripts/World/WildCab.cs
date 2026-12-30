using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The cab the taxi whistle calls. It takes the nearest street, swerves through wherever the whistler was looking and is gone.
/// The host picks the drive (<see cref="Drive"/>) and tells everybody. Where the cab is follows from that and the shared clock,
/// so every machine sees the same one. Each machine checks its own player (bowled over, never hurt), the host the strangers.
/// </summary>
public sealed class WildCab : MonoBehaviour
{
    public struct Drive : INetworkSerializeByMemcpy
    {
        public bool AlongZ;
        public float Line, From, To, Target, Side;   // flat plan: which street, where it starts and ends, where it swerves to and how far off the middle
        public double Start;
    }

    const float Speed = 17f, HalfLength = 2.3f, HalfWidth = 1.05f;
    /// <summary>Cabs on this machine right now (tests).</summary>
    public static int Count { get; private set; }
    /// <summary>Host: strangers bowled over so far (tests).</summary>
    public static int Bowled { get; private set; }

    Drive _drive;
    CityLayout _layout;
    ulong _by;
    bool _hitMe;
    readonly HashSet<int> _hit = new();
    Transform _body;

    /// <summary>Host: which street, which way. False if there's no road anywhere near.</summary>
    public static bool Plan(CityLayout L, Vector3 world, out Drive drive)
    {
        drive = default;
        if (L == null || L.root == null || L.xs == null) return false;
        Vector3 p = L.Flat(world);
        float best = 24f;
        for (int axis = 0; axis < 2; axis++)
        {
            bool z = axis == 1;
            float[] lines = z ? L.xs : L.zs, cuts = z ? L.zs : L.xs;
            float across = z ? p.x : p.z, along = Mathf.Clamp(z ? p.z : p.x, cuts[0] + .1f, cuts[^1] - .1f);
            int seg = 0;
            while (seg < cuts.Length - 2 && along > cuts[seg + 1]) seg++;
            for (int i = 0; i < lines.Length; i++)
            {
                float off = Mathf.Abs(across - lines[i]) + Mathf.Abs(along - (z ? p.z : p.x));
                if (off >= best || L.closed.Contains((axis, i, seg))) continue;
                best = off;
                // As far as the street goes without running into a market.
                int a = seg, b = seg;
                while (a > 0 && !L.closed.Contains((axis, i, a - 1))) a--;
                while (b < cuts.Length - 2 && !L.closed.Contains((axis, i, b + 1))) b++;
                float low = Mathf.Max(cuts[a], along - 45f), high = Mathf.Min(cuts[b + 1], along + 45f);
                bool up = along - low >= high - along;   // from the side it can be seen coming
                float most = L.roadWidth * .5f + L.sidewalkWidth * .5f;
                drive = new Drive { AlongZ = z, Line = lines[i], Target = along, From = up ? low : high, To = up ? high : low, Side = Mathf.Clamp(across - lines[i], -most, most) };
            }
        }
        return best < 24f;
    }

    public static void Send(Drive drive, ulong by)
    {
        var layout = PedestrianSystem.Instance != null ? PedestrianSystem.Instance.Layout : null;
        if (layout == null || layout.root == null) return;
        var cab = new GameObject("Wild cab").AddComponent<WildCab>();
        cab.transform.SetParent(layout.root, true);
        cab._drive = drive; cab._layout = layout; cab._by = by;
        cab.Build();
    }

    static readonly Dictionary<string, Material> _mats = new();
    static Material Slot(string slot)
    {
        if (_mats.TryGetValue(slot, out var m) && m != null) return m;
        return _mats[slot] = slot switch
        {
            "Paint" => PaintedLook.Make("Cab paint", new Color(.98f, .72f, .08f), .5f, new Color(.13f, .10f, .01f)),
            "Glass" => PaintedLook.Make("Cab glass", new Color(.14f, .18f, .24f), .9f),
            "HeadLight" => PaintedLook.Make("Cab head", new Color(.9f, .9f, .8f), .5f, new Color(3.5f, 3.3f, 2.6f)),
            "TailLight" => PaintedLook.Make("Cab tail", new Color(.5f, .03f, .03f), .5f, new Color(2f, .1f, .05f)),
            "Tire" => PaintedLook.Make("Cab tire", new Color(.03f, .03f, .03f), .2f),
            "Chrome" or "Plate" => PaintedLook.Make("Cab chrome", new Color(.6f, .6f, .62f), .8f),
            _ => CityDressing.PropMaterial(slot),
        };
    }

    void Build()
    {
        _body = CrewHouse.Model("Cars/Car_Taxi", transform, Slot);
        foreach (int s in new[] { -1, 1 })
        {
            var l = new GameObject("Headlight").AddComponent<Light>();
            l.transform.SetParent(transform, false);
            l.transform.localPosition = new Vector3(.6f * s, .75f, 2.3f);
            l.transform.localRotation = Quaternion.Euler(6f, 4f * s, 0f);
            l.type = LightType.Spot; l.color = new Color(1f, .93f, .8f); l.intensity = 60f; l.range = 26f; l.spotAngle = 60f; l.shadows = LightShadows.None;
            _lamps.Add(l);
        }
        _body.gameObject.SetActive(false);
        Count++;
    }

    void OnDestroy() { if (_body != null) Count--; }

    Vector3 At(float along)
    {
        float k = (along - _drive.Target) / 8f, off = _drive.Side * Mathf.Exp(-k * k);
        return _drive.AlongZ ? new Vector3(_drive.Line + off, 0f, along) : new Vector3(along, 0f, _drive.Line + off);
    }

    bool _honked;
    readonly List<Light> _lamps = new();

    void Update()
    {
        var net = NetworkManager.Singleton;
        if (net == null || !net.IsListening || _layout.root == null) { Destroy(gameObject); return; }
        float t = (float)(net.ServerTime.Time - _drive.Start), way = Mathf.Sign(_drive.To - _drive.From), along = _drive.From + way * Speed * t;
        foreach (var l in _lamps) l.intensity = 60f * CityPower.Battery;
        if (t < 0f) return;
        if (way * (along - _drive.To) > 0f) { Destroy(gameObject); return; }
        if (!_honked) { _honked = true; _body.gameObject.SetActive(true); }
        Vector3 here = _layout.World(At(along)), next = _layout.World(At(along + way));
        var turn = Quaternion.LookRotation(Vector3.ProjectOnPlane(next - here, Vector3.up));
        float steer = Vector3.SignedAngle(_layout.WorldDir(At(along), _drive.AlongZ ? Vector3.forward * way : Vector3.right * way), turn * Vector3.forward, Vector3.up);
        transform.SetPositionAndRotation(here, turn);
        _body.localRotation = Quaternion.Euler(0f, 0f, steer * .25f + 1.2f * Mathf.Sin(t * 31f));
        if (t < .1f && !_horn) { _horn = true; CombatFX.CarHorn(here); }
        Hit(turn);
    }

    bool _horn;

    bool Touches(Vector3 world)
    {
        Vector3 p = transform.InverseTransformPoint(world);
        return Mathf.Abs(p.z) < HalfLength + .45f && Mathf.Abs(p.x) < HalfWidth + .45f && Mathf.Abs(p.y) < 2.5f;
    }

    void Hit(Quaternion turn)
    {
        Vector3 Away(Vector3 at) => (turn * Vector3.forward + turn * Vector3.right * (.6f * Mathf.Sign(transform.InverseTransformPoint(at).x))).normalized;
        var me = NetworkPlayer.Local;
        if (!_hitMe && me != null && !me.Controller.IsFallen && Touches(me.transform.position))
        {
            _hitMe = true;
            me.ApplyHitLocal(Away(me.transform.position) * 17f, true);
            CameraRoll.HitByCar();
        }
        var crowd = PedestrianSystem.Instance;
        if (!NetworkManager.Singleton.IsServer || crowd == null || PedestrianNet.Instance == null) return;
        foreach (var b in crowd.Bodies)
        {
            if (b == null || !b.isActiveAndEnabled || b.Hurt || _hit.Contains(b.Id) || !Touches(b.transform.position)) continue;
            _hit.Add(b.Id);
            Bowled++;
            PedestrianNet.Instance.RunOver(_by, b.Id, Away(b.transform.position) * 14f);
        }
    }
}
