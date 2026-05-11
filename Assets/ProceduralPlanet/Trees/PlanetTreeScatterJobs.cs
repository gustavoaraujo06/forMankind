using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

[StructLayout(LayoutKind.Sequential)]
public struct TreeScatterProfileData
{
    public float MaxSlope;
    public float SuitabilityBlend;
    public float2 LandHeightRange;
    public float2 MoistureRange;
    public float2 TemperatureRange;
    public float2 PlainMaskRange;
    public float2 MountainMaskRange;
    public float2 PlateauMaskRange;
    public float2 CanyonMaskRange;
    public float ForestNoiseScale;
    public float ForestNoiseThreshold;
    public float ForestNoiseBlend;
    public float DensityPerSquareMeter;
    public float2 ScaleRange;
    public float MinimumSpacing;
    public int VariantCount;
    public float4 LeafColorMin;
    public float4 LeafColorMax;
    public float4 TrunkColor;
}

[StructLayout(LayoutKind.Sequential)]
public struct TreeScatterCandidate
{
    public int Valid;
    public int FaceIndex;
    public int DefinitionIndex;
    public int VariantIndex;
    public float3 LocalPosition;
    public float3 LocalUp;
    public float YawDegrees;
    public float Scale;
    public float4 GroundColor;
    public float4 LeafColor;
    public float4 TrunkColor;
}

[BurstCompile(FloatPrecision.Standard, FloatMode.Default, CompileSynchronously = true)]
public struct ScatterCandidatesJob : IJobParallelFor
{
    public int PatchStartIndex;
    public int PatchResolution;
    public int MaxCandidatesPerPatch;
    public float TotalDensity;
    public float SurfaceOffset;
    public uint PlanetSeed;
    public PlanetNoiseJobSettings Noise;

    [ReadOnly] public NativeArray<int> FaceVertexOffsets;
    [ReadOnly] public NativeArray<int> FaceStrides;
    [ReadOnly] public NativeArray<float3> FaceVertices;
    [ReadOnly] public NativeArray<float3> FaceNormals;
    [ReadOnly] public NativeArray<float4> FaceColors;
    [ReadOnly] public NativeArray<TreeScatterProfileData> Profiles;

    [NativeDisableParallelForRestriction, WriteOnly]
    public NativeArray<TreeScatterCandidate> Candidates;

