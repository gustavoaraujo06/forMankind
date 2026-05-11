using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class FractalTreeBurstBakeResult : IDisposable
{
    public readonly Mesh[] LodMeshes;             // length = variantCount * lodCount  (variantIndex * lodCount + lodIndex)
    public readonly Mesh[] BillboardMeshes;       // length = variantCount  (LOD3)
    public readonly Mesh[] ShadowProxyMeshes;     // length = variantCount
    public readonly int VariantCount;
    public readonly int LodCount;

    public FractalTreeBurstBakeResult(int variantCount, int lodCount)
    {
        VariantCount = variantCount;
        LodCount = lodCount;
        LodMeshes = new Mesh[variantCount * lodCount];
        BillboardMeshes = new Mesh[variantCount];
        ShadowProxyMeshes = new Mesh[variantCount];
    }

    public Mesh GetLodMesh(int variantIndex, int lodIndex) => LodMeshes[variantIndex * LodCount + lodIndex];

    public void Dispose()
    {
        for (int i = 0; i < LodMeshes.Length; i++)
            DestroySafe(LodMeshes[i]);
        for (int i = 0; i < BillboardMeshes.Length; i++)
            DestroySafe(BillboardMeshes[i]);
        for (int i = 0; i < ShadowProxyMeshes.Length; i++)
            DestroySafe(ShadowProxyMeshes[i]);
    }

    private static void DestroySafe(Mesh mesh)
    {
        if (mesh == null) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
        else UnityEngine.Object.DestroyImmediate(mesh);
    }
}

public static class FractalTreeBurstBaker
{
    private const int LodCount = 3;

    private const MeshUpdateFlags MeshUpdateFlagsAll =
        MeshUpdateFlags.DontRecalculateBounds |
        MeshUpdateFlags.DontValidateIndices |
        MeshUpdateFlags.DontResetBoneBounds |
        MeshUpdateFlags.DontNotifyMeshUsers;

    public static FractalTreeBurstBakeResult Bake(
        FractalTreeBurstProfileHandle handle,
        IReadOnlyList<FractalTreeGenerationContext> contexts)
    {
        if (handle == null || contexts == null || contexts.Count == 0)
            return null;

        FractalTreeBurstBakeResult[] results = BakeMany(
            new[] { handle },
            new IReadOnlyList<FractalTreeGenerationContext>[] { contexts });

        return results != null && results.Length > 0 ? results[0] : null;
    }

