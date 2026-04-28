using UnityEngine;

public class PlanetMeshGenerator
{
    private static readonly Vector3[] FaceNormals =
    {
        Vector3.up,
        Vector3.down,
        Vector3.left,
        Vector3.right,
        Vector3.forward,
        Vector3.back
    };

    public static Vector3[] CubeFaceNormals => FaceNormals;

    public PlanetMeshData GenerateTerrainFace(
        Vector3 faceNormal,
        Vector2 uvMin,
        Vector2 uvMax,
        int resolution,
        float radius,
        TerrainEvaluator terrainEvaluator,
        PlanetSettings settings)
    {
        resolution = Mathf.Max(1, resolution);
        int vertexStride = resolution + 1;
        int vertexCount = vertexStride * vertexStride;
        int triangleIndexCount = resolution * resolution * 6;

        PlanetMeshData meshData = new PlanetMeshData
        {
            Vertices = new Vector3[vertexCount],
            Triangles = new int[triangleIndexCount],
            Normals = new Vector3[vertexCount],
            UVs = new Vector2[vertexCount],
            Colors = new Color[vertexCount]
        };

        Vector3 axisA = new Vector3(faceNormal.y, faceNormal.z, faceNormal.x);
        Vector3 axisB = Vector3.Cross(faceNormal, axisA);

        int triangleIndex = 0;
        for (int y = 0; y <= resolution; y++)
        {
            for (int x = 0; x <= resolution; x++)
            {
                int vertexIndex = x + y * vertexStride;
                Vector2 percent = new Vector2(x, y) / resolution;
                Vector2 faceUv = new Vector2(
                    Mathf.Lerp(uvMin.x, uvMax.x, percent.x),
                    Mathf.Lerp(uvMin.y, uvMax.y, percent.y));

                Vector3 pointOnCube = faceNormal
                    + (faceUv.x - 0.5f) * 2f * axisA
                    + (faceUv.y - 0.5f) * 2f * axisB;

                Vector3 sphereDirection = pointOnCube.normalized;
                TerrainSample sample = terrainEvaluator.Evaluate(sphereDirection);

                meshData.Vertices[vertexIndex] = sphereDirection * (radius + sample.Elevation);
                meshData.UVs[vertexIndex] = faceUv;
                meshData.Colors[vertexIndex] = EvaluateTerrainColor(sample, settings);

                if (x == resolution || y == resolution)
                    continue;

                int a = vertexIndex;
                int b = vertexIndex + vertexStride;
                int c = vertexIndex + 1;
                int d = vertexIndex + vertexStride + 1;

                meshData.Triangles[triangleIndex++] = a;
                meshData.Triangles[triangleIndex++] = d;
                meshData.Triangles[triangleIndex++] = b;
                meshData.Triangles[triangleIndex++] = a;
                meshData.Triangles[triangleIndex++] = c;
                meshData.Triangles[triangleIndex++] = d;
            }
        }

        RecalculateNormals(meshData);

        return meshData;
    }