    public void Execute(int patchIndex)
    {
        int globalPatchIndex = PatchStartIndex + patchIndex;
        int patchesPerFace = PatchResolution * PatchResolution;
        int faceIndex = globalPatchIndex / patchesPerFace;
        int local = globalPatchIndex - faceIndex * patchesPerFace;
        int patchX = local % PatchResolution;
        int patchY = local / PatchResolution;

        int slotBase = patchIndex * MaxCandidatesPerPatch;
        for (int s = 0; s < MaxCandidatesPerPatch; s++)
            Candidates[slotBase + s] = default;

        int stride = FaceStrides[faceIndex];
        if (stride <= 1)
            return;

        int vertexOffset = FaceVertexOffsets[faceIndex];
        int resolution = stride - 1;

        float invPatch = 1f / PatchResolution;
        float2 uv00 = new float2(patchX * invPatch, patchY * invPatch);
        float2 uv11 = new float2((patchX + 1) * invPatch, (patchY + 1) * invPatch);

        SampleFaceSurface(vertexOffset, stride, resolution, uv00, out float3 p00, out float3 n00, out float4 c00);
        SampleFaceSurface(vertexOffset, stride, resolution, new float2(uv11.x, uv00.y), out float3 p10, out float3 n10, out float4 c10);
        SampleFaceSurface(vertexOffset, stride, resolution, new float2(uv00.x, uv11.y), out float3 p01, out float3 n01, out float4 c01);
        SampleFaceSurface(vertexOffset, stride, resolution, uv11, out float3 p11, out float3 n11, out float4 c11);

        float area = math.length(math.cross(p10 - p00, p11 - p00)) * 0.5f
            + math.length(math.cross(p11 - p00, p01 - p00)) * 0.5f;
        if (area <= 0f)
            return;

        uint patchSeed = CreatePatchSeed(PlanetSeed, faceIndex, patchX, patchY);
        float expectedCandidates = area * TotalDensity;
        int candidateCount = (int)math.floor(expectedCandidates);
        if (Hash01(patchSeed ^ 0xA24BAED5u) < expectedCandidates - candidateCount)
            candidateCount++;
        if (candidateCount > MaxCandidatesPerPatch)
            candidateCount = MaxCandidatesPerPatch;
        if (candidateCount <= 0)
            return;

        int profileCount = Profiles.Length;

        for (int candidateIndex = 0; candidateIndex < candidateCount; candidateIndex++)
        {
            uint candidateSeed = Hash(patchSeed ^ (uint)(candidateIndex + 1) * 0x9E3779B9u);
            float2 uv = new float2(
                math.lerp(uv00.x, uv11.x, Hash01(candidateSeed ^ 0x85EBCA6Bu)),
                math.lerp(uv00.y, uv11.y, Hash01(candidateSeed ^ 0xC2B2AE35u)));

            SampleFaceSurface(vertexOffset, stride, resolution, uv, out float3 position, out float3 normal, out float4 color);
            float3 sphereDirection = NormalizeOrFallback(position, normal);
            TerrainSample terrainSample = TerrainJobEvaluator.Evaluate(sphereDirection, Noise);

            float3 normalDir = NormalizeOrFallback(normal, sphereDirection);
            float meshSlope = 1f - math.saturate(math.dot(normalDir, sphereDirection));

            float totalWeight = 0f;
            for (int p = 0; p < profileCount; p++)
            {
                float suitability = EvaluateSuitability(Profiles[p], terrainSample, sphereDirection, meshSlope);
                float weight = math.max(0f, Profiles[p].DensityPerSquareMeter) * suitability;
                totalWeight += weight;
            }

            if (totalWeight <= 0f)
            {
                Candidates[slotBase + candidateIndex] = new TreeScatterCandidate { Valid = 2 };
                continue;
            }

            float selection = Hash01(candidateSeed ^ 0x68E31DA4u) * totalWeight;
            float accumulated = 0f;
            int definitionIndex = profileCount - 1;
            for (int p = 0; p < profileCount; p++)
            {
                float suitability = EvaluateSuitability(Profiles[p], terrainSample, sphereDirection, meshSlope);
                float weight = math.max(0f, Profiles[p].DensityPerSquareMeter) * suitability;
                accumulated += weight;
                if (selection <= accumulated)
                {
                    definitionIndex = p;
                    break;
                }
            }

            TreeScatterProfileData profile = Profiles[definitionIndex];
            float scale = math.lerp(profile.ScaleRange.x, profile.ScaleRange.y, Hash01(candidateSeed ^ 0xD6E8FEB9u));
            float yawDegrees = Hash01(candidateSeed ^ 0x27D4EB2Fu) * 360f;
            float3 localUp = NormalizeOrFallback(position, normal);
            float3 localPosition = position + localUp * math.max(0f, SurfaceOffset);
            int variantIndex = profile.VariantCount > 0
                ? (int)(Hash(candidateSeed ^ 0x517CC1B7u) % (uint)profile.VariantCount)
                : 0;

            float t = Hash01(candidateSeed ^ 0xB5297A4Du);
            float4 leafColor = math.lerp(profile.LeafColorMin, profile.LeafColorMax, t);

            Candidates[slotBase + candidateIndex] = new TreeScatterCandidate
            {
                Valid = 1,
                FaceIndex = faceIndex,
                DefinitionIndex = definitionIndex,
                VariantIndex = variantIndex,
                LocalPosition = localPosition,
                LocalUp = localUp,
                YawDegrees = yawDegrees,
                Scale = scale,
                GroundColor = color,
                LeafColor = leafColor,
                TrunkColor = profile.TrunkColor
            };
        }
    }

    private void SampleFaceSurface(int vertexOffset, int stride, int resolution, float2 uv, out float3 position, out float3 normal, out float4 color)
    {
        float scaledX = math.saturate(uv.x) * resolution;
        float scaledY = math.saturate(uv.y) * resolution;
        int x0 = math.clamp((int)math.floor(scaledX), 0, resolution);
        int y0 = math.clamp((int)math.floor(scaledY), 0, resolution);
        int x1 = math.min(x0 + 1, resolution);
        int y1 = math.min(y0 + 1, resolution);
        float tx = scaledX - x0;
        float ty = scaledY - y0;

        int i00 = vertexOffset + x0 + y0 * stride;
        int i10 = vertexOffset + x1 + y0 * stride;
        int i01 = vertexOffset + x0 + y1 * stride;
        int i11 = vertexOffset + x1 + y1 * stride;

        float3 p = Bilerp(FaceVertices[i00], FaceVertices[i10], FaceVertices[i01], FaceVertices[i11], tx, ty);
        float3 n = Bilerp(FaceNormals[i00], FaceNormals[i10], FaceNormals[i01], FaceNormals[i11], tx, ty);
        float4 c = Bilerp(FaceColors[i00], FaceColors[i10], FaceColors[i01], FaceColors[i11], tx, ty);

        position = p;
        normal = NormalizeOrFallback(n, NormalizeOrFallback(p, new float3(0f, 1f, 0f)));
        color = c;
    }

