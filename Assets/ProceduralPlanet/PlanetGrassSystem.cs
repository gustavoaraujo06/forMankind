using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[DisallowMultipleComponent]
public class PlanetGrassSystem : MonoBehaviour
{
    [Header("Planet")]
    public ProceduralPlanet planet;
    public bool generateOnPlanetGenerated = true;
    public bool renderGrass = true;

    [Header("Assets")]
    public Mesh grassMesh;
    public Mesh lowDetailGrassMesh;
    public Material grassMaterial;

    [Header("Generation")]
    [Min(0f)] public float densityPerSquareMeter = 5f;
    [Range(16, 256)] public int patchResolution = 96;
    [Min(1)] public int maxCandidatesPerPatch = 64;
    [Range(0f, 1f)] public float maxSlope = 0.65f;
    [Min(0f)] public float surfaceOffset = 0.03f;
    public Vector2 worldScaleRange = new Vector2(0.8f, 1.35f);

    [Header("Green Coverage")]
    [Range(0f, 1f)] public float minPatchCoverage = 0.01f;
    [Range(-0.25f, 0.5f)] public float greenDominanceThreshold = 0.02f;
    [Range(0.001f, 0.5f)] public float greenDominanceBlend = 0.18f;
    [Range(0f, 1f)] public float minGreenChannel = 0.16f;
    [Range(0.001f, 0.5f)] public float slopeFadeBand = 0.18f;

    [Header("Rendering")]
    public Vector3 lodDistances = new Vector3(60f, 120f, 220f);
    public Vector3 lodRatios = new Vector3(1f, 0.5f, 0.2f);
    [Tooltip("Optional raw mesh axis correction (degrees) for the high LOD mesh. Common FBX fixes are +/-90 on X.")]
    public Vector3 highLodMeshRotationOffsetEuler = Vector3.zero;
    [Tooltip("Optional raw mesh axis correction (degrees) for the low LOD mesh. Common FBX fixes are +/-90 on X.")]
    public Vector3 lowLodMeshRotationOffsetEuler = Vector3.zero;
    [Min(1f)] public float fadeBandMeters = 15f;
    public bool castShadows = false;
    public bool receiveShadows = true;
    [Range(0, 31)] public int layer = 0;
    public Camera targetCamera;
    public ComputeShader cullingShader;

    [Header("GPU Budgets")]
    [Min(1)] public int visiblePatchCapacity = 4096;
    [Min(1)] public int highLodVisibleBladeCapacity = 350000;
    [Min(1)] public int lowLodVisibleBladeCapacity = 700000;
    [Range(1, 32)] public int patchesPerChunkAxis = 8;
    [Min(0)] public int maxSuppressionSpheres = 128;

    [Header("Diagnostics")]
    public bool enableGrassDiagnostics = false;
    [Range(1, 300)] public int diagnosticsReadbackIntervalFrames = 15;

    private readonly PlanetGrassRenderer grassRenderer = new PlanetGrassRenderer();

    public long GeneratedInstanceCount => grassRenderer.GeneratedInstanceCount;
    public long VisibleInstanceCount => grassRenderer.VisibleInstanceCount;
    public int DrawCallCount => grassRenderer.DrawCallCount;
    public int ResidentChunkCount => grassRenderer.ResidentChunkCount;
    public int ActiveChunkCount => grassRenderer.ActiveChunkCount;
    public int QueuedChunkCount => grassRenderer.QueuedChunkCount;
    public long ResidentInstanceCount => grassRenderer.ResidentInstanceCount;
    public long ActiveInstanceCount => grassRenderer.ActiveInstanceCount;
    public float EstimatedGpuMemoryMegabytes => grassRenderer.EstimatedGpuMemoryMegabytes;

    private void Reset()
    {
        planet = GetComponent<ProceduralPlanet>();
        ResolveDefaultCullingShader();
    }

    private void OnValidate()
    {
        ResolveDefaultCullingShader();
    }

    private void OnEnable()
    {
        ResolvePlanetReference();
        SubscribeToPlanet();
    }

    private void Start()
    {
        ResolvePlanetReference();
        if (generateOnPlanetGenerated && planet != null && planet.GeneratedRoot != null)
            GenerateGrass();
    }

    private void OnDisable()
    {
        UnsubscribeFromPlanet();
        grassRenderer.Dispose();
    }

