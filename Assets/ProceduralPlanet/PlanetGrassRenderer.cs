using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class PlanetGrassRenderer : IDisposable
{
    private const string IndirectGrassShaderName = "ForMankind/Procedural Grass Indirect";
    private const string GrassPatchesProperty = "_GrassPatches";
    private const string GrassChunksProperty = "_GrassChunks";
    private const string VisibleChunkIndicesProperty = "_VisibleChunkIndices";
    private const string VisiblePatchIndicesProperty = "_VisiblePatchIndices";
    private const string VisibleGrassBladesProperty = "_VisibleGrassBlades";
    private const string VisibleGrassBladesHighProperty = "_VisibleGrassBladesHigh";
    private const string VisibleGrassBladesLowProperty = "_VisibleGrassBladesLow";
    private const string GrassCountersProperty = "_GrassCounters";
    private const string DrawArgsHighProperty = "_DrawArgsHigh";
    private const string DrawArgsLowProperty = "_DrawArgsLow";
    private const string PatchDispatchArgsProperty = "_PatchDispatchArgs";
    private const string DispatchArgsProperty = "_DispatchArgs";
    private const string SuppressionSpheresProperty = "_SuppressionSpheres";
    private const string GrassMeshToBladeLocalProperty = "_GrassMeshToBladeLocal";
    private const string GrassPlanetCenterProperty = "_GrassPlanetCenter";
    private const int PatchCullThreadGroupSize = 64;
    private const int BladeThreadGroupSize = 64;
    private const int CounterCount = 8;

    private static readonly int GrassPatchStride = Marshal.SizeOf<GrassPatchGpu>();
    private static readonly int GrassChunkStride = Marshal.SizeOf<GrassChunkGpu>();
    private static readonly int VisibleBladeStride = Marshal.SizeOf<VisibleGrassBladeGpu>();
    private static readonly int SuppressionSphereStride = Marshal.SizeOf<GrassSuppressionSphereGpu>();

    private static readonly string[] RuntimeMaterialPropertyNames =
    {
        "_Cull",
        "_CullMode",
        "_ColorWindStrength",
        "_WindNoiseMap",
        "_WindDirection",
        "_WindStrength",
        "_WindSpeed",
        "_WindScale",
        "_WindBendExponent",
        "_GrassRadialNormalBlend",
        "_GrassWrap",
        "_GrassTransmissionColor",
        "_GrassTransmissionPower",
        "_GrassTransmissionDistortion",
        "_GrassAmbientSky",
        "_GrassAmbientGround",
        "_GrassAmbientStrength",
        "_GrassSHWeight",
        "_GrassRootTint",
        "_GrassTipColor",
        "_GrassRootBlendPow",
        "_GrassVariationDarkTint",
        "_GrassVariationBrightTint",
        "_GrassMacroVariation"
    };

    private readonly Plane[] frustumPlanes = new Plane[6];
    private readonly Vector4[] planeData = new Vector4[6];
    private readonly List<GrassPatchGpu> patchBuildList = new List<GrassPatchGpu>();
    private readonly List<GrassChunkGpu> chunkBuildList = new List<GrassChunkGpu>();
    private readonly List<GrassSuppressionSphereGpu> suppressionSpheres = new List<GrassSuppressionSphereGpu>();
    private readonly uint[] clearedCounters = new uint[CounterCount];
    private readonly uint[] indirectArgs = new uint[5];
    private readonly uint[] dispatchArgs = new uint[3];
    private Camera[] cameraScratch = Array.Empty<Camera>();

    private ProceduralPlanet planet;
    private PlanetGrassSystem config;
    private PlanetSettings planetSettings;
    private Mesh grassMesh;
    private Mesh lowDetailGrassMesh;
    private Material grassMaterial;
    private MaterialPropertyBlock propertyBlock;
    private ComputeShader cullingShader;
    private ComputeBuffer patchBuffer;
    private ComputeBuffer chunkBuffer;
    private ComputeBuffer visibleChunkBuffer;
    private ComputeBuffer visiblePatchBuffer;
    private ComputeBuffer visibleBladeHighBuffer;
    private ComputeBuffer visibleBladeLowBuffer;
    private ComputeBuffer countersBuffer;
    private ComputeBuffer argsHighBuffer;
    private ComputeBuffer argsLowBuffer;
    private ComputeBuffer patchDispatchArgsBuffer;
    private ComputeBuffer dispatchArgsBuffer;
    private ComputeBuffer suppressionBuffer;
    private int cullChunksKernelIndex;
    private int preparePatchDispatchKernelIndex;
    private int cullPatchesInChunksKernelIndex;
    private int cullPatchesKernelIndex;
    private int prepareDispatchKernelIndex;
    private int generateBladesKernelIndex;
    private int finalizeDrawKernelIndex;
    private int layerMask;
    private int chunkCount;
    private int visibleChunkCapacity;
    private int patchCount;
    private int totalCandidateCount;
    private int visiblePatchCapacity;
    private int visibleBladeHighCapacity;
    private int visibleBladeLowCapacity;
    private int maxPatchesPerChunk;
    private int maxCandidatesPerPatch;
    private int suppressionCapacity;
    private int activePatchCount;
    private bool warnedMissingCamera;
    private bool warnedCameraLayer;
    private bool suppressionDirty;
    private Vector3 planetWorldCenter;
    private AsyncGPUReadbackRequest counterReadback;
    private bool counterReadbackPending;
    private int diagnosticsFrameCountdown;

    public int GeneratedChunkCount => chunkCount;
    public long GeneratedInstanceCount => totalCandidateCount;
    public long VisibleInstanceCount { get; private set; }
    public int DrawCallCount { get; private set; }
    public int ResidentChunkCount => chunkCount;
    public int ActiveChunkCount => activePatchCount;
    public int QueuedChunkCount => 0;
    public long ResidentInstanceCount => totalCandidateCount;
    public long ActiveInstanceCount => VisibleInstanceCount;
    public float EstimatedGpuMemoryMegabytes { get; private set; }

    private bool IsReady => planet != null
        && config != null
        && planetSettings != null
        && grassMesh != null
        && grassMaterial != null
        && cullingShader != null
        && chunkBuffer != null
        && visibleChunkBuffer != null
        && patchBuffer != null
        && visiblePatchBuffer != null
        && visibleBladeHighBuffer != null
        && visibleBladeLowBuffer != null
        && countersBuffer != null
        && argsHighBuffer != null
        && argsLowBuffer != null
        && patchDispatchArgsBuffer != null
        && dispatchArgsBuffer != null
        && suppressionBuffer != null
        && patchCount > 0
        && chunkCount > 0;

    private float PositiveElevation => planetSettings != null && planetSettings.noise != null
        ? Mathf.Max(0f, planetSettings.noise.elevationStrength)
        : 0f;

    private float MaxGrassScale => config != null
        ? Mathf.Max(0.01f, Mathf.Max(config.worldScaleRange.x, config.worldScaleRange.y))
        : 1f;

    public void Initialize(ProceduralPlanet planet, PlanetGrassSystem config)
    {
        ClearRuntime();

        if (planet == null || config == null || !config.renderGrass)
            return;

        if (planet.settings == null)
        {
            Debug.LogWarning("Planet grass cannot initialize without PlanetSettings on the target planet.", config);
            return;
        }

        if (config.grassMesh == null || config.grassMaterial == null)
        {
            Debug.LogWarning("Planet grass rendering is enabled, but grassMesh or grassMaterial is not assigned on PlanetGrassSystem.", config);
            return;
        }

        if (config.cullingShader == null)
        {
            Debug.LogWarning("Planet grass rendering requires a cullingShader assigned on PlanetGrassSystem.", config);
            return;
        }

        if (config.grassMesh.vertexCount == 0)
        {
            Debug.LogWarning("Assigned grassMesh has no vertices.", config);
            return;
        }

        if (!config.grassMesh.HasVertexAttribute(VertexAttribute.Color))
        {
            Debug.LogWarning("Modeled grass blade mesh requires vertex colors: R=height and bend weight from base to tip.", config);
            return;
        }

        if (!config.cullingShader.HasKernel("CullGrassChunks")
            || !config.cullingShader.HasKernel("PreparePatchDispatch")
            || !config.cullingShader.HasKernel("CullGrassPatchesInChunks")
            || !config.cullingShader.HasKernel("CullGrassPatches")
            || !config.cullingShader.HasKernel("PrepareGrassDispatch")
            || !config.cullingShader.HasKernel("GenerateGrassBlades")
            || !config.cullingShader.HasKernel("FinalizeGrassDraw"))
        {
            Debug.LogWarning("Assigned grass compute shader is missing one or more required kernels for chunked LOD grass.", config);
            return;
        }

        this.planet = planet;
        this.config = config;
        planetSettings = planet.settings;
        grassMesh = config.grassMesh;
        lowDetailGrassMesh = config.lowDetailGrassMesh != null ? config.lowDetailGrassMesh : config.grassMesh;
        if (config.lowDetailGrassMesh == null)
            Debug.LogWarning("PlanetGrassSystem.lowDetailGrassMesh is not assigned. Falling back to grassMesh for low LOD draw.", config);
        else if (!config.lowDetailGrassMesh.HasVertexAttribute(VertexAttribute.Color))
            Debug.LogWarning("Assigned lowDetailGrassMesh has no vertex colors. Shader expects blade shaping color channels; visuals may be degraded.", config);
        cullingShader = config.cullingShader;
        layerMask = 1 << config.layer;
        cullChunksKernelIndex = cullingShader.FindKernel("CullGrassChunks");
        preparePatchDispatchKernelIndex = cullingShader.FindKernel("PreparePatchDispatch");
        cullPatchesInChunksKernelIndex = cullingShader.FindKernel("CullGrassPatchesInChunks");
        cullPatchesKernelIndex = cullingShader.FindKernel("CullGrassPatches");
        prepareDispatchKernelIndex = cullingShader.FindKernel("PrepareGrassDispatch");
        generateBladesKernelIndex = cullingShader.FindKernel("GenerateGrassBlades");
        finalizeDrawKernelIndex = cullingShader.FindKernel("FinalizeGrassDraw");
        propertyBlock = new MaterialPropertyBlock();
        grassMaterial = CreateRuntimeMaterial(config.grassMaterial, config);
        if (!config.castShadows)
            grassMaterial.SetShaderPassEnabled("ShadowCaster", false);
        planetWorldCenter = planet.transform.position;

        BuildGrassPatches();
        if (patchCount <= 0 || chunkCount <= 0)
        {
            Debug.LogWarning("Planet grass generated no renderable green terrain patches.", config);
            return;
        }

        CreateGpuBuffers();

        Debug.Log(
            $"GPU-driven planet grass initialized: chunks={chunkCount}, patches={patchCount}, candidateBudget={totalCandidateCount}, "
            + $"visiblePatchCapacity={visiblePatchCapacity}, highBladeCapacity={visibleBladeHighCapacity}, lowBladeCapacity={visibleBladeLowCapacity}, gpuAllocated={EstimatedGpuMemoryMegabytes:0.0} MB.",
            config);
    }

    public void Render()
    {
        DrawCallCount = 0;

        if (!IsReady)
            return;

        Camera camera = ResolveCamera();
        if (camera == null)
        {
            if (!warnedMissingCamera)
            {
                Debug.LogWarning("Planet grass rendering needs an active Camera.", config);
                warnedMissingCamera = true;
            }

            return;
        }

        if ((camera.cullingMask & layerMask) == 0)
        {
            if (!warnedCameraLayer)
            {
                Debug.LogWarning($"Planet grass is on layer {config.layer}, but the active camera culling mask does not include that layer.", config);
                warnedCameraLayer = true;
            }

            return;
        }

        Matrix4x4 localToWorld = planet.transform.localToWorldMatrix;
        Matrix4x4 worldToLocal = planet.transform.worldToLocalMatrix;
        float maxWorldScale = GetMaxWorldScale(localToWorld);
        planetWorldCenter = localToWorld.MultiplyPoint3x4(Vector3.zero);
        Vector3 cameraWorld = camera.transform.position;

        GeometryUtility.CalculateFrustumPlanes(camera, frustumPlanes);
        for (int i = 0; i < 6; i++)
            planeData[i] = new Vector4(frustumPlanes[i].normal.x, frustumPlanes[i].normal.y, frustumPlanes[i].normal.z, frustumPlanes[i].distance);

        UploadSuppressionSpheresIfNeeded();
        DispatchGrass(cameraWorld, localToWorld, worldToLocal, maxWorldScale);
        DrawGrass(camera, localToWorld, maxWorldScale);
        UpdateCounterReadback();
    }

    public void Dispose()
    {
        ClearRuntime();
    }

    public void ClearRuntime()
    {
        ReleaseBuffers();
        ReleaseRuntimeMaterial();
        patchBuildList.Clear();
        suppressionDirty = true;
        ResetRuntimeState();
    }

    public void AddSuppressionSphere(Vector3 worldCenter, float radiusMeters)
    {
        if (planet == null || radiusMeters <= 0f)
            return;

        int capacity = Mathf.Max(1, config != null ? config.maxSuppressionSpheres : 1);
        while (suppressionSpheres.Count >= capacity)
            suppressionSpheres.RemoveAt(0);

        Matrix4x4 worldToLocal = planet.transform.worldToLocalMatrix;
        Matrix4x4 localToWorld = planet.transform.localToWorldMatrix;
        float localRadius = radiusMeters / GetMaxWorldScale(localToWorld);
        Vector3 localCenter = worldToLocal.MultiplyPoint3x4(worldCenter);
        suppressionSpheres.Add(new GrassSuppressionSphereGpu
        {
            LocalCenterRadius = new Vector4(localCenter.x, localCenter.y, localCenter.z, localRadius)
        });
        suppressionDirty = true;
    }

    public void ClearSuppressions()
    {
        suppressionSpheres.Clear();
        suppressionDirty = true;
    }

    private void ResetRuntimeState()
    {
        planet = null;
        config = null;
        planetSettings = null;
        grassMesh = null;
        lowDetailGrassMesh = null;
        propertyBlock = null;
        cullingShader = null;
        chunkCount = 0;
        patchCount = 0;
        totalCandidateCount = 0;
        visibleChunkCapacity = 0;
        visiblePatchCapacity = 0;
        visibleBladeHighCapacity = 0;
        visibleBladeLowCapacity = 0;
        maxPatchesPerChunk = 0;
        maxCandidatesPerPatch = 0;
        suppressionCapacity = 0;
        activePatchCount = 0;
        VisibleInstanceCount = 0;
        DrawCallCount = 0;
        EstimatedGpuMemoryMegabytes = 0f;
        warnedMissingCamera = false;
        warnedCameraLayer = false;
        counterReadbackPending = false;
        diagnosticsFrameCountdown = 0;
        prepareDispatchKernelIndex = 0;
    }

    private void BuildGrassPatches()
    {
        patchBuildList.Clear();
        chunkBuildList.Clear();
        totalCandidateCount = 0;
        maxPatchesPerChunk = 0;

        if (planet.Faces == null || planet.Faces.Count == 0)
        {
            Debug.LogWarning("Planet grass cannot build patches because the planet has no generated terrain faces.", config);
            return;
        }

        int patchResolution = Mathf.Max(1, config.patchResolution);
        float density = Mathf.Max(0f, config.densityPerSquareMeter);
        maxCandidatesPerPatch = Mathf.Max(1, config.maxCandidatesPerPatch);
        if (density <= 0f)
            return;

        int patchesPerChunkAxis = Mathf.Max(1, config.patchesPerChunkAxis);

        for (int faceIndex = 0; faceIndex < planet.Faces.Count; faceIndex++)
        {
            PlanetFace face = planet.Faces[faceIndex];
            if (!TryReadFaceSurface(face, out FaceSurfaceData surface))
                continue;

            int chunkGrid = Mathf.CeilToInt((float)patchResolution / patchesPerChunkAxis);
            var faceChunks = new List<GrassPatchGpu>[chunkGrid * chunkGrid];

            for (int y = 0; y < patchResolution; y++)
            {
                for (int x = 0; x < patchResolution; x++)
                {
                    Vector2 uv00 = new Vector2((float)x / patchResolution, (float)y / patchResolution);
                    Vector2 uv10 = new Vector2((x + 1f) / patchResolution, (float)y / patchResolution);
                    Vector2 uv01 = new Vector2((float)x / patchResolution, (y + 1f) / patchResolution);
                    Vector2 uv11 = new Vector2((x + 1f) / patchResolution, (y + 1f) / patchResolution);

                    SurfaceSample s00 = SampleSurface(surface, uv00);
                    SurfaceSample s10 = SampleSurface(surface, uv10);
                    SurfaceSample s01 = SampleSurface(surface, uv01);
                    SurfaceSample s11 = SampleSurface(surface, uv11);
                    float maxCoverage = Mathf.Max(Mathf.Max(s00.Coverage, s10.Coverage), Mathf.Max(s01.Coverage, s11.Coverage));
                    if (maxCoverage < config.minPatchCoverage)
                        continue;

                    float area = CalculateQuadArea(s00.Position, s10.Position, s01.Position, s11.Position);
                    if (area <= 0f)
                        continue;

                    int candidateCount = Mathf.Min(maxCandidatesPerPatch, Mathf.CeilToInt(area * density));
                    if (candidateCount <= 0)
                        continue;

                    Vector3 center = (s00.Position + s10.Position + s01.Position + s11.Position) * 0.25f;
                    float radius = Mathf.Max(
                        Mathf.Max(Vector3.Distance(center, s00.Position), Vector3.Distance(center, s10.Position)),
                        Mathf.Max(Vector3.Distance(center, s01.Position), Vector3.Distance(center, s11.Position)));
                    radius += MaxGrassScale * 4f + Mathf.Max(0f, config.surfaceOffset);

                    GrassPatchGpu patch = new GrassPatchGpu
                    {
                        PositionCoverage00 = new Vector4(s00.Position.x, s00.Position.y, s00.Position.z, s00.Coverage),
                        PositionCoverage10 = new Vector4(s10.Position.x, s10.Position.y, s10.Position.z, s10.Coverage),
                        PositionCoverage01 = new Vector4(s01.Position.x, s01.Position.y, s01.Position.z, s01.Coverage),
                        PositionCoverage11 = new Vector4(s11.Position.x, s11.Position.y, s11.Position.z, s11.Coverage),
                        CenterRadius = new Vector4(center.x, center.y, center.z, radius),
                        Color00 = ToColorVector(s00.Color),
                        Color10 = ToColorVector(s10.Color),
                        Color01 = ToColorVector(s01.Color),
                        Color11 = ToColorVector(s11.Color),
                        Seed = CreatePatchSeed(planetSettings.noise != null ? planetSettings.noise.seed : 0, faceIndex, x, y),
                        CandidateCount = (uint)candidateCount,
                        AverageCoverage = maxCoverage,
                        Padding = 0f
                    };

                    int chunkX = x / patchesPerChunkAxis;
                    int chunkY = y / patchesPerChunkAxis;
                    int chunkFlat = chunkY * chunkGrid + chunkX;
                    if (faceChunks[chunkFlat] == null)
                        faceChunks[chunkFlat] = new List<GrassPatchGpu>();
                    faceChunks[chunkFlat].Add(patch);

                    totalCandidateCount += candidateCount;
                }
            }

            for (int chunkIdx = 0; chunkIdx < faceChunks.Length; chunkIdx++)
            {
                List<GrassPatchGpu> chunkPatches = faceChunks[chunkIdx];
                if (chunkPatches == null || chunkPatches.Count == 0)
                    continue;

                int start = patchBuildList.Count;
                float radius = 0f;
                Vector3 center = Vector3.zero;
                for (int i = 0; i < chunkPatches.Count; i++)
                {
                    Vector4 patchCenter = chunkPatches[i].CenterRadius;
                    center += new Vector3(patchCenter.x, patchCenter.y, patchCenter.z);
                }
                center /= chunkPatches.Count;

                for (int i = 0; i < chunkPatches.Count; i++)
                {
                    GrassPatchGpu patch = chunkPatches[i];
                    patchBuildList.Add(patch);
                    Vector4 patchCenter = patch.CenterRadius;
                    float patchRadius = patch.CenterRadius.w + Vector3.Distance(center, new Vector3(patchCenter.x, patchCenter.y, patchCenter.z));
                    if (patchRadius > radius)
                        radius = patchRadius;
                }

                chunkBuildList.Add(new GrassChunkGpu
                {
                    CenterRadius = new Vector4(center.x, center.y, center.z, radius),
                    PatchStart = (uint)start,
                    PatchCount = (uint)chunkPatches.Count,
                    Padding0 = 0u,
                    Padding1 = 0u
                });

                if (chunkPatches.Count > maxPatchesPerChunk)
                    maxPatchesPerChunk = chunkPatches.Count;
            }
        }

        patchCount = patchBuildList.Count;
        chunkCount = chunkBuildList.Count;
    }

    private bool TryReadFaceSurface(PlanetFace face, out FaceSurfaceData surface)
    {
        surface = default;
        Mesh mesh = face != null && face.MeshFilter != null ? face.MeshFilter.sharedMesh : null;
        if (mesh == null || mesh.vertexCount == 0)
            return false;

        Vector3[] vertices = mesh.vertices;
        if (vertices == null || vertices.Length == 0)
            return false;

        int stride = Mathf.RoundToInt(Mathf.Sqrt(vertices.Length));
        if (stride <= 1 || stride * stride != vertices.Length)
            return false;

        Vector3[] normals = mesh.normals;
        Color[] colors = mesh.colors;
        surface = new FaceSurfaceData
        {
            Resolution = stride - 1,
            Stride = stride,
            Vertices = vertices,
            Normals = normals != null && normals.Length == vertices.Length ? normals : null,
            Colors = colors != null && colors.Length == vertices.Length ? colors : null
        };
        return true;
    }

    private SurfaceSample SampleSurface(FaceSurfaceData surface, Vector2 uv)
    {
        float scaledX = Mathf.Clamp01(uv.x) * surface.Resolution;
        float scaledY = Mathf.Clamp01(uv.y) * surface.Resolution;
        int x0 = Mathf.Clamp(Mathf.FloorToInt(scaledX), 0, surface.Resolution);
        int y0 = Mathf.Clamp(Mathf.FloorToInt(scaledY), 0, surface.Resolution);
        int x1 = Mathf.Min(x0 + 1, surface.Resolution);
        int y1 = Mathf.Min(y0 + 1, surface.Resolution);
        float tx = scaledX - x0;
        float ty = scaledY - y0;

        int i00 = x0 + y0 * surface.Stride;
        int i10 = x1 + y0 * surface.Stride;
        int i01 = x0 + y1 * surface.Stride;
        int i11 = x1 + y1 * surface.Stride;

        Vector3 position = Bilerp(surface.Vertices[i00], surface.Vertices[i10], surface.Vertices[i01], surface.Vertices[i11], tx, ty);
        Vector3 normal = surface.Normals != null
            ? NormalizeOrFallback(Bilerp(surface.Normals[i00], surface.Normals[i10], surface.Normals[i01], surface.Normals[i11], tx, ty), NormalizeOrFallback(position, Vector3.up))
            : NormalizeOrFallback(position, Vector3.up);
        Color color = surface.Colors != null
            ? Bilerp(surface.Colors[i00], surface.Colors[i10], surface.Colors[i01], surface.Colors[i11], tx, ty)
            : Color.white;

        return new SurfaceSample
        {
            Position = position,
            Normal = normal,
            Color = color,
            Coverage = EvaluateGreenCoverage(color, position, normal)
        };
    }

    private float EvaluateGreenCoverage(Color color, Vector3 position, Vector3 normal)
    {
        float maxNonGreen = Mathf.Max(color.r, color.b);
        float greenDominance = color.g - maxNonGreen;
        float dominanceMask = Mathf.InverseLerp(
            config.greenDominanceThreshold,
            config.greenDominanceThreshold + Mathf.Max(0.001f, config.greenDominanceBlend),
            greenDominance);
        float greenStrength = Mathf.InverseLerp(config.minGreenChannel, 1f, color.g);
        Vector3 radial = NormalizeOrFallback(position, normal);
        float normalDot = Mathf.Clamp01(Vector3.Dot(NormalizeOrFallback(normal, radial), radial));
        float slope01 = 1f - normalDot;
        float maxSlope = Mathf.Clamp01(config.maxSlope);
        float slopeStart = Mathf.Max(0f, maxSlope - Mathf.Max(0.001f, config.slopeFadeBand));
        float slopeMask = 1f - Mathf.SmoothStep(slopeStart, maxSlope, slope01);
        return Mathf.Clamp01(dominanceMask * greenStrength * slopeMask);
    }

    private void CreateGpuBuffers()
    {
        ReleaseBuffers();

        visiblePatchCapacity = Mathf.Clamp(config.visiblePatchCapacity, 1, Mathf.Max(1, patchCount));
        visibleChunkCapacity = Mathf.Max(1, chunkCount);
        visibleBladeHighCapacity = Mathf.Max(1, config.highLodVisibleBladeCapacity);
        visibleBladeLowCapacity = Mathf.Max(1, config.lowLodVisibleBladeCapacity);
        suppressionCapacity = Mathf.Max(1, config.maxSuppressionSpheres);

        chunkBuffer = new ComputeBuffer(chunkCount, GrassChunkStride, ComputeBufferType.Structured);
        visibleChunkBuffer = new ComputeBuffer(visibleChunkCapacity, sizeof(uint), ComputeBufferType.Structured);
        patchBuffer = new ComputeBuffer(patchCount, GrassPatchStride, ComputeBufferType.Structured);
        visiblePatchBuffer = new ComputeBuffer(visiblePatchCapacity, sizeof(uint), ComputeBufferType.Structured);
        visibleBladeHighBuffer = new ComputeBuffer(visibleBladeHighCapacity, VisibleBladeStride, ComputeBufferType.Structured);
        visibleBladeLowBuffer = new ComputeBuffer(visibleBladeLowCapacity, VisibleBladeStride, ComputeBufferType.Structured);
        countersBuffer = new ComputeBuffer(CounterCount, sizeof(uint), ComputeBufferType.Structured);
        argsHighBuffer = new ComputeBuffer(5, sizeof(uint), ComputeBufferType.IndirectArguments | ComputeBufferType.Structured);
        argsLowBuffer = new ComputeBuffer(5, sizeof(uint), ComputeBufferType.IndirectArguments | ComputeBufferType.Structured);
        patchDispatchArgsBuffer = new ComputeBuffer(3, sizeof(uint), ComputeBufferType.IndirectArguments | ComputeBufferType.Structured);
        dispatchArgsBuffer = new ComputeBuffer(3, sizeof(uint), ComputeBufferType.IndirectArguments | ComputeBufferType.Structured);
        suppressionBuffer = new ComputeBuffer(suppressionCapacity, SuppressionSphereStride, ComputeBufferType.Structured);

        chunkBuffer.SetData(chunkBuildList.ToArray());
        patchBuffer.SetData(patchBuildList.ToArray());
        Array.Clear(clearedCounters, 0, clearedCounters.Length);
        countersBuffer.SetData(clearedCounters);

        indirectArgs[0] = grassMesh.GetIndexCount(0);
        indirectArgs[1] = 0;
        indirectArgs[2] = grassMesh.GetIndexStart(0);
        indirectArgs[3] = grassMesh.GetBaseVertex(0);
        indirectArgs[4] = 0;
        argsHighBuffer.SetData(indirectArgs);
        indirectArgs[0] = lowDetailGrassMesh.GetIndexCount(0);
        indirectArgs[2] = lowDetailGrassMesh.GetIndexStart(0);
        indirectArgs[3] = lowDetailGrassMesh.GetBaseVertex(0);
        argsLowBuffer.SetData(indirectArgs);
        dispatchArgs[0] = (uint)Mathf.CeilToInt((float)Mathf.Max(1, maxPatchesPerChunk) / PatchCullThreadGroupSize);
        dispatchArgs[1] = 1;
        dispatchArgs[2] = 1;
        patchDispatchArgsBuffer.SetData(dispatchArgs);
        dispatchArgs[0] = (uint)Mathf.CeilToInt((float)maxCandidatesPerPatch / BladeThreadGroupSize);
        dispatchArgs[1] = 1;
        dispatchArgs[2] = 1;
        dispatchArgsBuffer.SetData(dispatchArgs);
        suppressionDirty = true;
        UploadSuppressionSpheresIfNeeded();
        diagnosticsFrameCountdown = 0;

        EstimatedGpuMemoryMegabytes = ((long)chunkCount * GrassChunkStride
            + (long)visibleChunkCapacity * sizeof(uint)
            + (long)patchCount * GrassPatchStride
            + (long)visiblePatchCapacity * sizeof(uint)
            + (long)visibleBladeHighCapacity * VisibleBladeStride
            + (long)visibleBladeLowCapacity * VisibleBladeStride
            + (long)CounterCount * sizeof(uint)
            + sizeof(uint) * 10L
            + sizeof(uint) * 3L
            + sizeof(uint) * 3L
            + (long)suppressionCapacity * SuppressionSphereStride) / (1024f * 1024f);
    }

    private void ReleaseBuffers()
    {
        counterReadbackPending = false;
        ReleaseBuffer(ref chunkBuffer);
        ReleaseBuffer(ref visibleChunkBuffer);
        ReleaseBuffer(ref patchBuffer);
        ReleaseBuffer(ref visiblePatchBuffer);
        ReleaseBuffer(ref visibleBladeHighBuffer);
        ReleaseBuffer(ref visibleBladeLowBuffer);
        ReleaseBuffer(ref countersBuffer);
        ReleaseBuffer(ref argsHighBuffer);
        ReleaseBuffer(ref argsLowBuffer);
        ReleaseBuffer(ref patchDispatchArgsBuffer);
        ReleaseBuffer(ref dispatchArgsBuffer);
        ReleaseBuffer(ref suppressionBuffer);
    }

    private static void ReleaseBuffer(ref ComputeBuffer buffer)
    {
        if (buffer == null)
            return;

        buffer.Release();
        buffer = null;
    }

    private void UploadSuppressionSpheresIfNeeded()
    {
        if (!suppressionDirty || suppressionBuffer == null)
            return;

        GrassSuppressionSphereGpu[] upload = new GrassSuppressionSphereGpu[suppressionCapacity];
        int count = Mathf.Min(suppressionSpheres.Count, suppressionCapacity);
        for (int i = 0; i < count; i++)
            upload[i] = suppressionSpheres[i];

        suppressionBuffer.SetData(upload);
        suppressionDirty = false;
    }

    private void DispatchGrass(Vector3 cameraWorld, Matrix4x4 localToWorld, Matrix4x4 worldToLocal, float maxWorldScale)
    {
        Array.Clear(clearedCounters, 0, clearedCounters.Length);
        countersBuffer.SetData(clearedCounters);

        float renderDistance = ResolveRenderDistance();
        float fadeBand = Mathf.Max(1f, config.fadeBandMeters);
        float fadeStart = Mathf.Max(ResolveLod1(), renderDistance - fadeBand);
        float camDist = Vector3.Distance(cameraWorld, planetWorldCenter);
        float planetRadius = planetSettings.radius * maxWorldScale;
        float backsideThreshold = camDist > planetRadius
            ? -Mathf.Sqrt(1f - Mathf.Clamp01((planetRadius * planetRadius) / (camDist * camDist)))
            : 0f;

        SetSharedComputeBuffers(cullChunksKernelIndex);
        cullingShader.SetInt("_ChunkCount", chunkCount);
        cullingShader.SetInt("_VisibleChunkCapacity", visibleChunkCapacity);
        cullingShader.SetInt("_VisiblePatchCapacity", visiblePatchCapacity);
        cullingShader.SetVectorArray("_FrustumPlanes", planeData);
        cullingShader.SetMatrix("_PlanetLocalToWorld", localToWorld);
        cullingShader.SetMatrix("_PlanetWorldToLocal", worldToLocal);
        cullingShader.SetFloat("_PlanetMaxScale", maxWorldScale);
        cullingShader.SetVector("_DensityOrigin", cameraWorld);
        cullingShader.SetVector("_PlanetCenter", planetWorldCenter);
        cullingShader.SetFloat("_BacksideCosThreshold", backsideThreshold);
        cullingShader.SetVector("_LodDistances", new Vector4(ResolveLod0(), ResolveLod1(), renderDistance, 0f));
        cullingShader.SetFloat("_MinCoverage", Mathf.Max(0f, config.minPatchCoverage));
        cullingShader.Dispatch(cullChunksKernelIndex, Mathf.CeilToInt((float)chunkCount / PatchCullThreadGroupSize), 1, 1);

        cullingShader.SetBuffer(preparePatchDispatchKernelIndex, GrassCountersProperty, countersBuffer);
        cullingShader.SetBuffer(preparePatchDispatchKernelIndex, PatchDispatchArgsProperty, patchDispatchArgsBuffer);
        cullingShader.SetInt("_VisibleChunkCapacity", visibleChunkCapacity);
        cullingShader.SetInt("_MaxPatchesPerChunk", Mathf.Max(1, maxPatchesPerChunk));
        cullingShader.Dispatch(preparePatchDispatchKernelIndex, 1, 1, 1);

        SetSharedComputeBuffers(cullPatchesInChunksKernelIndex);
        cullingShader.SetInt("_VisibleChunkCapacity", visibleChunkCapacity);
        cullingShader.SetInt("_VisiblePatchCapacity", visiblePatchCapacity);
        cullingShader.DispatchIndirect(cullPatchesInChunksKernelIndex, patchDispatchArgsBuffer, 0);

        SetSharedComputeBuffers(generateBladesKernelIndex);
        cullingShader.SetInt("_VisiblePatchCapacity", visiblePatchCapacity);
        cullingShader.SetInt("_VisibleBladeHighCapacity", visibleBladeHighCapacity);
        cullingShader.SetInt("_VisibleBladeLowCapacity", visibleBladeLowCapacity);
        cullingShader.SetInt("_MaxCandidatesPerPatch", maxCandidatesPerPatch);
        cullingShader.SetInt("_SuppressionCount", Mathf.Min(suppressionSpheres.Count, suppressionCapacity));
        cullingShader.SetVector("_LodRatios", new Vector4(
            Mathf.Clamp01(config.lodRatios.x),
            Mathf.Clamp01(config.lodRatios.y),
            Mathf.Clamp01(config.lodRatios.z),
            0f));
        cullingShader.SetFloat("_FadeStart", fadeStart);
        cullingShader.SetFloat("_FadeEnd", renderDistance);
        cullingShader.SetFloat("_MinScale", GetMinScale());
        cullingShader.SetFloat("_MaxScale", GetMaxScale());
        cullingShader.SetFloat("_SurfaceOffset", Mathf.Max(0f, config.surfaceOffset));
        cullingShader.SetBuffer(prepareDispatchKernelIndex, GrassCountersProperty, countersBuffer);
        cullingShader.SetBuffer(prepareDispatchKernelIndex, DispatchArgsProperty, dispatchArgsBuffer);
        cullingShader.SetInt("_VisiblePatchCapacity", visiblePatchCapacity);
        cullingShader.SetInt("_MaxCandidatesPerPatch", maxCandidatesPerPatch);
        cullingShader.Dispatch(prepareDispatchKernelIndex, 1, 1, 1);

        cullingShader.DispatchIndirect(generateBladesKernelIndex, dispatchArgsBuffer, 0);

        cullingShader.SetBuffer(finalizeDrawKernelIndex, GrassCountersProperty, countersBuffer);
        cullingShader.SetBuffer(finalizeDrawKernelIndex, DrawArgsHighProperty, argsHighBuffer);
        cullingShader.SetBuffer(finalizeDrawKernelIndex, DrawArgsLowProperty, argsLowBuffer);
        cullingShader.SetInt("_VisibleBladeHighCapacity", visibleBladeHighCapacity);
        cullingShader.SetInt("_VisibleBladeLowCapacity", visibleBladeLowCapacity);
        cullingShader.Dispatch(finalizeDrawKernelIndex, 1, 1, 1);
    }

    private void SetSharedComputeBuffers(int kernelIndex)
    {
        cullingShader.SetBuffer(kernelIndex, GrassChunksProperty, chunkBuffer);
        cullingShader.SetBuffer(kernelIndex, VisibleChunkIndicesProperty, visibleChunkBuffer);
        cullingShader.SetBuffer(kernelIndex, GrassPatchesProperty, patchBuffer);
        cullingShader.SetBuffer(kernelIndex, VisiblePatchIndicesProperty, visiblePatchBuffer);
        cullingShader.SetBuffer(kernelIndex, VisibleGrassBladesHighProperty, visibleBladeHighBuffer);
        cullingShader.SetBuffer(kernelIndex, VisibleGrassBladesLowProperty, visibleBladeLowBuffer);
        cullingShader.SetBuffer(kernelIndex, GrassCountersProperty, countersBuffer);
        cullingShader.SetBuffer(kernelIndex, DrawArgsHighProperty, argsHighBuffer);
        cullingShader.SetBuffer(kernelIndex, DrawArgsLowProperty, argsLowBuffer);
        cullingShader.SetBuffer(kernelIndex, PatchDispatchArgsProperty, patchDispatchArgsBuffer);
        cullingShader.SetBuffer(kernelIndex, DispatchArgsProperty, dispatchArgsBuffer);
        cullingShader.SetBuffer(kernelIndex, SuppressionSpheresProperty, suppressionBuffer);
    }

    private void DrawGrass(Camera camera, Matrix4x4 localToWorld, float maxWorldScale)
    {
        float drawRadius = (planetSettings.radius + PositiveElevation + MaxGrassScale * 4f) * maxWorldScale;
        Bounds drawBounds = new Bounds(planetWorldCenter, Vector3.one * drawRadius * 2f);
        Matrix4x4 highLodMeshToBladeLocal = Matrix4x4.Rotate(Quaternion.Euler(config.highLodMeshRotationOffsetEuler));
        Matrix4x4 lowLodMeshToBladeLocal = Matrix4x4.Rotate(Quaternion.Euler(config.lowLodMeshRotationOffsetEuler));

        Vector4 planetCenterVec = new Vector4(planetWorldCenter.x, planetWorldCenter.y, planetWorldCenter.z, 1f);

        propertyBlock.Clear();
        propertyBlock.SetBuffer(VisibleGrassBladesProperty, visibleBladeHighBuffer);
        propertyBlock.SetMatrix("_PlanetLocalToWorld", localToWorld);
        propertyBlock.SetMatrix(GrassMeshToBladeLocalProperty, highLodMeshToBladeLocal);
        propertyBlock.SetVector(GrassPlanetCenterProperty, planetCenterVec);
        Graphics.DrawMeshInstancedIndirect(grassMesh, 0, grassMaterial, drawBounds, argsHighBuffer, 0, propertyBlock,
            config.castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off, config.receiveShadows, config.layer, camera);

        propertyBlock.Clear();
        propertyBlock.SetBuffer(VisibleGrassBladesProperty, visibleBladeLowBuffer);
        propertyBlock.SetMatrix("_PlanetLocalToWorld", localToWorld);
        propertyBlock.SetMatrix(GrassMeshToBladeLocalProperty, lowLodMeshToBladeLocal);
        propertyBlock.SetVector(GrassPlanetCenterProperty, planetCenterVec);
        Graphics.DrawMeshInstancedIndirect(lowDetailGrassMesh, 0, grassMaterial, drawBounds, argsLowBuffer, 0, propertyBlock,
            config.castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off, config.receiveShadows, config.layer, camera);

        DrawCallCount = 2;
    }

    private void UpdateCounterReadback()
    {
        if (!config.enableGrassDiagnostics)
        {
            activePatchCount = 0;
            VisibleInstanceCount = 0;
            counterReadbackPending = false;
            return;
        }

        if (counterReadbackPending)
        {
            if (!counterReadback.done)
                return;

            if (!counterReadback.hasError)
            {
                NativeArray<uint> data = counterReadback.GetData<uint>();
                if (data.Length >= 2)
                {
                    int visibleChunks = (int)Math.Min(data[0], (uint)visibleChunkCapacity);
                    activePatchCount = (int)Math.Min(data[1], (uint)visiblePatchCapacity);
                    long highCount = Math.Min(data[2], (uint)visibleBladeHighCapacity);
                    long lowCount = Math.Min(data[3], (uint)visibleBladeLowCapacity);
                    VisibleInstanceCount = highCount + lowCount;
                    if (data.Length >= CounterCount)
                    {
                        uint highCapHits = data[4];
                        uint lowCapHits = data[5];
                        uint candidateGroups = data[6];
                        uint patchDispatchY = data[7];
                        if (activePatchCount == 0 || highCapHits > 0 || lowCapHits > 0)
                            Debug.Log($"Grass diagnostics: chunks={visibleChunks}/{visibleChunkCapacity}, patches={activePatchCount}/{visiblePatchCapacity}, high={highCount}/{visibleBladeHighCapacity}, low={lowCount}/{visibleBladeLowCapacity}, capHits(H/L)={highCapHits}/{lowCapHits}, patchDispatchY={patchDispatchY}, candidateGroups={candidateGroups}, maxPatchesPerChunk={maxPatchesPerChunk}, maxCandidatesPerPatch={maxCandidatesPerPatch}, estVramMB={EstimatedGpuMemoryMegabytes:0.0}", config);
                    }
                }
            }

            counterReadbackPending = false;
        }

        if (countersBuffer == null || counterReadbackPending)
            return;

        diagnosticsFrameCountdown--;
        if (diagnosticsFrameCountdown > 0)
            return;

        counterReadback = AsyncGPUReadback.Request(countersBuffer);
        counterReadbackPending = true;
        diagnosticsFrameCountdown = Mathf.Max(1, config.diagnosticsReadbackIntervalFrames);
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

    private float ResolveLod0()
    {
        return Mathf.Max(0f, config.lodDistances.x);
    }

    private float ResolveLod1()
    {
        return Mathf.Max(ResolveLod0(), config.lodDistances.y);
    }

    private float ResolveRenderDistance()
    {
        return Mathf.Max(ResolveLod1(), config.lodDistances.z);
    }

    private float GetMinScale()
    {
        return Mathf.Max(0.001f, Mathf.Min(config.worldScaleRange.x, config.worldScaleRange.y));
    }

    private float GetMaxScale()
    {
        return Mathf.Max(GetMinScale(), Mathf.Max(config.worldScaleRange.x, config.worldScaleRange.y));
    }

    private void ReleaseRuntimeMaterial()
    {
        if (grassMaterial == null)
            return;

        if (Application.isPlaying)
            UnityEngine.Object.Destroy(grassMaterial);
        else
            UnityEngine.Object.DestroyImmediate(grassMaterial);

        grassMaterial = null;
    }

    private static Material CreateRuntimeMaterial(Material sourceMaterial, UnityEngine.Object context)
    {
        Shader shader = Shader.Find(IndirectGrassShaderName);
        if (shader == null)
        {
            Debug.LogWarning($"Could not find shader '{IndirectGrassShaderName}'. Grass needs this shader for GPU indirect rendering.", context);
            shader = sourceMaterial.shader;
        }

        Material material = new Material(shader)
        {
            name = sourceMaterial.name + " Runtime GPU Grass",
            enableInstancing = true
        };

        for (int i = 0; i < RuntimeMaterialPropertyNames.Length; i++)
            CopyMaterialProperty(sourceMaterial, material, RuntimeMaterialPropertyNames[i]);

        if (material.HasProperty("_CullMode") && sourceMaterial.HasProperty("_Cull") && !sourceMaterial.HasProperty("_CullMode"))
            material.SetFloat("_CullMode", sourceMaterial.GetFloat("_Cull"));

        if (material.HasProperty("_CullMode"))
            material.SetFloat("_CullMode", (float)CullMode.Off);
        if (material.HasProperty("_Cull"))
            material.SetFloat("_Cull", (float)CullMode.Off);

        material.DisableKeyword("_ALPHATEST_ON");
        return material;
    }

    private static void CopyMaterialProperty(Material source, Material target, string propertyName)
    {
        if (!source.HasProperty(propertyName) || !target.HasProperty(propertyName))
            return;

        int targetIndex = target.shader.FindPropertyIndex(propertyName);
        if (targetIndex < 0)
            return;

        ShaderPropertyType type = target.shader.GetPropertyType(targetIndex);
        switch (type)
        {
            case ShaderPropertyType.Texture:
                target.SetTexture(propertyName, source.GetTexture(propertyName));
                target.SetTextureScale(propertyName, source.GetTextureScale(propertyName));
                target.SetTextureOffset(propertyName, source.GetTextureOffset(propertyName));
                break;
            case ShaderPropertyType.Color:
                target.SetColor(propertyName, source.GetColor(propertyName));
                break;
            case ShaderPropertyType.Vector:
                target.SetVector(propertyName, source.GetVector(propertyName));
                break;
            case ShaderPropertyType.Float:
            case ShaderPropertyType.Range:
#if UNITY_2021_1_OR_NEWER
            case ShaderPropertyType.Int:
#endif
                target.SetFloat(propertyName, source.GetFloat(propertyName));
                break;
        }
    }

    private static Vector3 Bilerp(Vector3 p00, Vector3 p10, Vector3 p01, Vector3 p11, float tx, float ty)
    {
        return Vector3.Lerp(Vector3.Lerp(p00, p10, tx), Vector3.Lerp(p01, p11, tx), ty);
    }

    private static Color Bilerp(Color c00, Color c10, Color c01, Color c11, float tx, float ty)
    {
        return Color.Lerp(Color.Lerp(c00, c10, tx), Color.Lerp(c01, c11, tx), ty);
    }

    private static Vector4 ToColorVector(Color color)
    {
        return new Vector4(color.r, color.g, color.b, color.a);
    }

    private static float CalculateQuadArea(Vector3 p00, Vector3 p10, Vector3 p01, Vector3 p11)
    {
        return Vector3.Cross(p10 - p00, p11 - p00).magnitude * 0.5f
            + Vector3.Cross(p11 - p00, p01 - p00).magnitude * 0.5f;
    }

    private static Vector3 NormalizeOrFallback(Vector3 value, Vector3 fallback)
    {
        if (value.sqrMagnitude > 0.000001f)
            return value.normalized;

        return fallback.sqrMagnitude > 0.000001f ? fallback.normalized : Vector3.up;
    }

    private static uint CreatePatchSeed(int planetSeed, int faceIndex, int x, int y)
    {
        unchecked
        {
            uint seed = ((uint)planetSeed + 1u) * 0xD1B54A32u;
            seed ^= (uint)(faceIndex + 1) * 0x9E3779B9u;
            seed ^= (uint)(x + 1) * 0x85EBCA6Bu;
            seed ^= (uint)(y + 1) * 0xC2B2AE35u;
            return Hash(seed);
        }
    }

    private static uint Hash(uint value)
    {
        unchecked
        {
            value ^= value >> 16;
            value *= 0x7FEB352Du;
            value ^= value >> 15;
            value *= 0x846CA68Bu;
            value ^= value >> 16;
            return value;
        }
    }

    private static float GetMaxWorldScale(Matrix4x4 matrix)
    {
        float x = new Vector3(matrix.m00, matrix.m10, matrix.m20).magnitude;
        float y = new Vector3(matrix.m01, matrix.m11, matrix.m21).magnitude;
        float z = new Vector3(matrix.m02, matrix.m12, matrix.m22).magnitude;
        return Mathf.Max(0.0001f, Mathf.Max(x, Mathf.Max(y, z)));
    }

    private struct FaceSurfaceData
    {
        public int Resolution;
        public int Stride;
        public Vector3[] Vertices;
        public Vector3[] Normals;
        public Color[] Colors;
    }

    private struct SurfaceSample
    {
        public Vector3 Position;
        public Vector3 Normal;
        public Color Color;
        public float Coverage;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GrassChunkGpu
    {
        public Vector4 CenterRadius;
        public uint PatchStart;
        public uint PatchCount;
        public uint Padding0;
        public uint Padding1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GrassPatchGpu
    {
        public Vector4 PositionCoverage00;
        public Vector4 PositionCoverage10;
        public Vector4 PositionCoverage01;
        public Vector4 PositionCoverage11;
        public Vector4 CenterRadius;
        public Vector4 Color00;
        public Vector4 Color10;
        public Vector4 Color01;
        public Vector4 Color11;
        public uint Seed;
        public uint CandidateCount;
        public float AverageCoverage;
        public float Padding;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct VisibleGrassBladeGpu
    {
        public Vector4 PositionScale;
        public Vector4 NormalYaw;
        public Vector4 ColorFade;
        public Vector4 VariationPhase;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GrassSuppressionSphereGpu
    {
        public Vector4 LocalCenterRadius;
    }
}
