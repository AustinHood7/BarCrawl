using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Core Mode: what your eyes are doing while the statue is out. It moves when nobody looks, so near it you have to blink like
/// anybody else, and the drunker you are the more often and the longer. The owner's own camera decides whether they see it
/// and tells the others (owner-written, false for somebody who just joined). Lids, flash and stone mask are drawn here only.
/// </summary>
public partial class NetworkPlayer
{
    readonly NetworkVariable<bool> _seesHunter = new(writePerm: NetworkVariableWritePermission.Owner);

    /// <summary>Any machine: this player is looking at the statue with their eyes open.</summary>
    public bool SeesHunter => IsSpawned && (IsOwner ? SeesHunterNow : _seesHunter.Value);
    /// <summary>Owner: the same, this frame.</summary>
    public bool SeesHunterNow { get; private set; }
    /// <summary>Owner: 0 open, 1 shut.</summary>
    public float EyesShut { get; private set; }
    /// <summary>Seconds a blink stays shut at this drunkenness, and the time between two.</summary>
    public static Vector2 Blink(float drunk) => new(Mathf.Lerp(.16f, .95f, drunk * drunk), Mathf.Lerp(7f, 2.3f, drunk));
    /// <summary>Tests: keep them open.</summary>
    internal bool NoBlinking;

    float _blinkAt, _blinkFor;
    EyeCover _cover;

    void TickEyes()
    {
        if (!IsOwner) return;
        var night = NightManager.Instance;
        var statue = night != null && night.Core ? night.HunterBody : null;
        bool danger = statue != null && night.HunterLoose && !night.IsHome(OwnerClientId) && (statue.Position - transform.position).sqrMagnitude < NightManager.HunterNear * NightManager.HunterNear;
        const float Close = .07f;
        if (!danger || NoBlinking) { _blinkAt = Time.time + 2.5f; EyesShut = Mathf.MoveTowards(EyesShut, 0f, Time.deltaTime / Close); }
        else
        {
            var how = Blink(_drunk.Drunk);
            if (Time.time >= _blinkAt)
            {
                _blinkFor = how.x;
                _blinkAt = Time.time + how.x + how.y * Random.Range(.75f, 1.25f);
                _shutUntil = Time.time + Close + _blinkFor;
            }
            EyesShut = Mathf.MoveTowards(EyesShut, Time.time < _shutUntil ? 1f : 0f, Time.deltaTime / Close);
        }
        SeesHunterNow = statue != null && EyesShut < .9f && Blinded < .5f && !KnockedOut && Looks(statue);
        if (_seesHunter.Value != SeesHunterNow) _seesHunter.Value = SeesHunterNow;

        bool mask = Disguised && CoreMode.On, cover = EyesShut > 0f || Blinded > 0f || mask;
        if (cover && _cover == null) _cover = EyeCover.Create();
        if (_cover != null) _cover.Set(EyesShut, Blinded, mask);
    }
    float _shutUntil;

    // Any part of it on the screen with nothing solid in front.
    static bool Looks(HunterView statue)
    {
        var cam = Camera.main;
        if (cam == null) return false;
        Vector3 eye = cam.transform.position;
        for (int i = 0; i < 3; i++)
        {
            Vector3 at = statue.Position + Vector3.up * (i == 0 ? 1.9f : i == 1 ? 1.2f : .4f), v = cam.WorldToViewportPoint(at);
            if (v.z <= 0f || v.z > 90f || v.x < -.03f || v.x > 1.03f || v.y < -.03f || v.y > 1.03f) continue;
            if (Clear(eye, at)) return true;
        }
        return false;
    }
}
