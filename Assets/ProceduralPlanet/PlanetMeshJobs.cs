using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine.Rendering;

[StructLayout(LayoutKind.Sequential)]
public struct PlanetVertex
{
    public float3 Position;
    public float3 Normal;
    public float4 Color;
    public float2 UV;
}

public struct PlanetMeshBuildStats
{
    public double SetupMilliseconds;
    public double JobMilliseconds;
    public double ApplyMilliseconds;

    public double TotalMilliseconds => SetupMilliseconds + JobMilliseconds + ApplyMilliseconds;
}

public struct PlanetNoiseJobSettings
{
    public int Seed;
    public float ContinentScale;
    public int ContinentOctaves;
    public float ContinentPersistence;
    public float ContinentLacunarity;
    public float ContinentStrength;
    public float WarpScale;
    public int WarpOctaves;
    public float WarpPersistence;
    public float WarpLacunarity;
    public float WarpStrength;
    public float DetailScale;
    public int DetailOctaves;
    public float DetailPersistence;
    public float DetailLacunarity;
    public float DetailStrength;
    public float PlainUndulationStrength;
    public float MountainStart;
    public float MountainBlend;
    public float MountainChainScale;
    public int MountainChainOctaves;
    public float MountainChainPersistence;
    public float MountainChainLacunarity;
    public float MountainChainStrength;
    public float MountainRidgeSharpness;
    public float PlateauStrength;
    public float CliffStrength;
    public float CanyonStrength;
    public float CanyonScale;
    public float MoistureScale;
    public float TemperatureScale;
    public float SeaLevel;
    public float CoastBlend;
    public float ElevationStrength;
    public float OceanDepthStrength;
    public float3 SeedOffset;
}

public struct PlanetColorJobSettings
{
    public float4 DeepOceanColor;
    public float4 ShallowOceanColor;
    public float4 BeachColor;
    public float4 LowlandColor;
    public float4 DryLowlandColor;
    public float4 WetLowlandColor;
    public float4 PlateauColor;
    public float4 CliffColor;
    public float4 CanyonColor;
    public float4 MountainColor;
    public float4 SnowColor;
}

[BurstCompile(FloatPrecision.Standard, FloatMode.Default, CompileSynchronously = true)]
public struct GenerateTerrainVerticesJob : IJobParallelFor
{
    public int Resolution;
    public float Radius;
    public float3 FaceNormal;
    public float2 UvMin;
    public float2 UvMax;
    public PlanetNoiseJobSettings NoiseSettings;
    public PlanetColorJobSettings ColorSettings;
    [NativeDisableContainerSafetyRestriction]
    public NativeArray<PlanetVertex> Vertices;

    public void Execute(int index)
    {
        int vertexStride = Resolution + 1;
        int x = index % vertexStride;
        int y = index / vertexStride;

        float2 percent = new float2(x, y) / Resolution;
        float2 faceUv = math.lerp(UvMin, UvMax, percent);
        float3 axisA = new float3(FaceNormal.y, FaceNormal.z, FaceNormal.x);
        float3 axisB = math.cross(FaceNormal, axisA);

        float3 pointOnCube = FaceNormal
            + (faceUv.x - 0.5f) * 2f * axisA
            + (faceUv.y - 0.5f) * 2f * axisB;

        float3 sphereDirection = math.normalize(pointOnCube);
        TerrainSample sample = TerrainJobEvaluator.Evaluate(sphereDirection, NoiseSettings);

        Vertices[index] = new PlanetVertex
        {
            Position = sphereDirection * (Radius + sample.Elevation),
            Normal = float3.zero,
            UV = faceUv,
            Color = TerrainJobEvaluator.EvaluateTerrainColor(sample, ColorSettings)
        };
    }
}

[BurstCompile(FloatPrecision.Standard, FloatMode.Default, CompileSynchronously = true)]
public struct GenerateTerrainIndicesJob : IJobParallelFor
{
    public int Resolution;
    [NativeDisableParallelForRestriction, NativeDisableContainerSafetyRestriction]
    public NativeArray<int> Indices;

