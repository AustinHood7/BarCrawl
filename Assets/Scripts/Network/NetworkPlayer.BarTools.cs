using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Core Mode: the things only one kind of bar sells that go in your hand. Same rules as the finds (NetworkPlayer.Finds.cs):
/// Q uses what's in your hand, the host checks it, counts what's left and rules.
///   glow sticks:  drop one behind you. It lies there glowing for the rest of the night, for everybody.
///   tiki torch:   a small light that needs no electricity while it's in your hand. What hunts in the dark sees it from
///                 further off, and shies away from it once when it's nearly on you.
///   firecrackers: thrown, they go off for five seconds. Everything that listens goes to look.
///   scent spray:  for forty seconds you leave no trail, and the one you left is gone.
///   flare:        (found) burns red where you drop it for a good minute.
/// The wrestling mask and the bat work by themselves.
/// </summary>
public partial class NetworkPlayer
{
    public const float SprayScentless = 40f, ThrowFuse = 1.5f;
    readonly NetworkVariable<double> _scentless = new();
    int _dropped;

    /// <summary>A burning torch in the hand, for everybody to see.</summary>
    public bool TorchLit => CoreMode.On && _kit.Value.Hand == Loot.Torch && !KnockedOut && !_pc.IsFallen && !Hidden;
    /// <summary>Leaves nothing to smell.</summary>
    public bool Scentless => IsSpawned && NetworkManager.ServerTime.Time < _scentless.Value;
    public float ScentlessFor => IsSpawned ? Mathf.Max(0f, (float)(_scentless.Value - NetworkManager.ServerTime.Time)) : 0f;

    internal void ServerClearBarTools() { if (IsServer) _scentless.Value = 0.0; }

    // Owner, on Q / LB. False = not one of these.
    bool UseBarTool(Loot item)
    {
        switch (item)
        {
            case Loot.GlowSticks: case Loot.Flare: DropGlowRpc(); return true;
            case Loot.Firecrackers: ThrowCrackersRpc(_drunk.SwayAim(Camera.main.transform.forward, 9f)); return true;
            case Loot.Spray: SprayRpc(); return true;
            case Loot.Torch: return true;   // it's lit. That's all it does
            default: return false;
        }
    }

    // Host: one less of whatever is in the hand.
    void ServerSpend()
    {
        var k = _kit.Value;
        if (k.HandLeft > 1) { k.HandLeft--; _kit.Value = k; }
        else ServerPutDown(k.Hand);
    }

    bool OutThere => NightManager.Instance != null && NightManager.Instance.CurrentPhase == NightPhase.Run && !NightManager.Instance.IsHome(OwnerClientId);

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void DropGlowRpc()
    {
        var item = _kit.Value.Hand;
        if (item is not (Loot.GlowSticks or Loot.Flare) || !OutThere || !ServerUses(item, .4f)) return;
        NightManager.Instance.ServerGlow(transform.position + transform.forward * .5f, item == Loot.Flare ? NightManager.FlareColour : (byte)(((int)OwnerClientId * 1 + _dropped++) % GoodModels.Glows.Length));
        ServerSpend();
        UsedRpc(item);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void SprayRpc()
    {
        if (!OutThere || !ServerUses(Loot.Spray, 1f)) return;
        _scentless.Value = NetworkManager.ServerTime.Time + SprayScentless;
        NightManager.Instance.ServerForgetScent(OwnerClientId);
        ServerSpend();
        UsedRpc(Loot.Spray);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void ThrowCrackersRpc(Vector3 aim)
    {
        if (!Aimed(ref aim) || !OutThere || !ServerUses(Loot.Firecrackers, 1f)) return;
        // Where they come down: worked out once here, so they go off in the same place for everybody.
        Vector3 at = ShotOrigin + aim * .4f, way = aim * 15f + Vector3.up * 3.5f;
        for (float t = 0f; t < 2.4f; t += .04f)
        {
            Vector3 next = at + way * .04f;
            way += Physics.gravity * .04f;
            if (Physics.Linecast(at, next, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(transform))
            {
                at = hit.point + hit.normal * .08f;
                if (hit.normal.y > .5f) break;
                way = Vector3.down * 2f;   // off a wall
                continue;
            }
            at = next;
        }
        NightManager.Instance.ServerCrackle(at, ThrowFuse);
        ServerSpend();
        CrackersRpc(ShotOrigin, at);
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void CrackersRpc(Vector3 from, Vector3 at)
    {
        Raise(Loot.Firecrackers, (at - from).normalized, .35f);
        CombatFX.Whoosh(from, false);
        Firecrackers.Throw(from, at, ThrowFuse, NightManager.CrackleSeconds);
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void UsedRpc(Loot item)
    {
        Raise(item, transform.forward, .5f);
        if (item == Loot.Spray) CombatFX.Spray(ShotOrigin); else CombatFX.Shutter(transform.position - Vector3.up * .6f, .8f);
        if (!IsOwner) return;
        if (item == Loot.Spray) NightManager.Instance.Tell($"YOU SMELL OF NOTHING FOR {SprayScentless:0} SECONDS");
    }

    // ── what works by itself ──

    /// <summary>Host: something has hold of you. With a mask on it's left holding the mask.</summary>
    internal bool ServerSlip()
    {
        if (!CoreMode.On || KnockedOut || !ServerUseGood(BarGood.Mask)) return false;
        SlippedRpc();
        return true;
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void SlippedRpc()
    {
        CombatFX.Tear(transform.position + Vector3.up * .7f);
        if (!IsOwner) return;
        NightManager.Instance.Tell("IT GOT THE MASK. RUN!");
        _drunk.ApplyImpulse(-transform.forward * 1.5f, false);
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    internal void BatBrokeRpc()
    {
        CombatFX.Hit(null, ShotOrigin + transform.forward * .5f, 1f, true);
        if (IsOwner) NightManager.Instance.Tell("THE BAT BROKE");
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    internal void TorchShooedRpc()
    {
        CombatFX.Whoosh(ShotOrigin, true);
        if (IsOwner) NightManager.Instance.Tell("IT DOESN'T LIKE THE FIRE. GO!");
    }
}
