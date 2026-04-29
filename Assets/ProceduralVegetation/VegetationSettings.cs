using UnityEngine;

[CreateAssetMenu(menuName = "ForMankind/Procedural Vegetation/Vegetation Settings")]
public sealed class VegetationSettings : ScriptableObject
{
    [Header("Seed")]
    public int vegetationSeedOffset = 10000;

    [Header("Chunk Sampling")]
    [Range(1, 16)] public int chunksPerFace = 6;
    [Range(1, 32)] public int samplesPerChunkAxis = 10;
    [Min(1)] public int maxTreesTotal = 5000;
    [Min(1)] public int maxTreesPerChunk = 96;

    [Header("Density Noise")]
    [Min(0.001f)] public float forestNoiseScale = 4f;
    [Min(0.001f)] public float detailNoiseScale = 24f;
    [Range(0f, 1f)] public float densityThreshold = 0.08f;

    [Header("Surface")]
    [Min(0.00001f)] public float normalSampleStep = 0.0025f;
    [Min(0f)] public float surfaceOffset = 0.02f;

    [Header("Instance Scale")]
    [Min(0.01f)] public float globalScaleMultiplier = 3f;

    [Header("LOD")]
    [Min(0f)] public float lod0Distance = 80f;
    [Min(0f)] public float lod1Distance = 180f;
    [Min(0f)] public float lod2Distance = 350f;

    [Header("Rendering")]
    public Material treeMaterial;
    public bool castShadows = true;
    public bool receiveShadows = true;

    [Header("Rules")]
    public VegetationRuleSet[] rules;
}
