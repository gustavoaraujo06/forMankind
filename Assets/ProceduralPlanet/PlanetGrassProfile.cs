using UnityEngine;

[CreateAssetMenu(menuName = "ForMankind/Procedural Planet/Grass Profile")]
public class PlanetGrassProfile : ScriptableObject
{
    [Header("Generation")]
    public bool generateOnPlanetGenerated = true;
    public bool renderGrass = true;

    [Header("Assets")]
    public Mesh grassMesh;
    public Mesh lowDetailGrassMesh;
    public Material grassMaterial;
    [Tooltip("Compute shader used for chunk/patch/blade culling. Must be assigned for runtime builds.")]
    public ComputeShader cullingShader;

    [Header("Placement")]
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
    public Vector3 highLodMeshRotationOffsetEuler = Vector3.zero;
    public Vector3 lowLodMeshRotationOffsetEuler = Vector3.zero;
    [Min(1f)] public float fadeBandMeters = 15f;
    public bool castShadows = false;
    public bool receiveShadows = true;
    [Range(0, 31)] public int layer = 0;

    [Header("GPU Budgets")]
    [Min(1)] public int visiblePatchCapacity = 4096;
    [Min(1)] public int highLodVisibleBladeCapacity = 350000;
    [Min(1)] public int lowLodVisibleBladeCapacity = 700000;
    [Range(1, 32)] public int patchesPerChunkAxis = 8;
    [Min(0)] public int maxSuppressionSpheres = 128;

    [Header("Diagnostics")]
    public bool enableGrassDiagnostics = false;
    [Range(1, 300)] public int diagnosticsReadbackIntervalFrames = 15;
}