    public static FractalTreeBurstBakeResult[] BakeMany(
        IReadOnlyList<FractalTreeBurstProfileHandle> handles,
        IReadOnlyList<IReadOnlyList<FractalTreeGenerationContext>> contextsPerProfile)
    {
        if (handles == null || contextsPerProfile == null || handles.Count == 0)
            return Array.Empty<FractalTreeBurstBakeResult>();

        int profileCount = handles.Count;
        if (contextsPerProfile.Count != profileCount)
            throw new ArgumentException("contextsPerProfile.Count must match handles.Count");

        var allocator = Allocator.TempJob;
        var states = new ProfileBakeState[profileCount];
        VertexAttributeDescriptor[] attrs = FractalTreeVertexLayout.CreateDescriptors();

        try
        {
            // ================================================================
            // Phase 1: skeleton + rings for every profile. Single barrier.
            // ================================================================
            NativeArray<JobHandle> phase1Handles = new NativeArray<JobHandle>(profileCount, Allocator.Temp);
            try
            {
                for (int p = 0; p < profileCount; p++)
                {
                    FractalTreeBurstProfileHandle handle = handles[p];
                    IReadOnlyList<FractalTreeGenerationContext> contexts = contextsPerProfile[p];
                    if (handle == null || contexts == null || contexts.Count == 0)
                    {
                        phase1Handles[p] = default;
                        continue;
                    }

                    var state = new ProfileBakeState
                    {
                        Handle = handle,
                        VariantCount = contexts.Count
                    };
                    states[p] = state;

                    state.ContextsBurst = new NativeArray<FractalTreeGenerationContextBurst>(state.VariantCount, allocator);
                    for (int v = 0; v < state.VariantCount; v++)
                        state.ContextsBurst[v] = FractalTreeGenerationContextBurst.FromManaged(contexts[v]);

                    state.LodParams = new NativeArray<FractalLodParamsBurst>(new[]
                    {
                        FractalLodParamsBurst.Detail(handle.Data.maxDepth),
                        FractalLodParamsBurst.DetailReduced(handle.Data.maxDepth),
                        FractalLodParamsBurst.Coarse()
                    }, allocator);

                    state.BakeOutputs = FractalTreeBakeOutputs.Allocate(handle.Data, state.VariantCount, allocator);

                    var skeletonJob = new BuildSkeletonJob
                    {
                        profile = handle.Data,
                        bands = handle.Bands,
                        contextsPerVariant = state.ContextsBurst,
                        nodesPerVariant = state.BakeOutputs.nodesPerVariant,
                        segmentsPerVariant = state.BakeOutputs.segmentsPerVariant,
                        terminalsPerVariant = state.BakeOutputs.terminalsPerVariant,
                        statsPerVariant = state.BakeOutputs.statsPerVariant
                    };
                    JobHandle skeletonHandle = skeletonJob.ScheduleParallel(state.VariantCount, 1, default);

                    var ringsJob = new BuildRingsJob
                    {
                        contextsPerVariant = state.ContextsBurst,
                        nodesPerVariant = state.BakeOutputs.nodesPerVariant,
                        segmentsPerVariant = state.BakeOutputs.segmentsPerVariant,
                        ringsPerVariant = state.BakeOutputs.ringsPerVariant,
                        statsPerVariant = state.BakeOutputs.statsPerVariant
                    };
                    phase1Handles[p] = ringsJob.ScheduleParallel(state.VariantCount, 1, skeletonHandle);
                }

                JobHandle.CombineDependencies(phase1Handles).Complete();
            }
            finally
            {
                phase1Handles.Dispose();
            }

            // ================================================================
            // Phase 2: measure mesh sizes for every profile. Single barrier.
            // ================================================================
            NativeArray<JobHandle> phase2Handles = new NativeArray<JobHandle>(profileCount, Allocator.Temp);
            try
            {
                for (int p = 0; p < profileCount; p++)
                {
                    var state = states[p];
                    if (state == null) { phase2Handles[p] = default; continue; }

                    int variantCount = state.VariantCount;
                    int meshCount = variantCount * LodCount;
                    state.MeshCount = meshCount;

                    int totalSegments = 0;
                    int totalTerminals = 0;
                    state.SegmentOffsetStartPerMesh = new NativeArray<int>(meshCount, allocator);
                    state.TerminalOffsetStartPerMesh = new NativeArray<int>(meshCount, allocator);
                    for (int v = 0; v < variantCount; v++)
                    {
                        int segCount = state.BakeOutputs.segmentsPerVariant[v].Length;
                        int termCount = state.BakeOutputs.terminalsPerVariant[v].Length;
                        for (int l = 0; l < LodCount; l++)
                        {
                            int meshIdx = v * LodCount + l;
                            state.SegmentOffsetStartPerMesh[meshIdx] = totalSegments;
                            state.TerminalOffsetStartPerMesh[meshIdx] = totalTerminals;
                            totalSegments += segCount;
                            totalTerminals += termCount;
                        }
                    }

                    state.SegmentOffsetsFlat = new NativeArray<FractalSegmentOffsetBurst>(math.max(1, totalSegments), allocator, NativeArrayOptions.ClearMemory);
                    state.TerminalOffsetsFlat = new NativeArray<FractalTerminalOffsetBurst>(math.max(1, totalTerminals), allocator, NativeArrayOptions.ClearMemory);
                    state.LayoutPerMesh = new NativeArray<FractalMeshLayoutBurst>(meshCount, allocator, NativeArrayOptions.ClearMemory);

                    var measureJob = new MeasureMeshJob
                    {
                        profile = state.Handle.Data,
                        lodParams = state.LodParams,
                        variantCount = variantCount,
                        lodCount = LodCount,
                        segmentsPerVariant = state.BakeOutputs.segmentsPerVariant,
                        ringsPerVariant = state.BakeOutputs.ringsPerVariant,
                        terminalsPerVariant = state.BakeOutputs.terminalsPerVariant,
                        statsPerVariant = state.BakeOutputs.statsPerVariant,
                        contextsPerVariant = state.ContextsBurst,
                        leafMeshVertexCount = state.Handle.LeafMeshPositions.IsCreated ? state.Handle.LeafMeshPositions.Length : 0,
                        leafMeshIndexCount = state.Handle.LeafMeshTriangles.IsCreated ? state.Handle.LeafMeshTriangles.Length : 0,
                        segmentOffsetsFlat = state.SegmentOffsetsFlat,
                        segmentOffsetStartPerMesh = state.SegmentOffsetStartPerMesh,
                        terminalOffsetsFlat = state.TerminalOffsetsFlat,
                        terminalOffsetStartPerMesh = state.TerminalOffsetStartPerMesh,
                        layoutPerMesh = state.LayoutPerMesh
                    };
                    phase2Handles[p] = measureJob.ScheduleParallel(meshCount, 1, default);
                }

                JobHandle.CombineDependencies(phase2Handles).Complete();
            }
            finally
            {
                phase2Handles.Dispose();
            }

            // ================================================================
            // Phase 3: allocate writable mesh data + write/billboard/proxy.
            // Single barrier across all profiles.
            // ================================================================
            NativeArray<JobHandle> phase3Handles = new NativeArray<JobHandle>(profileCount, Allocator.Temp);
            try
            {
                for (int p = 0; p < profileCount; p++)
                {
                    var state = states[p];
                    if (state == null) { phase3Handles[p] = default; continue; }

                    int variantCount = state.VariantCount;
                    int meshCount = state.MeshCount;
                    int totalMeshes = meshCount + variantCount * 2;

                    state.MeshDataArray = Mesh.AllocateWritableMeshData(totalMeshes);
                    state.MeshDataAllocated = true;
                    state.BillboardOffset = meshCount;
                    state.ProxyOffset = meshCount + variantCount;

                    for (int m = 0; m < meshCount; m++)
                    {
                        var md = state.MeshDataArray[m];
                        FractalMeshLayoutBurst layout = state.LayoutPerMesh[m];
                        int vertexCount = math.max(1, layout.totalVertexCount);
                        int indexCount = math.max(0, layout.barkIndexCount + layout.foliageIndexCount);

                        md.SetVertexBufferParams(vertexCount, attrs);
                        md.SetIndexBufferParams(indexCount, IndexFormat.UInt32);

                        int subMeshCount = layout.foliageIndexCount > 0 ? 2 : 1;
                        md.subMeshCount = subMeshCount;
                        md.SetSubMesh(0, new SubMeshDescriptor(0, layout.barkIndexCount, MeshTopology.Triangles), MeshUpdateFlagsAll);
                        if (subMeshCount == 2)
                            md.SetSubMesh(1, new SubMeshDescriptor(layout.foliageIndexOffset, layout.foliageIndexCount, MeshTopology.Triangles), MeshUpdateFlagsAll);
                    }

                    for (int v = 0; v < variantCount; v++)
                    {
                        var md = state.MeshDataArray[state.BillboardOffset + v];
                        md.SetVertexBufferParams(WriteBillboardJob.VertexCount, attrs);
                        md.SetIndexBufferParams(WriteBillboardJob.IndexCount, IndexFormat.UInt32);
                        md.subMeshCount = 1;
                        md.SetSubMesh(0, new SubMeshDescriptor(0, WriteBillboardJob.IndexCount, MeshTopology.Triangles), MeshUpdateFlagsAll);
                    }

                    for (int v = 0; v < variantCount; v++)
                    {
                        var md = state.MeshDataArray[state.ProxyOffset + v];
                        md.SetVertexBufferParams(WriteShadowProxyJob.VertexCount, attrs);
                        md.SetIndexBufferParams(WriteShadowProxyJob.IndexCount, IndexFormat.UInt32);
                        md.subMeshCount = 1;
                        md.SetSubMesh(0, new SubMeshDescriptor(0, WriteShadowProxyJob.IndexCount, MeshTopology.Triangles), MeshUpdateFlagsAll);
                    }

                    state.OwnLeafDummies = !state.Handle.LeafMeshPositions.IsCreated;
                    state.LeafPositions = state.Handle.LeafMeshPositions.IsCreated
                        ? state.Handle.LeafMeshPositions
                        : new NativeArray<float3>(1, allocator, NativeArrayOptions.ClearMemory);
                    state.LeafNormals = state.Handle.LeafMeshNormals.IsCreated
                        ? state.Handle.LeafMeshNormals
                        : new NativeArray<float3>(1, allocator, NativeArrayOptions.ClearMemory);
                    state.LeafUVs = state.Handle.LeafMeshUVs.IsCreated
                        ? state.Handle.LeafMeshUVs
                        : new NativeArray<float2>(1, allocator, NativeArrayOptions.ClearMemory);
                    state.LeafColors = state.Handle.LeafMeshColors.IsCreated
                        ? state.Handle.LeafMeshColors
                        : new NativeArray<float4>(1, allocator, NativeArrayOptions.ClearMemory);
                    state.LeafTriangles = state.Handle.LeafMeshTriangles.IsCreated
                        ? state.Handle.LeafMeshTriangles
                        : new NativeArray<int>(1, allocator, NativeArrayOptions.ClearMemory);

                    var writeJob = new WriteMeshJob
                    {
                        profile = state.Handle.Data,
                        lodParams = state.LodParams,
                        lodCount = LodCount,
                        contextsPerVariant = state.ContextsBurst,
                        segmentsPerVariant = state.BakeOutputs.segmentsPerVariant,
                        ringsPerVariant = state.BakeOutputs.ringsPerVariant,
                        terminalsPerVariant = state.BakeOutputs.terminalsPerVariant,
                        segmentOffsetsFlat = state.SegmentOffsetsFlat,
                        segmentOffsetStartPerMesh = state.SegmentOffsetStartPerMesh,
                        terminalOffsetsFlat = state.TerminalOffsetsFlat,
                        terminalOffsetStartPerMesh = state.TerminalOffsetStartPerMesh,
                        layoutPerMesh = state.LayoutPerMesh,
                        leafMeshPositions = state.LeafPositions,
                        leafMeshNormals = state.LeafNormals,
                        leafMeshUVs = state.LeafUVs,
                        leafMeshColors = state.LeafColors,
                        leafMeshTriangles = state.LeafTriangles,
                        leafMeshHasNormals = (byte)(state.Handle.LeafMeshNormals.IsCreated && state.Handle.LeafMeshNormals.Length > 0 ? 1 : 0),
                        leafMeshHasUVs = (byte)(state.Handle.LeafMeshUVs.IsCreated && state.Handle.LeafMeshUVs.Length > 0 ? 1 : 0),
                        leafMeshCenter = state.Handle.LeafMeshCenter,
                        leafMeshFaceNormal = state.Handle.LeafMeshFaceNormal,
                        meshDataArray = state.MeshDataArray
                    };
                    JobHandle writeHandle = writeJob.ScheduleParallel(meshCount, 1, default);

                    var billboardJob = new WriteBillboardJob
                    {
                        statsPerVariant = state.BakeOutputs.statsPerVariant,
                        contextsPerVariant = state.ContextsBurst,
                        meshDataArray = state.MeshDataArray,
                        meshIndexOffset = state.BillboardOffset
                    };
                    JobHandle billboardHandle = billboardJob.ScheduleParallel(variantCount, 1, writeHandle);

                    var proxyJob = new WriteShadowProxyJob
                    {
                        statsPerVariant = state.BakeOutputs.statsPerVariant,
                        contextsPerVariant = state.ContextsBurst,
                        terminalsPerVariant = state.BakeOutputs.terminalsPerVariant,
                        segmentsPerVariant = state.BakeOutputs.segmentsPerVariant,
                        nodesPerVariant = state.BakeOutputs.nodesPerVariant,
                        ruleset = state.Handle.Data.ruleset,
                        meshDataArray = state.MeshDataArray,
                        meshIndexOffset = state.ProxyOffset
                    };
                    phase3Handles[p] = proxyJob.ScheduleParallel(variantCount, 1, billboardHandle);
                }

                JobHandle.CombineDependencies(phase3Handles).Complete();
            }
            finally
            {
                phase3Handles.Dispose();
            }

            // ================================================================
            // Build Mesh objects, apply mesh data, set bounds.
            // ================================================================
            FractalTreeBurstBakeResult[] results = new FractalTreeBurstBakeResult[profileCount];
            for (int p = 0; p < profileCount; p++)
            {
                var state = states[p];
                if (state == null) continue;

                int variantCount = state.VariantCount;
                int totalMeshes = state.MeshCount + variantCount * 2;
                FractalTreeBurstBakeResult result = new FractalTreeBurstBakeResult(variantCount, LodCount);
                Mesh[] allMeshes = new Mesh[totalMeshes];

                for (int v = 0; v < variantCount; v++)
                {
                    for (int l = 0; l < LodCount; l++)
                    {
                        int idx = v * LodCount + l;
                        Mesh mesh = new Mesh
                        {
                            name = $"Tree v{v} LOD{l}",
                            indexFormat = IndexFormat.UInt32,
                            hideFlags = HideFlags.DontSave
                        };
                        allMeshes[idx] = mesh;
                        result.LodMeshes[idx] = mesh;
                    }

                    Mesh billboard = new Mesh
                    {
                        name = $"Tree v{v} Billboard",
                        indexFormat = IndexFormat.UInt32,
                        hideFlags = HideFlags.DontSave
                    };
                    allMeshes[state.BillboardOffset + v] = billboard;
                    result.BillboardMeshes[v] = billboard;

                    Mesh proxy = new Mesh
                    {
                        name = $"Tree v{v} ShadowProxy",
                        indexFormat = IndexFormat.UInt32,
                        hideFlags = HideFlags.DontSave
                    };
                    allMeshes[state.ProxyOffset + v] = proxy;
                    result.ShadowProxyMeshes[v] = proxy;
                }

                Mesh.ApplyAndDisposeWritableMeshData(state.MeshDataArray, allMeshes,
                    MeshUpdateFlags.DontRecalculateBounds |
                    MeshUpdateFlags.DontValidateIndices |
                    MeshUpdateFlags.DontResetBoneBounds |
                    MeshUpdateFlags.DontNotifyMeshUsers);
                state.MeshDataApplied = true;

                for (int v = 0; v < variantCount; v++)
                {
                    FractalTreeBakeStatsBurst stats = state.BakeOutputs.statsPerVariant[v];
                    Bounds variantBounds = MakeBounds(stats);
                    for (int l = 0; l < LodCount; l++)
                        result.LodMeshes[v * LodCount + l].bounds = variantBounds;
                    result.BillboardMeshes[v].bounds = variantBounds;
                    result.ShadowProxyMeshes[v].bounds = variantBounds;
                }

                results[p] = result;
            }

            return results;
        }
        catch
        {
            for (int p = 0; p < profileCount; p++)
                states[p]?.DisposeOnFailure();
            throw;
        }
        finally
        {
            for (int p = 0; p < profileCount; p++)
                states[p]?.DisposeScratch();
        }
    }