    public void Execute(int quadIndex)
    {
        int vertexStride = Resolution + 1;
        int x = quadIndex % Resolution;
        int y = quadIndex / Resolution;
        int vertexIndex = x + y * vertexStride;
        int triangleIndex = quadIndex * 6;

        int a = vertexIndex;
        int b = vertexIndex + vertexStride;
        int c = vertexIndex + 1;
        int d = vertexIndex + vertexStride + 1;

        Indices[triangleIndex] = a;
        Indices[triangleIndex + 1] = d;
        Indices[triangleIndex + 2] = b;
        Indices[triangleIndex + 3] = a;
        Indices[triangleIndex + 4] = c;
        Indices[triangleIndex + 5] = d;
    }
}

[BurstCompile(FloatPrecision.Standard, FloatMode.Default, CompileSynchronously = true)]
public struct RecalculateTerrainNormalsJob : IJob
{
    [NativeDisableContainerSafetyRestriction]
    public NativeArray<PlanetVertex> Vertices;
    [ReadOnly, NativeDisableContainerSafetyRestriction]
    public NativeArray<int> Indices;

    public void Execute()
    {
        for (int i = 0; i < Vertices.Length; i++)
        {
            PlanetVertex vertex = Vertices[i];
            vertex.Normal = float3.zero;
            Vertices[i] = vertex;
        }

        for (int i = 0; i < Indices.Length; i += 3)
        {
            int a = Indices[i];
            int b = Indices[i + 1];
            int c = Indices[i + 2];

            float3 normal = math.cross(Vertices[b].Position - Vertices[a].Position, Vertices[c].Position - Vertices[a].Position);
            float3 outward = math.normalize(Vertices[a].Position + Vertices[b].Position + Vertices[c].Position);

            if (math.dot(normal, outward) < 0f)
                normal = -normal;

            AddNormal(a, normal);
            AddNormal(b, normal);
            AddNormal(c, normal);
        }

        for (int i = 0; i < Vertices.Length; i++)
        {
            PlanetVertex vertex = Vertices[i];
            vertex.Normal = math.lengthsq(vertex.Normal) <= 0.000001f
                ? math.normalize(vertex.Position)
                : math.normalize(vertex.Normal);
            Vertices[i] = vertex;
        }
    }

    private void AddNormal(int index, float3 normal)
    {
        PlanetVertex vertex = Vertices[index];
        vertex.Normal += normal;
        Vertices[index] = vertex;
    }
}

[BurstCompile(FloatPrecision.Standard, FloatMode.Default, CompileSynchronously = true)]
public struct GenerateWaterVerticesJob : IJobParallelFor
{
    public int Resolution;
    public float Radius;
    [ReadOnly]
    public NativeArray<float3> FaceNormals;
    [NativeDisableContainerSafetyRestriction]
    public NativeArray<PlanetVertex> Vertices;

    public void Execute(int index)
    {
        int vertexStride = Resolution + 1;
        int verticesPerFace = vertexStride * vertexStride;
        int faceIndex = index / verticesPerFace;
        int localVertexIndex = index - faceIndex * verticesPerFace;
        int x = localVertexIndex % vertexStride;
        int y = localVertexIndex / vertexStride;
        float3 faceNormal = FaceNormals[faceIndex];

        float2 percent = new float2(x, y) / Resolution;
        float3 axisA = new float3(faceNormal.y, faceNormal.z, faceNormal.x);
        float3 axisB = math.cross(faceNormal, axisA);
        float3 pointOnCube = faceNormal
            + (percent.x - 0.5f) * 2f * axisA
            + (percent.y - 0.5f) * 2f * axisB;

        float3 sphereDirection = math.normalize(pointOnCube);

        Vertices[index] = new PlanetVertex
        {
            Position = sphereDirection * Radius,
            Normal = sphereDirection,
            UV = percent,
            Color = new float4(1f, 1f, 1f, 1f)
        };
    }
}

[BurstCompile(FloatPrecision.Standard, FloatMode.Default, CompileSynchronously = true)]
public struct GenerateWaterIndicesJob : IJobParallelFor
{
    public int Resolution;
    [NativeDisableParallelForRestriction, NativeDisableContainerSafetyRestriction]
    public NativeArray<int> Indices;