    private static float EvaluateSuitability(TreeScatterProfileData profile, TerrainSample terrainSample, float3 sphereDirection, float meshSlope)
    {
        if (!terrainSample.IsLand)
            return 0f;

        if (meshSlope > profile.MaxSlope)
            return 0f;

        float blend = math.max(0.001f, profile.SuitabilityBlend);
        float suitability = 1f;
        suitability *= RangeMask(terrainSample.LandHeight01, profile.LandHeightRange, blend);
        suitability *= RangeMask(terrainSample.Moisture01, profile.MoistureRange, blend);
        suitability *= RangeMask(terrainSample.Temperature01, profile.TemperatureRange, blend);
        suitability *= RangeMask(terrainSample.PlainMask, profile.PlainMaskRange, blend);
        suitability *= RangeMask(terrainSample.MountainMask, profile.MountainMaskRange, blend);
        suitability *= RangeMask(terrainSample.PlateauMask, profile.PlateauMaskRange, blend);
        suitability *= RangeMask(terrainSample.CanyonMask, profile.CanyonMaskRange, blend);
        suitability *= 1f - SmoothStep01(math.max(0f, profile.MaxSlope - blend), profile.MaxSlope, meshSlope);

        float forestNoise = noise.snoise(sphereDirection * profile.ForestNoiseScale + new float3(19.37f, 73.11f, 31.89f));
        forestNoise = forestNoise * 0.5f + 0.5f;
        suitability *= SmoothStep01(profile.ForestNoiseThreshold, profile.ForestNoiseThreshold + profile.ForestNoiseBlend, forestNoise);

        return math.saturate(suitability);
    }

    private static float RangeMask(float value, float2 range, float blend)
    {
        if (value < range.x || value > range.y)
            return 0f;

        float low = range.x <= 0f
            ? 1f
            : SmoothStep01(range.x, math.min(range.y, range.x + blend), value);
        float high = range.y >= 1f
            ? 1f
            : 1f - SmoothStep01(math.max(range.x, range.y - blend), range.y, value);
        return math.saturate(low * high);
    }

    private static float SmoothStep01(float from, float to, float value)
    {
        if (math.abs(from - to) <= 0.000001f)
            return value >= to ? 1f : 0f;

        float t = math.saturate((value - from) / (to - from));
        return t * t * (3f - 2f * t);
    }

    private static float3 NormalizeOrFallback(float3 value, float3 fallback)
    {
        float lenSq = math.dot(value, value);
        if (lenSq > 0.000001f)
            return value * math.rsqrt(lenSq);

        float fallbackLenSq = math.dot(fallback, fallback);
        return fallbackLenSq > 0.000001f ? fallback * math.rsqrt(fallbackLenSq) : new float3(0f, 1f, 0f);
    }

    private static float3 Bilerp(float3 p00, float3 p10, float3 p01, float3 p11, float tx, float ty)
    {
        return math.lerp(math.lerp(p00, p10, tx), math.lerp(p01, p11, tx), ty);
    }

    private static float4 Bilerp(float4 c00, float4 c10, float4 c01, float4 c11, float tx, float ty)
    {
        return math.lerp(math.lerp(c00, c10, tx), math.lerp(c01, c11, tx), ty);
    }

    private static uint CreatePatchSeed(uint planetSeed, int faceIndex, int x, int y)
    {
        uint seed = (planetSeed + 1u) * 0xD1B54A32u;
        seed ^= (uint)(faceIndex + 1) * 0x9E3779B9u;
        seed ^= (uint)(x + 1) * 0x85EBCA6Bu;
        seed ^= (uint)(y + 1) * 0xC2B2AE35u;
        return Hash(seed);
    }

    private static uint Hash(uint value)
    {
        value ^= value >> 16;
        value *= 0x7FEB352Du;
        value ^= value >> 15;
        value *= 0x846CA68Bu;
        value ^= value >> 16;
        return value;
    }

    private static float Hash01(uint value)
    {
        return (Hash(value) & 0x00FFFFFFu) / 16777216f;
    }
}