    private void LateUpdate()
    {
        if (renderGrass)
            grassRenderer.Render();
    }

    [ContextMenu("Generate Grass")]
    public void GenerateGrass()
    {
        ResolvePlanetReference();
        grassRenderer.Initialize(planet, this);
    }

    [ContextMenu("Clear Grass")]
    public void ClearGrass()
    {
        grassRenderer.ClearRuntime();
    }

    public void RefreshGrass()
    {
        GenerateGrass();
    }

    public void ApplyProfile(PlanetGrassProfile profile)
    {
        if (profile == null)
            return;

        generateOnPlanetGenerated = profile.generateOnPlanetGenerated;
        renderGrass = profile.renderGrass;

        grassMesh = profile.grassMesh;
        lowDetailGrassMesh = profile.lowDetailGrassMesh;
        grassMaterial = profile.grassMaterial;
        if (profile.cullingShader != null)
            cullingShader = profile.cullingShader;

        densityPerSquareMeter = profile.densityPerSquareMeter;
        patchResolution = profile.patchResolution;
        maxCandidatesPerPatch = profile.maxCandidatesPerPatch;
        maxSlope = profile.maxSlope;
        surfaceOffset = profile.surfaceOffset;
        worldScaleRange = profile.worldScaleRange;

        minPatchCoverage = profile.minPatchCoverage;
        greenDominanceThreshold = profile.greenDominanceThreshold;
        greenDominanceBlend = profile.greenDominanceBlend;
        minGreenChannel = profile.minGreenChannel;
        slopeFadeBand = profile.slopeFadeBand;

        lodDistances = profile.lodDistances;
        lodRatios = profile.lodRatios;
        highLodMeshRotationOffsetEuler = profile.highLodMeshRotationOffsetEuler;
        lowLodMeshRotationOffsetEuler = profile.lowLodMeshRotationOffsetEuler;
        fadeBandMeters = profile.fadeBandMeters;
        castShadows = profile.castShadows;
        receiveShadows = profile.receiveShadows;
        layer = profile.layer;

        visiblePatchCapacity = profile.visiblePatchCapacity;
        highLodVisibleBladeCapacity = profile.highLodVisibleBladeCapacity;
        lowLodVisibleBladeCapacity = profile.lowLodVisibleBladeCapacity;
        patchesPerChunkAxis = profile.patchesPerChunkAxis;
        maxSuppressionSpheres = profile.maxSuppressionSpheres;

        enableGrassDiagnostics = profile.enableGrassDiagnostics;
        diagnosticsReadbackIntervalFrames = profile.diagnosticsReadbackIntervalFrames;
    }

    public void AddGrassSuppressionSphere(Vector3 worldCenter, float radiusMeters)
    {
        grassRenderer.AddSuppressionSphere(worldCenter, radiusMeters);
    }

    public void ClearGrassSuppressions()
    {
        grassRenderer.ClearSuppressions();
    }

    private void ResolvePlanetReference()
    {
        if (planet != null)
            return;

        planet = GetComponent<ProceduralPlanet>();
        if (planet != null)
            return;

        planet = FindFirstObjectByType<ProceduralPlanet>();
    }

    private void SubscribeToPlanet()
    {
        if (planet == null)
            return;

        planet.Generated -= HandlePlanetGenerated;
        planet.Cleared -= HandlePlanetCleared;
        planet.Generated += HandlePlanetGenerated;
        planet.Cleared += HandlePlanetCleared;
    }

    private void UnsubscribeFromPlanet()
    {
        if (planet == null)
            return;

        planet.Generated -= HandlePlanetGenerated;
        planet.Cleared -= HandlePlanetCleared;
    }

    private void HandlePlanetGenerated(ProceduralPlanet generatedPlanet)
    {
        if (!generateOnPlanetGenerated || generatedPlanet != planet)
            return;

        GenerateGrass();
    }

    private void HandlePlanetCleared(ProceduralPlanet clearedPlanet)
    {
        if (clearedPlanet == planet)
            grassRenderer.Dispose();
    }

    private void ResolveDefaultCullingShader()
    {
#if UNITY_EDITOR
        if (cullingShader != null)
            return;

        cullingShader = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/ProceduralPlanet/GrassCulling.compute");
#endif
    }
}
