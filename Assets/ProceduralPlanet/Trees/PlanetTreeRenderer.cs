using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class PlanetTreeRenderer : IDisposable
{
    private const int TreeCullThreadGroupSize = 64;
    private const int ArgsUintCount = 5;
    private const uint InvalidBucketIndex = 0xFFFFFFFFu;
    private const uint TreeFlagRemoved = 1u << 0;
    private const uint TreeFlagInteractiveActive = 1u << 1;
    private const string TreeIndirectKeyword = "_TREE_INDIRECT";

    private static readonly int GroundColorProperty = Shader.PropertyToID("_GroundColor");
    private static readonly int LeafColorProperty = Shader.PropertyToID("_LeafColor");
    private static readonly int TrunkColorProperty = Shader.PropertyToID("_TrunkColor");
    private static readonly int ClusterEdgeFadeStrengthProperty = Shader.PropertyToID("_ClusterEdgeFadeStrength");
    private static readonly int ClusterInteriorTintProperty = Shader.PropertyToID("_ClusterInteriorTint");
    private static readonly int ClusterInteriorTintStrengthProperty = Shader.PropertyToID("_ClusterInteriorTintStrength");
    private static readonly int TreeInstancesProperty = Shader.PropertyToID("_TreeInstances");
    private static readonly int VisibleTreeInstancesProperty = Shader.PropertyToID("_VisibleTreeInstances");
    private static readonly int TreeCountersProperty = Shader.PropertyToID("_TreeCounters");
    private static readonly int DrawArgsProperty = Shader.PropertyToID("_DrawArgs");
    private static readonly int ArgsVisibilityBucketIndicesProperty = Shader.PropertyToID("_ArgsVisibilityBucketIndices");
    private static readonly int FrustumPlanesProperty = Shader.PropertyToID("_FrustumPlanes");
    private static readonly int PlanetLocalToWorldProperty = Shader.PropertyToID("_PlanetLocalToWorld");
    private static readonly int PlanetMaxScaleProperty = Shader.PropertyToID("_PlanetMaxScale");
    private static readonly int CameraWorldProperty = Shader.PropertyToID("_CameraWorld");
    private static readonly int PlanetCenterProperty = Shader.PropertyToID("_PlanetCenter");
    private static readonly int BacksideCosThresholdProperty = Shader.PropertyToID("_BacksideCosThreshold");
    private static readonly int LodDistancesProperty = Shader.PropertyToID("_LodDistances");
    private static readonly int ShadowDistanceProperty = Shader.PropertyToID("_ShadowDistance");
    private static readonly int TreeInstanceCountProperty = Shader.PropertyToID("_TreeInstanceCount");
    private static readonly int BucketCountProperty = Shader.PropertyToID("_BucketCount");
    private static readonly int DrawCallCountProperty = Shader.PropertyToID("_DrawCallCount");
    private static readonly int VisibleCapacityPerBucketProperty = Shader.PropertyToID("_VisibleCapacityPerBucket");
    private static readonly int CastShadowsProperty = Shader.PropertyToID("_CastShadows");
    private static readonly int VisibleTreeInstanceOffsetProperty = Shader.PropertyToID("_VisibleTreeInstanceOffset");

    private readonly List<TreeInstanceData> instances = new List<TreeInstanceData>();
    private readonly List<TreeChunk> chunks = new List<TreeChunk>();
    private readonly List<int> visibleChunkIndices = new List<int>();
    private readonly List<int> deactivateScratch = new List<int>();
    private readonly Dictionary<int, GameObject> activeObjects = new Dictionary<int, GameObject>();
    private readonly Dictionary<Vector3Int, List<int>> spacingCells = new Dictionary<Vector3Int, List<int>>();
    private readonly Plane[] frustumPlanes = new Plane[6];
    private readonly Vector4[] frustumPlaneData = new Vector4[6];

    private RuntimeTreeDefinition[] runtimeDefinitions = Array.Empty<RuntimeTreeDefinition>();
    private TreeDrawBucket[] drawBuckets = Array.Empty<TreeDrawBucket>();
    private TreeSourceInstanceGpu[] sourceInstancesGpu = Array.Empty<TreeSourceInstanceGpu>();
    private readonly TreeSourceInstanceGpu[] sourceInstanceUpdate = new TreeSourceInstanceGpu[1];
    private uint[] clearedCounters = Array.Empty<uint>();
    private uint[] indirectArgs = Array.Empty<uint>();
    private ProceduralPlanet planet;
    private PlanetTreeSystem config;
    private PlanetSettings planetSettings;
    private Transform runtimeRoot;
    private MaterialPropertyBlock propertyBlock;
    private ComputeShader cullingShader;
    private ComputeBuffer treeInstanceBuffer;
    private ComputeBuffer visibleTreeBuffer;
    private ComputeBuffer countersBuffer;
    private ComputeBuffer argsBuffer;
    private ComputeBuffer argsVisibilityBucketBuffer;
    private Material runtimeShadowProxyMaterial;
    private Material runtimeOpaqueMassFoliageMaterial;
    private readonly Dictionary<int, Material> sharedInstancedMaterials = new Dictionary<int, Material>();
    private readonly Dictionary<int, Material> sharedIndirectMaterials = new Dictionary<int, Material>();
    private Camera[] cameraScratch = Array.Empty<Camera>();
    private int layerMask;
    private int clearCountersKernelIndex;
    private int cullTreesKernelIndex;
    private int finalizeTreeArgsKernelIndex;
    private int visibleInstancesPerBucketCapacity;
    private int renderBucketCount;
    private int shadowBucketCount;
    private int totalBucketCount;
    private int totalDrawCallCount;
    private AsyncGPUReadbackRequest counterReadback;
    private bool counterReadbackPending;
    private bool warnedMissingCamera;
    private bool warnedCameraLayer;

    private static readonly IComparer<TreeDrawBucket> DrawBucketComparer = new TreeDrawBucketSortComparer();

    public int GeneratedInstanceCount => instances.Count;
    public int VisibleInstanceCount { get; private set; }
    public int ActiveInteractiveCount => activeObjects.Count;
    public int DrawCallCount { get; private set; }
    public int ChunkCount => chunks.Count;

    private bool IsReady => planet != null
        && config != null
        && runtimeDefinitions.Length > 0
        && instances.Count > 0
        && chunks.Count > 0
        && runtimeRoot != null
        && cullingShader != null
        && treeInstanceBuffer != null
        && visibleTreeBuffer != null
        && countersBuffer != null
        && argsBuffer != null
        && argsVisibilityBucketBuffer != null
        && drawBuckets.Length > 0;

    public void Initialize(ProceduralPlanet planet, PlanetTreeSystem config)
    {
        ClearRuntime();

        if (planet == null || config == null || !config.renderTrees)
            return;

        if (planet.settings == null)
        {
            Debug.LogWarning("Planet trees cannot initialize without PlanetSettings on the target planet.", config);
            return;
        }

        if (planet.Faces == null || planet.Faces.Count == 0)
        {
            Debug.LogWarning("Planet trees cannot initialize because the planet has no generated terrain faces.", config);
            return;
        }

        if (config.cullingShader == null)
        {
            Debug.LogWarning("Planet tree rendering requires a cullingShader assigned on PlanetTreeSystem.", config);
            return;
        }

        if (!config.cullingShader.HasKernel("ClearCounters") || !config.cullingShader.HasKernel("CullTrees") || !config.cullingShader.HasKernel("FinalizeTreeArgs"))
        {
            Debug.LogWarning("Assigned tree compute shader must contain ClearCounters, CullTrees and FinalizeTreeArgs kernels.", config);
            return;
        }

        this.planet = planet;
        this.config = config;
        planetSettings = planet.settings;
        cullingShader = config.cullingShader;
        layerMask = 1 << config.layer;
        clearCountersKernelIndex = cullingShader.FindKernel("ClearCounters");
        cullTreesKernelIndex = cullingShader.FindKernel("CullTrees");
        finalizeTreeArgsKernelIndex = cullingShader.FindKernel("FinalizeTreeArgs");
        propertyBlock = new MaterialPropertyBlock();

        BuildRuntimeDefinitions();
        if (runtimeDefinitions.Length == 0)
        {
            Debug.LogWarning("Planet trees need at least one enabled profile with a bark material assigned.", config);
            return;
        }

        BuildTreeInstances();
        if (instances.Count == 0)
        {
            Debug.LogWarning("Planet trees generated no suitable instances. Check density, biome ranges, slope limits, and forest noise thresholds.", config);
            return;
        }

        BuildDrawBuckets();
        CreateGpuBuffers();
        if (treeInstanceBuffer == null || visibleTreeBuffer == null || countersBuffer == null || argsBuffer == null)
            return;

        CreateRuntimeRoot();

        Debug.Log(
            $"Planet tree scatter initialized: profiles={runtimeDefinitions.Length}, instances={instances.Count}, chunks={chunks.Count}, "
            + $"renderDistance={config.renderDistance:0.#}m, interactionDistance={config.interactiveActivationDistance:0.#}m.",
            config);
    }

    public void Render()
    {
        DrawCallCount = 0;

        if (!IsReady)
        {
            VisibleInstanceCount = 0;
            return;
        }

        Camera camera = ResolveCamera();
        if (camera == null)
        {
            if (!warnedMissingCamera)
            {
                Debug.LogWarning("Planet tree rendering needs an active Camera.", config);
                warnedMissingCamera = true;
            }

            return;
        }

        if ((camera.cullingMask & layerMask) == 0)
        {
            if (!warnedCameraLayer)
            {
                Debug.LogWarning($"Planet trees are on layer {config.layer}, but the active camera culling mask does not include that layer.", config);
                warnedCameraLayer = true;
            }

            return;
        }

        Matrix4x4 localToWorld = planet.transform.localToWorldMatrix;
        float maxWorldScale = GetMaxWorldScale(localToWorld);
        Vector3 planetWorldCenter = localToWorld.MultiplyPoint3x4(Vector3.zero);
        Vector3 cameraWorld = camera.transform.position;

        GeometryUtility.CalculateFrustumPlanes(camera, frustumPlanes);
        StoreFrustumPlaneData();
        BuildVisibleChunks(cameraWorld, planetWorldCenter, localToWorld, maxWorldScale);
        UpdateInteractiveObjects(cameraWorld, localToWorld);
        DispatchTreeCulling(cameraWorld, planetWorldCenter, localToWorld, maxWorldScale);
        DrawVisibleInstances(camera, localToWorld, planetWorldCenter, maxWorldScale);
        UpdateCounterReadback();
    }

    public void Dispose()
    {
        ClearRuntime();
    }

    public void ClearRuntime()
    {
        ReleaseBuffers();
        DeactivateAllObjects();
        DestroyRuntimeRoot();
        ReleaseRuntimeMaterials();
        DisposeLibraries();
        runtimeDefinitions = Array.Empty<RuntimeTreeDefinition>();
        drawBuckets = Array.Empty<TreeDrawBucket>();
        sourceInstancesGpu = Array.Empty<TreeSourceInstanceGpu>();
        clearedCounters = Array.Empty<uint>();
        indirectArgs = Array.Empty<uint>();
        instances.Clear();
        chunks.Clear();
        visibleChunkIndices.Clear();
        spacingCells.Clear();
        planet = null;
        config = null;
        planetSettings = null;
        cullingShader = null;
        propertyBlock = null;
        runtimeShadowProxyMaterial = null;
        runtimeOpaqueMassFoliageMaterial = null;
        renderBucketCount = 0;
        shadowBucketCount = 0;
        totalBucketCount = 0;
        totalDrawCallCount = 0;
        visibleInstancesPerBucketCapacity = 0;
        counterReadbackPending = false;
        VisibleInstanceCount = 0;
        DrawCallCount = 0;
        warnedMissingCamera = false;
        warnedCameraLayer = false;
    }

    public void RemoveTree(int instanceId)
    {
        if (instanceId < 0 || instanceId >= instances.Count)
            return;

        TreeInstanceData instance = instances[instanceId];
        instance.Removed = true;
        instances[instanceId] = instance;
        UploadSourceInstance(instanceId);

        if (activeObjects.TryGetValue(instanceId, out GameObject activeObject))
            DeactivateObject(instanceId, activeObject);
    }

    private void BuildRuntimeDefinitions()
    {
        ReleaseRuntimeMaterials();
        DisposeLibraries();
        sharedInstancedMaterials.Clear();
        sharedIndirectMaterials.Clear();

        FractalTreeProfile[] sourceProfiles = config.profiles ?? Array.Empty<FractalTreeProfile>();
        int planetSeed = (planetSettings.noise != null ? planetSettings.noise.seed : 0) + config.seedOffset;

        List<FractalTreeProfile> bakeProfiles = new List<FractalTreeProfile>(sourceProfiles.Length);
        List<int> bakeSeeds = new List<int>(sourceProfiles.Length);
        List<int> bakeProfileIndices = new List<int>(sourceProfiles.Length);

        for (int i = 0; i < sourceProfiles.Length; i++)
        {
            FractalTreeProfile profile = sourceProfiles[i];
            if (profile == null || !profile.enabled || profile.densityPerSquareMeter <= 0f)
                continue;

            if (profile.barkMaterial == null)
            {
                Debug.LogWarning($"Tree profile '{profile.displayName}' has no bark material assigned and will be skipped.", config);
                continue;
            }

            if (profile.variantCount <= 0)
            {
                Debug.LogWarning($"Tree profile '{profile.displayName}' has variantCount <= 0 and will be skipped.", config);
                continue;
            }

            if (profile.foliage != null && profile.foliage.mode != FractalTreeFoliageMode.None && profile.foliageMaterial == null)
                Debug.LogWarning($"Tree profile '{profile.displayName}' has foliage enabled but no foliage material assigned; foliage will not render.", config);

            bakeProfiles.Add(profile);
            bakeSeeds.Add(unchecked(planetSeed + i * 1009));
            bakeProfileIndices.Add(i);
        }

        FractalTreeLibrary[] libraries = bakeProfiles.Count > 0
            ? FractalTreeLibrary.BakeMany(bakeProfiles, bakeSeeds, Vector3.up, Vector3.zero)
            : Array.Empty<FractalTreeLibrary>();

        List<RuntimeTreeDefinition> built = new List<RuntimeTreeDefinition>();
        for (int b = 0; b < bakeProfiles.Count; b++)
        {
            FractalTreeProfile profile = bakeProfiles[b];
            FractalTreeLibrary library = b < libraries.Length ? libraries[b] : null;
            if (library == null || library.VariantCount == 0)
            {
                Debug.LogWarning($"Tree profile '{profile.displayName}' produced no variants.", config);
                continue;
            }

            int effectiveRenderVariantCount = ResolveEffectiveVariantCount(library.VariantCount);
            if (effectiveRenderVariantCount <= 0)
            {
                library.Dispose();
                continue;
            }

            RuntimeTreeDefinition definition = BuildRuntimeDefinition(profile, library, bakeProfileIndices[b], built.Count, effectiveRenderVariantCount);
            if (definition == null)
                continue;

            built.Add(definition);
        }

        runtimeDefinitions = built.ToArray();
    }

    private RuntimeTreeDefinition BuildRuntimeDefinition(FractalTreeProfile profile, FractalTreeLibrary library, int profileIndex, int runtimeIndex, int effectiveVariantCount)
    {
        int variantsWithLeaves = 0;
        int validVariants = 0;
        long totalLeafIndices = 0;
        for (int v = 0; v < library.VariantCount; v++)
        {
            Mesh variantMesh = library.Variants[v]?.Mesh;
            if (variantMesh == null)
                continue;

            validVariants++;
            if (variantMesh.subMeshCount >= 2)
            {
                variantsWithLeaves++;
                totalLeafIndices += (long)variantMesh.GetIndexCount(1);
            }
        }

        if (validVariants == 0)
        {
            library.Dispose();
            Debug.LogWarning($"Tree profile '{profile.displayName}' produced no valid fractal meshes.", config);
            return null;
        }

        Debug.Log(
            $"Tree profile '{profile.displayName}': baked {validVariants}/{library.VariantCount} valid variants, "
            + $"{variantsWithLeaves} have leaf submesh, total leaf indices={totalLeafIndices}.",
            config);

        Material trunkMaterial = GetOrCreateSharedMaterial(profile.barkMaterial, false, "Pooled Trunk", profile.foliage?.clusters);
        Material leafMaterial = profile.foliageMaterial != null ? GetOrCreateSharedMaterial(profile.foliageMaterial, false, "Pooled Leaf", profile.foliage?.clusters) : null;
        Material indirectTrunkMaterial = GetOrCreateSharedMaterial(profile.barkMaterial, true, "Indirect Trunk", profile.foliage?.clusters);
        Material indirectLeafMaterial = profile.foliageMaterial != null ? GetOrCreateSharedMaterial(profile.foliageMaterial, true, "Indirect Leaf", profile.foliage?.clusters) : null;
        ApplyLeafClusterProperties(leafMaterial, profile.foliage?.clusters);
        ApplyLeafClusterProperties(indirectLeafMaterial, profile.foliage?.clusters);
        Material billboardMaterial = CreateCrossBillboardMaterial(profile.displayName);

        return new RuntimeTreeDefinition
        {
            RuntimeIndex = runtimeIndex,
            ProfileIndex = profileIndex,
            Source = profile,
            Library = library,
            TrunkMaterial = trunkMaterial,
            LeafMaterial = leafMaterial,
            IndirectTrunkMaterial = indirectTrunkMaterial,
            IndirectLeafMaterial = indirectLeafMaterial,
            BillboardMaterial = billboardMaterial,
            PoolByVariant = CreateEmptyPools(library.VariantCount),
            EffectiveVariantCount = effectiveVariantCount
        };
    }

    private int ResolveEffectiveVariantCount(int libraryVariantCount)
    {
        int clampedLibrary = Mathf.Max(1, libraryVariantCount);
        int cap = config != null ? config.maxRenderVariantsPerProfile : 0;
        if (cap <= 0)
            return clampedLibrary;
        return Mathf.Clamp(cap, 1, clampedLibrary);
    }

    private Material GetOrCreateSharedMaterial(Material source, bool indirect, string suffix, FractalLeafClusterSettings clusters)
    {
        if (source == null)
            return null;

        int key = ComputeMaterialPoolKey(source, indirect, clusters);
        Dictionary<int, Material> cache = indirect ? sharedIndirectMaterials : sharedInstancedMaterials;
        if (cache.TryGetValue(key, out Material existing) && existing != null)
            return existing;

        Material clone = indirect ? CloneForIndirect(source, suffix) : CloneForInstancing(source, suffix);
        ApplyLeafClusterProperties(clone, clusters);
        cache[key] = clone;
        return clone;
    }

    private static int ComputeMaterialPoolKey(Material source, bool indirect, FractalLeafClusterSettings clusters)
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + source.GetInstanceID();
            hash = hash * 31 + (indirect ? 1 : 0);
            if (clusters != null)
            {
                hash = hash * 31 + clusters.edgeFadeStrength.GetHashCode();
                hash = hash * 31 + clusters.interiorTint.GetHashCode();
                hash = hash * 31 + clusters.interiorTintStrength.GetHashCode();
            }
            return hash;
        }
    }

    private static Queue<GameObject>[] CreateEmptyPools(int count)
    {
        Queue<GameObject>[] pools = new Queue<GameObject>[count];
        for (int i = 0; i < count; i++)
            pools[i] = new Queue<GameObject>();
        return pools;
    }

    private static Material CloneForInstancing(Material source, string suffix)
    {
        if (source == null)
            return null;

        Material clone = new Material(source) { name = source.name + " Runtime " + suffix };
        clone.enableInstancing = true;
        return clone;
    }

    private static Material CloneForIndirect(Material source, string suffix)
    {
        Material clone = CloneForInstancing(source, suffix);
        if (clone != null)
            clone.EnableKeyword(TreeIndirectKeyword);
        return clone;
    }

    private Material CreateRuntimeShadowProxyMaterial()
    {
        Material source = config.shadowProxyMaterial;
        if (source == null)
        {
            Shader shader = Shader.Find("ForMankind/Tree Shadow Proxy");
            if (shader == null)
            {
                Debug.LogWarning("Tree shadow proxies need a material or the ForMankind/Tree Shadow Proxy shader.", config);
                return null;
            }

            Material material = new Material(shader) { name = "Tree Shadow Proxy Runtime" };
            material.enableInstancing = true;
            return material;
        }

        Material clone = new Material(source) { name = source.name + " Runtime" };
        clone.enableInstancing = true;
        return clone;
    }

    private Material CreateCrossBillboardMaterial(string displayName)
    {
        Shader shader = Shader.Find("ForMankind/Tree Billboard Cross");
        if (shader == null)
        {
            Debug.LogWarning("Tree cross-billboards require the ForMankind/Tree Billboard Cross shader.", config);
            return null;
        }

        Material material = new Material(shader)
        {
            name = $"{displayName} Runtime Cross Billboard",
            hideFlags = HideFlags.DontSave
        };
        material.enableInstancing = true;
        return material;
    }

    private Material CreateRuntimeOpaqueMassFoliageMaterial()
    {
        Material source = config.opaqueMassFoliageMaterial;
        if (source != null)
            return CloneForIndirect(source, "Runtime Opaque Mass Foliage");

        Shader shader = Shader.Find("ForMankind/Tree Mass Canopy Opaque");
        if (shader == null)
        {
            Debug.LogWarning("Opaque mass foliage requires a material override or the ForMankind/Tree Mass Canopy Opaque shader.", config);
            return null;
        }

        Material material = new Material(shader)
        {
            name = "Tree Mass Canopy Opaque Runtime",
            hideFlags = HideFlags.DontSave
        };
        material.enableInstancing = true;
        material.EnableKeyword(TreeIndirectKeyword);
        return material;
    }

    private static void ApplyLeafClusterProperties(Material material, FractalLeafClusterSettings clusters)
    {
        if (material == null || clusters == null)
            return;

        if (material.HasProperty(ClusterEdgeFadeStrengthProperty))
            material.SetFloat(ClusterEdgeFadeStrengthProperty, clusters.edgeFadeStrength);
        if (material.HasProperty(ClusterInteriorTintProperty))
            material.SetColor(ClusterInteriorTintProperty, clusters.interiorTint);
        if (material.HasProperty(ClusterInteriorTintStrengthProperty))
            material.SetFloat(ClusterInteriorTintStrengthProperty, clusters.interiorTintStrength);
    }

    private void BuildTreeInstances()
    {
        instances.Clear();
        chunks.Clear();
        spacingCells.Clear();

        int patchResolution = Mathf.Max(1, config.patchResolution);
        int maxCandidatesPerPatch = Mathf.Max(1, config.maxCandidatesPerPatch);
        float totalDensity = CalculateTotalDensity();
        if (totalDensity <= 0f)
            return;

        int faceCount = planet.Faces.Count;
        if (faceCount == 0)
            return;

        List<Mesh> validMeshes = new List<Mesh>(faceCount);
        List<int> validToFace = new List<int>(faceCount);
        int[] faceStrideHost = new int[faceCount];
        int[] faceVertexOffsetHost = new int[faceCount];
        int totalVerts = 0;

        for (int i = 0; i < faceCount; i++)
        {
            PlanetFace face = planet.Faces[i];
            Mesh mesh = face != null && face.MeshFilter != null ? face.MeshFilter.sharedMesh : null;
            if (mesh == null || mesh.vertexCount == 0)
                continue;

            int vc = mesh.vertexCount;
            int stride = Mathf.RoundToInt(Mathf.Sqrt(vc));
            if (stride <= 1 || stride * stride != vc)
                continue;

            faceStrideHost[i] = stride;
            faceVertexOffsetHost[i] = totalVerts;
            totalVerts += vc;
            validMeshes.Add(mesh);
            validToFace.Add(i);
        }

        if (totalVerts == 0 || validMeshes.Count == 0)
            return;

        float spacingCellSize = CalculateSpacingCellSize();
        int planetSeed = (planetSettings.noise != null ? planetSettings.noise.seed : 0) + config.seedOffset;
        int patchCount = faceCount * patchResolution * patchResolution;

        NativeArray<Vector3> verticesV3 = default;
        NativeArray<Vector3> normalsV3 = default;
        NativeArray<Color> colorsV4 = default;
        NativeArray<int> faceStrides = default;
        NativeArray<int> faceVertexOffsets = default;
        NativeArray<TreeScatterProfileData> profileData = default;
        NativeArray<TreeScatterCandidate> candidates = default;
        Mesh.MeshDataArray meshDataArray = default;
        bool meshDataAcquired = false;

        try
        {
            meshDataArray = Mesh.AcquireReadOnlyMeshData(validMeshes);
            meshDataAcquired = true;

            verticesV3 = new NativeArray<Vector3>(totalVerts, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            normalsV3 = new NativeArray<Vector3>(totalVerts, Allocator.TempJob, NativeArrayOptions.ClearMemory);
            colorsV4 = new NativeArray<Color>(totalVerts, Allocator.TempJob, NativeArrayOptions.ClearMemory);

            for (int v = 0; v < validMeshes.Count; v++)
            {
                int faceIndex = validToFace[v];
                int offset = faceVertexOffsetHost[faceIndex];
                int vc = faceStrideHost[faceIndex] * faceStrideHost[faceIndex];
                Mesh.MeshData md = meshDataArray[v];

                md.GetVertices(verticesV3.GetSubArray(offset, vc));
                if (md.HasVertexAttribute(VertexAttribute.Normal))
                    md.GetNormals(normalsV3.GetSubArray(offset, vc));
                if (md.HasVertexAttribute(VertexAttribute.Color))
                    md.GetColors(colorsV4.GetSubArray(offset, vc));
            }

            meshDataArray.Dispose();
            meshDataAcquired = false;

            faceStrides = new NativeArray<int>(faceStrideHost, Allocator.TempJob);
            faceVertexOffsets = new NativeArray<int>(faceVertexOffsetHost, Allocator.TempJob);
            profileData = BuildProfileScatterData();
            const int MaxCandidateSlotsPerBatch = 262144;
            int patchesPerBatch = Mathf.Max(1, MaxCandidateSlotsPerBatch / maxCandidatesPerPatch);
            NativeArray<float3> faceVertices = verticesV3.Reinterpret<float3>();
            NativeArray<float3> faceNormals = normalsV3.Reinterpret<float3>();
            NativeArray<float4> faceColors = colorsV4.Reinterpret<float4>();

            int sampledCandidates = 0;
            int rejectedUnsuitable = 0;
            int rejectedSpacing = 0;

            for (int patchStart = 0; patchStart < patchCount; patchStart += patchesPerBatch)
            {
                int currentBatchPatchCount = Mathf.Min(patchesPerBatch, patchCount - patchStart);
                candidates = new NativeArray<TreeScatterCandidate>(currentBatchPatchCount * maxCandidatesPerPatch, Allocator.TempJob, NativeArrayOptions.ClearMemory);

                ScatterCandidatesJob job = new ScatterCandidatesJob
                {
                    PatchStartIndex = patchStart,
                    PatchResolution = patchResolution,
                    MaxCandidatesPerPatch = maxCandidatesPerPatch,
                    TotalDensity = totalDensity,
                    SurfaceOffset = config.surfaceOffset,
                    PlanetSeed = unchecked((uint)planetSeed),
                    Noise = PlanetNoiseJobSettingsFactory.Create(planetSettings.noise),
                    FaceVertexOffsets = faceVertexOffsets,
                    FaceStrides = faceStrides,
                    FaceVertices = faceVertices,
                    FaceNormals = faceNormals,
                    FaceColors = faceColors,
                    Profiles = profileData,
                    Candidates = candidates
                };

                job.Schedule(currentBatchPatchCount, 16).Complete();

                for (int patchLocal = 0; patchLocal < currentBatchPatchCount; patchLocal++)
                {
                    int slotBase = patchLocal * maxCandidatesPerPatch;
                    for (int s = 0; s < maxCandidatesPerPatch; s++)
                    {
                        TreeScatterCandidate c = candidates[slotBase + s];
                        if (c.Valid == 0)
                            continue;

                        sampledCandidates++;
                        if (c.Valid != 1)
                        {
                            rejectedUnsuitable++;
                            continue;
                        }

                        Vector3 localPosition = new Vector3(c.LocalPosition.x, c.LocalPosition.y, c.LocalPosition.z);
                        Vector3 localUp = new Vector3(c.LocalUp.x, c.LocalUp.y, c.LocalUp.z);
                        FractalTreeProfile profile = runtimeDefinitions[c.DefinitionIndex].Source;
                        float requiredSpacing = Mathf.Max(0.1f, profile.minimumSpacing);

                        if (!IsSpacingAllowed(localPosition, requiredSpacing, spacingCellSize))
                        {
                            rejectedSpacing++;
                            continue;
                        }

                        TreeInstanceData instance = new TreeInstanceData
                        {
                            Id = instances.Count,
                            DefinitionIndex = c.DefinitionIndex,
                            VariantIndex = c.VariantIndex,
                            LocalPosition = localPosition,
                            LocalUp = localUp,
                            YawDegrees = c.YawDegrees,
                            Scale = c.Scale,
                            GroundColor = new Color(c.GroundColor.x, c.GroundColor.y, c.GroundColor.z, c.GroundColor.w),
                            LeafColor = new Color(c.LeafColor.x, c.LeafColor.y, c.LeafColor.z, c.LeafColor.w),
                            TrunkColor = new Color(c.TrunkColor.x, c.TrunkColor.y, c.TrunkColor.z, c.TrunkColor.w),
                            ActiveInteractive = false,
                            Removed = false
                        };

                        instances.Add(instance);
                        AddSpacingCell(instance.Id, localPosition, spacingCellSize);
                    }
                }

                candidates.Dispose();
                candidates = default;
            }

            BuildChunks();

            Debug.Log(
                $"Planet tree placement candidates={sampledCandidates}, accepted={instances.Count}, rejectedUnsuitable={rejectedUnsuitable}, rejectedSpacing={rejectedSpacing}.",
                config);
        }
        finally
        {
            if (meshDataAcquired)
                meshDataArray.Dispose();
            if (verticesV3.IsCreated) verticesV3.Dispose();
            if (normalsV3.IsCreated) normalsV3.Dispose();
            if (colorsV4.IsCreated) colorsV4.Dispose();
            if (faceStrides.IsCreated) faceStrides.Dispose();
            if (faceVertexOffsets.IsCreated) faceVertexOffsets.Dispose();
            if (profileData.IsCreated) profileData.Dispose();
            if (candidates.IsCreated) candidates.Dispose();
        }
    }

    private NativeArray<TreeScatterProfileData> BuildProfileScatterData()
    {
        NativeArray<TreeScatterProfileData> data = new NativeArray<TreeScatterProfileData>(runtimeDefinitions.Length, Allocator.TempJob);
        for (int i = 0; i < runtimeDefinitions.Length; i++)
        {
            RuntimeTreeDefinition definition = runtimeDefinitions[i];
            FractalTreeProfile p = definition.Source;
            data[i] = new TreeScatterProfileData
            {
                MaxSlope = p.maxSlope,
                SuitabilityBlend = p.suitabilityBlend,
                LandHeightRange = new float2(p.landHeightRange.x, p.landHeightRange.y),
                MoistureRange = new float2(p.moistureRange.x, p.moistureRange.y),
                TemperatureRange = new float2(p.temperatureRange.x, p.temperatureRange.y),
                PlainMaskRange = new float2(p.plainMaskRange.x, p.plainMaskRange.y),
                MountainMaskRange = new float2(p.mountainMaskRange.x, p.mountainMaskRange.y),
                PlateauMaskRange = new float2(p.plateauMaskRange.x, p.plateauMaskRange.y),
                CanyonMaskRange = new float2(p.canyonMaskRange.x, p.canyonMaskRange.y),
                ForestNoiseScale = p.forestNoiseScale,
                ForestNoiseThreshold = p.forestNoiseThreshold,
                ForestNoiseBlend = p.forestNoiseBlend,
                DensityPerSquareMeter = p.densityPerSquareMeter,
                ScaleRange = new float2(p.scaleRange.x, p.scaleRange.y),
                MinimumSpacing = p.minimumSpacing,
                VariantCount = definition.EffectiveVariantCount,
                LeafColorMin = new float4(p.leafColorMin.r, p.leafColorMin.g, p.leafColorMin.b, p.leafColorMin.a),
                LeafColorMax = new float4(p.leafColorMax.r, p.leafColorMax.g, p.leafColorMax.b, p.leafColorMax.a),
                TrunkColor = new float4(p.trunkColor.r, p.trunkColor.g, p.trunkColor.b, p.trunkColor.a)
            };
        }
        return data;
    }

    private float CalculateTotalDensity()
    {
        float density = 0f;
        for (int i = 0; i < runtimeDefinitions.Length; i++)
            density += Mathf.Max(0f, runtimeDefinitions[i].Source.densityPerSquareMeter);
        return density;
    }

    private float CalculateSpacingCellSize()
    {
        float spacing = 1f;
        for (int i = 0; i < runtimeDefinitions.Length; i++)
            spacing = Mathf.Max(spacing, runtimeDefinitions[i].Source.minimumSpacing);
        return spacing;
    }

    private bool IsSpacingAllowed(Vector3 localPosition, float requiredSpacing, float spacingCellSize)
    {
        Vector3Int key = PositionToCell(localPosition, spacingCellSize);
        int searchRadius = Mathf.Max(1, Mathf.CeilToInt(requiredSpacing / spacingCellSize));

        for (int z = -searchRadius; z <= searchRadius; z++)
        {
            for (int y = -searchRadius; y <= searchRadius; y++)
            {
                for (int x = -searchRadius; x <= searchRadius; x++)
                {
                    Vector3Int neighborKey = new Vector3Int(key.x + x, key.y + y, key.z + z);
                    if (!spacingCells.TryGetValue(neighborKey, out List<int> neighborInstances))
                        continue;

                    for (int i = 0; i < neighborInstances.Count; i++)
                    {
                        TreeInstanceData neighbor = instances[neighborInstances[i]];
                        float neighborSpacing = runtimeDefinitions[neighbor.DefinitionIndex].Source.minimumSpacing;
                        float spacing = Mathf.Max(requiredSpacing, neighborSpacing);
                        if ((neighbor.LocalPosition - localPosition).sqrMagnitude < spacing * spacing)
                            return false;
                    }
                }
            }
        }

        return true;
    }

    private void AddSpacingCell(int instanceIndex, Vector3 localPosition, float spacingCellSize)
    {
        Vector3Int key = PositionToCell(localPosition, spacingCellSize);
        if (!spacingCells.TryGetValue(key, out List<int> cellInstances))
        {
            cellInstances = new List<int>();
            spacingCells.Add(key, cellInstances);
        }

        cellInstances.Add(instanceIndex);
    }

    private static Vector3Int PositionToCell(Vector3 position, float cellSize)
    {
        cellSize = Mathf.Max(0.001f, cellSize);
        return new Vector3Int(
            Mathf.FloorToInt(position.x / cellSize),
            Mathf.FloorToInt(position.y / cellSize),
            Mathf.FloorToInt(position.z / cellSize));
    }

    private void BuildChunks()
    {
        chunks.Clear();
        Dictionary<Vector3Int, int> chunkLookup = new Dictionary<Vector3Int, int>();
        float chunkSize = Mathf.Max(1f, config.chunkSizeMeters);

        for (int i = 0; i < instances.Count; i++)
        {
            TreeInstanceData instance = instances[i];
            RuntimeTreeDefinition definition = runtimeDefinitions[instance.DefinitionIndex];
            Vector3Int key = PositionToCell(instance.LocalPosition, chunkSize);

            if (!chunkLookup.TryGetValue(key, out int chunkIndex))
            {
                chunkIndex = chunks.Count;
                chunkLookup.Add(key, chunkIndex);
                chunks.Add(new TreeChunk
                {
                    Key = key,
                    LocalBounds = new Bounds(instance.LocalPosition, Vector3.zero),
                    InstanceIndices = new List<int>()
                });
            }

            TreeChunk chunk = chunks[chunkIndex];
            float radius = definition.Library.BoundsRadius[instance.VariantIndex] * instance.Scale + Mathf.Max(0f, config.surfaceOffset);
            chunk.LocalBounds.Encapsulate(new Bounds(instance.LocalPosition, Vector3.one * radius * 2f));
            chunk.InstanceIndices.Add(i);
        }
    }

    private void BuildDrawBuckets()
    {
        runtimeShadowProxyMaterial = CreateRuntimeShadowProxyMaterial();
        runtimeOpaqueMassFoliageMaterial = config.useOpaqueMassFoliage ? CreateRuntimeOpaqueMassFoliageMaterial() : null;

        List<TreeDrawBucket> builtDraws = new List<TreeDrawBucket>();
        int visibilityBucketIndex = 0;

        for (int definitionIndex = 0; definitionIndex < runtimeDefinitions.Length; definitionIndex++)
        {
            RuntimeTreeDefinition definition = runtimeDefinitions[definitionIndex];
            int variantCount = Mathf.Min(definition.Library.VariantCount, Mathf.Max(1, definition.EffectiveVariantCount));
            int lodCount = Mathf.Max(1, definition.Library.RenderLodCount);
            definition.RenderLodCount = lodCount;
            definition.RenderBucketLodIndicesByVariant = new Vector4[variantCount];
            definition.ShadowBucketIndex = -1;
            definition.OpaqueMassFoliageBucketIndex = -1;

            Mesh massFoliageMesh = null;
            int massFoliageSourceVariantIndex = 0;
            bool useMassFoliage = config.useOpaqueMassFoliage
                && runtimeOpaqueMassFoliageMaterial != null
                && lodCount > 1
                && config.opaqueMassFoliageStartLod < lodCount;

            if (useMassFoliage)
            {
                for (int variantIndex = 0; variantIndex < variantCount; variantIndex++)
                {
                    Mesh candidate = definition.Library.GetShadowProxyMesh(variantIndex);
                    if (candidate == null)
                        continue;

                    massFoliageMesh = candidate;
                    massFoliageSourceVariantIndex = variantIndex;
                    break;
                }

                if (massFoliageMesh != null)
                {
                    definition.OpaqueMassFoliageBucketIndex = visibilityBucketIndex++;
                    AddDrawBucket(
                        builtDraws,
                        definition.OpaqueMassFoliageBucketIndex,
                        definitionIndex,
                        massFoliageSourceVariantIndex,
                        config.opaqueMassFoliageStartLod,
                        massFoliageMesh,
                        0,
                        runtimeOpaqueMassFoliageMaterial,
                        false,
                        false,
                        true);
                }
                else
                {
                    useMassFoliage = false;
                }
            }

            for (int variantIndex = 0; variantIndex < variantCount; variantIndex++)
            {
                Vector4 lodBucketIndices = new Vector4(-1f, -1f, -1f, -1f);

                for (int lodIndex = 0; lodIndex < lodCount; lodIndex++)
                {
                    if (lodIndex >= 4)
                        break;

                    if (useMassFoliage && lodIndex >= config.opaqueMassFoliageStartLod && definition.OpaqueMassFoliageBucketIndex >= 0)
                    {
                        lodBucketIndices[lodIndex] = definition.OpaqueMassFoliageBucketIndex;
                        continue;
                    }

                    Mesh mesh = definition.Library.GetRenderMesh(variantIndex, lodIndex);
                    int bucketIndex = visibilityBucketIndex++;
                    lodBucketIndices[lodIndex] = bucketIndex;
                    if (mesh == null)
                        continue;

                    bool billboardLod = lodIndex == lodCount - 1 && lodCount > 1;
                    if (billboardLod)
                    {
                        Material material = definition.BillboardMaterial != null
                            ? definition.BillboardMaterial
                            : definition.IndirectLeafMaterial != null
                            ? definition.IndirectLeafMaterial
                            : definition.IndirectTrunkMaterial;
                        AddDrawBucket(builtDraws, bucketIndex, definitionIndex, variantIndex, lodIndex, mesh, 0, material, false, true, false);
                        continue;
                    }

                    AddDrawBucket(builtDraws, bucketIndex, definitionIndex, variantIndex, lodIndex, mesh, 0, definition.IndirectTrunkMaterial, false, false, false);
                    if (mesh.subMeshCount >= 2)
                        AddDrawBucket(builtDraws, bucketIndex, definitionIndex, variantIndex, lodIndex, mesh, 1, definition.IndirectLeafMaterial, false, false, false);
                }

                definition.RenderBucketLodIndicesByVariant[variantIndex] = lodBucketIndices;
            }
        }

        renderBucketCount = visibilityBucketIndex;

        for (int definitionIndex = 0; definitionIndex < runtimeDefinitions.Length; definitionIndex++)
        {
            RuntimeTreeDefinition definition = runtimeDefinitions[definitionIndex];
            int variantCount = Mathf.Min(definition.Library.VariantCount, Mathf.Max(1, definition.EffectiveVariantCount));

            if (!config.castShadows || runtimeShadowProxyMaterial == null)
            {
                definition.ShadowBucketIndex = -1;
                continue;
            }

            int shadowBucketIndex = visibilityBucketIndex++;
            definition.ShadowBucketIndex = shadowBucketIndex;

            if (config.collapseShadowBucketsPerProfile)
            {
                Mesh proxyMesh = null;
                int sourceVariantIndex = 0;
                for (int variantIndex = 0; variantIndex < variantCount; variantIndex++)
                {
                    Mesh candidate = definition.Library.GetShadowProxyMesh(variantIndex);
                    if (candidate != null)
                    {
                        proxyMesh = candidate;
                        sourceVariantIndex = variantIndex;
                        break;
                    }
                }

                AddDrawBucket(builtDraws, shadowBucketIndex, definitionIndex, sourceVariantIndex, -1, proxyMesh, 0, runtimeShadowProxyMaterial, true, false, false);
            }
            else
            {
                // Non-collapsed mode retains per-variant shadow mesh choice but shares visibility bucket.
                Mesh proxyMesh = definition.Library.GetShadowProxyMesh(0);
                AddDrawBucket(builtDraws, shadowBucketIndex, definitionIndex, 0, -1, proxyMesh, 0, runtimeShadowProxyMaterial, true, false, false);
            }
        }

        builtDraws.Sort(DrawBucketComparer);

        shadowBucketCount = visibilityBucketIndex - renderBucketCount;
        totalBucketCount = visibilityBucketIndex;
        drawBuckets = builtDraws.ToArray();
        totalDrawCallCount = drawBuckets.Length;

        if (config.logDrawBucketDiagnostics)
            LogDrawBucketDiagnostics();
    }

    private void LogDrawBucketDiagnostics()
    {
        int zeroMeshBuckets = 0;
        int nonShadowBuckets = 0;
        int billboardBuckets = 0;
        int opaqueMassFoliageBuckets = 0;
        for (int i = 0; i < drawBuckets.Length; i++)
        {
            TreeDrawBucket bucket = drawBuckets[i];
            if (bucket.Mesh == null || bucket.Material == null)
                zeroMeshBuckets++;
            if (!bucket.ShadowOnly)
                nonShadowBuckets++;
            if (bucket.Billboard)
                billboardBuckets++;
            if (bucket.OpaqueMassFoliage)
                opaqueMassFoliageBuckets++;
        }

        string variantSummary = string.Empty;
        for (int i = 0; i < runtimeDefinitions.Length; i++)
        {
            RuntimeTreeDefinition definition = runtimeDefinitions[i];
            if (i > 0)
                variantSummary += ", ";

            variantSummary += definition.Source.displayName + "="
                + definition.EffectiveVariantCount.ToString(CultureInfo.InvariantCulture)
                + "/" + definition.Library.VariantCount.ToString(CultureInfo.InvariantCulture);
        }

        Debug.Log(
            "Tree draw bucket diagnostics: "
            + $"profiles={runtimeDefinitions.Length}, variants(effective/library)=[{variantSummary}], "
            + $"renderBuckets={renderBucketCount}, shadowBuckets={shadowBucketCount}, totalBuckets={totalBucketCount}, "
            + $"drawCalls={totalDrawCallCount}, renderDraws={nonShadowBuckets}, billboardDraws={billboardBuckets}, "
            + $"opaqueMassFoliageDraws={opaqueMassFoliageBuckets}, "
            + $"emptyDrawBuckets={zeroMeshBuckets}, collapseShadowBucketsPerProfile={config.collapseShadowBucketsPerProfile}, "
            + $"maxRenderVariantsPerProfile={config.maxRenderVariantsPerProfile}, useOpaqueMassFoliage={config.useOpaqueMassFoliage}, "
            + $"opaqueMassFoliageStartLod={config.opaqueMassFoliageStartLod}.",
            config);
    }

    private static void AddDrawBucket(
        List<TreeDrawBucket> buckets,
        int visibilityBucketIndex,
        int definitionIndex,
        int variantIndex,
        int lodIndex,
        Mesh mesh,
        int submeshIndex,
        Material material,
        bool shadowOnly,
        bool billboard,
        bool opaqueMassFoliage)
    {
        if (mesh == null || material == null || submeshIndex < 0 || submeshIndex >= mesh.subMeshCount)
            return;

        buckets.Add(new TreeDrawBucket
        {
            VisibilityBucketIndex = visibilityBucketIndex,
            DefinitionIndex = definitionIndex,
            VariantIndex = variantIndex,
            LodIndex = lodIndex,
            Mesh = mesh,
            SubmeshIndex = submeshIndex,
            Material = material,
            ShadowOnly = shadowOnly,
            Billboard = billboard,
            OpaqueMassFoliage = opaqueMassFoliage
        });
    }

    private void CreateGpuBuffers()
    {
        ReleaseBuffers();

        if (instances.Count == 0 || totalBucketCount == 0 || totalDrawCallCount == 0)
            return;

        visibleInstancesPerBucketCapacity = Mathf.Max(1, Mathf.Min(config.visibleInstancesPerBucketCapacity, instances.Count));
        sourceInstancesGpu = new TreeSourceInstanceGpu[instances.Count];
        for (int i = 0; i < instances.Count; i++)
            sourceInstancesGpu[i] = BuildSourceInstanceGpu(instances[i]);

        int visibleCapacity = checked(totalBucketCount * visibleInstancesPerBucketCapacity);
        treeInstanceBuffer = new ComputeBuffer(instances.Count, Marshal.SizeOf<TreeSourceInstanceGpu>(), ComputeBufferType.Structured);
        visibleTreeBuffer = new ComputeBuffer(visibleCapacity, Marshal.SizeOf<VisibleTreeInstanceGpu>(), ComputeBufferType.Structured);
        countersBuffer = new ComputeBuffer(totalBucketCount, sizeof(uint), ComputeBufferType.Structured);
        argsBuffer = new ComputeBuffer(totalDrawCallCount * ArgsUintCount, sizeof(uint), ComputeBufferType.IndirectArguments | ComputeBufferType.Structured);
        argsVisibilityBucketBuffer = new ComputeBuffer(totalDrawCallCount, sizeof(uint), ComputeBufferType.Structured);

        treeInstanceBuffer.SetData(sourceInstancesGpu);
        clearedCounters = new uint[totalBucketCount];
        countersBuffer.SetData(clearedCounters);

        indirectArgs = new uint[totalDrawCallCount * ArgsUintCount];
        uint[] argsVisibilityBuckets = new uint[totalDrawCallCount];
        for (int i = 0; i < totalDrawCallCount; i++)
        {
            TreeDrawBucket bucket = drawBuckets[i];
            int argsOffset = i * ArgsUintCount;
            indirectArgs[argsOffset + 0] = bucket.Mesh != null ? bucket.Mesh.GetIndexCount(bucket.SubmeshIndex) : 0u;
            indirectArgs[argsOffset + 1] = 0u;
            indirectArgs[argsOffset + 2] = bucket.Mesh != null ? bucket.Mesh.GetIndexStart(bucket.SubmeshIndex) : 0u;
            indirectArgs[argsOffset + 3] = bucket.Mesh != null ? bucket.Mesh.GetBaseVertex(bucket.SubmeshIndex) : 0u;
            indirectArgs[argsOffset + 4] = 0u;
            argsVisibilityBuckets[i] = (uint)Mathf.Max(0, bucket.VisibilityBucketIndex);
        }

        argsBuffer.SetData(indirectArgs);
        argsVisibilityBucketBuffer.SetData(argsVisibilityBuckets);

        for (int i = 0; i < drawBuckets.Length; i++)
        {
            TreeDrawBucket bucket = drawBuckets[i];
            if (bucket.Mesh == null || bucket.Material == null)
                continue;

            MaterialPropertyBlock block = new MaterialPropertyBlock();
            block.SetBuffer(VisibleTreeInstancesProperty, visibleTreeBuffer);
            block.SetInt(VisibleTreeInstanceOffsetProperty, bucket.VisibilityBucketIndex * visibleInstancesPerBucketCapacity);
            bucket.PropertyBlock = block;
        }
    }

    private TreeSourceInstanceGpu BuildSourceInstanceGpu(TreeInstanceData instance)
    {
        RuntimeTreeDefinition definition = runtimeDefinitions[instance.DefinitionIndex];
        Vector4 renderBucketLodIndices = definition.RenderBucketLodIndicesByVariant != null && instance.VariantIndex < definition.RenderBucketLodIndicesByVariant.Length
            ? definition.RenderBucketLodIndicesByVariant[instance.VariantIndex]
            : new Vector4(-1f, -1f, -1f, -1f);
        int shadowBucketIndex = definition.ShadowBucketIndex;

        uint flags = 0u;
        if (instance.Removed)
            flags |= TreeFlagRemoved;
        if (instance.ActiveInteractive)
            flags |= TreeFlagInteractiveActive;

        return new TreeSourceInstanceGpu
        {
            LocalPositionScale = new Vector4(instance.LocalPosition.x, instance.LocalPosition.y, instance.LocalPosition.z, instance.Scale),
            LocalUpYaw = new Vector4(instance.LocalUp.x, instance.LocalUp.y, instance.LocalUp.z, instance.YawDegrees * Mathf.Deg2Rad),
            GroundColor = ColorToVector(instance.GroundColor),
            LeafColor = ColorToVector(instance.LeafColor),
            TrunkColor = ColorToVector(instance.TrunkColor),
            BucketData = new Vector4(
                shadowBucketIndex >= 0 ? shadowBucketIndex : -1f,
                Mathf.Max(1, definition.RenderLodCount),
                flags,
                0f),
            BucketLodIndices = renderBucketLodIndices,
            CullingData = new Vector4(definition.Library.BoundsRadius[instance.VariantIndex] * instance.Scale, 0f, 0f, 0f)
        };
    }

    private void UploadSourceInstance(int instanceId)
    {
        if (instanceId < 0 || instanceId >= instances.Count || sourceInstancesGpu.Length != instances.Count)
            return;

        TreeSourceInstanceGpu source = BuildSourceInstanceGpu(instances[instanceId]);
        sourceInstancesGpu[instanceId] = source;
        if (treeInstanceBuffer == null)
            return;

        sourceInstanceUpdate[0] = source;
        treeInstanceBuffer.SetData(sourceInstanceUpdate, 0, instanceId, 1);
    }

    private void ReleaseBuffers()
    {
        counterReadbackPending = false;
        ReleaseBuffer(ref treeInstanceBuffer);
        ReleaseBuffer(ref visibleTreeBuffer);
        ReleaseBuffer(ref countersBuffer);
        ReleaseBuffer(ref argsBuffer);
        ReleaseBuffer(ref argsVisibilityBucketBuffer);
    }

    private static void ReleaseBuffer(ref ComputeBuffer buffer)
    {
        if (buffer == null)
            return;

        buffer.Release();
        buffer = null;
    }

    private void CreateRuntimeRoot()
    {
        DestroyRuntimeRoot();

        Transform parent = planet.GeneratedRoot != null ? planet.GeneratedRoot : planet.transform;
        GameObject rootObject = new GameObject("Generated Trees");
        rootObject.transform.SetParent(parent, false);
        runtimeRoot = rootObject.transform;
    }

    private void BuildVisibleChunks(Vector3 cameraWorld, Vector3 planetWorldCenter, Matrix4x4 localToWorld, float maxWorldScale)
    {
        visibleChunkIndices.Clear();

        float renderDistance = Mathf.Max(1f, config.renderDistance);
        float planetRadius = planetSettings.radius * maxWorldScale;
        float cameraPlanetDistance = Vector3.Distance(cameraWorld, planetWorldCenter);
        float backsideThreshold = cameraPlanetDistance > planetRadius && config.cullBackside
            ? -Mathf.Sqrt(1f - Mathf.Clamp01((planetRadius * planetRadius) / (cameraPlanetDistance * cameraPlanetDistance)))
            : -1f;
        Vector3 cameraDirection = NormalizeOrFallback(cameraWorld - planetWorldCenter, Vector3.up);

        for (int i = 0; i < chunks.Count; i++)
        {
            TreeChunk chunk = chunks[i];
            Bounds worldBounds = TransformBounds(localToWorld, chunk.LocalBounds);
            float distanceToChunk = Vector3.Distance(cameraWorld, worldBounds.ClosestPoint(cameraWorld));
            if (distanceToChunk > renderDistance)
                continue;

            Vector3 chunkDirection = NormalizeOrFallback(worldBounds.center - planetWorldCenter, cameraDirection);
            if (Vector3.Dot(chunkDirection, cameraDirection) < backsideThreshold)
                continue;

            if (!GeometryUtility.TestPlanesAABB(frustumPlanes, worldBounds))
                continue;

            visibleChunkIndices.Add(i);
        }
    }

    private void UpdateInteractiveObjects(Vector3 cameraWorld, Matrix4x4 localToWorld)
    {
        DeactivateDistantObjects(cameraWorld, localToWorld);

        if (config.maxActiveInteractiveTrees <= 0 || config.interactiveActivationDistance <= 0f)
            return;

        float activationDistanceSqr = config.interactiveActivationDistance * config.interactiveActivationDistance;

        for (int chunkSlot = 0; chunkSlot < visibleChunkIndices.Count; chunkSlot++)
        {
            if (activeObjects.Count >= config.maxActiveInteractiveTrees)
                return;

            TreeChunk chunk = chunks[visibleChunkIndices[chunkSlot]];
            for (int i = 0; i < chunk.InstanceIndices.Count; i++)
            {
                if (activeObjects.Count >= config.maxActiveInteractiveTrees)
                    return;

                TreeInstanceData instance = instances[chunk.InstanceIndices[i]];
                if (instance.Removed || activeObjects.ContainsKey(instance.Id))
                    continue;

                RuntimeTreeDefinition definition = runtimeDefinitions[instance.DefinitionIndex];
                if (!definition.Source.activatePrefabForInteraction)
                    continue;

                Vector3 worldPosition = localToWorld.MultiplyPoint3x4(instance.LocalPosition);
                if ((worldPosition - cameraWorld).sqrMagnitude > activationDistanceSqr)
                    continue;

                ActivateObject(instance, definition);
            }
        }
    }

    private void DeactivateDistantObjects(Vector3 cameraWorld, Matrix4x4 localToWorld)
    {
        deactivateScratch.Clear();
        float deactivateDistance = Mathf.Max(config.interactiveActivationDistance, config.interactiveDeactivateDistance);
        float deactivateDistanceSqr = deactivateDistance * deactivateDistance;

        foreach (KeyValuePair<int, GameObject> pair in activeObjects)
        {
            int instanceId = pair.Key;
            if (instanceId < 0 || instanceId >= instances.Count || instances[instanceId].Removed)
            {
                deactivateScratch.Add(instanceId);
                continue;
            }

            Vector3 worldPosition = localToWorld.MultiplyPoint3x4(instances[instanceId].LocalPosition);
            if ((worldPosition - cameraWorld).sqrMagnitude > deactivateDistanceSqr)
                deactivateScratch.Add(instanceId);
        }

        for (int i = 0; i < deactivateScratch.Count; i++)
        {
            int instanceId = deactivateScratch[i];
            if (activeObjects.TryGetValue(instanceId, out GameObject activeObject))
                DeactivateObject(instanceId, activeObject);
        }
    }

    private void ActivateObject(TreeInstanceData instance, RuntimeTreeDefinition definition)
    {
        Queue<GameObject> pool = definition.PoolByVariant[instance.VariantIndex];
        GameObject treeObject = pool.Count > 0 ? pool.Dequeue() : CreatePooledObject(definition, instance.VariantIndex);
        if (treeObject == null)
            return;

        treeObject.SetActive(true);
        treeObject.transform.SetParent(runtimeRoot, false);
        treeObject.transform.localPosition = instance.LocalPosition;
        treeObject.transform.localRotation = CreateSurfaceRotation(instance);
        treeObject.transform.localScale = Vector3.one * instance.Scale;

        PlanetTreeInstance treeInstance = treeObject.GetComponent<PlanetTreeInstance>();
        if (treeInstance != null)
        {
            treeInstance.Initialize(
                config,
                planet,
                instance.Id,
                instance.DefinitionIndex,
                instance.VariantIndex,
                definition.Source.displayName,
                instance.GroundColor,
                instance.LeafColor,
                instance.TrunkColor);
        }

        ApplyInstancePropertyBlocks(treeObject, instance);
        activeObjects[instance.Id] = treeObject;
        instance.ActiveInteractive = true;
        instances[instance.Id] = instance;
        UploadSourceInstance(instance.Id);
    }

    private GameObject CreatePooledObject(RuntimeTreeDefinition definition, int variantIndex)
    {
        Mesh mesh = definition.Library.Variants[variantIndex]?.Mesh;
        if (mesh == null)
            return null;

        GameObject wrapper = new GameObject($"{definition.Source.displayName} Tree V{variantIndex}");
        wrapper.layer = config.layer;
        wrapper.transform.SetParent(runtimeRoot, false);
        wrapper.AddComponent<PlanetTreeInstance>();

        GameObject visual = new GameObject("Visual");
        visual.transform.SetParent(wrapper.transform, false);
        visual.layer = config.layer;

        MeshFilter meshFilter = visual.AddComponent<MeshFilter>();
        meshFilter.sharedMesh = mesh;

        MeshRenderer meshRenderer = visual.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterials = ResolvePooledMaterials(definition, mesh);
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = config.receiveShadows;

        if (definition.Source.addGeneratedCapsuleCollider)
        {
            CapsuleCollider capsule = wrapper.AddComponent<CapsuleCollider>();
            capsule.radius = ResolveColliderRadius(definition, variantIndex);
            capsule.height = ResolveColliderHeight(definition, variantIndex);
            capsule.center = new Vector3(0f, ResolveColliderCenterY(definition, variantIndex, capsule.height), 0f);
        }

        wrapper.SetActive(false);
        return wrapper;
    }

    private Material[] ResolvePooledMaterials(RuntimeTreeDefinition definition, Mesh mesh)
    {
        int submeshCount = Mathf.Max(1, mesh.subMeshCount);
        Material[] materials = new Material[submeshCount];
        materials[0] = definition.TrunkMaterial;
        for (int i = 1; i < submeshCount; i++)
            materials[i] = definition.LeafMaterial != null ? definition.LeafMaterial : runtimeShadowProxyMaterial;
        return materials;
    }

    private float ResolveColliderRadius(RuntimeTreeDefinition definition, int variantIndex)
    {
        if (definition.Source.generatedColliderRadius > 0f)
            return definition.Source.generatedColliderRadius;

        Bounds bounds = definition.Library.LocalBounds[variantIndex];
        return Mathf.Max(0.15f, Mathf.Max(bounds.extents.x, bounds.extents.z) * 0.35f);
    }

    private float ResolveColliderHeight(RuntimeTreeDefinition definition, int variantIndex)
    {
        if (definition.Source.generatedColliderHeight > 0f)
            return definition.Source.generatedColliderHeight;

        return Mathf.Max(1f, definition.Library.LocalBounds[variantIndex].size.y);
    }

    private float ResolveColliderCenterY(RuntimeTreeDefinition definition, int variantIndex, float height)
    {
        if (definition.Source.generatedColliderCenterY > 0f)
            return definition.Source.generatedColliderCenterY;

        return definition.Library.LocalBounds[variantIndex].center.y;
    }

    private void ApplyInstancePropertyBlocks(GameObject treeObject, TreeInstanceData instance)
    {
        MeshRenderer[] renderers = treeObject.GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            MeshRenderer meshRenderer = renderers[i];
            propertyBlock.Clear();
            meshRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor(GroundColorProperty, instance.GroundColor);
            propertyBlock.SetColor(LeafColorProperty, instance.LeafColor);
            propertyBlock.SetColor(TrunkColorProperty, instance.TrunkColor);
            meshRenderer.SetPropertyBlock(propertyBlock);
        }
    }

    private void DeactivateObject(int instanceId, GameObject treeObject)
    {
        activeObjects.Remove(instanceId);
        if (treeObject == null)
            return;

        PlanetTreeInstance treeInstance = treeObject.GetComponent<PlanetTreeInstance>();
        int definitionIndex = treeInstance != null ? treeInstance.DefinitionIndex : -1;
        int variantIndex = treeInstance != null ? treeInstance.VariantIndex : -1;
        if (instanceId >= 0 && instanceId < instances.Count)
        {
            TreeInstanceData instance = instances[instanceId];
            instance.ActiveInteractive = false;
            instances[instanceId] = instance;
            UploadSourceInstance(instanceId);
        }

        treeObject.SetActive(false);

        if (definitionIndex >= 0 && definitionIndex < runtimeDefinitions.Length
            && variantIndex >= 0 && variantIndex < runtimeDefinitions[definitionIndex].PoolByVariant.Length)
        {
            runtimeDefinitions[definitionIndex].PoolByVariant[variantIndex].Enqueue(treeObject);
        }
        else
        {
            DestroyRuntimeObject(treeObject);
        }
    }

    private void DeactivateAllObjects()
    {
        foreach (KeyValuePair<int, GameObject> pair in activeObjects)
        {
            if (pair.Value != null)
                pair.Value.SetActive(false);
        }

        activeObjects.Clear();

        for (int i = 0; i < runtimeDefinitions.Length; i++)
        {
            Queue<GameObject>[] pools = runtimeDefinitions[i].PoolByVariant;
            if (pools == null)
                continue;

            for (int v = 0; v < pools.Length; v++)
            {
                Queue<GameObject> queue = pools[v];
                if (queue == null)
                    continue;

                while (queue.Count > 0)
                {
                    GameObject pooledObject = queue.Dequeue();
                    if (pooledObject != null)
                        DestroyRuntimeObject(pooledObject);
                }
            }
        }
    }

    private void StoreFrustumPlaneData()
    {
        for (int i = 0; i < frustumPlanes.Length; i++)
        {
            Plane plane = frustumPlanes[i];
            Vector3 normal = plane.normal;
            frustumPlaneData[i] = new Vector4(normal.x, normal.y, normal.z, plane.distance);
        }
    }

    private void DispatchTreeCulling(Vector3 cameraWorld, Vector3 planetWorldCenter, Matrix4x4 localToWorld, float maxWorldScale)
    {
        cullingShader.SetInt(BucketCountProperty, totalBucketCount);
        cullingShader.SetBuffer(clearCountersKernelIndex, TreeCountersProperty, countersBuffer);
        cullingShader.Dispatch(clearCountersKernelIndex, Mathf.CeilToInt((float)totalBucketCount / TreeCullThreadGroupSize), 1, 1);

        float renderDistance = Mathf.Max(1f, config.renderDistance);
        float planetRadius = planetSettings.radius * maxWorldScale;
        float cameraPlanetDistance = Vector3.Distance(cameraWorld, planetWorldCenter);
        float backsideThreshold = cameraPlanetDistance > planetRadius && config.cullBackside
            ? -Mathf.Sqrt(1f - Mathf.Clamp01((planetRadius * planetRadius) / (cameraPlanetDistance * cameraPlanetDistance)))
            : -1f;

        cullingShader.SetBuffer(cullTreesKernelIndex, TreeInstancesProperty, treeInstanceBuffer);
        cullingShader.SetBuffer(cullTreesKernelIndex, VisibleTreeInstancesProperty, visibleTreeBuffer);
        cullingShader.SetBuffer(cullTreesKernelIndex, TreeCountersProperty, countersBuffer);
        cullingShader.SetInt(TreeInstanceCountProperty, instances.Count);
        cullingShader.SetInt(BucketCountProperty, totalBucketCount);
        cullingShader.SetInt(VisibleCapacityPerBucketProperty, visibleInstancesPerBucketCapacity);
        cullingShader.SetInt(CastShadowsProperty, config.castShadows ? 1 : 0);
        cullingShader.SetVectorArray(FrustumPlanesProperty, frustumPlaneData);
        cullingShader.SetMatrix(PlanetLocalToWorldProperty, localToWorld);
        cullingShader.SetFloat(PlanetMaxScaleProperty, maxWorldScale);
        cullingShader.SetVector(CameraWorldProperty, new Vector4(cameraWorld.x, cameraWorld.y, cameraWorld.z, 0f));
        cullingShader.SetVector(PlanetCenterProperty, new Vector4(planetWorldCenter.x, planetWorldCenter.y, planetWorldCenter.z, 0f));
        cullingShader.SetFloat(BacksideCosThresholdProperty, backsideThreshold);
        cullingShader.SetVector(LodDistancesProperty, new Vector4(config.lod0Distance, config.lod1Distance, config.lod2Distance, renderDistance));
        cullingShader.SetFloat(ShadowDistanceProperty, Mathf.Max(1f, config.shadowDistance));
        cullingShader.Dispatch(cullTreesKernelIndex, Mathf.CeilToInt((float)instances.Count / TreeCullThreadGroupSize), 1, 1);

        cullingShader.SetBuffer(finalizeTreeArgsKernelIndex, TreeCountersProperty, countersBuffer);
        cullingShader.SetBuffer(finalizeTreeArgsKernelIndex, DrawArgsProperty, argsBuffer);
        cullingShader.SetBuffer(finalizeTreeArgsKernelIndex, ArgsVisibilityBucketIndicesProperty, argsVisibilityBucketBuffer);
        cullingShader.SetInt(DrawCallCountProperty, totalDrawCallCount);
        cullingShader.SetInt(VisibleCapacityPerBucketProperty, visibleInstancesPerBucketCapacity);
        cullingShader.Dispatch(finalizeTreeArgsKernelIndex, Mathf.CeilToInt((float)totalDrawCallCount / TreeCullThreadGroupSize), 1, 1);
    }

    private void DrawVisibleInstances(Camera camera, Matrix4x4 planetLocalToWorld, Vector3 planetWorldCenter, float maxWorldScale)
    {
        Bounds drawBounds = BuildPlanetDrawBounds(planetWorldCenter, maxWorldScale);

        for (int i = 0; i < drawBuckets.Length; i++)
        {
            TreeDrawBucket bucket = drawBuckets[i];
            if (bucket.Mesh == null || bucket.Material == null || bucket.PropertyBlock == null)
                continue;

            bucket.PropertyBlock.SetMatrix(PlanetLocalToWorldProperty, planetLocalToWorld);

            Graphics.DrawMeshInstancedIndirect(
                bucket.Mesh,
                bucket.SubmeshIndex,
                bucket.Material,
                drawBounds,
                argsBuffer,
                i * ArgsUintCount * sizeof(uint),
                bucket.PropertyBlock,
                bucket.ShadowOnly ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.Off,
                !bucket.ShadowOnly && config.receiveShadows,
                config.layer,
                camera);

            DrawCallCount++;
        }
    }

    private void UpdateCounterReadback()
    {
        if (counterReadbackPending)
        {
            if (!counterReadback.done)
                return;

            if (!counterReadback.hasError)
            {
                NativeArray<uint> data = counterReadback.GetData<uint>();
                ulong visible = 0UL;
                int count = Mathf.Min(renderBucketCount, data.Length);
                for (int i = 0; i < count; i++)
                    visible += Math.Min(data[i], (uint)visibleInstancesPerBucketCapacity);

                VisibleInstanceCount = visible > int.MaxValue ? int.MaxValue : (int)visible;
            }

            counterReadbackPending = false;
        }

        if (!counterReadbackPending && countersBuffer != null)
        {
            counterReadback = AsyncGPUReadback.Request(countersBuffer);
            counterReadbackPending = true;
        }
    }

    private Bounds BuildPlanetDrawBounds(Vector3 planetWorldCenter, float maxWorldScale)
    {
        float treeRadius = 1f;
        for (int d = 0; d < runtimeDefinitions.Length; d++)
        {
            RuntimeTreeDefinition definition = runtimeDefinitions[d];
            for (int v = 0; v < definition.Library.BoundsRadius.Length; v++)
                treeRadius = Mathf.Max(treeRadius, definition.Library.BoundsRadius[v] * Mathf.Max(definition.Source.scaleRange.x, definition.Source.scaleRange.y));
        }

        float elevation = planetSettings.noise != null ? Mathf.Max(0f, planetSettings.noise.elevationStrength) : 0f;
        float radius = (planetSettings.radius + elevation + treeRadius + Mathf.Max(0f, config.surfaceOffset)) * maxWorldScale;
        return new Bounds(planetWorldCenter, Vector3.one * radius * 2f);
    }

    private Quaternion CreateSurfaceRotation(TreeInstanceData instance)
    {
        Vector3 up = NormalizeOrFallback(instance.LocalUp, instance.LocalPosition);
        Quaternion alignToPlanetUp = Quaternion.FromToRotation(Vector3.up, up);
        Quaternion yaw = Quaternion.AngleAxis(instance.YawDegrees, up);
        return yaw * alignToPlanetUp;
    }

    private Camera ResolveCamera()
    {
        if (config.targetCamera != null)
            return config.targetCamera;

        Camera camera = Camera.main;
        if (camera != null)
            return camera;

        int cameraCount = Camera.allCamerasCount;
        if (cameraScratch.Length < cameraCount)
            cameraScratch = new Camera[cameraCount];

        Camera.GetAllCameras(cameraScratch);
        for (int i = 0; i < cameraCount; i++)
        {
            Camera candidate = cameraScratch[i];
            if (candidate != null && candidate.isActiveAndEnabled)
                return candidate;
        }

        return null;
    }


    private void ReleaseRuntimeMaterials()
    {
        for (int i = 0; i < runtimeDefinitions.Length; i++)
        {
            RuntimeTreeDefinition definition = runtimeDefinitions[i];
            if (definition == null)
                continue;

            if (definition.BillboardMaterial != null)
                DestroyRuntimeObject(definition.BillboardMaterial);

            definition.TrunkMaterial = null;
            definition.LeafMaterial = null;
            definition.IndirectTrunkMaterial = null;
            definition.IndirectLeafMaterial = null;
            definition.BillboardMaterial = null;
        }

        foreach (Material material in sharedInstancedMaterials.Values)
        {
            if (material != null)
                DestroyRuntimeObject(material);
        }
        sharedInstancedMaterials.Clear();

        foreach (Material material in sharedIndirectMaterials.Values)
        {
            if (material != null)
                DestroyRuntimeObject(material);
        }
        sharedIndirectMaterials.Clear();

        if (runtimeShadowProxyMaterial != null)
            DestroyRuntimeObject(runtimeShadowProxyMaterial);
        runtimeShadowProxyMaterial = null;

        if (runtimeOpaqueMassFoliageMaterial != null)
            DestroyRuntimeObject(runtimeOpaqueMassFoliageMaterial);
        runtimeOpaqueMassFoliageMaterial = null;
    }

    private void DisposeLibraries()
    {
        for (int i = 0; i < runtimeDefinitions.Length; i++)
        {
            RuntimeTreeDefinition definition = runtimeDefinitions[i];
            if (definition == null || definition.Library == null)
                continue;

            definition.Library.Dispose();
            definition.Library = null;
        }
    }

    private void DestroyRuntimeRoot()
    {
        if (runtimeRoot == null)
            return;

        DestroyRuntimeObject(runtimeRoot.gameObject);
        runtimeRoot = null;
    }

    private static void DestroyRuntimeObject(UnityEngine.Object value)
    {
        if (value == null)
            return;

        if (Application.isPlaying)
            UnityEngine.Object.Destroy(value);
        else
            UnityEngine.Object.DestroyImmediate(value);
    }

    private static Bounds TransformBounds(Matrix4x4 matrix, Bounds bounds)
    {
        Vector3 center = bounds.center;
        Vector3 extents = bounds.extents;
        Bounds transformed = new Bounds(matrix.MultiplyPoint3x4(center), Vector3.zero);

        for (int x = -1; x <= 1; x += 2)
        {
            for (int y = -1; y <= 1; y += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 corner = center + Vector3.Scale(extents, new Vector3(x, y, z));
                    transformed.Encapsulate(matrix.MultiplyPoint3x4(corner));
                }
            }
        }

        return transformed;
    }

    private static Vector3 NormalizeOrFallback(Vector3 value, Vector3 fallback)
    {
        if (value.sqrMagnitude > 0.000001f)
            return value.normalized;

        return fallback.sqrMagnitude > 0.000001f ? fallback.normalized : Vector3.up;
    }

    private static Vector4 ColorToVector(Color color)
    {
        return new Vector4(color.r, color.g, color.b, color.a);
    }

    private static float GetMaxWorldScale(Matrix4x4 matrix)
    {
        float x = new Vector3(matrix.m00, matrix.m10, matrix.m20).magnitude;
        float y = new Vector3(matrix.m01, matrix.m11, matrix.m21).magnitude;
        float z = new Vector3(matrix.m02, matrix.m12, matrix.m22).magnitude;
        return Mathf.Max(0.0001f, Mathf.Max(x, Mathf.Max(y, z)));
    }

    private sealed class RuntimeTreeDefinition
    {
        public int RuntimeIndex;
        public int ProfileIndex;
        public FractalTreeProfile Source;
        public FractalTreeLibrary Library;
        public Material TrunkMaterial;
        public Material LeafMaterial;
        public Material IndirectTrunkMaterial;
        public Material IndirectLeafMaterial;
        public Material BillboardMaterial;
        public Queue<GameObject>[] PoolByVariant;
        public int RenderLodCount;
        public int EffectiveVariantCount;
        public Vector4[] RenderBucketLodIndicesByVariant;
        public int ShadowBucketIndex;
        public int OpaqueMassFoliageBucketIndex;
    }

    private sealed class TreeDrawBucketSortComparer : IComparer<TreeDrawBucket>
    {
        public int Compare(TreeDrawBucket a, TreeDrawBucket b)
        {
            if (ReferenceEquals(a, b))
                return 0;
            if (a == null)
                return -1;
            if (b == null)
                return 1;

            int cmp = a.ShadowOnly.CompareTo(b.ShadowOnly);
            if (cmp != 0) return cmp;

            int shaderA = a.Material != null && a.Material.shader != null ? a.Material.shader.GetInstanceID() : 0;
            int shaderB = b.Material != null && b.Material.shader != null ? b.Material.shader.GetInstanceID() : 0;
            cmp = shaderA.CompareTo(shaderB);
            if (cmp != 0) return cmp;

            int materialA = a.Material != null ? a.Material.GetInstanceID() : 0;
            int materialB = b.Material != null ? b.Material.GetInstanceID() : 0;
            cmp = materialA.CompareTo(materialB);
            if (cmp != 0) return cmp;

            cmp = a.LodIndex.CompareTo(b.LodIndex);
            if (cmp != 0) return cmp;

            int meshA = a.Mesh != null ? a.Mesh.GetInstanceID() : 0;
            int meshB = b.Mesh != null ? b.Mesh.GetInstanceID() : 0;
            cmp = meshA.CompareTo(meshB);
            if (cmp != 0) return cmp;

            cmp = a.SubmeshIndex.CompareTo(b.SubmeshIndex);
            if (cmp != 0) return cmp;

            return a.VisibilityBucketIndex.CompareTo(b.VisibilityBucketIndex);
        }
    }

    private sealed class TreeDrawBucket
    {
        public int VisibilityBucketIndex;
        public int DefinitionIndex;
        public int VariantIndex;
        public int LodIndex;
        public Mesh Mesh;
        public int SubmeshIndex;
        public Material Material;
        public bool ShadowOnly;
        public bool Billboard;
        public bool OpaqueMassFoliage;
        public MaterialPropertyBlock PropertyBlock;
    }

    private sealed class TreeChunk
    {
        public Vector3Int Key;
        public Bounds LocalBounds;
        public List<int> InstanceIndices;
    }

    private struct TreeInstanceData
    {
        public int Id;
        public int DefinitionIndex;
        public int VariantIndex;
        public Vector3 LocalPosition;
        public Vector3 LocalUp;
        public float YawDegrees;
        public float Scale;
        public Color GroundColor;
        public Color LeafColor;
        public Color TrunkColor;
        public bool ActiveInteractive;
        public bool Removed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TreeSourceInstanceGpu
    {
        public Vector4 LocalPositionScale;
        public Vector4 LocalUpYaw;
        public Vector4 GroundColor;
        public Vector4 LeafColor;
        public Vector4 TrunkColor;
        public Vector4 BucketData;
        public Vector4 BucketLodIndices;
        public Vector4 CullingData;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct VisibleTreeInstanceGpu
    {
        public Vector4 LocalPositionScale;
        public Vector4 LocalUpYaw;
        public Vector4 GroundColor;
        public Vector4 LeafColor;
        public Vector4 TrunkColor;
    }

}
