using System;
using Unity.Netcode;
using UnityEngine;

public enum WeaponKind : byte { None, Bat, Pistol }

// Stable per-city slots keep pickups, rounds and cooldowns together across handoffs.
public partial class NightManager
{
    public struct Gear : INetworkSerializeByMemcpy, IEquatable<Gear>
    {
        public WeaponKind Kind;
        public ulong Owner;
        public Vector3 Position, Aim;
        public int Slot, Rounds, Reserve;
        public double ReloadUntil;
        public double Ready;
        public float Slow;   // how much drink stretched this attack / reload (host sets it; 0 = not used yet)
        public float Pace => Slow < 1f ? 1f : Slow;
        public bool Loose => Owner == ulong.MaxValue;
        public bool Equals(Gear b) => Kind == b.Kind && Owner == b.Owner && Position.Equals(b.Position)
            && Slot == b.Slot && Reserve == b.Reserve && ReloadUntil == b.ReloadUntil
            && Aim.Equals(b.Aim) && Rounds == b.Rounds && Ready == b.Ready && Slow == b.Slow;
    }

    public const int Magazine = 6, MaxReserve = 18;
    public const float ReloadSeconds = 1.15f;
    const int Slots = 2 + ConnectionMenu.MaxPlayers + 12;   // street, lockers, bought over a bar
    readonly NetworkVariable<int> _takenAmmo = new();
    readonly WeaponModel[] boxes = new WeaponModel[12];
    NetworkList<Gear> _gear;
    readonly WeaponModel[] models = new WeaponModel[Slots];
    readonly Vector3[] lastPosition = new Vector3[Slots];
    public bool CanUseGear => CurrentPhase is NightPhase.Run or NightPhase.Briefing or NightPhase.FirstBar;
    public Gear Equipped(ulong id)
    {
        if (IsSpawned)
            foreach (var item in _gear) if (item.Owner == id && !item.Loose) return item;
        return default;
    }

    void ResetGear()
    {
        _gear.Clear();
        _takenAmmo.Value = 0;
        _sold.Value = 0;
        if (Core || !city.MeetingDoor) return;
        for (int i = 0; i < 2; i++)
        {
            Vector3 at = city.MeetingDoor.TransformPoint(i == 0 ? -1.03f : 1.03f, -.54f, -.47f);
            _gear.Add(new Gear { Kind = i == 0 ? WeaponKind.Bat : WeaponKind.Pistol,
                Slot = i, Position = at, Owner = ulong.MaxValue, Rounds = i == 0 ? 0 : Magazine });
        }
    }

    public Gear Nearby(NetworkPlayer player)
    {
        Gear best = default;
        float distance = 2.35f;
        Vector3 from = player.transform.position;
        foreach (var item in _gear)
        {
            if (!item.Loose || item.Kind == WeaponKind.None) continue;
            Vector3 delta = item.Position - from;
            float d = delta.magnitude;
            if (d > distance) continue;
            if (!ClearReach(from,delta,d)) continue;
            distance = d;
            best = item;
        }
        return best;
    }

    internal void ChangeGear(NetworkPlayer player, WeaponKind requested)
    {
        if (!IsServer || !CanUseGear || IsHome(player.OwnerClientId) || player.BatBusy) return;
        var held = Equipped(player.OwnerClientId);
        if (held.Kind != WeaponKind.None)
        {
            if (requested == WeaponKind.None && held.ReloadUntil == 0 && NetworkManager.ServerTime.Time >= held.Ready)
                DropGear(player.OwnerClientId,player.transform.position);
            return;
        }
        if (requested == WeaponKind.None || player.Grappling || player.FistUp) return;
        foreach (var prop in GrabbableProp.All)
            if (prop && prop.IsHeld && prop.HolderId == player.OwnerClientId) return;
        var item = Nearby(player);
        if (item.Kind != requested) return;
        if (Core && player.Kit.Hand != Loot.None) return;   // one hand, and it's full
        item.Owner = player.OwnerClientId;
        int slot = item.Slot;
        lastPosition[slot] = player.transform.position;
        _gear[slot] = item;
    }