    public void Execute(int quadIndex)
    {
        int vertexStride = Resolution + 1;
        int verticesPerFace = vertexStride * vertexStride;
        int quadsPerFace = Resolution * Resolution;
        int faceIndex = quadIndex / quadsPerFace;
        int localQuadIndex = quadIndex - faceIndex * quadsPerFace;
        int x = localQuadIndex % Resolution;
        int y = localQuadIndex / Resolution;
        int vertexOffset = faceIndex * verticesPerFace;
        int localVertexIndex = x + y * vertexStride;
        int triangleIndex = quadIndex * 6;

        int a = vertexOffset + localVertexIndex;
        int b = vertexOffset + localVertexIndex + vertexStride;
        int c = vertexOffset + localVertexIndex + 1;
        int d = vertexOffset + localVertexIndex + vertexStride + 1;

        Indices[triangleIndex] = a;
        Indices[triangleIndex + 1] = d;
        Indices[triangleIndex + 2] = b;
        Indices[triangleIndex + 3] = a;
        Indices[triangleIndex + 4] = c;
        Indices[triangleIndex + 5] = d;
    }
}

public static class PlanetMeshVertexLayout
{
    public static readonly VertexAttributeDescriptor[] Descriptors =
    {
        new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
        new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
        new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2)
    };
}

public static class TerrainJobEvaluator
{
    private const int OceanBiomeId = 0;
    private const int BeachBiomeId = 1;
    private const int WetPlainsBiomeId = 2;
    private const int PlateauBiomeId = 3;
    private const int CanyonBiomeId = 4;
    private const int MountainBiomeId = 5;
    private const int SnowBiomeId = 6;
    private const int DryPlainsBiomeId = 7;

