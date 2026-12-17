using UnityEngine;

/// <summary>
/// The meeting bar's bartender. Built by <see cref="CityGenerator"/> behind the counter.
///
/// Ownership: local scenery on every machine (like <see cref="BarVenue"/>). Each machine only checks
/// whether its OWN player is standing at the counter (<see cref="LocalInRange"/>); the HUD then opens
/// the drinks menu and the purchase goes to the host (<see cref="NightManager.RequestBuy"/>), which
/// validates it. Nothing here is synced: the head-turn and the nod after a sale are cosmetic, driven
/// on each machine from synced data (player positions, NightManager.Purchased).
///
/// Visuals: a humanoid (the Mixamo model with the player controller idling) gets a procedural layer:
/// breathing, the head turns toward the nearest player, and a nod when someone buys a drink.
/// Works with a non-humanoid stand-in too (just no head-turn).
/// </summary>
public class BartenderNPC : MonoBehaviour
{
    [SerializeField] private float orderRadius = 1.6f;
    [SerializeField] private float lookRange = 7f;
    [SerializeField] private Color clothesTint = new Color(0.42f, 0.4f, 0.5f);

    /// <summary>The bartender the local player is standing in front of (null if none).</summary>
    public static BartenderNPC LocalInRange { get; private set; }

    public string BarName { get; private set; } = "";
    public Transform OrderPoint { get; private set; }

    Animator _anim;
    Transform _head, _neck, _chest;
    Quaternion _lookOffset = Quaternion.identity;
    float _nod, _breathT;
    TMPro.TextMeshPro _tag;

    public void Init(Transform orderPoint, string barName)
    {
        OrderPoint = orderPoint;
        BarName = barName;
    }

    void Awake()
    {
        _anim = GetComponentInChildren<Animator>();
        if (_anim != null && _anim.isHuman)
        {
            _anim.applyRootMotion = false;
            _head = _anim.GetBoneTransform(HumanBodyBones.Head);
            _neck = _anim.GetBoneTransform(HumanBodyBones.Neck);
            _chest = _anim.GetBoneTransform(HumanBodyBones.Chest);
        }
        // Same model as the players: tint it so nobody tries to buy a drink from their friend.
        // A dressed character (CharacterOutfit, fixed seed) already looks like its own person.
        var block = new MaterialPropertyBlock();
        if (GetComponentInChildren<CharacterOutfit>() == null)
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", clothesTint);
            block.SetColor("_Color", clothesTint);
            r.SetPropertyBlock(block);
        }
        _breathT = Random.value * 10f; // cosmetic, local only
    }

    /// <summary>The bartender's look (CharacterOutfit option indices): short hair, shirt and tie, dark jeans.</summary>
    static readonly PlayerAppearance Look = new PlayerAppearance
    {
        valid = true, body = 0, skin = 2, hair = 2, hairColor = 1, top = 4, topColor = 0,
        bottom = 0, bottomColor = 1, shoes = 1, hat = 0, glasses = 0, accessory = 3,
    };

    void Start()
    {
        var outfit = GetComponentInChildren<CharacterOutfit>();
        if (outfit != null)
        {
            outfit.Apply(Look);
            outfit.SetFaceOverride(CharacterOutfit.Face.Sober);
        }
        if (!Application.isPlaying) return;
        var go = new GameObject("NameTag");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = Vector3.up * 2.05f;
        _tag = go.AddComponent<TMPro.TextMeshPro>();
        _tag.text = "BARTENDER";
        _tag.alignment = TMPro.TextAlignmentOptions.Center;
        _tag.fontSize = 1.6f;
        _tag.color = new Color(1f, 0.85f, 0.55f, 0.85f);
        _tag.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        _tag.rectTransform.sizeDelta = new Vector2(3f, 0.6f);
    }

    void OnEnable()
    {
        if (NightManager.Instance != null) NightManager.Instance.Purchased += OnPurchased;
    }

    void OnDisable()
    {
        if (NightManager.Instance != null) NightManager.Instance.Purchased -= OnPurchased;
        if (LocalInRange == this) LocalInRange = null;
    }

    void OnPurchased(ulong client, DrinkType drink, int venue)
    {
        if (venue == NightManager.MeetingVenue) _nod = 1f;
    }

    void Update()
    {
        var local = NetworkPlayer.Local;
        bool inRange = false;
        if (local != null && OrderPoint != null)
        {
            Vector3 d = local.transform.position - OrderPoint.position;
            d.y = 0f;
            inRange = d.magnitude < orderRadius && Mathf.Abs(local.transform.position.y - OrderPoint.position.y) < 1.5f;
        }
        if (inRange) LocalInRange = this;
        else if (LocalInRange == this) LocalInRange = null;

        if (_tag != null && Camera.main != null)
        {
            Vector3 toCam = _tag.transform.position - Camera.main.transform.position;
            if (toCam.sqrMagnitude > 0.01f) _tag.transform.rotation = Quaternion.LookRotation(toCam, Vector3.up);
        }
    }

    void LateUpdate()
    {
        if (_head == null) return;
        float dt = Time.deltaTime;
        _breathT += dt;
        _nod = Mathf.MoveTowards(_nod, 0f, dt * 1.5f);

        if (_chest != null) _chest.localRotation *= Quaternion.Euler(Mathf.Sin(_breathT * 1.6f) * 1.2f, 0f, 0f);

        // Look at the nearest player's head (any player: everyone is drawn on every machine).
        Transform target = null;
        float best = lookRange * lookRange;
        foreach (var p in FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None))
        {
            float sq = (p.transform.position - transform.position).sqrMagnitude;
            if (sq < best) { best = sq; target = p.transform; }
        }

        Quaternion want = Quaternion.identity;
        if (target != null)
        {
            Vector3 eye = target.position + Vector3.up * 0.65f - _head.position;
            Vector3 local = transform.InverseTransformDirection(eye);
            float yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -60f, 60f);
            float pitch = Mathf.Clamp(-Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg, -25f, 25f);
            want = Quaternion.Euler(pitch, yaw, 0f);
        }
        _lookOffset = Quaternion.Slerp(_lookOffset, want, 1f - Mathf.Exp(-4f * dt));
        float nodPitch = Mathf.Sin((1f - _nod) * Mathf.PI * 2f) * 14f * _nod;

        // Apply in the body's frame, split between neck and head.
        Quaternion offset = _lookOffset * Quaternion.Euler(nodPitch, 0f, 0f);
        Quaternion body = transform.rotation;
        Quaternion half = Quaternion.Slerp(Quaternion.identity, offset, 0.4f);
        if (_neck != null) _neck.rotation = body * half * Quaternion.Inverse(body) * _neck.rotation;
        _head.rotation = body * Quaternion.Slerp(Quaternion.identity, offset, 0.6f) * Quaternion.Inverse(body) * _head.rotation;
    }
}
