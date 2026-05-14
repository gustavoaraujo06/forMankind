using System;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[DisallowMultipleComponent]
public class PlanetTreeSystem : MonoBehaviour
{
    [Header("Planet")]
    public ProceduralPlanet planet;
    public bool generateOnPlanetGenerated = true;
    public bool renderTrees = true;

    [Header("Profiles")]
    public FractalTreeProfile[] profiles = Array.Empty<FractalTreeProfile>();

    [Header("Generation")]
    [Range(16, 256)] public int patchResolution = 128;
    [Min(1)] public int maxCandidatesPerPatch = 8;
    [Min(0f)] public float surfaceOffset = 0.03f;
    [Min(1f)] public float chunkSizeMeters = 96f;
    public int seedOffset = 7193;

    [Header("Rendering")]
    [Min(1f)] public float renderDistance = 900f;
    [Min(1f)] public float lod0Distance = 50f;
    [Min(1f)] public float lod1Distance = 150f;
    [Min(1f)] public float lod2Distance = 400f;
    [Min(1f)] public float shadowDistance = 450f;
    public bool cullBackside = true;
    public bool castShadows = true;
    public bool receiveShadows = true;
    [Range(0, 31)] public int layer = 0;
    public Camera targetCamera;
    public ComputeShader cullingShader;
    public Material shadowProxyMaterial;

    [Header("GPU Budgets")]
    [Min(1)] public int visibleInstancesPerBucketCapacity = 4096;
    [Range(0, 32)] public int maxRenderVariantsPerProfile = 3;
    public bool collapseShadowBucketsPerProfile = true;
    public bool logDrawBucketDiagnostics = true;

    [Header("Mass Foliage")]
    public bool useOpaqueMassFoliage = true;
    [Range(1, 3)] public int opaqueMassFoliageStartLod = 2;
    public Material opaqueMassFoliageMaterial;

    [Header("Interaction Pool")]
    [Min(0f)] public float interactiveActivationDistance = 65f;
    [Min(0f)] public float interactiveDeactivateDistance = 85f;
    [Min(0)] public int maxActiveInteractiveTrees = 384;

    private readonly PlanetTreeRenderer treeRenderer = new PlanetTreeRenderer();

    public int GeneratedInstanceCount => treeRenderer.GeneratedInstanceCount;
    public int VisibleInstanceCount => treeRenderer.VisibleInstanceCount;
    public int ActiveInteractiveCount => treeRenderer.ActiveInteractiveCount;
    public int DrawCallCount => treeRenderer.DrawCallCount;
    public int ChunkCount => treeRenderer.ChunkCount;

    private void Reset()
    {
        planet = GetComponent<ProceduralPlanet>();
        ResolveDefaultAssets();
    }

    private void OnValidate()
    {
        if (interactiveDeactivateDistance < interactiveActivationDistance)
            interactiveDeactivateDistance = interactiveActivationDistance;

        if (profiles == null)
            profiles = Array.Empty<FractalTreeProfile>();

        lod0Distance = Mathf.Max(1f, lod0Distance);
        lod1Distance = Mathf.Max(lod0Distance + 1f, lod1Distance);
        lod2Distance = Mathf.Max(lod1Distance + 1f, lod2Distance);
        renderDistance = Mathf.Max(lod2Distance + 1f, renderDistance);
        shadowDistance = Mathf.Max(1f, shadowDistance);
        visibleInstancesPerBucketCapacity = Mathf.Max(1, visibleInstancesPerBucketCapacity);
        maxRenderVariantsPerProfile = Mathf.Clamp(maxRenderVariantsPerProfile, 0, 32);
        opaqueMassFoliageStartLod = Mathf.Clamp(opaqueMassFoliageStartLod, 1, 3);

        ResolveDefaultAssets();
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
            GenerateTrees();
    }

    private void OnDisable()
    {
        UnsubscribeFromPlanet();
        treeRenderer.Dispose();
    }

    private void LateUpdate()
    {
        if (renderTrees)
            treeRenderer.Render();
    }

    [ContextMenu("Generate Trees")]
    public void GenerateTrees()
    {
        ResolvePlanetReference();
        treeRenderer.Initialize(planet, this);
    }

    [ContextMenu("Clear Trees")]
    public void ClearTrees()
    {
        treeRenderer.ClearRuntime();
    }

    public void ApplyProfile(PlanetTreeProfile profile)
    {
        if (profile == null)
            return;

        generateOnPlanetGenerated = profile.generateOnPlanetGenerated;
        renderTrees = profile.renderTrees;

        profiles = profile.profiles ?? Array.Empty<FractalTreeProfile>();

        patchResolution = profile.patchResolution;
        maxCandidatesPerPatch = profile.maxCandidatesPerPatch;
        surfaceOffset = profile.surfaceOffset;
        chunkSizeMeters = profile.chunkSizeMeters;
        seedOffset = profile.seedOffset;

        renderDistance = profile.renderDistance;
        lod0Distance = profile.lod0Distance;
        lod1Distance = profile.lod1Distance;
        lod2Distance = profile.lod2Distance;
        shadowDistance = profile.shadowDistance;
        cullBackside = profile.cullBackside;
        castShadows = profile.castShadows;
        receiveShadows = profile.receiveShadows;
        layer = profile.layer;
        if (profile.cullingShader != null)
            cullingShader = profile.cullingShader;
        if (profile.shadowProxyMaterial != null)
            shadowProxyMaterial = profile.shadowProxyMaterial;

        visibleInstancesPerBucketCapacity = profile.visibleInstancesPerBucketCapacity;
        maxRenderVariantsPerProfile = profile.maxRenderVariantsPerProfile;
        collapseShadowBucketsPerProfile = profile.collapseShadowBucketsPerProfile;
        logDrawBucketDiagnostics = profile.logDrawBucketDiagnostics;

        useOpaqueMassFoliage = profile.useOpaqueMassFoliage;
        opaqueMassFoliageStartLod = profile.opaqueMassFoliageStartLod;
        if (profile.opaqueMassFoliageMaterial != null)
            opaqueMassFoliageMaterial = profile.opaqueMassFoliageMaterial;

        interactiveActivationDistance = profile.interactiveActivationDistance;
        interactiveDeactivateDistance = profile.interactiveDeactivateDistance;
        maxActiveInteractiveTrees = profile.maxActiveInteractiveTrees;
    }

    public void RefreshTrees()
    {
        GenerateTrees();
    }

    public void RemoveTreeInstance(int instanceId)
    {
        treeRenderer.RemoveTree(instanceId);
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

    private void ResolveDefaultAssets()
    {
#if UNITY_EDITOR
        if (cullingShader == null)
            cullingShader = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/ProceduralPlanet/Trees/TreeCull.compute");

        if (shadowProxyMaterial == null)
            shadowProxyMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/ProceduralPlanet/Trees/Tree Shadow Proxy.mat");

        if (opaqueMassFoliageMaterial == null)
            opaqueMassFoliageMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/ProceduralPlanet/Trees/Tree Mass Canopy Opaque.mat");
#endif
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

        GenerateTrees();
    }

    private void HandlePlanetCleared(ProceduralPlanet clearedPlanet)
    {
        if (clearedPlanet == planet)
            treeRenderer.ClearRuntime();
    }
}