    public static TerrainSample Evaluate(float3 sphereDirection, PlanetNoiseJobSettings settings)
    {
        float3 warpedDirection = WarpDirection(sphereDirection, settings);

        float continents = FractalNoise01(
            warpedDirection,
            settings.ContinentScale,
            settings.ContinentOctaves,
            settings.ContinentPersistence,
            settings.ContinentLacunarity,
            new float3(0f, 0f, 0f),
            settings);

        continents = math.saturate((continents - 0.5f) * settings.ContinentStrength + 0.5f);
        float coastMask = Smooth01(settings.SeaLevel, settings.SeaLevel + settings.CoastBlend, continents);
        float baseLandHeight01 = math.saturate((continents - settings.SeaLevel) / (1f - settings.SeaLevel));
        float mountainEnd = math.max(settings.MountainStart + 0.001f, math.saturate(settings.MountainStart + settings.MountainBlend));
        float highlandMask = Smooth01(settings.MountainStart, mountainEnd, baseLandHeight01);

        float detail = FractalNoise01(
            warpedDirection,
            settings.DetailScale,
            settings.DetailOctaves,
            settings.DetailPersistence,
            settings.DetailLacunarity,
            new float3(19.37f, 73.11f, 31.89f),
            settings);

        float centeredDetail = detail * 2f - 1f;
        float mountainMass = FractalNoise01(
            warpedDirection,
            settings.MountainChainScale * 0.42f,
            math.min(4, settings.MountainChainOctaves),
            0.46f,
            1.85f,
            new float3(81.2f, 203.6f, 47.9f),
            settings);

        float mountainRidges = RidgedNoise01(
            warpedDirection,
            settings.MountainChainScale * 0.5f,
            math.min(2, settings.MountainChainOctaves),
            math.min(settings.MountainChainPersistence, 0.35f),
            math.min(settings.MountainChainLacunarity, 1.75f),
            new float3(101.5f, 17.3f, 211.9f),
            settings);

        float broadMountains = math.saturate(mountainMass * 0.9f + mountainRidges * 0.1f);
        float mountainMask = Smooth01(0.44f, 0.76f, broadMountains)
            * Smooth01(settings.MountainStart, mountainEnd, baseLandHeight01)
            * coastMask;

        mountainMask = math.saturate(math.max(mountainMask, highlandMask * Smooth01(0.48f, 0.82f, broadMountains) * 0.35f));

        float mountainExponent = math.lerp(1.15f, 1.75f, math.saturate((settings.MountainRidgeSharpness - 0.5f) / 7.5f));
        float mountains = math.pow(Smooth01(0.42f, 1f, broadMountains), mountainExponent)
            * settings.MountainChainStrength
            * mountainMask;

        float plateauNoise = FractalNoise01(
            warpedDirection,
            settings.MountainChainScale * 0.72f,
            3,
            0.48f,
            2.05f,
            new float3(317.7f, 43.2f, 89.4f),
            settings);

        float plateauMask = Smooth01(0.58f, 0.84f, plateauNoise)
            * Smooth01(0.25f, 0.78f, baseLandHeight01)
            * (1f - mountainMask * 0.65f)
            * coastMask;

        float plateauLift = Smooth01(0.54f, 0.9f, plateauNoise) * settings.PlateauStrength * 0.28f;

        float canyonLines = RidgedNoise01(
            warpedDirection,
            settings.CanyonScale,
            4,
            0.5f,
            2.2f,
            new float3(503.8f, 281.6f, 13.4f),
            settings);

        float canyonMask = Smooth01(0.76f, 0.94f, canyonLines)
            * Smooth01(0.18f, 0.72f, baseLandHeight01)
            * (1f - mountainMask * 0.75f)
            * coastMask;

        float plainMask = coastMask
            * (1f - math.saturate(mountainMask + plateauMask * 0.7f + canyonMask * 0.5f));

        float plainUndulation = centeredDetail
            * settings.PlainUndulationStrength
            * plainMask
            * 0.35f;

        float cliffMask = math.saturate(
            plateauMask * Smooth01(0.52f, 0.88f, plateauNoise) * settings.CliffStrength * 0.28f
            + mountainMask * 0.18f
            + canyonMask * 0.22f);

        float smoothBaseLand = Smooth01(0f, 1f, baseLandHeight01);
        float playableLowlands = smoothBaseLand * 0.18f + math.pow(smoothBaseLand, 2.35f) * 0.08f;

        float landShape = playableLowlands
            + plainUndulation
            + centeredDetail * settings.DetailStrength * plainMask * 0.05f
            + mountains
            + plateauLift * plateauMask * 0.35f
            - canyonMask * settings.CanyonStrength * 0.18f;

        float landHeight01 = math.saturate(landShape);
        bool isLand = continents >= settings.SeaLevel;
        float height01 = isLand ? math.lerp(settings.SeaLevel, 1f, landHeight01) : continents;
        float coast01 = math.saturate((height01 - (settings.SeaLevel - settings.CoastBlend)) / (settings.CoastBlend * 2f));

        float elevation = isLand
            ? landHeight01 * settings.ElevationStrength
            : -math.saturate((height01 - settings.SeaLevel) / -settings.SeaLevel) * settings.OceanDepthStrength;

        float moisture01 = FractalNoise01(
            warpedDirection,
            settings.MoistureScale,
            4,
            0.52f,
            2f,
            new float3(719.2f, 151.8f, 607.4f),
            settings);

        float temperatureNoise = FractalNoise01(
            warpedDirection,
            settings.TemperatureScale,
            3,
            0.5f,
            2f,
            new float3(53.5f, 941.3f, 409.1f),
            settings);

        float latitudeWarmth = 1f - math.abs(sphereDirection.y);
        float temperature01 = math.saturate(latitudeWarmth * 1.18f + (temperatureNoise - 0.5f) * 0.32f - landHeight01 * 0.22f);
        float slope01 = math.saturate(cliffMask + mountainMask * 0.55f + canyonMask * 0.35f);
        int biomeId = DetermineBiomeId(isLand, landHeight01, mountainMask, plateauMask, canyonMask, moisture01, temperature01);

        return new TerrainSample
        {
            RawHeight01 = height01,
            LandHeight01 = landHeight01,
            Elevation = elevation,
            IsLand = isLand,
            Coast01 = coast01,
            Continent01 = continents,
            MountainMask = mountainMask,
            PlainMask = plainMask,
            PlateauMask = plateauMask,
            CliffMask = cliffMask,
            CanyonMask = canyonMask,
            Moisture01 = moisture01,
            Temperature01 = temperature01,
            Slope01 = slope01,
            BiomeId = biomeId
        };
    }

    public static float4 EvaluateTerrainColor(TerrainSample sample, PlanetColorJobSettings settings)
    {
        if (!sample.IsLand)
            return Lerp(settings.DeepOceanColor, settings.ShallowOceanColor, sample.Coast01);

        float beachMask = 1f - Smooth01(0.003f, 0.028f, sample.LandHeight01);
        float warmDryMask = sample.Temperature01 * (1f - sample.Moisture01);
        float4 lowland = Lerp(settings.DryLowlandColor, settings.WetLowlandColor, sample.Moisture01);
        lowland = Lerp(lowland, settings.LowlandColor, sample.PlainMask * 0.62f);
        lowland = Lerp(lowland, settings.DryLowlandColor, warmDryMask * 0.18f);

        float4 color = Lerp(settings.BeachColor, lowland, 1f - beachMask);
        color = Lerp(color, settings.PlateauColor, sample.PlateauMask * 0.75f);
        color = Lerp(color, settings.CanyonColor, sample.CanyonMask * 0.85f);
        color = Lerp(color, settings.CliffColor, sample.CliffMask * 0.9f);
        color = Lerp(color, settings.MountainColor, sample.MountainMask * 0.85f);

        float snowMask = Smooth01(0.72f, 0.92f, sample.LandHeight01)
            * (1f - Smooth01(0.2f, 0.62f, sample.Temperature01));

        return Lerp(color, settings.SnowColor, snowMask);
    }

