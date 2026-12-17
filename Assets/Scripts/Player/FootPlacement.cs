using UnityEngine;

/// <summary>
/// Keeps the feet out of geometry: if an animated foot would sink into something (a box edge
/// while landing early, a kerb, half-standing on a crate), IK lifts it onto the surface.
/// Purely visual and local; runs for remote players too.
///
/// Lives on the Animator's GameObject (OnAnimatorIK is only called there); added automatically
/// by <see cref="DrunkCharacterAnimator"/>. Needs "IK Pass" on the base layer
/// (BarCrawl > Setup Character Animations turns it on).
/// </summary>
[RequireComponent(typeof(Animator))]
public class FootPlacement : MonoBehaviour
{
    [Tooltip("How far above the animated foot to start looking for a surface it has sunk into.")]
    [SerializeField] private float probeAbove = 0.6f;
    [Tooltip("Never lift a foot more than this (taller things are a wall, not a step).")]
    [SerializeField] private float maxLift = 0.55f;
    [SerializeField] private float skin = 0.01f;
    [SerializeField] private float blendSpeed = 12f;
    [SerializeField] private LayerMask layers = Physics.DefaultRaycastLayers;

    private Animator _animator;
    private Transform _owner;
    private readonly RaycastHit[] _hits = new RaycastHit[8];
    private float _leftWeight, _rightWeight, _leftY, _rightY;

    public bool Active { get; set; } = true;

    void Awake()
    {
        _animator = GetComponent<Animator>();
        var rb = GetComponentInParent<Rigidbody>();
        _owner = rb != null ? rb.transform : transform.root;
    }

    void OnAnimatorIK(int layerIndex)
    {
        if (layerIndex != 0) return;
        float dt = Time.deltaTime;
        Place(AvatarIKGoal.LeftFoot, _animator.leftFeetBottomHeight, ref _leftWeight, ref _leftY, dt);
        Place(AvatarIKGoal.RightFoot, _animator.rightFeetBottomHeight, ref _rightWeight, ref _rightY, dt);
    }

    void Place(AvatarIKGoal goal, float soleBelowAnkle, ref float weight, ref float liftedY, float dt)
    {
        Vector3 ankle = _animator.GetIKPosition(goal);
        float sole = ankle.y - soleBelowAnkle;
        bool sunk = false;

        if (Active && SurfaceAbove(ankle, sole, out float surfaceY) && surfaceY > sole + skin && surfaceY - sole < maxLift)
        {
            sunk = true;
            float target = surfaceY + soleBelowAnkle + skin;
            liftedY = weight <= 0.001f ? target : Mathf.Lerp(liftedY, target, 1f - Mathf.Exp(-blendSpeed * 2f * dt));
        }
        weight = Mathf.MoveTowards(weight, sunk ? 1f : 0f, blendSpeed * dt);
        if (weight <= 0.001f) return;

        // Only the height changes; the animation keeps its stride and foot rotation.
        _animator.SetIKPositionWeight(goal, weight);
        _animator.SetIKPosition(goal, new Vector3(ankle.x, Mathf.Max(ankle.y, liftedY), ankle.z));
    }

    bool SurfaceAbove(Vector3 ankle, float sole, out float surfaceY)
    {
        surfaceY = float.MinValue;
        Vector3 origin = new Vector3(ankle.x, sole + probeAbove, ankle.z);
        int n = Physics.RaycastNonAlloc(origin, Vector3.down, _hits, probeAbove + 0.05f, layers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = _hits[i].collider;
            if (c.transform.IsChildOf(_owner)) continue; // our own capsule
            if (_hits[i].normal.y < 0.5f) continue;       // a wall face, not something to stand on
            surfaceY = Mathf.Max(surfaceY, _hits[i].point.y);
        }
        return surfaceY > float.MinValue;
    }
}
