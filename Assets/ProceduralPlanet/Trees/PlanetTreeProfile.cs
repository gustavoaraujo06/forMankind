using System;
using UnityEngine;

[CreateAssetMenu(menuName = "ForMankind/Procedural Planet/Tree Profile")]
public class PlanetTreeProfile : ScriptableObject
{
    [Header("Generation")]
    public bool generateOnPlanetGenerated = true;
    public bool renderTrees = true;

    [Header("Profiles")]
    public FractalTreeProfile[] profiles = Array.Empty<FractalTreeProfile>();

    [Header("Placement")]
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
    [Tooltip("Compute shader used for tree culling. Must be assigned for runtime builds.")]
    public ComputeShader cullingShader;
    public Material shadowProxyMaterial;

    [Header("GPU Budgets")]
    [Min(1)] public int visibleInstancesPerBucketCapacity = 4096;
    [Range(0, 32)] public int maxRenderVariantsPerProfile = 3;
    public bool collapseShadowBucketsPerProfile = true;
    public bool logDrawBucketDiagnostics = false;

    [Header("Mass Foliage")]
    public bool useOpaqueMassFoliage = true;
    [Range(1, 3)] public int opaqueMassFoliageStartLod = 2;
    public Material opaqueMassFoliageMaterial;

    [Header("Interaction Pool")]
    [Min(0f)] public float interactiveActivationDistance = 65f;
    [Min(0f)] public float interactiveDeactivateDistance = 85f;
    [Min(0)] public int maxActiveInteractiveTrees = 384;
}
