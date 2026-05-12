using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class PlanetWalker : MonoBehaviour
{
    [Header("Planet")]
    public Transform planet;
    public float alignSpeed = 30f;

    [Header("Movement")]
    public float moveSpeed = 6f;
    public float acceleration = 30f;
    public float airControlMultiplier = 0.3f;
    public float jumpForce = 8f;

    [Header("Ground Check")]
    // Set to capsule half-height + small epsilon (default capsule = 1.1)
    public float groundCheckDistance = 1.1f;
    public LayerMask groundMask = ~0;

    [Header("First Person Look")]
    public Transform cameraTransform;
    public float mouseSensitivity = 0.15f;
    public float pitchMin = -80f;
    public float pitchMax = 80f;

    private Rigidbody rb;
    private Vector3 up;
    private bool grounded;
    private bool jumpQueued;
    private float pendingYaw;
    private float pitch;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.useGravity = false;
        rb.freezeRotation = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        if (planet != null)
            up = (transform.position - planet.position).normalized;
    }

    void Start()
    {

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        var mouse = Mouse.current;
        if (mouse != null)
        {
            Vector2 delta = mouse.delta.ReadValue();
            pendingYaw += delta.x * mouseSensitivity;
            pitch = Mathf.Clamp(pitch - delta.y * mouseSensitivity, pitchMin, pitchMax);

            if (cameraTransform != null)
                cameraTransform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        var kb = Keyboard.current;
        if (kb != null && kb.spaceKey.wasPressedThisFrame && grounded)
            jumpQueued = true;
    }

    void FixedUpdate()
    {
        UpdateUp();
        AlignToSurface();
        CheckGrounded();
        Move();

        if (jumpQueued)
        {
            jumpQueued = false;
            Jump();
        }
    }

    void UpdateUp()
    {
        if (planet != null)
            up = (transform.position - planet.position).normalized;
    }

    void AlignToSurface()
    {
        // Project current forward onto the new surface plane, then apply pending yaw
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, up);
        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.ProjectOnPlane(transform.right, up);
        forward.Normalize();

        forward = Quaternion.AngleAxis(pendingYaw, up) * forward;
        pendingYaw = 0f;

        Quaternion targetRot = Quaternion.LookRotation(forward, up);
        rb.MoveRotation(Quaternion.Slerp(rb.rotation, targetRot, alignSpeed * Time.fixedDeltaTime));
    }

    void CheckGrounded()
    {
        grounded = Physics.Raycast(transform.position, -up, groundCheckDistance, groundMask);
    }

    void Move()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        float h = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
        float v = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);

        // Movement relative to character's facing (already driven by mouse yaw)
        Vector3 refForward = Vector3.ProjectOnPlane(transform.forward, up).normalized;
        Vector3 refRight = Vector3.Cross(up, refForward).normalized;
        Vector3 moveDir = refForward * v + refRight * h;
        if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

        Vector3 vel = rb.linearVelocity;
        Vector3 vertVel = Vector3.Project(vel, -up);
        Vector3 horzVel = vel - vertVel;

        Vector3 velDelta = moveDir * moveSpeed - horzVel;
        float control = grounded ? 1f : airControlMultiplier;
        float maxDelta = acceleration * control * Time.fixedDeltaTime;
        if (velDelta.magnitude > maxDelta)
            velDelta = velDelta.normalized * maxDelta;

        rb.linearVelocity = vertVel + horzVel + velDelta;
    }

    void Jump()
    {
        Vector3 vel = rb.linearVelocity;
        Vector3 downComponent = Vector3.Project(vel, -up);
        if (Vector3.Dot(downComponent, -up) > 0)
            vel -= downComponent;
        rb.linearVelocity = vel;
        rb.AddForce(up * jumpForce, ForceMode.VelocityChange);
    }
}
