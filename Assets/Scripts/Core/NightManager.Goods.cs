using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Core Mode: what the things from one kind of bar leave behind in the city. Glow sticks and flares lie where they were dropped
/// for everybody and every late joiner (<see cref="_glows"/>); firecrackers go off where they land and are over in seconds.
/// The host rules on all of it. The people using them are in NetworkPlayer.BarTools.cs.
/// </summary>
public partial class NightManager
{
    public struct Glow : INetworkSerializeByMemcpy, IEquatable<Glow>
    {
        public int Seed;
        public Vector3 Position;
        public float Yaw;
        public byte Colour;      // GoodModels.Glows, or a flare
        public double Until;     // server time it burns out (0 = never)
        public bool Equals(Glow o) => Seed == o.Seed && Position == o.Position && Yaw == o.Yaw && Colour == o.Colour && Until == o.Until;
    }

    public const byte FlareColour = 200;
    public const float FlareSeconds = 75f, CrackleSeconds = 5f;
    const int MostGlows = 72;

    NetworkList<Glow> _glows;
    readonly List<Transform> _glowViews = new();
    readonly List<(Vector3 at, float from, float until, float next)> _crackles = new();
    static readonly Light[] _glowLights = new Light[7];

    internal NetworkList<Glow> GlowsNow => _glows;

    void ClearGoods()
    {
        foreach (var v in _glowViews) if (v != null) Destroy(v.gameObject);
        _glowViews.Clear();
        _crackles.Clear();
        foreach (var l in _glowLights) if (l != null) l.enabled = false;
        if (IsSpawned && IsServer) _glows.Clear();
    }

    /// <summary>Host: one goes down here.</summary>
    internal void ServerGlow(Vector3 near, byte colour)
    {
        if (!IsServer || !Core || city == null || _phase.Value != NightPhase.Run) return;
        Vector3 at = Physics.Raycast(near + Vector3.up * .2f, Vector3.down, out var floor, 6f, ~(1 << LayerMask.NameToLayer("Ignore Raycast")), QueryTriggerInteraction.Ignore) ? floor.point : near - Vector3.up;
        if (_glows.Count >= MostGlows) { _glows.RemoveAt(0); RedrawGlowsRpc(); }
        _glows.Add(new Glow { Seed = Night.Seed, Position = at, Yaw = (float)_luck.NextDouble() * 360f, Colour = colour, Until = colour == FlareColour ? NetworkManager.ServerTime.Time + FlareSeconds : 0.0 });
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void RedrawGlowsRpc() { foreach (var v in _glowViews) if (v != null) Destroy(v.gameObject); _glowViews.Clear(); }

    void TickGoods()
    {
        if (!Core || city == null) return;
        if (IsServer) ServerCrackles();
        for (int i = 0; i < _glows.Count; i++)
        {
            var g = _glows[i];
            if (g.Seed != city.Seed) return;
            if (i == _glowViews.Count)
            {
                var t = GoodModels.Lying(g.Colour, transform);
                t.SetPositionAndRotation(g.Position, Quaternion.Euler(0f, g.Yaw, 0f));
                _glowViews.Add(t);
            }
            bool lit = g.Until == 0.0 || NetworkManager.ServerTime.Time < g.Until;
            if (_glowViews[i] != null && _glowViews[i].gameObject.activeSelf != lit) _glowViews[i].gameObject.SetActive(lit);
        }
        LightGlows();
    }

    // Dozens of these can lie about: only the nearest few get a real light. They need no electricity.
    void LightGlows()
    {
        var cam = Camera.main;
        if (cam == null) return;
        Span<float> far = stackalloc float[_glowLights.Length];
        Span<int> pick = stackalloc int[_glowLights.Length];
        for (int k = 0; k < far.Length; k++) { far[k] = 45f * 45f; pick[k] = -1; }
        for (int i = 0; i < _glows.Count && i < _glowViews.Count; i++)
        {
            if (_glowViews[i] == null || !_glowViews[i].gameObject.activeSelf) continue;
            float d = (_glows[i].Position - cam.transform.position).sqrMagnitude * (_glows[i].Colour == FlareColour ? .15f : 1f);
            for (int k = 0; k < far.Length; k++)
            {
                if (d >= far[k]) continue;
                for (int n = far.Length - 1; n > k; n--) { far[n] = far[n - 1]; pick[n] = pick[n - 1]; }
                far[k] = d; pick[k] = i;
                break;
            }
        }
        for (int k = 0; k < pick.Length; k++)
        {
            var l = _glowLights[k];
            if (pick[k] < 0) { if (l != null) l.enabled = false; continue; }
            if (l == null)
            {
                l = _glowLights[k] = new GameObject("Glow light").AddComponent<Light>();
                l.transform.SetParent(transform, false);
                l.type = LightType.Point; l.shadows = LightShadows.None;
            }
            var g = _glows[pick[k]];
            bool flare = g.Colour == FlareColour;
            l.enabled = true;
            l.transform.position = g.Position + Vector3.up * (flare ? .5f : .22f);
            l.color = flare ? GoodModels.FlareRed : GoodModels.Glows[g.Colour % GoodModels.Glows.Length];
            l.range = flare ? 17f : 4f;
            l.intensity = flare ? 9f * (.8f + .4f * Mathf.PerlinNoise(Time.time * 13f, 2f)) : 1.5f;
        }
    }

    /// <summary>Host: a string of firecrackers comes down here in a moment.</summary>
    internal void ServerCrackle(Vector3 at, float fuse) => _crackles.Add((at, Time.time + fuse, Time.time + fuse + CrackleSeconds, Time.time + fuse));

    void ServerCrackles()
    {
        for (int i = _crackles.Count - 1; i >= 0; i--)
        {
            var c = _crackles[i];
            if (Time.time > c.until || _phase.Value != NightPhase.Run) { _crackles.RemoveAt(i); continue; }
            if (Time.time < c.next) continue;
            bool first = c.next == c.from;
            c.next = Time.time + .6f;
            _crackles[i] = c;
            HearNoise(c.at);
            Racket(c.at, 60f);
            if (first && PedestrianNet.Instance != null) foreach (var p in NetworkPlayer.All) if (p != null) PedestrianNet.Instance.LoseTrack(p.OwnerClientId, c.at, 12f);
        }
    }

    // ── the lounge's buyer ──

    /// <summary>What he pays for what this player has in their hand, or on their head if it's new (0 = nothing he wants).</summary>
    public int Offer(NetworkPlayer player, out Loot item)
    {
        item = Loot.None;
        if (player == null) return 0;
        var kit = player.Kit;
        item = LootTable.Worth(kit.Hand) > 0 ? kit.Hand : kit.NewHat ? kit.Hat : Loot.None;
        return 2 * LootTable.Worth(item);
    }

    /// <summary>Host: a hard hit with it. It doesn't last for ever.</summary>
    internal void ServerWearBat(ulong id)
    {
        if (!IsServer || !Core) return;
        var bat = Equipped(id);
        if (bat.Kind != WeaponKind.Bat || bat.Rounds <= 0) return;
        bat.Rounds--;
        if (bat.Rounds == 0) { bat = new Gear { Kind = WeaponKind.None, Slot = bat.Slot, Owner = ulong.MaxValue }; ServerPlayer(id)?.BatBrokeRpc(); }
        _gear[bat.Slot] = bat;
    }
}
