using System.Diagnostics;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

public class PlanetMeshGenerator
{
    private const int TerrainVertexBatchSize = 32;
    private const int IndexBatchSize = 64;
    private const int WaterVertexBatchSize = 64;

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

    public Mesh[] GenerateTerrainFaceMeshes(
        int resolution,
        float radius,
        PlanetSettings settings,
        out PlanetMeshBuildStats stats)
    {
        resolution = Mathf.Max(1, resolution);
        stats = new PlanetMeshBuildStats();

        Stopwatch stopwatch = Stopwatch.StartNew();
        int vertexStride = resolution + 1;
        int vertexCount = vertexStride * vertexStride;
        int indexCount = resolution * resolution * 6;
        Bounds meshBounds = CreatePlanetBounds(radius, settings.noise.elevationStrength);
        PlanetNoiseJobSettings noiseSettings = CreateNoiseJobSettings(settings.noise);
        PlanetColorJobSettings colorSettings = CreateColorJobSettings(settings);
        Mesh.MeshDataArray meshDataArray = Mesh.AllocateWritableMeshData(FaceNormals.Length);
        Mesh[] meshes = new Mesh[FaceNormals.Length];
        NativeArray<PlanetVertex>[] vertexBuffers = new NativeArray<PlanetVertex>[FaceNormals.Length];
        NativeArray<int>[] indexBuffers = new NativeArray<int>[FaceNormals.Length];
        JobHandle combinedHandle = default;

        for (int i = 0; i < FaceNormals.Length; i++)
        {
            Mesh.MeshData meshData = meshDataArray[i];
            meshData.SetVertexBufferParams(vertexCount, PlanetMeshVertexLayout.Descriptors);
            meshData.SetIndexBufferParams(indexCount, IndexFormat.UInt32);
            meshData.subMeshCount = 1;
            vertexBuffers[i] = meshData.GetVertexData<PlanetVertex>();
            indexBuffers[i] = meshData.GetIndexData<int>();
            meshes[i] = CreateWritableMesh($"Planet Terrain Face {i}");
        }

        for (int i = 0; i < FaceNormals.Length; i++)
        {
            NativeArray<PlanetVertex> vertices = vertexBuffers[i];
            NativeArray<int> indices = indexBuffers[i];
            float3 faceNormal = ToFloat3(FaceNormals[i]);

            JobHandle vertexHandle = new GenerateTerrainVerticesJob
            {
                Resolution = resolution,
                Radius = radius,
                FaceNormal = faceNormal,
                UvMin = float2.zero,
                UvMax = new float2(1f, 1f),
                NoiseSettings = noiseSettings,
                ColorSettings = colorSettings,
                Vertices = vertices
            }.Schedule(vertexCount, TerrainVertexBatchSize);

            JobHandle indexHandle = new GenerateTerrainIndicesJob
            {
                Resolution = resolution,
                Indices = indices
            }.Schedule(resolution * resolution, IndexBatchSize, vertexHandle);

            JobHandle normalsHandle = new RecalculateTerrainNormalsJob
            {
                Vertices = vertices,
                Indices = indices
            }.Schedule(indexHandle);

            combinedHandle = JobHandle.CombineDependencies(combinedHandle, normalsHandle);
        }

        stats.SetupMilliseconds = stopwatch.Elapsed.TotalMilliseconds;

        stopwatch.Restart();
        combinedHandle.Complete();
        for (int i = 0; i < FaceNormals.Length; i++)
            meshDataArray[i].SetSubMesh(0, CreateSubMeshDescriptor(indexCount, vertexCount, meshBounds), MeshUpdateFlags.DontRecalculateBounds);
        stats.JobMilliseconds = stopwatch.Elapsed.TotalMilliseconds;

        stopwatch.Restart();
        Mesh.ApplyAndDisposeWritableMeshData(meshDataArray, meshes, MeshUpdateFlags.DontRecalculateBounds);
        for (int i = 0; i < meshes.Length; i++)
            meshes[i].bounds = meshBounds;
        stats.ApplyMilliseconds = stopwatch.Elapsed.TotalMilliseconds;

        return meshes;
    }