    public PlanetMeshData GenerateWaterSphere(int resolution, float radius)
    {
        resolution = Mathf.Max(1, resolution);
        int vertexStride = resolution + 1;
        int verticesPerFace = vertexStride * vertexStride;
        int indicesPerFace = resolution * resolution * 6;
        int vertexCount = verticesPerFace * FaceNormals.Length;
        int triangleIndexCount = indicesPerFace * FaceNormals.Length;

        PlanetMeshData meshData = new PlanetMeshData
        {
            Vertices = new Vector3[vertexCount],
            Triangles = new int[triangleIndexCount],
            Normals = new Vector3[vertexCount],
            UVs = new Vector2[vertexCount],
            Colors = new Color[vertexCount]
        };

        int vertexOffset = 0;
        int triangleOffset = 0;

        for (int faceIndex = 0; faceIndex < FaceNormals.Length; faceIndex++)
        {
            Vector3 faceNormal = FaceNormals[faceIndex];
            Vector3 axisA = new Vector3(faceNormal.y, faceNormal.z, faceNormal.x);
            Vector3 axisB = Vector3.Cross(faceNormal, axisA);

            for (int y = 0; y <= resolution; y++)
            {
                for (int x = 0; x <= resolution; x++)
                {
                    int localVertexIndex = x + y * vertexStride;
                    int vertexIndex = vertexOffset + localVertexIndex;
                    Vector2 percent = new Vector2(x, y) / resolution;

                    Vector3 pointOnCube = faceNormal
                        + (percent.x - 0.5f) * 2f * axisA
                        + (percent.y - 0.5f) * 2f * axisB;

                    Vector3 sphereDirection = pointOnCube.normalized;

                    meshData.Vertices[vertexIndex] = sphereDirection * radius;
                    meshData.Normals[vertexIndex] = sphereDirection;
                    meshData.UVs[vertexIndex] = percent;
                    meshData.Colors[vertexIndex] = Color.white;

                    if (x == resolution || y == resolution)
                        continue;

                    int a = vertexOffset + localVertexIndex;
                    int b = vertexOffset + localVertexIndex + vertexStride;
                    int c = vertexOffset + localVertexIndex + 1;
                    int d = vertexOffset + localVertexIndex + vertexStride + 1;

                    meshData.Triangles[triangleOffset++] = a;
                    meshData.Triangles[triangleOffset++] = d;
                    meshData.Triangles[triangleOffset++] = b;
                    meshData.Triangles[triangleOffset++] = a;
                    meshData.Triangles[triangleOffset++] = c;
                    meshData.Triangles[triangleOffset++] = d;
                }
            }

            vertexOffset += verticesPerFace;
        }

        return meshData;
    }

    private Color EvaluateTerrainColor(TerrainSample sample, PlanetSettings settings)
    {
        if (!sample.IsLand)
            return Color.Lerp(settings.deepOceanColor, settings.shallowOceanColor, sample.Coast01);

        float beachMask = 1f - Smooth01(0.02f, 0.12f, sample.LandHeight01);
        float warmDryMask = sample.Temperature01 * (1f - sample.Moisture01);
        Color lowland = Color.Lerp(settings.dryLowlandColor, settings.wetLowlandColor, sample.Moisture01);
        lowland = Color.Lerp(lowland, settings.lowlandColor, sample.PlainMask * 0.35f);
        lowland = Color.Lerp(lowland, settings.dryLowlandColor, warmDryMask * 0.45f);

        Color color = Color.Lerp(settings.beachColor, lowland, 1f - beachMask);
        color = Color.Lerp(color, settings.plateauColor, sample.PlateauMask * 0.75f);
        color = Color.Lerp(color, settings.canyonColor, sample.CanyonMask * 0.85f);
        color = Color.Lerp(color, settings.cliffColor, sample.CliffMask * 0.9f);
        color = Color.Lerp(color, settings.mountainColor, sample.MountainMask * 0.85f);

        float snowMask = Smooth01(0.72f, 0.92f, sample.LandHeight01)
            * (1f - Smooth01(0.2f, 0.62f, sample.Temperature01));

        return Color.Lerp(color, settings.snowColor, snowMask);
    }

    private float Smooth01(float from, float to, float value)
    {
        if (Mathf.Approximately(from, to))
            return value >= to ? 1f : 0f;

        float t = Mathf.Clamp01((value - from) / (to - from));
        return t * t * (3f - 2f * t);
    }

    private void RecalculateNormals(PlanetMeshData meshData)
    {
        for (int i = 0; i < meshData.Normals.Length; i++)
            meshData.Normals[i] = Vector3.zero;

        for (int i = 0; i < meshData.Triangles.Length; i += 3)
        {
            int a = meshData.Triangles[i];
            int b = meshData.Triangles[i + 1];
            int c = meshData.Triangles[i + 2];

            Vector3 normal = Vector3.Cross(meshData.Vertices[b] - meshData.Vertices[a], meshData.Vertices[c] - meshData.Vertices[a]);
            Vector3 outward = (meshData.Vertices[a] + meshData.Vertices[b] + meshData.Vertices[c]).normalized;

            if (Vector3.Dot(normal, outward) < 0f)
                normal = -normal;

            meshData.Normals[a] += normal;
            meshData.Normals[b] += normal;
            meshData.Normals[c] += normal;
        }

        for (int i = 0; i < meshData.Normals.Length; i++)
        {
            if (meshData.Normals[i].sqrMagnitude <= 0.000001f)
                meshData.Normals[i] = meshData.Vertices[i].normalized;
            else
                meshData.Normals[i].Normalize();
        }
    }
}
