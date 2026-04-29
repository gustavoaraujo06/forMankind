using UnityEngine;

public sealed class PlanetSurfaceSampler
{
    private readonly Transform planetTransform;
    private readonly PlanetSettings planetSettings;
    private readonly TerrainEvaluator terrainEvaluator;
    private readonly float normalSampleStep;

    public PlanetSurfaceSampler(Transform planetTransform, PlanetSettings planetSettings, float normalSampleStep)
    {
        this.planetTransform = planetTransform;
        this.planetSettings = planetSettings;
        this.normalSampleStep = Mathf.Max(0.00001f, normalSampleStep);
        terrainEvaluator = new TerrainEvaluator(planetSettings.noise);
    }

    public PlanetSurfaceSample Sample(Vector3 direction)
    {
        direction.Normalize();
        TerrainSample terrain = terrainEvaluator.Evaluate(direction);
        Vector3 localPosition = LocalSurfacePosition(direction, terrain.Elevation);
        Vector3 localNormal = ComputeLocalNormal(direction);

        return new PlanetSurfaceSample
        {
            Direction = direction,
            Position = planetTransform.TransformPoint(localPosition),
            Normal = planetTransform.TransformDirection(localNormal).normalized,
            Elevation = terrain.Elevation,
            SlopeAngle = Vector3.Angle(localNormal, direction),
            Slope01 = terrain.Slope01,
            Moisture01 = terrain.Moisture01,
            Temperature01 = terrain.Temperature01,
            BiomeId = terrain.BiomeId,
            IsLand = terrain.IsLand
        };
    }

    public Vector3 CubeSphereDirection(int faceIndex, Vector2 uv)
    {
        Vector3 faceNormal = PlanetMeshGenerator.CubeFaceNormals[Mathf.Clamp(faceIndex, 0, PlanetMeshGenerator.CubeFaceNormals.Length - 1)];
        Vector3 axisA = new Vector3(faceNormal.y, faceNormal.z, faceNormal.x);
        Vector3 axisB = Vector3.Cross(faceNormal, axisA);

        Vector3 pointOnCube = faceNormal
            + (uv.x - 0.5f) * 2f * axisA
            + (uv.y - 0.5f) * 2f * axisB;

        return pointOnCube.normalized;
    }

    private Vector3 ComputeLocalNormal(Vector3 direction)
    {
        Vector3 tangentA = Vector3.Cross(direction, Vector3.up);
        if (tangentA.sqrMagnitude < 0.0001f)
            tangentA = Vector3.Cross(direction, Vector3.right);

        tangentA.Normalize();
        Vector3 tangentB = Vector3.Cross(direction, tangentA).normalized;

        Vector3 p0 = LocalSurfacePosition(direction);
        Vector3 p1 = LocalSurfacePosition((direction + tangentA * normalSampleStep).normalized);
        Vector3 p2 = LocalSurfacePosition((direction + tangentB * normalSampleStep).normalized);

        Vector3 normal = Vector3.Cross(p1 - p0, p2 - p0);
        if (normal.sqrMagnitude <= 0.000001f)
            return direction;

        normal.Normalize();
        if (Vector3.Dot(normal, direction) < 0f)
            normal = -normal;

        return normal;
    }

    private Vector3 LocalSurfacePosition(Vector3 direction)
    {
        TerrainSample terrain = terrainEvaluator.Evaluate(direction);
        return LocalSurfacePosition(direction, terrain.Elevation);
    }

    private Vector3 LocalSurfacePosition(Vector3 direction, float elevation)
    {
        return direction * (planetSettings.radius + elevation);
    }
}