    public Mesh GenerateWaterMesh(
        int resolution,
        float radius,
        out PlanetMeshBuildStats stats)
    {
        resolution = Mathf.Max(1, resolution);
        stats = new PlanetMeshBuildStats();

        Stopwatch stopwatch = Stopwatch.StartNew();
        int vertexStride = resolution + 1;
        int verticesPerFace = vertexStride * vertexStride;
        int indicesPerFace = resolution * resolution * 6;
        int vertexCount = verticesPerFace * FaceNormals.Length;
        int indexCount = indicesPerFace * FaceNormals.Length;
        Bounds meshBounds = CreatePlanetBounds(radius, 0f);
        Mesh.MeshDataArray meshDataArray = Mesh.AllocateWritableMeshData(1);
        Mesh.MeshData meshData = meshDataArray[0];
        meshData.SetVertexBufferParams(vertexCount, PlanetMeshVertexLayout.Descriptors);
        meshData.SetIndexBufferParams(indexCount, IndexFormat.UInt32);
        meshData.subMeshCount = 1;

        NativeArray<PlanetVertex> vertices = meshData.GetVertexData<PlanetVertex>();
        NativeArray<int> indices = meshData.GetIndexData<int>();
        NativeArray<float3> faceNormals = new NativeArray<float3>(FaceNormals.Length, Allocator.TempJob);
        for (int i = 0; i < FaceNormals.Length; i++)
            faceNormals[i] = ToFloat3(FaceNormals[i]);

        JobHandle vertexHandle = new GenerateWaterVerticesJob
        {
            Resolution = resolution,
            Radius = radius,
            FaceNormals = faceNormals,
            Vertices = vertices
        }.Schedule(vertexCount, WaterVertexBatchSize);

        JobHandle indexHandle = new GenerateWaterIndicesJob
        {
            Resolution = resolution,
            Indices = indices
        }.Schedule(resolution * resolution * FaceNormals.Length, IndexBatchSize, vertexHandle);

        JobHandle combinedHandle = JobHandle.CombineDependencies(vertexHandle, indexHandle);
        Mesh mesh = CreateWritableMesh("Planet Water");
        stats.SetupMilliseconds = stopwatch.Elapsed.TotalMilliseconds;

        stopwatch.Restart();
        combinedHandle.Complete();
        faceNormals.Dispose();
        meshData.SetSubMesh(0, CreateSubMeshDescriptor(indexCount, vertexCount, meshBounds), MeshUpdateFlags.DontRecalculateBounds);
        stats.JobMilliseconds = stopwatch.Elapsed.TotalMilliseconds;

        stopwatch.Restart();
        Mesh.ApplyAndDisposeWritableMeshData(meshDataArray, mesh, MeshUpdateFlags.DontRecalculateBounds);
        mesh.bounds = meshBounds;
        stats.ApplyMilliseconds = stopwatch.Elapsed.TotalMilliseconds;

        return mesh;
    }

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

        float beachMask = 1f - Smooth01(0.005f, 0.055f, sample.LandHeight01);
        float warmDryMask = sample.Temperature01 * (1f - sample.Moisture01);
        Color lowland = Color.Lerp(settings.dryLowlandColor, settings.wetLowlandColor, sample.Moisture01);
        lowland = Color.Lerp(lowland, settings.lowlandColor, sample.PlainMask * 0.62f);
        lowland = Color.Lerp(lowland, settings.dryLowlandColor, warmDryMask * 0.18f);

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

    private static Mesh CreateWritableMesh(string meshName)
    {
        return new Mesh
        {
            name = meshName,
            indexFormat = IndexFormat.UInt32
        };
    }

