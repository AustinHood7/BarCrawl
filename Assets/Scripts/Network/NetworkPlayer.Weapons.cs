using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public partial class NetworkPlayer
{
    public NightManager.Gear Gear => IsSpawned && NightManager.Instance ? NightManager.Instance.Equipped(OwnerClientId) : default;
    public bool Armed => Gear.Kind != WeaponKind.None;

    [System.Serializable]
    sealed class Locker
    {
        public int bats;
        public List<Ammo> pistols = new();
    }
    [System.Serializable]
    struct Ammo { public int loaded, spare; }
    public struct Inventory : INetworkSerializeByMemcpy
    {
        public int Bats, Pistols, Loaded, Spare;
        public WeaponKind Selected, Saved;
    }
    readonly NetworkVariable<Inventory> inventory = new(default,NetworkVariableReadPermission.Owner);
    public Inventory Stash => inventory.Value;
    string lockerKey;
    Locker locker;

    void OpenLocker()
    {
        if (IsServer) { LoadLocker("gear.host"); return; }
        const string key = "gear.profile";
        if (!PlayerPrefs.HasKey(key))
        {
            PlayerPrefs.SetString(key,System.Guid.NewGuid().ToString("N"));
            PlayerPrefs.Save();
        }
        RegisterLockerRpc(new Unity.Collections.FixedString64Bytes(PlayerPrefs.GetString(key)));
    }

    [Rpc(SendTo.Server)]
    void RegisterLockerRpc(Unity.Collections.FixedString64Bytes profile, RpcParams args=default)
    {
        if (args.Receive.SenderClientId != OwnerClientId || locker != null ||
            !System.Guid.TryParseExact(profile.ToString(),"N",out var id)) return;
        string key = "gear.guest." + id.ToString("N");
        foreach (var p in All)
            if (p && p.lockerKey == key) return;
        LoadLocker(key);
    }

    void LoadLocker(string key)
    {
        lockerKey = key;
        locker = JsonUtility.FromJson<Locker>(PlayerPrefs.GetString(key,"{}")) ?? new Locker();
        locker.pistols ??= new List<Ammo>();
        PublishLocker();
    }

    void PublishLocker(WeaponKind saved=WeaponKind.None, bool persist=false)
    {
        if (persist)
        {
            PlayerPrefs.SetString(lockerKey,JsonUtility.ToJson(locker));
            PlayerPrefs.Save();
        }
        int count = locker.pistols.Count;
        Ammo gun = count == 0 ? default : locker.pistols[count-1];
        inventory.Value = new Inventory { Bats=locker.bats, Pistols=count, Loaded=gun.loaded, Spare=gun.spare, Saved=saved };
    }

    public void CycleLoadout()
    {
        if (IsOwner) CycleLoadoutRpc();
    }

    [Rpc(SendTo.Server)]
    void CycleLoadoutRpc(RpcParams args=default)
    {
        if (args.Receive.SenderClientId == OwnerClientId && NightManager.Instance && NightManager.Instance.CurrentPhase is NightPhase.Briefing or NightPhase.House) ServerCycleLoadout();
    }

    /// <summary>Host: the next thing in the locker, or nothing. It's handed out when the run starts.</summary>
    internal void ServerCycleLoadout()
    {
        if (!IsServer || locker == null || Armed) return;
        var s = Stash;
        s.Selected = s.Selected == WeaponKind.None && s.Bats > 0 ? WeaponKind.Bat :
            s.Selected != WeaponKind.Pistol && s.Pistols > 0 ? WeaponKind.Pistol : WeaponKind.None;
        inventory.Value = s;
    }

    internal void ClearLoadout()
    {
        if (IsServer && locker != null) PublishLocker();
    }

    internal NightManager.Gear WithdrawWeapon()
    {
        if (!IsServer || locker == null) return default;
        var gear = new NightManager.Gear { Kind=Stash.Selected };
        if (gear.Kind == WeaponKind.Bat && locker.bats > 0) locker.bats--;
        else if (gear.Kind == WeaponKind.Pistol && locker.pistols.Count > 0)
        {
            int i = locker.pistols.Count-1;
            gear.Rounds = locker.pistols[i].loaded;
            gear.Reserve = locker.pistols[i].spare;
            locker.pistols.RemoveAt(i);
        }
        else { PublishLocker(); return default; }
        PublishLocker(persist:true);
        return gear;
    }

    internal bool StoreWeapon(NightManager.Gear gear)
    {
        if (!IsServer || locker == null) return false;
        if (gear.Kind == WeaponKind.Bat) locker.bats++;
        else if (gear.Kind == WeaponKind.Pistol)
            locker.pistols.Add(new Ammo { loaded=gear.Rounds, spare=gear.Reserve });
        else return false;
        PublishLocker(gear.Kind,true);
        return true;
    }

#if UNITY_EDITOR
    bool testLocker;
    internal void UseTestLocker()
    {
        if (!testLocker) lockerKey = "gear.test." + System.Guid.NewGuid().ToString("N");
        testLocker = true;
        LoadLocker(lockerKey);
    }
#endif

    internal bool ReadyForGear => _pc && !_pc.IsFallen && !_pc.IsGettingUp && !_pc.Dashing && !Grappling &&
        (!_combat || !_combat.Reeling) && NightManager.Instance && NightManager.Instance.CanUseGear;

    void TickGear()
    {
        if (!IsOwner) return;
        bool controls = ReadyForGear && _pc.enabled && _input && _input.enabled && !_pc.InputBlocked &&
            !_pc.OrderClickConsumed && !_pc.OrderPointingAt.HasValue && _input.WeaponControlsActive;
        if (_bat.Active) { GuideBat(controls); return; }
        if (!controls) return;
        var item = Gear;
        if (_input.WeaponSwapPressed)
        {
            if (_input.GrabHeld || _input.PunchHeld || _input.RightPunchHeld || _combat && _combat.IsAttacking ||
                TryGetComponent<PlayerGrab>(out var grab) && grab.IsHolding) return;
            WeaponKind choice = Armed ? WeaponKind.None : NightManager.Instance.Nearby(this).Kind;
            if (Armed || choice != WeaponKind.None) SwapGearRpc(choice);
            return;
        }
        if (!Armed || item.ReloadUntil != 0 || item.Ready > NetworkManager.ServerTime.Time) return;
        if (item.Kind == WeaponKind.Pistol && _input.WeaponReloadPressed)
        {
            ReloadRpc();
            return;
        }
        if (item.Kind == WeaponKind.Pistol && _input.ShovePressed && Mix.Move == DrinkMove.Fireball)
        {
            AimFireball(Camera.main);
            return;
        }
        if (!_input.WeaponAttackPressed) return;
        var view = Camera.main;
        if (!view) return;
        if (item.Kind == WeaponKind.Bat) StartBat(_drunk.SwayAim(ViewAim(view, 3f)), _input.RightPunchHeld);
        else ShootRpc(_drunk.SwayAim(ViewAim(view,32f), PistolSway));
    }

    [Rpc(SendTo.Server)]
    void ReloadRpc(RpcParams args=default)
    {
        if (args.Receive.SenderClientId == OwnerClientId && ReadyForGear)
            NightManager.Instance.StartReload(OwnerClientId);
    }

    [Rpc(SendTo.Server)]
    void SwapGearRpc(WeaponKind choice,RpcParams args = default)
    {
        if (args.Receive.SenderClientId == OwnerClientId && ReadyForGear)
            NightManager.Instance.ChangeGear(this,choice);
    }

    [Rpc(SendTo.Server)]
    void ShootRpc(Vector3 aim,RpcParams args = default)
    {
        if (args.Receive.SenderClientId != OwnerClientId || !ReadyForGear ||
            !float.IsFinite(aim.sqrMagnitude) || Mathf.Abs(aim.sqrMagnitude-1f) > .01f ||
            !NightManager.Instance.BeginAttack(OwnerClientId,WeaponKind.Pistol,aim)) return;
        Vector3 origin = ShotOrigin;
        var hit = FirstObstacle(origin,aim,32f);
        Vector3 end = hit.collider ? hit.point : origin + aim*32f;
        if (hit.collider) ApplyImpact(hit.collider,hit.point,aim*12f);
        PedestrianNet.Instance?.ShotNoise(OwnerClientId,origin);
        PistolRpc(origin,end,hit.collider != null);
    }

    RaycastHit FirstObstacle(Vector3 from,Vector3 dir,float range)
    {
        RaycastHit first = default;
        foreach (var h in Physics.RaycastAll(from,dir,range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(transform) && (!first.collider || h.distance < first.distance)) first = h;
        return first;
    }

    [Rpc(SendTo.Owner,InvokePermission=RpcInvokePermission.Server)]
    void OverstepRpc(Vector3 aim) => _drunk.ApplyImpulse(aim*(1.3f+_drunk.Drunk*4f),false);

    [Rpc(SendTo.Everyone,InvokePermission=RpcInvokePermission.Server)]
    void SwingRpc() => CombatFX.Whoosh(ShotOrigin,true);

    [Rpc(SendTo.Everyone,InvokePermission=RpcInvokePermission.Server)]
    void PistolRpc(Vector3 origin,Vector3 end,bool hit)
    {
        Pose pose = WeaponPose(Gear);
        CombatFX.Gunshot(WeaponModel.HandToPivot(pose) + pose.rotation * new Vector3(0,.093f,.24f),end);
        if (hit) CombatFX.Hit(null,end,1,true);
        if (IsOwner) _drunk.ApplyImpulse((origin-end).normalized*(.45f+_drunk.Impaired*2.6f),false);
    }

    // The server deadline also gives observers and late joiners the current animation frame.
    internal float ReloadProgress(NightManager.Gear item) => item.ReloadUntil == 0 ? 0f :
        Mathf.Clamp01(1f - (float)(item.ReloadUntil-NetworkManager.ServerTime.Time)/(NightManager.ReloadSeconds*item.Pace));

    const float PistolSway = 8f;

    internal Pose WeaponPose(NightManager.Gear item)
    {
        bool bat = item.Kind == WeaponKind.Bat;
        var rig = IsOwner ? _pc.CameraRig : null;
        bool first = rig && rig.FirstPerson;
        float t = (float)(NetworkManager.ServerTime.Time-item.Ready) + .42f*item.Pace;
        Quaternion frame = rig ? rig.transform.rotation : !bat && t < .5f && item.Aim.sqrMagnitude > .1f ?
            Quaternion.LookRotation(item.Aim) : transform.rotation;
        // The barrel points where the shot will really go.
        // (Somebody else's shot already carries the sway in its aim.)
        if (rig || bat || t >= .5f) frame = _drunk.SwayTurn(frame*Vector3.forward, bat ? 9f : PistolSway)*frame;
        Vector3 anchor = first ? rig.transform.position : transform.position + Vector3.up*.55f;
        Vector3 grip = new Vector3(.25f,-.24f,first ? .46f : .55f);
        if (!bat)
        {
            float kick = Mathf.Clamp01(1-t/.19f);
            float reload = ReloadProgress(item);
            float tilt = WeaponModel.Window(reload,0,.21f,.81f,1);
            float seat = WeaponModel.Window(reload,.75f,.79f,.79f,.86f);
            grip += new Vector3(-.058f,first ? .216f : .045f,-.014f)*tilt;
            grip += new Vector3(.019f,.012f,0)*seat;
            grip.z -= .06f*kick;
            return new Pose(anchor + frame*grip,frame*Quaternion.Euler(-18f*kick-7*tilt,-7-20*tilt,-67*tilt));
        }
        var rest = new Pose(anchor + frame*grip,frame*Quaternion.Euler(first ? 43 : 14,0,-16));
        return BatPose(rest, item.Aim);
    }
}
