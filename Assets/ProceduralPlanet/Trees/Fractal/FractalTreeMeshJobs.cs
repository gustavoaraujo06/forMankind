using System;
using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

[StructLayout(LayoutKind.Sequential)]
public struct FractalTreeVertex
{
    public float3 position;
    public float3 normal;
    public float4 tangent;
    public float4 color;
    public float2 uv0;
    public float4 uv1;
}

public static class FractalTreeVertexLayout
{
    public const int VertexSize = 80;

    public static VertexAttributeDescriptor[] CreateDescriptors()
    {
        return new[]
        {
            new VertexAttributeDescriptor(VertexAttribute.Position,  VertexAttributeFormat.Float32, 3, 0),
            new VertexAttributeDescriptor(VertexAttribute.Normal,    VertexAttributeFormat.Float32, 3, 0),
            new VertexAttributeDescriptor(VertexAttribute.Tangent,   VertexAttributeFormat.Float32, 4, 0),
            new VertexAttributeDescriptor(VertexAttribute.Color,     VertexAttributeFormat.Float32, 4, 0),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2, 0),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4, 0)
        };
    }
}

public enum FractalTreeMeshLodKind
{
    Detail = 0,
    DetailReduced = 1,
    Coarse = 2,
    Billboard = 3,
    ShadowProxy = 4
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalLodParamsBurst
{
    public FractalTreeMeshLodKind kind;
    public float radialMultiplier;
    public int ringStride;
    public int depthCutoff;
    public float foliageMultiplier;
    public byte enableBark;
    public byte enableFoliage;
    public byte enableCaps;
    public byte enableFoliageProxy;
    public byte proxyReplacesFoliage;

    public static FractalLodParamsBurst Detail(int maxDepth)
    {
        return new FractalLodParamsBurst
        {
            kind = FractalTreeMeshLodKind.Detail,
            radialMultiplier = 1f,
            ringStride = 1,
            depthCutoff = math.max(0, maxDepth),
            foliageMultiplier = 1f,
            enableBark = 1,
            enableFoliage = 1,
            enableCaps = 1,
            enableFoliageProxy = 0,
            proxyReplacesFoliage = 0
        };
    }

    public static FractalLodParamsBurst DetailReduced(int maxDepth)
    {
        return new FractalLodParamsBurst
        {
            kind = FractalTreeMeshLodKind.DetailReduced,
            radialMultiplier = 0.6f,
            ringStride = 2,
            depthCutoff = math.max(0, maxDepth - 1),
            foliageMultiplier = 0.5f,
            enableBark = 1,
            enableFoliage = 1,
            enableCaps = 1,
            enableFoliageProxy = 1,
            proxyReplacesFoliage = 0
        };
    }

    public static FractalLodParamsBurst Coarse()
    {
        return new FractalLodParamsBurst
        {
            kind = FractalTreeMeshLodKind.Coarse,
            radialMultiplier = 0.4f,
            ringStride = 3,
            depthCutoff = 1,
            foliageMultiplier = 0f,
            enableBark = 1,
            enableFoliage = 0,
            enableCaps = 1,
            enableFoliageProxy = 1,
            proxyReplacesFoliage = 1
        };
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalSegmentOffsetBurst
{
    public int barkVertexOffset;
    public int barkVertexCount;
    public int barkIndexOffset;
    public int barkIndexCount;
    public int radialSegments;
    public int firstRingLocal;
    public int ringCountUsed;
    public int bottomCapVertexOffset;
    public int bottomCapIndexOffset;
    public int bottomCapRadialSegments;
    public byte hasBottomCap;
    public int topCapVertexOffset;
    public int topCapIndexOffset;
    public int topCapRadialSegments;
    public byte hasTopCap;
    public int pineVertexOffset;
    public int pineVertexCount;
    public int pineIndexOffset;
    public int pineIndexCount;
    public int pineRadialSegments;
    public int pineFirstShellLocal;
    public int pineShellRingCount;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalTerminalOffsetBurst
{
    public int vertexOffset;
    public int vertexCount;
    public int indexOffset;
    public int indexCount;
    public int cardCount;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalMeshLayoutBurst
{
    public int totalVertexCount;
    public int barkIndexCount;
    public int foliageIndexCount;
    public int foliageVertexOffset;
    public int foliageIndexOffset;
    public float3 boundsMin;
    public float3 boundsMax;
    public int proxyFoliageVertexOffset;
    public int proxyFoliageIndexOffset;
    public int proxyFoliageVertexCount;
    public int proxyFoliageIndexCount;
}

[BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
public struct MeasureMeshJob : IJobFor
{
    [ReadOnly] public FractalTreeBurstProfile profile;
    [ReadOnly] public NativeArray<FractalLodParamsBurst> lodParams;
    [ReadOnly] public int variantCount;
    [ReadOnly] public int lodCount;
    [ReadOnly] public NativeArray<UnsafeList<FractalTreeSegmentBurst>> segmentsPerVariant;
    [ReadOnly] public NativeArray<UnsafeList<FractalBranchRingBurst>> ringsPerVariant;
    [ReadOnly] public NativeArray<UnsafeList<FractalTerminalNodeBurst>> terminalsPerVariant;
    [ReadOnly] public NativeArray<FractalTreeBakeStatsBurst> statsPerVariant;
    [ReadOnly] public NativeArray<FractalTreeGenerationContextBurst> contextsPerVariant;
    [ReadOnly] public int leafMeshVertexCount;
    [ReadOnly] public int leafMeshIndexCount;

    [NativeDisableParallelForRestriction] public NativeArray<FractalSegmentOffsetBurst> segmentOffsetsFlat;
    [ReadOnly] public NativeArray<int> segmentOffsetStartPerMesh;
    [NativeDisableParallelForRestriction] public NativeArray<FractalTerminalOffsetBurst> terminalOffsetsFlat;
    [ReadOnly] public NativeArray<int> terminalOffsetStartPerMesh;
    [WriteOnly] public NativeArray<FractalMeshLayoutBurst> layoutPerMesh;

    public void Execute(int meshIndex)
    {
        int variantIndex = meshIndex / lodCount;
        int lodIndex = meshIndex % lodCount;

        FractalLodParamsBurst lod = lodParams[lodIndex];
        UnsafeList<FractalTreeSegmentBurst> segments = segmentsPerVariant[variantIndex];
        UnsafeList<FractalBranchRingBurst> rings = ringsPerVariant[variantIndex];
        UnsafeList<FractalTerminalNodeBurst> terminals = terminalsPerVariant[variantIndex];
        FractalTreeBakeStatsBurst stats = statsPerVariant[variantIndex];

        int segStart = segmentOffsetStartPerMesh[meshIndex];
        int termStart = terminalOffsetStartPerMesh[meshIndex];

        int vertexCursor = 0;
        int indexCursor = 0;
        int maxVertexBudget = math.max(1, profile.budget.maxMeshVertices);

        // ===== BARK =====
        for (int s = 0; s < segments.Length; s++)
        {
            FractalSegmentOffsetBurst offsets = default;
            FractalTreeSegmentBurst seg = segments[s];

            bool emit = lod.enableBark != 0
                        && seg.ringCount >= 2
                        && seg.depth <= lod.depthCutoff;

            if (!emit)
            {
                segmentOffsetsFlat[segStart + s] = offsets;
                continue;
            }

            int baseRadial = seg.depth == 0 ? profile.bark.trunkRadialSegments : profile.bark.branchRadialSegments;
            int radialSegments = math.max(3, (int)math.round(baseRadial * lod.radialMultiplier));
            int ringStride = lod.ringStride;
            int ringCountUsed = (seg.ringCount + ringStride - 1) / ringStride;
            if (ringCountUsed < 2)
            {
                segmentOffsetsFlat[segStart + s] = offsets;
                continue;
            }

            int verticesPerRing = radialSegments + 1;
            int barkVerts = ringCountUsed * verticesPerRing;
            int barkIdx = (ringCountUsed - 1) * radialSegments * 6;
            if (vertexCursor + barkVerts > maxVertexBudget)
            {
                segmentOffsetsFlat[segStart + s] = offsets;
                continue;
            }

            offsets.radialSegments = radialSegments;
            offsets.firstRingLocal = 0;
            offsets.ringCountUsed = ringCountUsed;
            offsets.barkVertexOffset = vertexCursor;
            offsets.barkVertexCount = barkVerts;
            offsets.barkIndexOffset = indexCursor;
            offsets.barkIndexCount = barkIdx;
            vertexCursor += barkVerts;
            indexCursor += barkIdx;

            // Bottom cap on root trunk segment
            if (lod.enableCaps != 0 && seg.depth == 0 && seg.parentSegmentIndex < 0)
            {
                int capVerts = 1 + verticesPerRing;
                int capIdx = radialSegments * 3;
                if (vertexCursor + capVerts <= maxVertexBudget)
                {
                    offsets.bottomCapVertexOffset = vertexCursor;
                    offsets.bottomCapIndexOffset = indexCursor;
                    offsets.bottomCapRadialSegments = radialSegments;
                    offsets.hasBottomCap = 1;
                    vertexCursor += capVerts;
                    indexCursor += capIdx;
                }
            }

            // Top cap on terminal segments
            if (lod.enableCaps != 0 && seg.hasChildren == 0)
            {
                int capVerts = 1 + verticesPerRing;
                int capIdx = radialSegments * 3;
                if (vertexCursor + capVerts <= maxVertexBudget)
                {
                    offsets.topCapVertexOffset = vertexCursor;
                    offsets.topCapIndexOffset = indexCursor;
                    offsets.topCapRadialSegments = radialSegments;
                    offsets.hasTopCap = 1;
                    vertexCursor += capVerts;
                    indexCursor += capIdx;
                }
            }

            segmentOffsetsFlat[segStart + s] = offsets;
        }

        int barkIndexCountTotal = indexCursor;
        int foliageVertexOffsetLocal = vertexCursor;
        int foliageIndexOffsetLocal = indexCursor;

        // ===== FOLIAGE =====
        if (lod.enableFoliage != 0 && lod.proxyReplacesFoliage == 0)
        {
            switch (profile.foliage.mode)
            {
                case FractalTreeFoliageMode.TerminalClusterCanopy:
                {
                    bool useLeafMesh = profile.hasLeafMesh != 0 && leafMeshVertexCount > 0 && leafMeshIndexCount > 0;
                    int vertsPerCard = useLeafMesh ? leafMeshVertexCount : 4;
                    int idxPerCard = useLeafMesh ? leafMeshIndexCount : 6;

                    FractalTreeGenerationContextBurst measureCtx = contextsPerVariant[variantIndex];
                    for (int t = 0; t < terminals.Length; t++)
                    {
                        FractalTerminalNodeBurst terminal = terminals[t];
                        FractalTerminalOffsetBurst tOff = default;
                        FractalTreeBurstRandom rng = new FractalTreeBurstRandom(
                            FractalTreeBurstMath.Hash(measureCtx.seed, (uint)t, 0x1EAFu));
                        rng.Range(profile.foliage.clusters.radiusRange.x, profile.foliage.clusters.radiusRange.y);
                        int baseCardCount = rng.RangeInt(profile.foliage.clusters.cardsPerTerminal.x, profile.foliage.clusters.cardsPerTerminal.y);
                        int scaledCardCount = math.max(0, (int)math.round(baseCardCount * lod.foliageMultiplier));
                        int remainingCardsByBudget = math.max(0, (maxVertexBudget - vertexCursor) / math.max(1, vertsPerCard));
                        scaledCardCount = math.min(scaledCardCount, remainingCardsByBudget);
                        if (scaledCardCount <= 0)
                        {
                            terminalOffsetsFlat[termStart + t] = tOff;
                            continue;
                        }

                        tOff.cardCount = scaledCardCount;
                        tOff.vertexOffset = vertexCursor;
                        tOff.vertexCount = scaledCardCount * vertsPerCard;
                        tOff.indexOffset = indexCursor;
                        tOff.indexCount = scaledCardCount * idxPerCard;
                        vertexCursor += tOff.vertexCount;
                        indexCursor += tOff.indexCount;
                        terminalOffsetsFlat[termStart + t] = tOff;
                    }
                    break;
                }
                case FractalTreeFoliageMode.PineShellAlongBranches:
                {
                    int radialSegments = math.max(4, (int)math.round(profile.foliage.pineShell.radialSegments * lod.radialMultiplier));
                    int ringStride = radialSegments + 1;

                    for (int s = 0; s < segments.Length; s++)
                    {
                        FractalSegmentOffsetBurst offsets = segmentOffsetsFlat[segStart + s];
                        FractalTreeSegmentBurst seg = segments[s];
                        if (seg.ringCount < 2 || seg.depth > lod.depthCutoff)
                        {
                            segmentOffsetsFlat[segStart + s] = offsets;
                            continue;
                        }

                        int firstShell = -1;
                        int shellRingCount = 0;
                        for (int r = 0; r < seg.ringCount; r++)
                        {
                            FractalBranchRingBurst ring = rings[seg.firstRingIndex + r];
                            float coverage = seg.depth == 0 ? profile.foliage.pineShell.trunkCoverage : profile.foliage.pineShell.branchCoverage;
                            float startN = profile.foliage.pineShell.startHeightNormalized;
                            float t = math.unlerp(startN, math.min(1f, startN + 0.18f), ring.normalizedHeight);
                            float heightMask = FractalTreeBurstMath.Smooth01(t);
                            float shellMask = math.saturate(heightMask * coverage);
                            if (shellMask <= 0.01f) continue;
                            if (firstShell < 0) firstShell = r;
                            shellRingCount++;
                        }

                        if (shellRingCount >= 2)
                        {
                            int pineVerts = shellRingCount * ringStride;
                            int pineIdx = (shellRingCount - 1) * radialSegments * 6;
                            if (vertexCursor + pineVerts > maxVertexBudget)
                            {
                                segmentOffsetsFlat[segStart + s] = offsets;
                                continue;
                            }

                            offsets.pineRadialSegments = radialSegments;
                            offsets.pineFirstShellLocal = firstShell;
                            offsets.pineShellRingCount = shellRingCount;
                            offsets.pineVertexOffset = vertexCursor;
                            offsets.pineVertexCount = pineVerts;
                            offsets.pineIndexOffset = indexCursor;
                            offsets.pineIndexCount = pineIdx;
                            vertexCursor += pineVerts;
                            indexCursor += pineIdx;
                        }
                        segmentOffsetsFlat[segStart + s] = offsets;
                    }
                    break;
                }
            }
        }

        int proxyFoliageVertexOffset = 0;
        int proxyFoliageIndexOffset = 0;
        int proxyFoliageVertexCount = 0;
        int proxyFoliageIndexCount = 0;
        bool hasFoliage = indexCursor > foliageIndexOffsetLocal;
        bool needsProxy = lod.enableFoliageProxy != 0
                          && profile.foliage.mode != FractalTreeFoliageMode.None
                          && terminals.Length > 0
                          && (lod.proxyReplacesFoliage != 0 || !hasFoliage);
        if (needsProxy && vertexCursor + 8 <= maxVertexBudget)
        {
            proxyFoliageVertexOffset = vertexCursor;
            proxyFoliageIndexOffset = indexCursor;
            proxyFoliageVertexCount = 8;
            proxyFoliageIndexCount = 12;
            vertexCursor += proxyFoliageVertexCount;
            indexCursor += proxyFoliageIndexCount;
        }

        FractalMeshLayoutBurst layout = new FractalMeshLayoutBurst
        {
            totalVertexCount = vertexCursor,
            barkIndexCount = barkIndexCountTotal,
            foliageIndexCount = indexCursor - foliageIndexOffsetLocal,
            foliageVertexOffset = foliageVertexOffsetLocal,
            foliageIndexOffset = foliageIndexOffsetLocal,
            boundsMin = stats.boundsMin,
            boundsMax = stats.boundsMax,
            proxyFoliageVertexOffset = proxyFoliageVertexOffset,
            proxyFoliageIndexOffset = proxyFoliageIndexOffset,
            proxyFoliageVertexCount = proxyFoliageVertexCount,
            proxyFoliageIndexCount = proxyFoliageIndexCount
        };
        layoutPerMesh[meshIndex] = layout;
    }
}

[BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
public struct WriteMeshJob : IJobFor
{
    [ReadOnly] public FractalTreeBurstProfile profile;
    [ReadOnly] public NativeArray<FractalLodParamsBurst> lodParams;
    [ReadOnly] public int lodCount;
    [ReadOnly] public NativeArray<FractalTreeGenerationContextBurst> contextsPerVariant;
    [ReadOnly] public NativeArray<UnsafeList<FractalTreeSegmentBurst>> segmentsPerVariant;
    [ReadOnly] public NativeArray<UnsafeList<FractalBranchRingBurst>> ringsPerVariant;
    [ReadOnly] public NativeArray<UnsafeList<FractalTerminalNodeBurst>> terminalsPerVariant;

    [ReadOnly] public NativeArray<FractalSegmentOffsetBurst> segmentOffsetsFlat;
    [ReadOnly] public NativeArray<int> segmentOffsetStartPerMesh;
    [ReadOnly] public NativeArray<FractalTerminalOffsetBurst> terminalOffsetsFlat;
    [ReadOnly] public NativeArray<int> terminalOffsetStartPerMesh;
    [ReadOnly] public NativeArray<FractalMeshLayoutBurst> layoutPerMesh;

    [ReadOnly] public NativeArray<float3> leafMeshPositions;
    [ReadOnly] public NativeArray<float3> leafMeshNormals;
    [ReadOnly] public NativeArray<float2> leafMeshUVs;
    [ReadOnly] public NativeArray<float4> leafMeshColors;
    [ReadOnly] public NativeArray<int> leafMeshTriangles;
    [ReadOnly] public byte leafMeshHasNormals;
    [ReadOnly] public byte leafMeshHasUVs;
    [ReadOnly] public float3 leafMeshCenter;
    [ReadOnly] public float3 leafMeshFaceNormal;

    public Mesh.MeshDataArray meshDataArray;

    public void Execute(int meshIndex)
    {
        int variantIndex = meshIndex / lodCount;
        int lodIndex = meshIndex % lodCount;
        FractalLodParamsBurst lod = lodParams[lodIndex];
        FractalMeshLayoutBurst layout = layoutPerMesh[meshIndex];
        if (layout.totalVertexCount <= 0) return;

        Mesh.MeshData md = meshDataArray[meshIndex];
        NativeArray<FractalTreeVertex> verts = md.GetVertexData<FractalTreeVertex>();
        NativeArray<int> indices = md.GetIndexData<int>();

        UnsafeList<FractalTreeSegmentBurst> segments = segmentsPerVariant[variantIndex];
        UnsafeList<FractalBranchRingBurst> rings = ringsPerVariant[variantIndex];
        UnsafeList<FractalTerminalNodeBurst> terminals = terminalsPerVariant[variantIndex];
        FractalTreeGenerationContextBurst ctx = contextsPerVariant[variantIndex];
        int segStart = segmentOffsetStartPerMesh[meshIndex];
        int termStart = terminalOffsetStartPerMesh[meshIndex];

        WriteBark(segments, rings, segStart, lod, verts, indices);

        if (lod.enableFoliage != 0 && lod.proxyReplacesFoliage == 0)
        {
            switch (profile.foliage.mode)
            {
                case FractalTreeFoliageMode.TerminalClusterCanopy:
                    WriteTerminalClusters(terminals, termStart, ctx, lod, verts, indices);
                    break;
                case FractalTreeFoliageMode.PineShellAlongBranches:
                    WritePineShell(segments, rings, segStart, verts, indices);
                    break;
            }
        }

        if (layout.proxyFoliageVertexCount > 0)
            WriteFoliageProxy(terminals, ctx, layout, verts, indices);
    }

    private void WriteBark(
        UnsafeList<FractalTreeSegmentBurst> segments,
        UnsafeList<FractalBranchRingBurst> rings,
        int segStart,
        FractalLodParamsBurst lod,
        NativeArray<FractalTreeVertex> verts,
        NativeArray<int> indices)
    {
        if (lod.enableBark == 0) return;

        for (int s = 0; s < segments.Length; s++)
        {
            FractalSegmentOffsetBurst offsets = segmentOffsetsFlat[segStart + s];
            if (offsets.barkVertexCount <= 0) continue;

            FractalTreeSegmentBurst seg = segments[s];
            int radial = offsets.radialSegments;
            int verticesPerRing = radial + 1;
            int ringStride = lod.ringStride;
            FractalBranchRingBurst firstRing = rings[seg.firstRingIndex];

            for (int localRing = 0; localRing < offsets.ringCountUsed; localRing++)
            {
                int sourceRing = math.min(localRing * ringStride, seg.ringCount - 1);
                FractalBranchRingBurst ring = rings[seg.firstRingIndex + sourceRing];
                float collar = GetCollarScale(ring, firstRing, seg);
                float radius = ring.radius * collar;
                float arclength = profile.bark.resetVPerBranch != 0 ? ring.arclength - firstRing.arclength : ring.arclength;
                float v = arclength / math.max(1e-4f, profile.bark.uvMetersPerTile);
                int ringBase = offsets.barkVertexOffset + localRing * verticesPerRing;

                for (int sIdx = 0; sIdx <= radial; sIdx++)
                {
                    float u = (float)sIdx / radial;
                    float angle = u * FractalTreeBurstMath.TwoPi;
                    float cosA = math.cos(angle);
                    float sinA = math.sin(angle);
                    float3 radial3 = ring.normal * cosA + ring.binormal * sinA;
                    FractalTreeVertex vert = default;
                    vert.position = ring.center + radial3 * radius;
                    vert.normal = FractalTreeBurstMath.NormalizeOrFallback(radial3, new float3(0f, 1f, 0f));
                    vert.tangent = new float4(ring.tangent, 1f);
                    vert.color = new float4(1f, 1f, 1f, 1f);
                    vert.uv0 = new float2(u, v);
                    vert.uv1 = new float4(seg.depth, ring.normalizedHeight, ring.radius, 0f);
                    verts[ringBase + sIdx] = vert;
                }
            }

            int triCursor = offsets.barkIndexOffset;
            for (int localRing = 0; localRing < offsets.ringCountUsed - 1; localRing++)
            {
                int r0 = offsets.barkVertexOffset + localRing * verticesPerRing;
                int r1 = offsets.barkVertexOffset + (localRing + 1) * verticesPerRing;
                for (int sIdx = 0; sIdx < radial; sIdx++)
                {
                    int a = r0 + sIdx;
                    int b = r0 + sIdx + 1;
                    int c = r1 + sIdx;
                    int d = r1 + sIdx + 1;
                    indices[triCursor++] = a;
                    indices[triCursor++] = c;
                    indices[triCursor++] = b;
                    indices[triCursor++] = b;
                    indices[triCursor++] = c;
                    indices[triCursor++] = d;
                }
            }

            if (offsets.hasBottomCap != 0)
                WriteCap(rings[seg.firstRingIndex], offsets.barkVertexOffset, radial,
                         -firstRing.tangent, true,
                         offsets.bottomCapVertexOffset, offsets.bottomCapIndexOffset,
                         seg.depth, verts, indices);

            if (offsets.hasTopCap != 0)
            {
                int lastRingStart = offsets.barkVertexOffset + (offsets.ringCountUsed - 1) * verticesPerRing;
                int lastSourceRing = math.min((offsets.ringCountUsed - 1) * ringStride, seg.ringCount - 1);
                FractalBranchRingBurst lastRing = rings[seg.firstRingIndex + lastSourceRing];
                WriteCap(lastRing, lastRingStart, radial,
                         lastRing.tangent, false,
                         offsets.topCapVertexOffset, offsets.topCapIndexOffset,
                         seg.depth, verts, indices);
            }
        }
    }

    private float GetCollarScale(FractalBranchRingBurst ring, FractalBranchRingBurst firstRing, FractalTreeSegmentBurst seg)
    {
        if (seg.depth == 0 || profile.bark.branchCollarLength <= 0f)
            return 1f;
        float distance = math.max(0f, ring.arclength - firstRing.arclength);
        float t = math.saturate(distance / profile.bark.branchCollarLength);
        return math.lerp(profile.bark.branchCollarRadiusScale, 1f, FractalTreeBurstMath.Smooth01(t));
    }

    private void WriteCap(
        FractalBranchRingBurst ring,
        int sourceRingStart,
        int radial,
        float3 capNormal,
        bool bottom,
        int capVertexOffset,
        int capIndexOffset,
        int depth,
        NativeArray<FractalTreeVertex> verts,
        NativeArray<int> indices)
    {
        int verticesPerRing = radial + 1;
        FractalTreeVertex centerVert = default;
        centerVert.position = ring.center;
        centerVert.normal = FractalTreeBurstMath.NormalizeOrFallback(capNormal, new float3(0f, 1f, 0f));
        centerVert.tangent = new float4(ring.tangent, 1f);
        centerVert.color = new float4(1f, 1f, 1f, 1f);
        centerVert.uv0 = new float2(0.5f, 0.5f);
        centerVert.uv1 = new float4(depth, ring.normalizedHeight, ring.radius, 0f);
        verts[capVertexOffset] = centerVert;

        int capRingStart = capVertexOffset + 1;
        for (int s = 0; s <= radial; s++)
        {
            FractalTreeVertex source = verts[sourceRingStart + s];
            source.normal = centerVert.normal;
            source.uv0 = new float2((float)s / radial, 0.5f);
            verts[capRingStart + s] = source;
        }

        int triCursor = capIndexOffset;
        for (int s = 0; s < radial; s++)
        {
            int a = capRingStart + s;
            int b = capRingStart + s + 1;
            if (bottom)
            {
                indices[triCursor++] = capVertexOffset;
                indices[triCursor++] = b;
                indices[triCursor++] = a;
            }
            else
            {
                indices[triCursor++] = capVertexOffset;
                indices[triCursor++] = a;
                indices[triCursor++] = b;
            }
        }
    }

    private void WriteTerminalClusters(
        UnsafeList<FractalTerminalNodeBurst> terminals,
        int termStart,
        FractalTreeGenerationContextBurst ctx,
        FractalLodParamsBurst lod,
        NativeArray<FractalTreeVertex> verts,
        NativeArray<int> indices)
    {
        FractalLeafClusterBurst settings = profile.foliage.clusters;
        bool useLeafMesh = profile.hasLeafMesh != 0 && leafMeshPositions.Length > 0 && leafMeshTriangles.Length > 0;
        float maxAxisScale = math.cmax(settings.axisScale);
        float3 axisScale = settings.axisScale;

        for (int t = 0; t < terminals.Length; t++)
        {
            FractalTerminalOffsetBurst tOff = terminalOffsetsFlat[termStart + t];
            if (tOff.cardCount <= 0) continue;

            FractalTerminalNodeBurst terminal = terminals[t];
            FractalTreeBurstRandom rng = new FractalTreeBurstRandom(
                FractalTreeBurstMath.Hash(ctx.seed, (uint)t, 0x1EAFu));
            quaternion frame = FractalTreeBurstMath.SafeLookRotation(terminal.tangent, terminal.normal);
            float3 clusterCenter = terminal.position + terminal.tangent * settings.terminalOffset;
            float clusterRadius = rng.Range(settings.radiusRange.x, settings.radiusRange.y) * terminal.scale;
            float clusterDataRadius = math.max(0.001f, clusterRadius * maxAxisScale);

            // Skip the same number of dummy rng draws so per-card RNG matches the legacy generator.
            int rolledCardCount = rng.RangeInt(settings.cardsPerTerminal.x, settings.cardsPerTerminal.y);
            int cardsToWrite = math.min(rolledCardCount, tOff.cardCount);

            int vertCursor = tOff.vertexOffset;
            int idxCursor = tOff.indexOffset;
            int vertsPerCard = useLeafMesh ? leafMeshPositions.Length : 4;
            int idxPerCard = useLeafMesh ? leafMeshTriangles.Length : 6;

            for (int cardIndex = 0; cardIndex < cardsToWrite; cardIndex++)
            {
                float3 localOffset = rng.InsideUnitSphere() * axisScale * clusterRadius;
                float3 cardCenter = clusterCenter + math.mul(frame, localOffset);
                float3 outward = FractalTreeBurstMath.NormalizeOrFallback(cardCenter - clusterCenter, terminal.normal);
                float3 cardNormal = FractalTreeBurstMath.Slerp(terminal.normal, outward, settings.sphericalNormalStrength);
                cardNormal = FractalTreeBurstMath.NormalizeOrFallback(cardNormal, terminal.normal);
                cardNormal = FractalTreeBurstMath.NormalizeOrFallback(
                    cardNormal + ctx.growthUp * (settings.radialUpWeight * 0.22f) + terminal.tangent * (settings.forwardWeight * 0.18f),
                    cardNormal);
                float twistAngle = rng.Range(0f, 360f);
                float3 right = FractalTreeBurstMath.RotateAroundAxisDegrees(
                    FractalTreeBurstMath.AnyPerpendicular(cardNormal), cardNormal, twistAngle);
                float3 up = math.normalize(math.cross(cardNormal, right));
                float halfSize = settings.cardSize * terminal.scale * rng.Range(0.72f, 1.28f) * 0.5f;

                if (useLeafMesh)
                {
                    quaternion normalRot = FractalTreeBurstMath.FromToRotation(leafMeshFaceNormal, cardNormal);
                    quaternion finalRot = math.mul(quaternion.AxisAngle(cardNormal, math.radians(rng.Range(0f, 360f))), normalRot);
                    float meshScale = settings.cardSize * terminal.scale * rng.Range(settings.scaleRange.x, settings.scaleRange.y) * rng.Range(0.72f, 1.28f);
                    float4 clusterData = new float4(clusterCenter.x, clusterCenter.y, clusterCenter.z, clusterDataRadius);
                    float3 faceNormalWorld = FractalTreeBurstMath.NormalizeOrFallback(math.mul(finalRot, leafMeshFaceNormal), new float3(0f, 1f, 0f));
                    float4 faceTangent = new float4(faceNormalWorld, 1f);

                    for (int i = 0; i < leafMeshPositions.Length; i++)
                    {
                        float3 local = (leafMeshPositions[i] - leafMeshCenter) * meshScale;
                        float3 worldPos = cardCenter + math.mul(finalRot, local);
                        float3 normalWS = leafMeshHasNormals != 0 ? math.mul(finalRot, leafMeshNormals[i]) : faceNormalWorld;
                        float2 uv = leafMeshHasUVs != 0 ? leafMeshUVs[i] : float2.zero;
                        FractalTreeVertex vert = default;
                        vert.position = worldPos;
                        vert.normal = FractalTreeBurstMath.NormalizeOrFallback(normalWS, new float3(0f, 1f, 0f));
                        vert.tangent = faceTangent;
                        vert.color = leafMeshColors.Length > i ? leafMeshColors[i] : new float4(1f, 1f, 1f, 1f);
                        vert.uv0 = uv;
                        vert.uv1 = clusterData;
                        verts[vertCursor + i] = vert;
                    }
                    for (int i = 0; i < leafMeshTriangles.Length; i++)
                        indices[idxCursor + i] = vertCursor + leafMeshTriangles[i];
                }
                else
                {
                    float4 clusterData = new float4(clusterCenter.x, clusterCenter.y, clusterCenter.z, clusterDataRadius);
                    float3 c0 = cardCenter - right * halfSize - up * halfSize;
                    float3 c1 = cardCenter + right * halfSize - up * halfSize;
                    float3 c2 = cardCenter + right * halfSize + up * halfSize;
                    float3 c3 = cardCenter - right * halfSize + up * halfSize;
                    WriteClusterVertex(c0, clusterCenter, clusterDataRadius, cardNormal, settings.sphericalNormalStrength, new float2(0f, 0f), clusterData, vertCursor + 0, verts);
                    WriteClusterVertex(c1, clusterCenter, clusterDataRadius, cardNormal, settings.sphericalNormalStrength, new float2(1f, 0f), clusterData, vertCursor + 1, verts);
                    WriteClusterVertex(c2, clusterCenter, clusterDataRadius, cardNormal, settings.sphericalNormalStrength, new float2(1f, 1f), clusterData, vertCursor + 2, verts);
                    WriteClusterVertex(c3, clusterCenter, clusterDataRadius, cardNormal, settings.sphericalNormalStrength, new float2(0f, 1f), clusterData, vertCursor + 3, verts);
                    indices[idxCursor + 0] = vertCursor + 0;
                    indices[idxCursor + 1] = vertCursor + 1;
                    indices[idxCursor + 2] = vertCursor + 2;
                    indices[idxCursor + 3] = vertCursor + 0;
                    indices[idxCursor + 4] = vertCursor + 2;
                    indices[idxCursor + 5] = vertCursor + 3;
                }

                vertCursor += vertsPerCard;
                idxCursor += idxPerCard;
            }

            // Zero-fill any unused slots reserved by the measure pass (cardsToWrite may be < tOff.cardCount).
            int unusedVerts = tOff.vertexOffset + tOff.vertexCount - vertCursor;
            for (int i = 0; i < unusedVerts; i++)
            {
                FractalTreeVertex zero = default;
                verts[vertCursor + i] = zero;
            }
            int unusedIdx = tOff.indexOffset + tOff.indexCount - idxCursor;
            for (int i = 0; i < unusedIdx; i++)
                indices[idxCursor + i] = vertCursor; // degenerate triangle that points to a valid vertex
        }
    }

    private void WriteClusterVertex(
        float3 position,
        float3 clusterCenter,
        float clusterDataRadius,
        float3 cardNormal,
        float sphericalNormalStrength,
        float2 uv,
        float4 clusterData,
        int vertIndex,
        NativeArray<FractalTreeVertex> verts)
    {
        float3 sphericalNormal = FractalTreeBurstMath.NormalizeOrFallback(position - clusterCenter, cardNormal);
        float3 normal = FractalTreeBurstMath.Slerp(cardNormal, sphericalNormal, sphericalNormalStrength);
        normal = FractalTreeBurstMath.NormalizeOrFallback(normal, cardNormal);
        FractalTreeVertex vert = default;
        vert.position = position;
        vert.normal = normal;
        vert.tangent = new float4(cardNormal, 1f);
        vert.color = new float4(1f, 1f, 1f, 1f);
        vert.uv0 = uv;
        vert.uv1 = clusterData;
        verts[vertIndex] = vert;
    }

    private void WritePineShell(
        UnsafeList<FractalTreeSegmentBurst> segments,
        UnsafeList<FractalBranchRingBurst> rings,
        int segStart,
        NativeArray<FractalTreeVertex> verts,
        NativeArray<int> indices)
    {
        FractalPineShellBurst settings = profile.foliage.pineShell;

        for (int s = 0; s < segments.Length; s++)
        {
            FractalSegmentOffsetBurst offsets = segmentOffsetsFlat[segStart + s];
            if (offsets.pineVertexCount <= 0) continue;

            FractalTreeSegmentBurst seg = segments[s];
            int radial = offsets.pineRadialSegments;
            int ringStride = radial + 1;
            int writtenRings = 0;
            int vertCursor = offsets.pineVertexOffset;

            for (int r = offsets.pineFirstShellLocal; r < seg.ringCount && writtenRings < offsets.pineShellRingCount; r++)
            {
                FractalBranchRingBurst ring = rings[seg.firstRingIndex + r];
                float coverage = seg.depth == 0 ? settings.trunkCoverage : settings.branchCoverage;
                float startN = settings.startHeightNormalized;
                float t = math.unlerp(startN, math.min(1f, startN + 0.18f), ring.normalizedHeight);
                float heightMask = FractalTreeBurstMath.Smooth01(t);
                float shellMask = math.saturate(heightMask * coverage);
                if (shellMask <= 0.01f) continue;

                float v = ring.arclength / math.max(1e-4f, settings.uvMetersPerTile);
                float shellBaseRadius = ring.radius + settings.needleLength * settings.needleRadiusScale * shellMask;

                for (int sIdx = 0; sIdx <= radial; sIdx++)
                {
                    float u = (float)sIdx / radial;
                    float angle = u * FractalTreeBurstMath.TwoPi;
                    float cosA = math.cos(angle);
                    float sinA = math.sin(angle);
                    float3 radial3 = ring.normal * cosA + ring.binormal * sinA;
                    float noise = 1f + math.sin(s * 17.17f + r * 2.31f + sIdx * 4.77f) * settings.silhouetteNoise;
                    float3 position = ring.center + radial3 * (shellBaseRadius * noise);
                    float3 normal = FractalTreeBurstMath.Slerp(ring.tangent, radial3, settings.normalOutwardBias);
                    normal = FractalTreeBurstMath.NormalizeOrFallback(normal, radial3);
                    FractalTreeVertex vert = default;
                    vert.position = position;
                    vert.normal = normal;
                    vert.tangent = new float4(ring.tangent, 1f);
                    vert.color = new float4(1f, 1f, 1f, shellMask);
                    vert.uv0 = new float2(u, v);
                    vert.uv1 = new float4(seg.depth, ring.normalizedHeight, shellMask, 0f);
                    verts[vertCursor + writtenRings * ringStride + sIdx] = vert;
                }
                writtenRings++;
            }

            int triCursor = offsets.pineIndexOffset;
            for (int rp = 0; rp < writtenRings - 1; rp++)
            {
                int r0 = offsets.pineVertexOffset + rp * ringStride;
                int r1 = offsets.pineVertexOffset + (rp + 1) * ringStride;
                for (int sIdx = 0; sIdx < radial; sIdx++)
                {
                    int a = r0 + sIdx;
                    int b = r0 + sIdx + 1;
                    int c = r1 + sIdx;
                    int d = r1 + sIdx + 1;
                    indices[triCursor++] = a;
                    indices[triCursor++] = c;
                    indices[triCursor++] = b;
                    indices[triCursor++] = b;
                    indices[triCursor++] = c;
                    indices[triCursor++] = d;
                }
            }
        }
    }

    private void WriteFoliageProxy(
        UnsafeList<FractalTerminalNodeBurst> terminals,
        FractalTreeGenerationContextBurst ctx,
        FractalMeshLayoutBurst layout,
        NativeArray<FractalTreeVertex> verts,
        NativeArray<int> indices)
    {
        float3 up = FractalTreeBurstMath.NormalizeOrFallback(ctx.growthUp, new float3(0f, 1f, 0f));
        float3 right = FractalTreeBurstMath.AnyPerpendicular(up);
        float3 forward = math.normalize(math.cross(up, right));

        float minR = float.MaxValue;
        float maxR = float.MinValue;
        float minF = float.MaxValue;
        float maxF = float.MinValue;
        float minU = float.MaxValue;
        float maxU = float.MinValue;

        for (int i = 0; i < terminals.Length; i++)
        {
            float3 p = terminals[i].position;
            float terminalRadius = math.max(0.05f, terminals[i].scale * profile.foliage.clusters.cardSize * 0.75f);
            float r = math.dot(p, right);
            float f = math.dot(p, forward);
            float u = math.dot(p, up);
            minR = math.min(minR, r - terminalRadius);
            maxR = math.max(maxR, r + terminalRadius);
            minF = math.min(minF, f - terminalRadius);
            maxF = math.max(maxF, f + terminalRadius);
            minU = math.min(minU, u - terminalRadius);
            maxU = math.max(maxU, u + terminalRadius);
        }

        if (minR == float.MaxValue)
        {
            float3 boundsCenter = (layout.boundsMin + layout.boundsMax) * 0.5f;
            float3 boundsExtents = (layout.boundsMax - layout.boundsMin) * 0.5f;
            float centerR = math.dot(boundsCenter, right);
            float centerF = math.dot(boundsCenter, forward);
            float centerU = math.dot(boundsCenter, up);
            minR = centerR - boundsExtents.x;
            maxR = centerR + boundsExtents.x;
            minF = centerF - boundsExtents.z;
            maxF = centerF + boundsExtents.z;
            minU = centerU;
            maxU = centerU + boundsExtents.y;
        }

        float centerRFinal = (minR + maxR) * 0.5f;
        float centerFFinal = (minF + maxF) * 0.5f;
        float centerUFinal = (minU + maxU) * 0.5f;
        float3 center = right * centerRFinal + forward * centerFFinal + up * centerUFinal;
        float halfWidthRight = math.max(0.25f, (maxR - minR) * 0.5f);
        float halfWidthForward = math.max(0.25f, (maxF - minF) * 0.5f);
        float halfHeight = math.max(0.25f, (maxU - minU) * 0.5f);
        float radius = math.max(halfWidthRight, halfWidthForward);
        float4 clusterData = new float4(center.x, center.y, center.z, math.max(0.001f, radius));

        WriteProxyQuad(verts, indices, layout.proxyFoliageVertexOffset, layout.proxyFoliageIndexOffset,
            center, right, up, halfWidthRight, halfHeight, clusterData);
        WriteProxyQuad(verts, indices, layout.proxyFoliageVertexOffset + 4, layout.proxyFoliageIndexOffset + 6,
            center, forward, up, halfWidthForward, halfHeight, clusterData);
    }

    private static void WriteProxyQuad(
        NativeArray<FractalTreeVertex> verts,
        NativeArray<int> indices,
        int vertexOffset,
        int indexOffset,
        float3 center,
        float3 right,
        float3 up,
        float halfWidth,
        float halfHeight,
        float4 clusterData)
    {
        float3 normal = FractalTreeBurstMath.NormalizeOrFallback(math.cross(up, right), new float3(0f, 0f, 1f));
        WriteProxyVertex(center - right * halfWidth - up * halfHeight, center, normal, new float2(0f, 0f), clusterData, vertexOffset + 0, verts);
        WriteProxyVertex(center + right * halfWidth - up * halfHeight, center, normal, new float2(1f, 0f), clusterData, vertexOffset + 1, verts);
        WriteProxyVertex(center + right * halfWidth + up * halfHeight, center, normal, new float2(1f, 1f), clusterData, vertexOffset + 2, verts);
        WriteProxyVertex(center - right * halfWidth + up * halfHeight, center, normal, new float2(0f, 1f), clusterData, vertexOffset + 3, verts);

        indices[indexOffset + 0] = vertexOffset + 0;
        indices[indexOffset + 1] = vertexOffset + 1;
        indices[indexOffset + 2] = vertexOffset + 2;
        indices[indexOffset + 3] = vertexOffset + 0;
        indices[indexOffset + 4] = vertexOffset + 2;
        indices[indexOffset + 5] = vertexOffset + 3;
    }

    private static void WriteProxyVertex(
        float3 position,
        float3 center,
        float3 normal,
        float2 uv,
        float4 clusterData,
        int index,
        NativeArray<FractalTreeVertex> verts)
    {
        FractalTreeVertex vert = default;
        vert.position = position;
        vert.normal = normal;
        vert.tangent = new float4(normal, 1f);
        vert.color = new float4(1f, 1f, 1f, 1f);
        vert.uv0 = uv;
        vert.uv1 = clusterData;
        verts[index] = vert;
    }
}

[BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
public struct WriteBillboardJob : IJobFor
{
    [ReadOnly] public NativeArray<FractalTreeBakeStatsBurst> statsPerVariant;
    [ReadOnly] public NativeArray<FractalTreeGenerationContextBurst> contextsPerVariant;
    public Mesh.MeshDataArray meshDataArray;
    [ReadOnly] public int meshIndexOffset;

    public const int VertexCount = 8;
    public const int IndexCount = 12;

    public void Execute(int variantIndex)
    {
        Mesh.MeshData md = meshDataArray[meshIndexOffset + variantIndex];
        NativeArray<FractalTreeVertex> verts = md.GetVertexData<FractalTreeVertex>();
        NativeArray<int> indices = md.GetIndexData<int>();

        FractalTreeBakeStatsBurst stats = statsPerVariant[variantIndex];
        FractalTreeGenerationContextBurst ctx = contextsPerVariant[variantIndex];

        float3 boundsCenter = (stats.boundsMin + stats.boundsMax) * 0.5f;
        float3 boundsExtents = (stats.boundsMax - stats.boundsMin) * 0.5f;
        float halfWidth = math.max(0.1f, math.max(boundsExtents.x, boundsExtents.z));
        float halfHeight = math.max(0.1f, boundsExtents.y);

        float3 up = math.normalize(ctx.growthUp);
        float3 right = FractalTreeBurstMath.AnyPerpendicular(up);
        float3 forward = math.normalize(math.cross(up, right));

        WriteBillboardCross(verts, indices, boundsCenter, right, forward, up, halfWidth, halfHeight);
    }

    private static void WriteBillboardCross(
        NativeArray<FractalTreeVertex> verts,
        NativeArray<int> indices,
        float3 center,
        float3 right,
        float3 forward,
        float3 up,
        float halfWidth,
        float halfHeight)
    {
        float4 clusterData = new float4(center.x, center.y, center.z, halfWidth);
        WriteCrossQuad(verts, indices, 0, 0, center, right, up, halfWidth, halfHeight, clusterData);
        WriteCrossQuad(verts, indices, 4, 6, center, forward, up, halfWidth, halfHeight, clusterData);
    }

    private static void WriteCrossQuad(
        NativeArray<FractalTreeVertex> verts,
        NativeArray<int> indices,
        int vertexOffset,
        int indexOffset,
        float3 center,
        float3 right,
        float3 up,
        float halfWidth,
        float halfHeight,
        float4 clusterData)
    {
        float3 normal = math.normalize(math.cross(up, right));
        float4 tangent = new float4(right, 1f);

        FractalTreeVertex v0 = default;
        v0.position = center - right * halfWidth - up * halfHeight;
        v0.normal = normal; v0.tangent = tangent; v0.color = new float4(1f, 1f, 1f, 1f);
        v0.uv0 = new float2(0f, 0f); v0.uv1 = clusterData;
        FractalTreeVertex v1 = v0;
        v1.position = center + right * halfWidth - up * halfHeight; v1.uv0 = new float2(1f, 0f);
        FractalTreeVertex v2 = v0;
        v2.position = center + right * halfWidth + up * halfHeight; v2.uv0 = new float2(1f, 1f);
        FractalTreeVertex v3 = v0;
        v3.position = center - right * halfWidth + up * halfHeight; v3.uv0 = new float2(0f, 1f);

        verts[vertexOffset + 0] = v0;
        verts[vertexOffset + 1] = v1;
        verts[vertexOffset + 2] = v2;
        verts[vertexOffset + 3] = v3;

        indices[indexOffset + 0] = vertexOffset + 0;
        indices[indexOffset + 1] = vertexOffset + 1;
        indices[indexOffset + 2] = vertexOffset + 2;
        indices[indexOffset + 3] = vertexOffset + 0;
        indices[indexOffset + 4] = vertexOffset + 2;
        indices[indexOffset + 5] = vertexOffset + 3;
    }
}

[BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
public struct WriteShadowProxyJob : IJobFor
{
    public const int TrunkRings = 4;
    public const int TrunkRadial = 8;
    public const int CanopyLatitudes = 4;
    public const int CanopyLongitudes = 8;

    public const int VertexCount = TrunkRings * (TrunkRadial + 1) + (CanopyLatitudes - 1) * (CanopyLongitudes + 1) + 2;
    public const int IndexCount = (TrunkRings - 1) * TrunkRadial * 6 + (CanopyLatitudes - 2) * CanopyLongitudes * 6 + 2 * CanopyLongitudes * 3;

    [ReadOnly] public NativeArray<FractalTreeBakeStatsBurst> statsPerVariant;
    [ReadOnly] public NativeArray<FractalTreeGenerationContextBurst> contextsPerVariant;
    [ReadOnly] public NativeArray<UnsafeList<FractalTerminalNodeBurst>> terminalsPerVariant;
    [ReadOnly] public NativeArray<UnsafeList<FractalTreeSegmentBurst>> segmentsPerVariant;
    [ReadOnly] public NativeArray<UnsafeList<FractalTreeNodeBurst>> nodesPerVariant;
    [ReadOnly] public FractalRulesetBurst ruleset;
    public Mesh.MeshDataArray meshDataArray;
    [ReadOnly] public int meshIndexOffset;

    public void Execute(int variantIndex)
    {
        Mesh.MeshData md = meshDataArray[meshIndexOffset + variantIndex];
        NativeArray<FractalTreeVertex> verts = md.GetVertexData<FractalTreeVertex>();
        NativeArray<int> indices = md.GetIndexData<int>();

        FractalTreeBakeStatsBurst stats = statsPerVariant[variantIndex];
        FractalTreeGenerationContextBurst ctx = contextsPerVariant[variantIndex];
        UnsafeList<FractalTerminalNodeBurst> terminals = terminalsPerVariant[variantIndex];

        float3 up = math.normalize(ctx.growthUp);
        float3 right = FractalTreeBurstMath.AnyPerpendicular(up);
        float3 forward = math.normalize(math.cross(up, right));

        // Trunk capsule: 4 tapered rings from root upward by the precomputed tree height.
        float3 trunkBaseCenter = float3.zero;
        float trunkHeight = math.max(0.1f, stats.height);

        float baseRadius = math.max(0.05f, ruleset.trunkRadius);
        float tipRadius = math.max(0.02f, baseRadius * ruleset.trunkTipRadiusScale);

        int vertCursor = 0;
        for (int ringIndex = 0; ringIndex < TrunkRings; ringIndex++)
        {
            float t = (float)ringIndex / (TrunkRings - 1);
            float radius = math.lerp(baseRadius, tipRadius, t);
            float3 ringCenter = trunkBaseCenter + up * (trunkHeight * t);
            for (int s = 0; s <= TrunkRadial; s++)
            {
                float u = (float)s / TrunkRadial;
                float angle = u * FractalTreeBurstMath.TwoPi;
                float3 radial3 = right * math.cos(angle) + forward * math.sin(angle);
                FractalTreeVertex vert = default;
                vert.position = ringCenter + radial3 * radius;
                vert.normal = radial3;
                vert.tangent = new float4(up, 1f);
                vert.color = new float4(1f, 1f, 1f, 1f);
                vert.uv0 = new float2(u, t);
                vert.uv1 = new float4(0f, t, radius, 0f);
                verts[vertCursor++] = vert;
            }
        }

        int trunkIndexCursor = 0;
        int trunkRingStride = TrunkRadial + 1;
        for (int rp = 0; rp < TrunkRings - 1; rp++)
        {
            int r0 = rp * trunkRingStride;
            int r1 = (rp + 1) * trunkRingStride;
            for (int s = 0; s < TrunkRadial; s++)
            {
                int a = r0 + s;
                int b = r0 + s + 1;
                int c = r1 + s;
                int d = r1 + s + 1;
                indices[trunkIndexCursor++] = a;
                indices[trunkIndexCursor++] = c;
                indices[trunkIndexCursor++] = b;
                indices[trunkIndexCursor++] = b;
                indices[trunkIndexCursor++] = c;
                indices[trunkIndexCursor++] = d;
            }
        }

        // Canopy ellipsoid sized to terminal point cloud.
        float3 canopyMin = stats.boundsMax;
        float3 canopyMax = stats.boundsMin;
        bool hasTerminals = terminals.Length > 0;
        if (hasTerminals)
        {
            for (int i = 0; i < terminals.Length; i++)
            {
                float3 p = terminals[i].position;
                canopyMin = math.min(canopyMin, p);
                canopyMax = math.max(canopyMax, p);
            }
        }
        else
        {
            canopyMin = stats.boundsMin;
            canopyMax = stats.boundsMax;
        }

        float3 canopyCenter = (canopyMin + canopyMax) * 0.5f;
        float3 canopyExtents = (canopyMax - canopyMin) * 0.5f + new float3(0.5f, 0.5f, 0.5f);
        float radiusH = math.max(0.5f, math.max(canopyExtents.x, canopyExtents.z));
        float radiusV = math.max(0.5f, canopyExtents.y);

        // Top pole vertex.
        int polesStart = vertCursor;
        FractalTreeVertex topPole = default;
        topPole.position = canopyCenter + up * radiusV;
        topPole.normal = up;
        topPole.tangent = new float4(right, 1f);
        topPole.color = new float4(1f, 1f, 1f, 1f);
        topPole.uv0 = new float2(0.5f, 1f);
        topPole.uv1 = new float4(0f, 1f, 0f, 0f);
        verts[vertCursor++] = topPole;

        // Bottom pole vertex.
        FractalTreeVertex bottomPole = topPole;
        bottomPole.position = canopyCenter - up * radiusV;
        bottomPole.normal = -up;
        bottomPole.uv0 = new float2(0.5f, 0f);
        verts[vertCursor++] = bottomPole;

        // Latitude rings (excluding poles): CanopyLatitudes-1 rings.
        int firstLatVertex = vertCursor;
        int latRingStride = CanopyLongitudes + 1;
        for (int lat = 1; lat < CanopyLatitudes; lat++)
        {
            float v = (float)lat / CanopyLatitudes;
            float phi = math.lerp(math.PI * 0.5f, -math.PI * 0.5f, v);
            float ringRadius = math.cos(phi);
            float ringHeight = math.sin(phi);
            for (int s = 0; s <= CanopyLongitudes; s++)
            {
                float u = (float)s / CanopyLongitudes;
                float theta = u * FractalTreeBurstMath.TwoPi;
                float horizontalCos = ringRadius * math.cos(theta);
                float horizontalSin = ringRadius * math.sin(theta);
                float3 dir = right * horizontalCos + forward * horizontalSin + up * ringHeight;
                FractalTreeVertex vert = default;
                vert.position = canopyCenter + right * (horizontalCos * radiusH) + forward * (horizontalSin * radiusH) + up * (ringHeight * radiusV);
                vert.normal = math.normalize(dir);
                vert.tangent = new float4(right, 1f);
                vert.color = new float4(1f, 1f, 1f, 1f);
                vert.uv0 = new float2(u, v);
                vert.uv1 = new float4(0f, v, ringRadius, 0f);
                verts[vertCursor++] = vert;
            }
        }

        int canopyIndexCursor = trunkIndexCursor;

        // Top cap (top pole → first latitude ring)
        for (int s = 0; s < CanopyLongitudes; s++)
        {
            int a = polesStart;          // top pole
            int b = firstLatVertex + s;
            int c = firstLatVertex + s + 1;
            indices[canopyIndexCursor++] = a;
            indices[canopyIndexCursor++] = c;
            indices[canopyIndexCursor++] = b;
        }

        // Middle quads (between latitude rings)
        for (int lat = 0; lat < CanopyLatitudes - 2; lat++)
        {
            int r0 = firstLatVertex + lat * latRingStride;
            int r1 = firstLatVertex + (lat + 1) * latRingStride;
            for (int s = 0; s < CanopyLongitudes; s++)
            {
                int a = r0 + s;
                int b = r0 + s + 1;
                int c = r1 + s;
                int d = r1 + s + 1;
                indices[canopyIndexCursor++] = a;
                indices[canopyIndexCursor++] = c;
                indices[canopyIndexCursor++] = b;
                indices[canopyIndexCursor++] = b;
                indices[canopyIndexCursor++] = c;
                indices[canopyIndexCursor++] = d;
            }
        }

        // Bottom cap (bottom pole → last latitude ring)
        int lastLatStart = firstLatVertex + (CanopyLatitudes - 2) * latRingStride;
        for (int s = 0; s < CanopyLongitudes; s++)
        {
            int a = polesStart + 1;     // bottom pole
            int b = lastLatStart + s;
            int c = lastLatStart + s + 1;
            indices[canopyIndexCursor++] = a;
            indices[canopyIndexCursor++] = b;
            indices[canopyIndexCursor++] = c;
        }
    }
}
