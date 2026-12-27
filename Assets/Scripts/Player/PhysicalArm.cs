using UnityEngine;

// Owner-only articulated arm. The goal is a motor target, never a transform write
// during a swing. PhysX resolves contact on all three segments before hit sampling.
internal sealed class PhysicalArm
{
    const float Upper = 0.34f, Forearm = 0.32f, Palm = 0.095f;
    readonly float side;
    readonly Rigidbody shoulder, upper, lower, fist;
    readonly GameObject root;
    readonly Collider[] shapes;
    readonly Transform owner;
    readonly HingeJoint hinge;
    float restBend;
    readonly ConfigurableJoint wrist;
    public float Orbit { get; set; }
    public float Spin { get; set; }
    /// <summary>0..1 extra drive for a thrown punch: gets there quicker without extra bounce.</summary>
    public float Snap { get; set; }
    public PlayerCombat.ArmTuning Tuning { get; set; }
    public bool Active => root != null && root.activeSelf;
    public Vector3 Elbow => lower.position;
    public Vector3 Position => fist.position;
    public Vector3 Velocity => fist.linearVelocity;
    public Vector3 Goal { get; set; }

    public PhysicalArm(Transform player, bool right)
    {
        owner = player;
        side = right ? 1f : -1f;
        root = new GameObject(right ? "Right physical arm" : "Left physical arm");
        root.SetActive(false);
        shoulder = Body("Shoulder", 0f, 0f);
        upper = Body("Upper arm", 1.4f, Upper);
        lower = Body("Forearm", 0.95f, Forearm);
        fist = Body("Fist", 0.65f, Palm);
        var ball = upper.gameObject.AddComponent<ConfigurableJoint>();
        Pin(ball, shoulder, Vector3.zero);
        hinge = lower.gameObject.AddComponent<HingeJoint>();
        hinge.autoConfigureConnectedAnchor = false;
        hinge.connectedBody = upper;
        hinge.anchor = Vector3.zero;
        hinge.connectedAnchor = Vector3.forward * Upper;
        hinge.axis = Vector3.right;
        wrist = fist.gameObject.AddComponent<ConfigurableJoint>();
        Pin(wrist, lower, Vector3.forward * Forearm);
        wrist.anchor = Vector3.back * Palm;
        wrist.angularXMotion = wrist.angularYMotion = wrist.angularZMotion = ConfigurableJointMotion.Limited;
        wrist.lowAngularXLimit = new SoftJointLimit { limit = -22f };
        wrist.highAngularXLimit = wrist.angularYLimit = wrist.angularZLimit = new SoftJointLimit { limit = 22f };
        wrist.rotationDriveMode = RotationDriveMode.Slerp;
        wrist.slerpDrive = new JointDrive { positionSpring = 12f, positionDamper = 0.6f, maximumForce = 8f };
        shapes = root.GetComponentsInChildren<Collider>(true);
    }

    Rigidbody Body(string name, float mass, float length)
    {
        var obj = new GameObject(name) { layer = LayerMask.NameToLayer("Ignore Raycast") };
        obj.transform.SetParent(root.transform, false);
        var body = obj.AddComponent<Rigidbody>();
        body.useGravity = false;
        if (mass == 0f) { body.isKinematic = true; return body; }
        if (length == Palm) obj.AddComponent<SphereCollider>().radius = 0.09f;
        else
        {
            var shape = obj.AddComponent<CapsuleCollider>();
            shape.direction = 2;
            shape.radius = 0.065f;
            shape.height = length + 0.06f;
            shape.center = Vector3.forward * (length * 0.5f);
        }
        body.mass = mass;
        body.maxAngularVelocity = 30f;
        body.angularDamping = 4f;
        body.maxDepenetrationVelocity = 3f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.solverIterations = 14;
        body.solverVelocityIterations = 5;
        return body;
    }

    static void Pin(ConfigurableJoint joint, Rigidbody parent, Vector3 anchor)
    {
        joint.autoConfigureConnectedAnchor = false;
        joint.connectedBody = parent;
        joint.anchor = Vector3.zero;
        joint.connectedAnchor = anchor;
        joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
    }

    Vector3 Shoulder(Vector3 eye, Quaternion frame)
    {
        Vector3 socket = eye + frame * new Vector3(side * 0.215f, -0.235f, 0.015f);
        if (Tuning != null)
        {
            float across = Mathf.Clamp(-side * Vector3.Dot(Goal - socket, frame * Vector3.right) * 2f, -1f, 1f);
            socket += frame * Vector3.forward * (across * 0.085f * Tuning.rotation);
        }
        if (Orbit > 0f)
        {
            Vector3 local = Quaternion.Inverse(frame) * (Goal - socket);
            socket += frame * new Vector3(side * 0.065f, local.y * 0.12f, local.z * 0.10f) * Orbit;
        }
        // Shoulder protraction gives a little more reach without lengthening the bones.
        Vector3 offset = Goal - socket;
        return socket + offset.normalized * Mathf.Clamp(offset.magnitude - 0.71f, 0f, 0.175f);
    }