    private static int DetermineBiomeId(bool isLand, float landHeight01, float mountainMask, float plateauMask, float canyonMask, float moisture01, float temperature01)
    {
        if (!isLand)
            return OceanBiomeId;

        if (landHeight01 < 0.05f)
            return BeachBiomeId;

        if (landHeight01 > 0.78f && temperature01 < 0.48f)
            return SnowBiomeId;

        if (mountainMask > 0.48f)
            return MountainBiomeId;

        if (canyonMask > 0.5f)
            return CanyonBiomeId;

        if (plateauMask > 0.45f)
            return PlateauBiomeId;

        return moisture01 > 0.52f && temperature01 > 0.32f ? WetPlainsBiomeId : DryPlainsBiomeId;
    }

    private static float3 WarpDirection(float3 direction, PlanetNoiseJobSettings settings)
    {
        if (settings.WarpStrength <= 0f)
            return direction;

        float3 warp = new float3(
            FractalNoise01(direction, settings.WarpScale, settings.WarpOctaves, settings.WarpPersistence, settings.WarpLacunarity, new float3(23.1f, 11.7f, 97.4f), settings) * 2f - 1f,
            FractalNoise01(direction, settings.WarpScale, settings.WarpOctaves, settings.WarpPersistence, settings.WarpLacunarity, new float3(149.9f, 283.2f, 37.5f), settings) * 2f - 1f,
            FractalNoise01(direction, settings.WarpScale, settings.WarpOctaves, settings.WarpPersistence, settings.WarpLacunarity, new float3(401.4f, 67.6f, 191.8f), settings) * 2f - 1f);

        return math.normalize(direction + warp * settings.WarpStrength);
    }

    private static float RidgedNoise01(float3 direction, float scale, int octaves, float persistence, float lacunarity, float3 offset, PlanetNoiseJobSettings settings)
    {
        float amplitude = 1f;
        float frequency = 1f;
        float value = 0f;
        float amplitudeSum = 0f;
        int octaveCount = math.max(1, octaves);

        for (int i = 0; i < octaveCount; i++)
        {
            float3 samplePoint = direction * scale * frequency + settings.SeedOffset + offset;
            float ridge = 1f - math.abs(noise.snoise(samplePoint));
            value += ridge * amplitude;
            amplitudeSum += amplitude;
            amplitude *= persistence;
            frequency *= lacunarity;
        }

        if (amplitudeSum <= 0f)
            return 0f;

        return math.saturate(value / amplitudeSum);
    }

    private static float FractalNoise01(float3 direction, float scale, int octaves, float persistence, float lacunarity, float3 offset, PlanetNoiseJobSettings settings)
    {
        float amplitude = 1f;
        float frequency = 1f;
        float value = 0f;
        float amplitudeSum = 0f;
        int octaveCount = math.max(1, octaves);

        for (int i = 0; i < octaveCount; i++)
        {
            float3 samplePoint = direction * scale * frequency + settings.SeedOffset + offset;
            value += noise.snoise(samplePoint) * amplitude;
            amplitudeSum += amplitude;
            amplitude *= persistence;
            frequency *= lacunarity;
        }

        if (amplitudeSum <= 0f)
            return 0.5f;

        value /= amplitudeSum;
        return value * 0.5f + 0.5f;
    }

    private static float Smooth01(float from, float to, float value)
    {
        if (math.abs(from - to) <= 0.000001f)
            return value >= to ? 1f : 0f;

        float t = math.saturate((value - from) / (to - from));
        return t * t * (3f - 2f * t);
    }

    private static float4 Lerp(float4 from, float4 to, float value)
    {
        return math.lerp(from, to, math.saturate(value));
    }
}
