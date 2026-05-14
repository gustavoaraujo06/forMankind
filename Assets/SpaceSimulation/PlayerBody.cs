using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

[DefaultExecutionOrder(-50)]
[RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
public sealed class PlayerBody : MonoBehaviour, IUniverseObject
{
    [Header("Gravity Reference")]
    [SerializeField, FormerlySerializedAs("dominantBody")] private GravityBody owner;
    [SerializeField] private bool autoTrackDominantBody = true;

    [Header("Movement")]
    [SerializeField, Min(0f)] private float walkSpeed = 8f;
    [SerializeField, Min(0f)] private float airAcceleration = 12f;
    [SerializeField, Min(0f)] private float jumpSpeed = 8f;
    [SerializeField, Min(0f)] private float gravityScale = 1f;

    [Header("Grounding")]
    [SerializeField, Min(0f)] private float groundProbeDistance = 0.35f;
    [SerializeField, Range(0f, 89f)] private float slopeLimitDegrees = 65f;
    [SerializeField, Min(0.001f)] private float skinWidth = 0.035f;
    [SerializeField] private LayerMask collisionMask = ~0;

    [Header("Look")]
    [SerializeField] private Transform cameraTransform;
    [SerializeField, Min(0f)] private float mouseSensitivity = 0.15f;
    [SerializeField] private float pitchMin = -85f;
    [SerializeField] private float pitchMax = 85f;
    [SerializeField, Min(0f)] private float alignSpeed = 20f;

    [Header("Push")]
    [SerializeField, Min(0f)] private float pushStrength = 1f;
    [SerializeField, Min(0f)] private float maxPushVelocityChange = 8f;

    private readonly RaycastHit[] groundHits = new RaycastHit[8];
    private readonly RaycastHit[] sweepHits = new RaycastHit[8];
    private readonly Collider[] overlapHits = new Collider[8];

    private Rigidbody rb;
    private CapsuleCollider capsule;

    // Body-relative state. localPos / localVel live in the owner's rotating (surface) body-local axes.
    // Standing still on a rotating planet is then literally localVel = 0; co-rotation is geometric, not a
    // velocity-matching trick that floating point can lose.
    private Vector3d localPos = Vector3d.zero;
    private Vector3d localVel = Vector3d.zero;
    private Quaternion localRot = Quaternion.identity;

    // Start-of-tick snapshots so Present() can lerp the local-frame state across the FixedUpdate
    // interval. Without these, Present would have to LERP world-space chord positions, which
    // diverge from the owner's slerped rotation arc and produce the "surface treadmill" artifact.
    private Vector3d localPosPrevious = Vector3d.zero;
    private Quaternion localRotPrevious = Quaternion.identity;

    // World-space snapshots for IUniverseObject interpolation (captured at FixedUpdate edges).
    private UniverseState previousState = UniverseState.Identity;
    private UniverseState currentState = UniverseState.Identity;

    private Vector2 moveInput;
    private float pitch;
    private float pendingYaw;
    private bool grounded;
    private bool jumpQueued;
    private bool initialized;
    private bool registered;

    public GravityBody Owner => owner;
    public UniverseState PreviousState => previousState;
    public UniverseState CurrentState => currentState;
    public Vector3d UniversePosition => currentState.position;
    public Vector3d UniverseVelocity => currentState.velocity;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        capsule = GetComponent<CapsuleCollider>();

        rb.useGravity = false;
        rb.isKinematic = true;
        rb.freezeRotation = true;
        rb.interpolation = RigidbodyInterpolation.None;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        if (cameraTransform == null)
        {
            Camera child = GetComponentInChildren<Camera>(true);
            if (child != null)
                cameraTransform = child.transform;
        }

        EnsureRegistered();
    }

    private void OnDestroy()
    {
        if (registered && Universe.Instance != null)
        {
            Universe.Instance.Unregister(this);
            registered = false;
        }
    }

    private void EnsureRegistered()
    {
        if (registered)
            return;
        Universe.EnsureExists().Register(this);
        registered = true;
    }

    public void Initialize(GravityBody body, Vector3d localSpawnPos, Quaternion localSpawnRot)
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        owner = body;
        localPos = localSpawnPos;
        localVel = Vector3d.zero;
        localRot = Quaternion.Normalize(localSpawnRot);
        localPosPrevious = localPos;
        localRotPrevious = localRot;
        grounded = false;
        initialized = true;

        UniverseState world = ComputeWorldState();
        previousState = world;
        currentState = world;

        Universe universe = Universe.EnsureExists();
        universe.SetFocus(world.position);
        Vector3 unityPos = universe.ProjectToUnity(world.position);
        transform.SetPositionAndRotation(unityPos, world.rotation);
        rb.position = unityPos;
        rb.rotation = world.rotation;
        Physics.SyncTransforms();
    }

    public void SetReferenceBody(GravityBody body)
    {
        SwitchOwnerPreservingWorldState(body);
    }

    /// <summary>
    /// Sets <c>localVel</c> for a circular orbit in the body-local rotating frame. Because the
    /// player rides the rotating frame (no Coriolis or centrifugal applied), gravity is the only
    /// radial acceleration acting on <c>localPos</c>, so the standard v = sqrt(GM/r) tangent
    /// velocity in local axes produces a closed circular orbit relative to the surface.
    /// </summary>
    public void StartCircularOrbit(Vector3 worldOrbitAxis)
    {
        if (owner == null || owner.Mass <= 0d)
            return;

        double rSqr = localPos.SqrMagnitude;
        if (rSqr <= 1e-6d)
            return;

        double r = Math.Sqrt(rSqr);
        Vector3d radialLocal = localPos / r;

        Vector3d axisWorld = Vector3d.FromVector3(worldOrbitAxis);
        if (axisWorld.SqrMagnitude <= 1e-8d)
            axisWorld = Vector3d.up;
        Vector3d axisLocal = Vector3d.RotateInverse(owner.SurfaceRotation, axisWorld).Normalized;

        Vector3d tangentLocal = Vector3d.Cross(axisLocal, radialLocal);
        if (tangentLocal.SqrMagnitude <= 1e-8d)
            tangentLocal = Vector3d.Cross(Vector3d.right, radialLocal);
        if (tangentLocal.SqrMagnitude <= 1e-8d)
            tangentLocal = Vector3d.Cross(Vector3d.forward, radialLocal);
        if (tangentLocal.SqrMagnitude <= 1e-8d)
            return;

        double speed = Math.Sqrt((GravityConstants.G * owner.Mass) / r);
        localVel = tangentLocal.Normalized * speed;
        grounded = false;

        UniverseState world = ComputeWorldState();
        previousState = world;
        currentState = world;
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            moveInput = new Vector2(
                (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f));

            if (moveInput.sqrMagnitude > 1f)
                moveInput.Normalize();

            if (keyboard.spaceKey.wasPressedThisFrame && grounded)
                jumpQueued = true;
        }

        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            Vector2 delta = mouse.delta.ReadValue();
            pendingYaw += delta.x * mouseSensitivity;
            pitch = Mathf.Clamp(pitch - delta.y * mouseSensitivity, pitchMin, pitchMax);

            if (cameraTransform != null)
                cameraTransform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }
    }

    private void FixedUpdate()
    {
        if (!initialized)
        {
            CaptureStateFromTransform();
            if (!initialized)
                return;
        }
        if (owner == null)
            return;

        float dt = Time.fixedDeltaTime;
        Universe universe = Universe.EnsureExists();

        // Snapshot the local-frame state at the tick edge — Present() lerps from these to the
        // post-integration values so the rendered pose rides the owner's slerped rotation curve.
        localPosPrevious = localPos;
        localRotPrevious = localRot;

        // previousState anchors to the owner's previous-tick rotation so external queries
        // (IUniverseObject.PreviousState) and SOI handoff math see a consistent snapshot.
        previousState = ComputeWorldStateFor(owner.PreviousState);

        Quaternion R_O = owner.SurfaceRotation;
        Vector3d p_O = owner.UniversePosition;
        Vector3d v_O = owner.UniverseVelocity;
        Vector3d w_O = owner.AngularVelocity;

        // 1. Align rig rotation to body-local "up" at the player's position.
        Vector3 upLocalV3 = localPos.ToVector3();
        upLocalV3 = upLocalV3.sqrMagnitude > 1e-8f ? upLocalV3.normalized : Vector3.up;
        localRot = ComputeAlignedRotation(localRot, upLocalV3, pendingYaw, dt);
        pendingYaw = 0f;

        // 2. World-space pose for collision queries / ground probe.
        Vector3d offsetWorldBefore = Vector3d.Rotate(R_O, localPos);
        Vector3d rWorldBefore = p_O + offsetWorldBefore;
        Vector3 startUnity = universe.ProjectToUnity(rWorldBefore);
        Quaternion rotWorld = R_O * localRot;
        Vector3 upWorld = R_O * upLocalV3;
        upWorld = upWorld.sqrMagnitude > 1e-8f ? upWorld.normalized : Vector3.up;

        transform.SetPositionAndRotation(startUnity, rotWorld);
        rb.position = startUnity;
        rb.rotation = rotWorld;

        grounded = ProbeGround(startUnity, rotWorld, upWorld);

        // 3. Gravity (always) in body-local axes. The owner sits at localPos = 0, so gravity is purely radial.
        double rMag = Math.Sqrt(localPos.SqrMagnitude);
        if (rMag > 1e-3d && owner.Mass > 0d)
        {
            double accel = (GravityConstants.G * owner.Mass) / (rMag * rMag) * gravityScale;
            localVel += (-localPos / rMag) * (accel * dt);
        }

        // 4. No Coriolis or centrifugal in the local frame: the player rides the rotating body,
        //    so a vertical jump lands on the same surface point regardless of spin rate.
        //    Re-add the two fictitious terms here to recover physically realistic projectile motion.

        // 5. Walk input in body-local axes.
        Vector3 wishDirWorld = ComputeWishDirection(upWorld, rotWorld);
        Vector3d wishDirLocal = Vector3d.RotateInverse(R_O, Vector3d.FromVector3(wishDirWorld));

        if (grounded)
        {
            // Discard tangent velocity carried over from airborne — walking is kinematic.
            // Preserve the radial component so collision can absorb gravity-into-ground.
            Vector3d upLocal = rMag > 1e-6d ? localPos / rMag : Vector3d.up;
            // Clamp to outward only: the ground absorbs gravity instantly, so inward velocity must
            // not accumulate through the skinWidth buffer (that's the source of the idle bounce).
            // Upward radial velocity is preserved so a fresh jump impulse can escape.
            double vRadial = Math.Max(0d, Vector3d.Dot(localVel, upLocal));
            localVel = upLocal * vRadial;

            localPos += wishDirLocal * (walkSpeed * dt);

            if (jumpQueued)
            {
                jumpQueued = false;
                localVel += upLocal * jumpSpeed;
                grounded = false;
            }
        }
        else
        {
            if (airAcceleration > 0f && wishDirLocal.SqrMagnitude > 0d)
            {
                Vector3d upLocal = rMag > 1e-6d ? localPos / rMag : Vector3d.up;
                Vector3d tangentWish = wishDirLocal - upLocal * Vector3d.Dot(wishDirLocal, upLocal);
                localVel += tangentWish * (airAcceleration * dt);
            }
            jumpQueued = false;
        }

        // 6. Integrate the velocity-driven component of motion.
        localPos += localVel * dt;

        // 7. Convert post-integration state to world-space for collision.
        Vector3d offsetWorldAfter = Vector3d.Rotate(R_O, localPos);
        Vector3d rWorldAfter = p_O + offsetWorldAfter;
        Vector3d vWorld = v_O + Vector3d.Cross(w_O, offsetWorldAfter) + Vector3d.Rotate(R_O, localVel);
        Vector3 desiredUnity = universe.ProjectToUnity(rWorldAfter);

        // 8. Collision in Unity space. ResolveMovement projects vWorld onto contact planes in-place.
        Vector3 motorVelocity = dt > 0f ? (desiredUnity - startUnity) / dt : Vector3.zero;
        Vector3 resolvedUnity = ResolveMovement(startUnity, desiredUnity, motorVelocity, rotWorld, upWorld, ref vWorld);
        resolvedUnity = ResolveOverlaps(resolvedUnity, rotWorld);

        // 9. Reconvert resolved world pose back to the rotating local frame.
        Vector3d rWorldResolved = universe.UnprojectFromUnity(resolvedUnity);
        Vector3d offsetResolved = rWorldResolved - p_O;
        localPos = Vector3d.RotateInverse(R_O, offsetResolved);
        Vector3d vRelativeInertial = vWorld - v_O - Vector3d.Cross(w_O, offsetResolved);
        localVel = Vector3d.RotateInverse(R_O, vRelativeInertial);

        // 10. SOI handoff: world pose stays identical; only the local frame changes.
        if (autoTrackDominantBody)
            TrySoiHandoff(rWorldResolved, vWorld);

        // 11. Final physics-pose write & snapshot.
        UniverseState finalState = ComputeWorldState();
        Vector3 finalUnity = universe.ProjectToUnity(finalState.position);
        transform.SetPositionAndRotation(finalUnity, finalState.rotation);
        rb.position = finalUnity;
        rb.rotation = finalState.rotation;

        currentState = finalState;
        universe.SetFocus(finalState.position);
    }

    private void TrySoiHandoff(Vector3d rWorld, Vector3d vWorld)
    {
        Universe universe = Universe.Instance;
        if (universe == null || owner == null)
            return;

        bool outsideSoi = localPos.Magnitude > owner.SoiRadius;
        GravityBody candidate = universe.FindDominantBody(rWorld);
        bool dominantChanged = candidate != null && candidate != owner;

        if (!outsideSoi && !dominantChanged)
            return;
        if (candidate == null || candidate == owner)
            return;

        SwitchOwnerToInertialState(candidate, rWorld, vWorld);
        grounded = false;
    }

    private void SwitchOwnerPreservingWorldState(GravityBody newOwner)
    {
        if (newOwner == null)
        {
            owner = null;
            return;
        }
        if (newOwner == owner)
            return;
        UniverseState world = ComputeWorldState();
        SwitchOwnerToInertialState(newOwner, world.position, world.velocity);
    }

    private void SwitchOwnerToInertialState(GravityBody newOwner, Vector3d rWorld, Vector3d vWorld)
    {
        Quaternion rotWorld = owner != null ? owner.SurfaceRotation * localRot : localRot;

        Quaternion R_N = newOwner.SurfaceRotation;
        Vector3d offsetNew = rWorld - newOwner.UniversePosition;
        localPos = Vector3d.RotateInverse(R_N, offsetNew);
        Vector3d vRelativeInertial = vWorld - newOwner.UniverseVelocity - Vector3d.Cross(newOwner.AngularVelocity, offsetNew);
        localVel = Vector3d.RotateInverse(R_N, vRelativeInertial);
        localRot = Quaternion.Inverse(R_N) * rotWorld;

        owner = newOwner;
    }

    private UniverseState ComputeWorldState()
    {
        return ComputeWorldStateFor(owner != null ? owner.CurrentState : UniverseState.Identity);
    }

    private UniverseState ComputeWorldStateFor(UniverseState ownerState)
    {
        if (owner == null)
            return new UniverseState(Vector3d.zero, Vector3d.zero, localRot, Vector3d.zero);

        Quaternion R_O = ownerState.rotation;
        Vector3d offsetWorld = Vector3d.Rotate(R_O, localPos);
        Vector3d positionWorld = ownerState.position + offsetWorld;
        Vector3d velocityWorld = ownerState.velocity
                                 + Vector3d.Cross(ownerState.angularVelocity, offsetWorld)
                                 + Vector3d.Rotate(R_O, localVel);
        Quaternion rotationWorld = R_O * localRot;
        return new UniverseState(positionWorld, velocityWorld, rotationWorld, ownerState.angularVelocity);
    }

    private Quaternion ComputeAlignedRotation(Quaternion current, Vector3 targetUp, float yawDeg, float dt)
    {
        Vector3 currentUp = current * Vector3.up;
        Quaternion deltaUp = Quaternion.FromToRotation(currentUp, targetUp);
        float alignT = alignSpeed > 0f ? Mathf.Clamp01(alignSpeed * dt) : 1f;
        Quaternion alignStep = Quaternion.Slerp(Quaternion.identity, deltaUp, alignT);
        Quaternion aligned = alignStep * current;
        if (Mathf.Abs(yawDeg) > 0f)
        {
            Quaternion yawStep = Quaternion.AngleAxis(yawDeg, targetUp);
            aligned = yawStep * aligned;
        }
        return Quaternion.Normalize(aligned);
    }

    private Vector3 ComputeWishDirection(Vector3 upWorld, Quaternion rigRotation)
    {
        Vector3 forwardSource = cameraTransform != null ? cameraTransform.forward : (rigRotation * Vector3.forward);
        Vector3 forward = Vector3.ProjectOnPlane(forwardSource, upWorld);
        if (forward.sqrMagnitude < 1e-6f)
            forward = Vector3.ProjectOnPlane(rigRotation * Vector3.forward, upWorld);
        if (forward.sqrMagnitude < 1e-6f)
            return Vector3.zero;
        forward.Normalize();

        Vector3 right = Vector3.Cross(upWorld, forward).normalized;
        Vector3 wish = forward * moveInput.y + right * moveInput.x;
        if (wish.sqrMagnitude > 1f)
            wish.Normalize();
        return wish;
    }

    private bool ProbeGround(Vector3 unityPos, Quaternion rigRotation, Vector3 upWorld)
    {
        float radius = Mathf.Max(0.01f, capsule.radius * 0.95f);
        float halfHeightOffset = (capsule.height * 0.5f) - capsule.radius;
        Vector3 castOrigin = unityPos + rigRotation * capsule.center - upWorld * Mathf.Max(0f, halfHeightOffset);
        float castDistance = groundProbeDistance + skinWidth + 0.05f;

        int count = Physics.SphereCastNonAlloc(castOrigin, radius, -upWorld, groundHits, castDistance, collisionMask, QueryTriggerInteraction.Ignore);

        float minGroundDot = Mathf.Cos(slopeLimitDegrees * Mathf.Deg2Rad);
        float bestDistance = float.MaxValue;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundHits[i];
            if (hit.collider == null || hit.collider == capsule)
                continue;
            float groundDot = Vector3.Dot(hit.normal, upWorld);
            if (groundDot < minGroundDot)
                continue;
            if (hit.distance >= bestDistance)
                continue;
            bestDistance = hit.distance;
            found = true;
        }
        return found;
    }

    private Vector3 ResolveMovement(Vector3 start, Vector3 desired, Vector3 motorVelocity, Quaternion rigRotation, Vector3 upWorld, ref Vector3d velocity)
    {
        // Depenetrate before sweeping: CapsuleCast returns hit.distance=0 when started in overlap,
        // which freezes tangent motion against a curved/rotating ground surface.
        Vector3 motion = desired - start;
        Vector3 position = ResolveOverlaps(start, rigRotation);
        Vector3 remaining = motion;

        for (int i = 0; i < 4; i++)
        {
            float distance = remaining.magnitude;
            if (distance < 1e-4f)
                break;

            Vector3 direction = remaining / distance;
            if (!CapsuleSweep(position, direction, distance + skinWidth, rigRotation, out RaycastHit hit))
            {
                position += remaining;
                break;
            }

            float moveDistance = Mathf.Max(0f, hit.distance - skinWidth);
            position += direction * moveDistance;
            PushDynamicBody(hit, motorVelocity, upWorld);

            Vector3 leftover = remaining - direction * moveDistance;
            remaining = Vector3.ProjectOnPlane(leftover, hit.normal);

            Vector3 floatVel = velocity.ToVector3();
            float intoWall = Vector3.Dot(floatVel, -hit.normal);
            if (intoWall > 0f)
            {
                floatVel = Vector3.ProjectOnPlane(floatVel, hit.normal);
                velocity = Vector3d.FromVector3(floatVel);
            }
        }
        return position;
    }

    private bool CapsuleSweep(Vector3 position, Vector3 direction, float distance, Quaternion rigRotation, out RaycastHit bestHit)
    {
        bestHit = default;
        GetCapsulePoints(position, rigRotation, out Vector3 pointA, out Vector3 pointB, out float radius);
        int count = Physics.CapsuleCastNonAlloc(pointA, pointB, radius, direction, sweepHits, distance, collisionMask, QueryTriggerInteraction.Ignore);

        float best = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = sweepHits[i];
            if (hit.collider == null || hit.collider == capsule)
                continue;
            if (hit.distance >= best)
                continue;
            best = hit.distance;
            bestHit = hit;
            found = true;
        }
        return found;
    }

    private Vector3 ResolveOverlaps(Vector3 position, Quaternion rigRotation)
    {
        for (int iter = 0; iter < 2; iter++)
        {
            GetCapsulePoints(position, rigRotation, out Vector3 pointA, out Vector3 pointB, out float radius);
            int count = Physics.OverlapCapsuleNonAlloc(pointA, pointB, radius, overlapHits, collisionMask, QueryTriggerInteraction.Ignore);
            bool any = false;
            for (int i = 0; i < count; i++)
            {
                Collider other = overlapHits[i];
                if (other == null || other == capsule)
                    continue;
                if (Physics.ComputePenetration(capsule, position, rigRotation, other, other.transform.position, other.transform.rotation, out Vector3 dir, out float dist))
                {
                    position += dir * (dist + skinWidth);
                    any = true;
                }
            }
            if (!any)
                break;
        }
        return position;
    }

    private void GetCapsulePoints(Vector3 position, Quaternion rigRotation, out Vector3 pointA, out Vector3 pointB, out float radius)
    {
        radius = Mathf.Max(0.01f, capsule.radius - skinWidth);
        float halfHeight = Mathf.Max(radius, capsule.height * 0.5f);
        float segment = Mathf.Max(0f, halfHeight - radius);
        Vector3 center = position + rigRotation * capsule.center;
        Vector3 axis = rigRotation * Vector3.up;
        pointA = center + axis * segment;
        pointB = center - axis * segment;
    }

    private void PushDynamicBody(RaycastHit hit, Vector3 motorVelocity, Vector3 upWorld)
    {
        Rigidbody other = hit.rigidbody;
        if (other == null || other == rb || other.isKinematic || pushStrength <= 0f)
            return;

        Vector3 pushDir = Vector3.ProjectOnPlane(-hit.normal, upWorld);
        if (pushDir.sqrMagnitude < 1e-4f)
            pushDir = -hit.normal;
        pushDir.Normalize();

        Vector3 relative = motorVelocity - other.linearVelocity;
        float closing = Vector3.Dot(relative, pushDir);
        if (closing <= 0f)
            return;

        float change = Mathf.Min(closing * pushStrength, maxPushVelocityChange);
        other.AddForceAtPosition(pushDir * change, hit.point, ForceMode.VelocityChange);
    }

    private void CaptureStateFromTransform()
    {
        Universe universe = Universe.EnsureExists();
        Vector3d worldPos = universe.UnprojectFromUnity(transform.position);

        if (owner == null && autoTrackDominantBody)
        {
            GravityBody candidate = universe.FindDominantBody(worldPos);
            if (candidate != null)
                owner = candidate;
        }
        if (owner == null)
            return;

        Quaternion R_O = owner.SurfaceRotation;
        Vector3d offset = worldPos - owner.UniversePosition;
        localPos = Vector3d.RotateInverse(R_O, offset);
        localVel = Vector3d.zero;
        localRot = Quaternion.Inverse(R_O) * transform.rotation;
        grounded = false;
        initialized = true;

        UniverseState world = ComputeWorldState();
        previousState = world;
        currentState = world;
    }

    public void ApplyOriginShift(Vector3d delta)
    {
        Vector3 d = delta.ToVector3();
        transform.position += d;
        if (rb != null)
            rb.position += d;
    }

    public void Present(double alpha)
    {
        Universe universe = Universe.Instance;
        if (universe == null)
            return;

        if (owner == null)
        {
            Vector3d pFallback = new Vector3d(
                previousState.position.x + (currentState.position.x - previousState.position.x) * alpha,
                previousState.position.y + (currentState.position.y - previousState.position.y) * alpha,
                previousState.position.z + (currentState.position.z - previousState.position.z) * alpha);
            Quaternion rFallback = Quaternion.Slerp(previousState.rotation, currentState.rotation, (float)alpha);
            transform.SetPositionAndRotation(universe.ProjectToUnity(pFallback), rFallback);
            return;
        }

        // Derive the rendered pose from the owner's interpolated state composed with the lerped
        // local-frame state. This is the exact same rotation curve GravityBody.Present applies to
        // surfaceTransform, so a stationary player (constant localPos) is rendered at the same
        // point as a surface texel — no chord-vs-arc drift, no treadmill.
        float t = (float)alpha;
        UniverseState ownerPrev = owner.PreviousState;
        UniverseState ownerCurr = owner.CurrentState;

        Quaternion R_O_alpha = Quaternion.Slerp(ownerPrev.rotation, ownerCurr.rotation, t);
        Vector3d ownerPos_alpha = new Vector3d(
            ownerPrev.position.x + (ownerCurr.position.x - ownerPrev.position.x) * alpha,
            ownerPrev.position.y + (ownerCurr.position.y - ownerPrev.position.y) * alpha,
            ownerPrev.position.z + (ownerCurr.position.z - ownerPrev.position.z) * alpha);

        Vector3d localPos_alpha = new Vector3d(
            localPosPrevious.x + (localPos.x - localPosPrevious.x) * alpha,
            localPosPrevious.y + (localPos.y - localPosPrevious.y) * alpha,
            localPosPrevious.z + (localPos.z - localPosPrevious.z) * alpha);
        Quaternion localRot_alpha = Quaternion.Slerp(localRotPrevious, localRot, t);

        Vector3d worldPos = ownerPos_alpha + Vector3d.Rotate(R_O_alpha, localPos_alpha);
        Quaternion worldRot = R_O_alpha * localRot_alpha;
        transform.SetPositionAndRotation(universe.ProjectToUnity(worldPos), worldRot);
    }
}