    Vector3 Bend(Vector3 socket, Quaternion frame)
    {
        Vector3 dir = Goal - socket;
        float d = Mathf.Clamp(dir.magnitude, 0.18f, Upper + Forearm + Palm - 0.005f);
        dir.Normalize();
        // Raise the elbow on high or crossing hooks and tuck it below low punches.
        Vector3 local = Quaternion.Inverse(frame) * dir;
        float flare = (Tuning?.assist ?? 0f) * Mathf.Clamp01(local.y + 0.35f - side * local.x);
        flare = Mathf.Lerp(flare, 1.15f, Orbit);
        Vector3 pole = Vector3.ProjectOnPlane(frame * new Vector3(side * (0.55f + flare), -1f + 0.8f * flare, -0.2f), dir).normalized;
        float along = (Upper * Upper + d * d - (Forearm + Palm) * (Forearm + Palm)) / (2f * d);
        return socket + dir * along + pole * Mathf.Sqrt(Mathf.Max(0f, Upper * Upper - along * along));
    }

    public void Raise(Vector3 eye, Quaternion frame, Vector3 velocity, PhysicalArm other)
    {
        Vector3 socket = Shoulder(eye, frame);
        Vector3 elbow = Bend(socket, frame);
        Vector3 u = (elbow - socket).normalized, l = (Goal - elbow).normalized;
        Vector3 axis = Vector3.Cross(u, l).normalized;
        float angle = Vector3.Angle(u, l);
        restBend = angle;
        hinge.limits = new JointLimits { min = 5f - angle, max = 148f - angle };
        hinge.useLimits = true;
        shoulder.transform.SetPositionAndRotation(socket, frame);
        upper.transform.SetPositionAndRotation(socket, Quaternion.LookRotation(u, Vector3.Cross(u, axis)));
        lower.transform.SetPositionAndRotation(elbow, Quaternion.LookRotation(l, Vector3.Cross(l, axis)));
        fist.transform.SetPositionAndRotation(elbow + l * (Forearm + Palm), lower.transform.rotation);
        root.SetActive(true);
        var self = owner.GetComponentsInChildren<Collider>();
        foreach (var c in shapes)
        {
            c.attachedRigidbody.linearVelocity = velocity;
            c.attachedRigidbody.angularVelocity = Vector3.zero;
            foreach (var own in self) Physics.IgnoreCollision(c, own);
            foreach (var same in shapes) if (c != same) Physics.IgnoreCollision(c, same);
            if (other != null && other.Active)
                foreach (var opposite in other.shapes) Physics.IgnoreCollision(c, opposite);
        }
    }

    public void Drive(Vector3 eye, Quaternion frame, Vector3 velocity, float drunk)
    {
        Vector3 socket = Shoulder(eye, frame);
        shoulder.MovePosition(socket);
        // A straight elbow has little leverage for the wrist motor. Supply
        // flexion torque at the hinge so it folds again after a wide hook.
        float length = Forearm + Palm;
        float cosine = ((Goal - socket).sqrMagnitude - Upper * Upper - length * length) / (2f * Upper * length);
        float flexion = Mathf.Clamp(Mathf.Acos(Mathf.Clamp(cosine, -1f, 1f)) * Mathf.Rad2Deg, 15f, 140f);
        hinge.spring = new JointSpring { targetPosition = flexion - restBend, spring = 13f, damper = 1.1f };
        hinge.useSpring = true;
        // Finite motor force lets a wall pin the wrist and turn the elbow.
        if (Tuning != null && fist.mass != Tuning.mass) fist.mass = Tuning.mass;
        // Scale spring and damping together to shorten response without extra bounce.
        float rate = 1f + 0.24f * Spin + 0.24f * Orbit + 0.6f * Snap;
        Vector3 drive = (Goal - Position) * (Tuning?.spring ?? 540f) * rate * rate
            - (Velocity - velocity) * (Tuning?.damping ?? 28f) * rate;
        if (Tuning != null) drive *= 0.65f / Tuning.mass;
        fist.AddForce(Vector3.ClampMagnitude(drive, 135f * rate * rate * (1f - 0.25f * drunk)), ForceMode.Acceleration);
        Vector3 bend = (Bend(socket, frame) - Elbow) * (165f + 130f * (Tuning?.assist ?? 0f)) - (lower.GetPointVelocity(Elbow) - velocity) * 9f;
        // Drive the upper arm around the socket, too. Keep both motors force limited.
        bend *= 1f + Orbit;
        upper.AddForceAtPosition(Vector3.ClampMagnitude(bend, 55f + 50f * Orbit), Elbow, ForceMode.Acceleration);
    }

    /// <summary>Hit-stop: the whole arm hangs where it connected, carried along with the player.</summary>
    public void Hold(Vector3 eye, Quaternion frame, Vector3 velocity)
    {
        shoulder.MovePosition(Shoulder(eye, frame));
        foreach (var c in shapes)
        {
            var body = c.attachedRigidbody;
            body.linearVelocity = velocity;
            body.angularVelocity = Vector3.zero;
        }
    }

    /// <summary>Leave the hit-stop at this speed. The motor takes over again from there.</summary>
    public void Release(Vector3 velocity) => fist.linearVelocity = velocity;

    public void Lower() { if (Active) root.SetActive(false); }
    public void Dispose() { if (root != null) Object.Destroy(root); }
}
