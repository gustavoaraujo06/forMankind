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
                meshData.Normals[vertexIndex] = sphereDirection;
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

        if (sample.LandHeight01 < 0.25f)
            return settings.lowlandColor;

        if (sample.LandHeight01 < 0.7f)
            return settings.mountainColor;

        return settings.snowColor;
    }
}