    internal void DropGear(ulong id, Vector3? at = null)
    {
        var held = Equipped(id);
        if (held.Kind == WeaponKind.None) return;
        int slot = held.Slot;
        held.ReloadUntil = 0;
        Vector3 origin = at ?? lastPosition[slot];
        held.Position = origin - Vector3.up * .45f;
        if (Physics.Raycast(origin,Vector3.down,out var floor,5f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            held.Position = floor.point + Vector3.up * .46f;
        held.Owner = ulong.MaxValue;
        _gear[slot] = held;
    }

    internal bool BeginAttack(ulong id, WeaponKind kind, Vector3 aim)
    {
        if (!IsServer || !CanUseGear || IsHome(id)) return false;
        var held = Equipped(id);
        double now = NetworkManager.ServerTime.Time;
        if (held.Kind != kind || kind == WeaponKind.None || held.ReloadUntil != 0 || now < held.Ready) return false;
        if (kind == WeaponKind.Pistol)
        {
            if (held.Rounds <= 0) return false;
            held.Rounds--;
            ReportTrouble(id,6);
        }
        held.Slow = DrunkPace(id);
        held.Ready = now + (kind == WeaponKind.Bat ? .46 : .42) * held.Slow;
        held.Aim = aim;
        _gear[held.Slot] = held;
        return true;
    }

#if UNITY_EDITOR
    internal void SetTestRounds(ulong id, int rounds)
    {
        var gun = Equipped(id);
        gun.Rounds = rounds;
        _gear[gun.Slot] = gun;
    }
#endif

    // Drunk hands fumble: up to 1.7x as long between shots, swings and for a reload.
    static float DrunkPace(ulong id)
    {
        foreach (var p in NetworkPlayer.All)
            if (p && p.OwnerClientId == id) return 1f + .7f * p.Controller.Drunkness.Impaired;
        return 1f;
    }

    static bool ClearReach(Vector3 from, Vector3 delta, float distance)
    {
        foreach (var h in Physics.RaycastAll(from,delta.normalized,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            if (!h.collider.GetComponentInParent<NetworkPlayer>() && !PedestrianBody.From(h.collider)) return false;
        return true;
    }

    void IssueGear(NetworkPlayer player)
    {
        if (Core) return;   // the locker keeps what's in it
        if (player.Armed || player.Grappling || player.FistUp || _gear.Count >= Slots)
        {
            player.ClearLoadout();
            return;
        }
        foreach (var prop in GrabbableProp.All)
            if (prop && prop.IsHeld && prop.HolderId == player.OwnerClientId) { player.ClearLoadout(); return; }
        var item = player.WithdrawWeapon();
        if (item.Kind == WeaponKind.None) return;
        item.Owner = player.OwnerClientId;
        item.Slot = _gear.Count;
        lastPosition[item.Slot] = player.transform.position;
        _gear.Add(item);
    }

    void SecureGear(NetworkPlayer player)
    {
        var item = Equipped(player.OwnerClientId);
        if (item.Kind != WeaponKind.None && player.StoreWeapon(item))
            _gear[item.Slot] = new Gear { Owner = ulong.MaxValue };
    }

    internal void StartReload(ulong id)
    {
        if (!IsServer || !CanUseGear || IsHome(id)) return;
        var gun = Equipped(id);
        double now = NetworkManager.ServerTime.Time;
        if (gun.Kind != WeaponKind.Pistol || gun.Rounds >= Magazine || gun.Reserve == 0 ||
            gun.ReloadUntil != 0 || now < gun.Ready) return;
        gun.Slow = DrunkPace(id);
        gun.ReloadUntil = now + ReloadSeconds * gun.Slow;
        _gear[gun.Slot] = gun;
    }

    Vector3 AmmoPoint(int i) => city.Bars[i].transform.TransformPoint(1.02f,-.79f,.15f);

    void UpdateAmmo()
    {
        bool running = CurrentPhase == NightPhase.Run && city && !Core;
        for (int i=0; i<boxes.Length; i+=2)
        {
            if (!running || i >= city.Bars.Count || (_takenAmmo.Value & (1<<i)) != 0)
            {
                boxes[i]?.Hide();
                continue;
            }
            Vector3 at = AmmoPoint(i);
            boxes[i] ??= new WeaponModel(WeaponKind.Pistol,transform,true);
            boxes[i].Display(at);
            if (!IsServer) continue;
            foreach (var p in NetworkPlayer.All)
            {
                if (!p || !p.IsSpawned || !p.ReadyForGear || IsHome(p.OwnerClientId)) continue;
                Vector3 from = p.transform.position, delta = at-from;
                if (delta.sqrMagnitude > 2.1f*2.1f) continue;
                var gun = Equipped(p.OwnerClientId);
                if (gun.Kind != WeaponKind.Pistol || gun.Reserve >= MaxReserve || !ClearReach(from,delta,delta.magnitude)) continue;
                gun.Reserve = Mathf.Min(MaxReserve,gun.Reserve+Magazine);
                _gear[gun.Slot] = gun;
                _takenAmmo.Value |= 1<<i;
                break;
            }
        }
    }

    void LateUpdate()
    {
        if (!IsSpawned) return;
        UpdateAmmo();
        for (int i=0; i<models.Length; i++)
        {
            if (i >= _gear.Count || _gear[i].Kind == WeaponKind.None) { models[i]?.Hide(); continue; }
            var item = _gear[i];
            NetworkPlayer owner = null;
            if (!item.Loose)
                foreach (var p in NetworkPlayer.All)
                    if (p && p.OwnerClientId == item.Owner) { owner = p; break; }
            if (owner) lastPosition[i] = owner.transform.position;
            if (IsServer && item.ReloadUntil != 0)
            {
                bool cancel = !owner || !owner.ReadyForGear || IsHome(item.Owner);
                if (cancel || NetworkManager.ServerTime.Time >= item.ReloadUntil)
                {
                    int count = cancel ? 0 : Mathf.Min(Magazine-item.Rounds,item.Reserve);
                    item.Rounds += count;
                    item.Reserve -= count;
                    item.ReloadUntil = 0;
                    _gear[i] = item;
                }
            }
            if (models[i] != null && models[i].Kind != item.Kind)
            {
                models[i].Dispose();
                models[i] = null;
            }
            if (models[i] == null) models[i] = new WeaponModel(item.Kind,transform);
            if (item.Loose) models[i].Display(item.Position);
            else if (!owner || owner.Controller.IsFallen || owner.Controller.OrderPointingAt.HasValue)
                models[i].Hide();
            else models[i].Hold(owner.WeaponPose(item),owner.ReloadProgress(item));
        }
    }
}