    private static Bounds CreatePlanetBounds(float radius, float positiveElevation)
    {
        float maxRadius = Mathf.Max(0f, radius + Mathf.Max(0f, positiveElevation));
        return new Bounds(Vector3.zero, Vector3.one * maxRadius * 2f);
    }

    private static SubMeshDescriptor CreateSubMeshDescriptor(int indexCount, int vertexCount, Bounds bounds)
    {
        return new SubMeshDescriptor(0, indexCount, MeshTopology.Triangles)
        {
            bounds = bounds,
            vertexCount = vertexCount
        };
    }

    private static PlanetNoiseJobSettings CreateNoiseJobSettings(NoiseSettings settings)
    {
        settings ??= new NoiseSettings();

        return new PlanetNoiseJobSettings
        {
            Seed = settings.seed,
            ContinentScale = settings.continentScale,
            ContinentOctaves = settings.continentOctaves,
            ContinentPersistence = settings.continentPersistence,
            ContinentLacunarity = settings.continentLacunarity,
            ContinentStrength = settings.continentStrength,
            WarpScale = settings.warpScale,
            WarpOctaves = settings.warpOctaves,
            WarpPersistence = settings.warpPersistence,
            WarpLacunarity = settings.warpLacunarity,
            WarpStrength = settings.warpStrength,
            DetailScale = settings.detailScale,
            DetailOctaves = settings.detailOctaves,
            DetailPersistence = settings.detailPersistence,
            DetailLacunarity = settings.detailLacunarity,
            DetailStrength = settings.detailStrength,
            PlainUndulationStrength = settings.plainUndulationStrength,
            MountainStart = settings.mountainStart,
            MountainBlend = settings.mountainBlend,
            MountainChainScale = settings.mountainChainScale,
            MountainChainOctaves = settings.mountainChainOctaves,
            MountainChainPersistence = settings.mountainChainPersistence,
            MountainChainLacunarity = settings.mountainChainLacunarity,
            MountainChainStrength = settings.mountainChainStrength,
            MountainRidgeSharpness = settings.mountainRidgeSharpness,
            PlateauStrength = settings.plateauStrength,
            CliffStrength = settings.cliffStrength,
            CanyonStrength = settings.canyonStrength,
            CanyonScale = settings.canyonScale,
            MoistureScale = settings.moistureScale,
            TemperatureScale = settings.temperatureScale,
            SeaLevel = settings.seaLevel,
            CoastBlend = settings.coastBlend,
            ElevationStrength = settings.elevationStrength,
            OceanDepthStrength = settings.oceanDepthStrength,
            SeedOffset = new float3(
                settings.seed * 13.17f,
                settings.seed * 37.91f,
                settings.seed * 91.43f)
        };
    }

    private static PlanetColorJobSettings CreateColorJobSettings(PlanetSettings settings)
    {
        return new PlanetColorJobSettings
        {
            DeepOceanColor = ToFloat4(settings.deepOceanColor),
            ShallowOceanColor = ToFloat4(settings.shallowOceanColor),
            BeachColor = ToFloat4(settings.beachColor),
            LowlandColor = ToFloat4(settings.lowlandColor),
            DryLowlandColor = ToFloat4(settings.dryLowlandColor),
            WetLowlandColor = ToFloat4(settings.wetLowlandColor),
            PlateauColor = ToFloat4(settings.plateauColor),
            CliffColor = ToFloat4(settings.cliffColor),
            CanyonColor = ToFloat4(settings.canyonColor),
            MountainColor = ToFloat4(settings.mountainColor),
            SnowColor = ToFloat4(settings.snowColor)
        };
    }

    private static float3 ToFloat3(Vector3 value)
    {
        return new float3(value.x, value.y, value.z);
    }

    private static float4 ToFloat4(Color value)
    {
        return new float4(value.r, value.g, value.b, value.a);
    }
}
