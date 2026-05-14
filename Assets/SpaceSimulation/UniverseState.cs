using UnityEngine;

public readonly struct UniverseState
{
    public readonly Vector3d position;
    public readonly Vector3d velocity;
    public readonly Quaternion rotation;
    public readonly Vector3d angularVelocity;

    public UniverseState(Vector3d position, Vector3d velocity, Quaternion rotation, Vector3d angularVelocity)
    {
        this.position = position;
        this.velocity = velocity;
        this.rotation = rotation;
        this.angularVelocity = angularVelocity;
    }

    public static UniverseState Identity =>
        new UniverseState(Vector3d.zero, Vector3d.zero, Quaternion.identity, Vector3d.zero);

    public static UniverseState Lerp(in UniverseState a, in UniverseState b, double alpha)
    {
        float t = (float)alpha;
        return new UniverseState(
            new Vector3d(
                a.position.x + (b.position.x - a.position.x) * alpha,
                a.position.y + (b.position.y - a.position.y) * alpha,
                a.position.z + (b.position.z - a.position.z) * alpha),
            new Vector3d(
                a.velocity.x + (b.velocity.x - a.velocity.x) * alpha,
                a.velocity.y + (b.velocity.y - a.velocity.y) * alpha,
                a.velocity.z + (b.velocity.z - a.velocity.z) * alpha),
            Quaternion.Slerp(a.rotation, b.rotation, t),
            new Vector3d(
                a.angularVelocity.x + (b.angularVelocity.x - a.angularVelocity.x) * alpha,
                a.angularVelocity.y + (b.angularVelocity.y - a.angularVelocity.y) * alpha,
                a.angularVelocity.z + (b.angularVelocity.z - a.angularVelocity.z) * alpha));
    }
}