    private static Bounds MakeBounds(FractalTreeBakeStatsBurst stats)
    {
        float3 min = stats.boundsMin;
        float3 max = stats.boundsMax;
        float3 center = (min + max) * 0.5f;
        float3 size = math.max(new float3(0.1f, 0.1f, 0.1f), max - min);
        return new Bounds(center, size);
    }

    private sealed class ProfileBakeState
    {
        public FractalTreeBurstProfileHandle Handle;
        public int VariantCount;
        public int MeshCount;
        public int BillboardOffset;
        public int ProxyOffset;

        public NativeArray<FractalTreeGenerationContextBurst> ContextsBurst;
        public NativeArray<FractalLodParamsBurst> LodParams;
        public FractalTreeBakeOutputs BakeOutputs;

        public NativeArray<int> SegmentOffsetStartPerMesh;
        public NativeArray<int> TerminalOffsetStartPerMesh;
        public NativeArray<FractalSegmentOffsetBurst> SegmentOffsetsFlat;
        public NativeArray<FractalTerminalOffsetBurst> TerminalOffsetsFlat;
        public NativeArray<FractalMeshLayoutBurst> LayoutPerMesh;

        public NativeArray<float3> LeafPositions;
        public NativeArray<float3> LeafNormals;
        public NativeArray<float2> LeafUVs;
        public NativeArray<float4> LeafColors;
        public NativeArray<int> LeafTriangles;
        public bool OwnLeafDummies;

