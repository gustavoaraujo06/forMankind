using System;
using UnityEngine;

[DefaultExecutionOrder(-500)]
public sealed class GravityBody : MonoBehaviour, IUniverseObject
{
    [SerializeField] private PlanetSettings settings;
    [SerializeField] private Transform surfaceTransform;
    [SerializeField] private double mass;
    [SerializeField] private double radius;

    private UniverseState previousState = UniverseState.Identity;
    private UniverseState currentState = UniverseState.Identity;
    private bool registered;

    public PlanetSettings Settings => settings;
    public Transform SurfaceTransform => surfaceTransform;
    public double Mass => mass;
    public double Radius => radius;

    public UniverseState PreviousState => previousState;
    public UniverseState CurrentState => currentState;

    public Vector3d UniversePosition => currentState.position;
    public Vector3d UniverseVelocity => currentState.velocity;
    public Quaternion SurfaceRotation => currentState.rotation;
    public Vector3d AngularVelocity => currentState.angularVelocity;

    public double SoiRadius
    {
        get
        {
            if (settings != null && settings.soiRadius > 0f)
                return settings.soiRadius;
            return radius * 5d;
        }
    }

    private void Awake()
    {
        EnsureRegistered();
    }

    private void OnEnable()
    {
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

    public void Configure(PlanetSettings settings, Transform surfaceTransform, double radius, double mass)
    {
        this.settings = settings;
        this.surfaceTransform = surfaceTransform;
        this.radius = radius;
        this.mass = mass;
    }

    public void SetState(Vector3d position, Vector3d velocity, Quaternion surfaceRotation, Vector3d angularVelocity)
    {
        previousState = currentState;
        currentState = new UniverseState(position, velocity, surfaceRotation, angularVelocity);
        WritePhysicsPose();
    }

    public void ResetState(Vector3d position, Vector3d velocity, Quaternion surfaceRotation, Vector3d angularVelocity)
    {
        UniverseState state = new UniverseState(position, velocity, surfaceRotation, angularVelocity);
        previousState = state;
        currentState = state;
        WritePhysicsPose();
    }

    private void WritePhysicsPose()
    {
        Universe universe = Universe.Instance;
        if (universe == null)
            return;

        transform.position = universe.ProjectToUnity(currentState.position);
        transform.rotation = Quaternion.identity;
        if (surfaceTransform != null)
            surfaceTransform.localRotation = currentState.rotation;
    }

    /// <summary>
    /// Returns gravitational acceleration vector at <paramref name="universePosition"/> pulling toward this body.
    /// </summary>
    public Vector3d GetGravityAt(Vector3d universePosition)
    {
        if (mass <= 0d)
            return Vector3d.zero;

        Vector3d offset = currentState.position - universePosition;
        double rSqr = offset.SqrMagnitude;
        if (rSqr <= 1e-6d)
            return Vector3d.zero;

        double r = Math.Sqrt(rSqr);
        return offset * ((GravityConstants.G * mass) / (rSqr * r));
    }

    /// <summary>
    /// Velocity of a point co-rotating with this body's surface at <paramref name="universePosition"/>.
    /// </summary>
    public Vector3d GetSurfaceVelocityAt(Vector3d universePosition)
    {
        Vector3d r = universePosition - currentState.position;
        return currentState.velocity + Vector3d.Cross(currentState.angularVelocity, r);
    }

    public void ApplyOriginShift(Vector3d delta)
    {
        // Body state is universe-absolute; only the Unity-space transform is rebased.
        transform.position += delta.ToVector3();
    }

    public void Present(double alpha)
    {
        Universe universe = Universe.Instance;
        if (universe == null)
            return;

        Vector3d p = new Vector3d(
            previousState.position.x + (currentState.position.x - previousState.position.x) * alpha,
            previousState.position.y + (currentState.position.y - previousState.position.y) * alpha,
            previousState.position.z + (currentState.position.z - previousState.position.z) * alpha);

        transform.position = universe.ProjectToUnity(p);
        transform.rotation = Quaternion.identity;

        if (surfaceTransform != null)
        {
            Quaternion rot = Quaternion.Slerp(previousState.rotation, currentState.rotation, (float)alpha);
            surfaceTransform.localRotation = rot;
        }
    }
}
