using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-1000)]
public sealed class Universe : MonoBehaviour
{
    private static Universe instance;

    [SerializeField, Min(100f)] private double snapRadius = 5000d;
    [SerializeField, Min(1f)] private double snapGridSize = 1000d;

    private readonly List<IUniverseObject> objects = new List<IUniverseObject>(64);
    private readonly List<GravityBody> bodies = new List<GravityBody>(16);
    private Vector3d focus;

    public static Universe Instance => instance;
    public Vector3d Origin { get; private set; }
    public IReadOnlyList<GravityBody> Bodies => bodies;

    public static Universe EnsureExists()
    {
        if (instance != null)
            return instance;

        Universe existing = FindFirstObjectByType<Universe>();
        if (existing != null)
        {
            instance = existing;
            return instance;
        }

        GameObject host = new GameObject("Universe");
        instance = host.AddComponent<Universe>();
        return instance;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    private void LateUpdate()
    {
        StepOriginIfNeeded();
    }

    public void Register(IUniverseObject obj)
    {
        if (obj == null || objects.Contains(obj))
            return;
        objects.Add(obj);
        if (obj is GravityBody body && !bodies.Contains(body))
            bodies.Add(body);
        UniversePresenter.EnsureExists().Register(obj);
    }

    public void Unregister(IUniverseObject obj)
    {
        objects.Remove(obj);
        if (obj is GravityBody body)
            bodies.Remove(body);
        if (UniversePresenter.Instance != null)
            UniversePresenter.Instance.Unregister(obj);
    }

    public void SetFocus(Vector3d universePosition)
    {
        focus = universePosition;
    }

    public Vector3 ProjectToUnity(Vector3d universePosition)
    {
        return (universePosition - Origin).ToVector3();
    }

    public Vector3d UnprojectFromUnity(Vector3 localPosition)
    {
        return Origin + Vector3d.FromVector3(localPosition);
    }

    public void StepOriginIfNeeded()
    {
        Vector3d localFocus = focus - Origin;
        if (localFocus.SqrMagnitude < snapRadius * snapRadius)
            return;

        Vector3d oldOrigin = Origin;
        Vector3d newOrigin = QuantizeToGrid(focus, snapGridSize);
        Vector3d delta = newOrigin - oldOrigin;
        if (delta.SqrMagnitude <= 0d)
            return;

        Origin = newOrigin;
        Vector3 localShift = (-delta).ToVector3();

        for (int i = objects.Count - 1; i >= 0; i--)
        {
            IUniverseObject obj = objects[i];
            if (!(obj is UnityEngine.Object unityObj) || unityObj == null)
            {
                objects.RemoveAt(i);
                continue;
            }
            obj.ApplyOriginShift(Vector3d.FromVector3(localShift));
        }

        Physics.SyncTransforms();
    }

    public GravityBody FindDominantBody(Vector3d universePosition)
    {
        GravityBody best = null;
        double bestAccel = 0d;
        for (int i = 0; i < bodies.Count; i++)
        {
            GravityBody body = bodies[i];
            if (body == null || body.Mass <= 0d)
                continue;

            Vector3d offset = body.CurrentState.position - universePosition;
            double rSqr = offset.SqrMagnitude;
            if (rSqr <= 1e-8d)
                continue;

            double accel = (GravityConstants.G * body.Mass) / rSqr;
            if (accel > bestAccel)
            {
                bestAccel = accel;
                best = body;
            }
        }
        return best;
    }

    public Vector3d ComputeGravityAt(Vector3d universePosition, GravityBody self = null)
    {
        Vector3d g = Vector3d.zero;
        for (int i = 0; i < bodies.Count; i++)
        {
            GravityBody body = bodies[i];
            if (body == null || body == self || body.Mass <= 0d)
                continue;
            g += body.GetGravityAt(universePosition);
        }
        return g;
    }

    private static Vector3d QuantizeToGrid(Vector3d value, double gridSize)
    {
        return new Vector3d(
            Math.Floor(value.x / gridSize) * gridSize,
            Math.Floor(value.y / gridSize) * gridSize,
            Math.Floor(value.z / gridSize) * gridSize);
    }
}
