using UnityEngine;

public interface IUniverseObject
{
    UniverseState PreviousState { get; }
    UniverseState CurrentState { get; }

    void ApplyOriginShift(Vector3d delta);
    void Present(double alpha);
}