        public Mesh.MeshDataArray MeshDataArray;
        public bool MeshDataAllocated;
        public bool MeshDataApplied;

        public void DisposeOnFailure()
        {
            // No-op: mesh objects haven't been created if we throw before that.
        }

        public void DisposeScratch()
        {
            if (MeshDataAllocated && !MeshDataApplied)
                MeshDataArray.Dispose();
            if (ContextsBurst.IsCreated) ContextsBurst.Dispose();
            if (LodParams.IsCreated) LodParams.Dispose();
            BakeOutputs.Dispose();
            if (SegmentOffsetStartPerMesh.IsCreated) SegmentOffsetStartPerMesh.Dispose();
            if (TerminalOffsetStartPerMesh.IsCreated) TerminalOffsetStartPerMesh.Dispose();
            if (SegmentOffsetsFlat.IsCreated) SegmentOffsetsFlat.Dispose();
            if (TerminalOffsetsFlat.IsCreated) TerminalOffsetsFlat.Dispose();
            if (LayoutPerMesh.IsCreated) LayoutPerMesh.Dispose();
            if (OwnLeafDummies)
            {
                if (LeafPositions.IsCreated) LeafPositions.Dispose();
                if (LeafNormals.IsCreated) LeafNormals.Dispose();
                if (LeafUVs.IsCreated) LeafUVs.Dispose();
                if (LeafColors.IsCreated) LeafColors.Dispose();
                if (LeafTriangles.IsCreated) LeafTriangles.Dispose();
            }
        }
    }
}
