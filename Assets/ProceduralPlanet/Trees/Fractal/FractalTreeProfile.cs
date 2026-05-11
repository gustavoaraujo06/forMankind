using System;
using UnityEngine;

[CreateAssetMenu(menuName = "ForMankind/Procedural Trees/Fractal Tree Profile", fileName = "Fractal Tree Profile")]
public sealed class FractalTreeProfile : ScriptableObject
{
    public static event Action<FractalTreeProfile> ProfileValidated;

    [Header("Identity")]
    public string displayName = "Fractal Tree";
    public bool enabled = true;

    [Header("Runtime Variant Library")]
    [Range(1, 32)] public int variantCount = 8;
    public int seedOffset;

    [Header("Materials & Leaf Mesh")]
    public Material barkMaterial;
    public Material foliageMaterial;
    public Mesh leafMesh;

    [Header("Placement")]
    [Min(0f)] public float densityPerSquareMeter = 0.0012f;
    [Min(0.1f)] public float minimumSpacing = 9f;
    public Vector2 scaleRange = new Vector2(0.9f, 1.25f);

    [Header("Suitability")]
    [Range(0f, 1f)] public float maxSlope = 0.45f;
    public Vector2 landHeightRange = new Vector2(0.06f, 0.78f);
    public Vector2 moistureRange = new Vector2(0.25f, 1f);
    public Vector2 temperatureRange = new Vector2(0.03f, 0.9f);
    public Vector2 plainMaskRange = new Vector2(0.05f, 1f);
    public Vector2 mountainMaskRange = new Vector2(0f, 0.65f);
    public Vector2 plateauMaskRange = new Vector2(0f, 0.85f);
    public Vector2 canyonMaskRange = new Vector2(0f, 0.45f);
    [Range(0.001f, 0.25f)] public float suitabilityBlend = 0.08f;

    [Header("Forest Pattern")]
    [Min(0.001f)] public float forestNoiseScale = 9f;
    [Range(0f, 1f)] public float forestNoiseThreshold = 0.22f;
    [Range(0.001f, 0.5f)] public float forestNoiseBlend = 0.25f;

    [Header("Color Tint")]
    public Color leafColorMin = new Color(0.06f, 0.42f, 0.08f, 1f);
    public Color leafColorMax = new Color(0.18f, 0.72f, 0.12f, 1f);
    public Color trunkColor = new Color(0.46f, 0.3f, 0.18f, 1f);

    [Header("Interaction")]
    public bool activatePrefabForInteraction = true;
    public bool addGeneratedCapsuleCollider = true;
    [Min(0f)] public float generatedColliderRadius;
    [Min(0f)] public float generatedColliderHeight;
    [Min(0f)] public float generatedColliderCenterY;

    [Header("Generation")]
    [Range(0, 12)] public int maxDepth = 7;
    public FractalTreeRuleset fractal = new FractalTreeRuleset();
    public FractalBranchingArchitecture architecture = new FractalBranchingArchitecture();
    public FractalBarkMeshSettings bark = new FractalBarkMeshSettings();
    public FractalFoliageSettings foliage = new FractalFoliageSettings();
    public FractalTreeLodSettings lod = new FractalTreeLodSettings();
    public FractalGenerationBudgetSettings budget = new FractalGenerationBudgetSettings();

    private void OnValidate()
    {
        displayName = string.IsNullOrWhiteSpace(displayName) ? name : displayName;
        variantCount = Mathf.Clamp(variantCount, 1, 32);
        maxDepth = Mathf.Clamp(maxDepth, 0, 12);
        densityPerSquareMeter = Mathf.Max(0f, densityPerSquareMeter);
        minimumSpacing = Mathf.Max(0.1f, minimumSpacing);
        scaleRange = NormalizePositiveRange(scaleRange, 0.001f);
        maxSlope = Mathf.Clamp01(maxSlope);
        landHeightRange = Normalize01Range(landHeightRange);
        moistureRange = Normalize01Range(moistureRange);
        temperatureRange = Normalize01Range(temperatureRange);
        plainMaskRange = Normalize01Range(plainMaskRange);
        mountainMaskRange = Normalize01Range(mountainMaskRange);
        plateauMaskRange = Normalize01Range(plateauMaskRange);
        canyonMaskRange = Normalize01Range(canyonMaskRange);
        suitabilityBlend = Mathf.Clamp(suitabilityBlend, 0.001f, 0.25f);
        forestNoiseScale = Mathf.Max(0.001f, forestNoiseScale);
        forestNoiseThreshold = Mathf.Clamp01(forestNoiseThreshold);
        forestNoiseBlend = Mathf.Clamp(forestNoiseBlend, 0.001f, 0.5f);
        generatedColliderRadius = Mathf.Max(0f, generatedColliderRadius);
        generatedColliderHeight = Mathf.Max(0f, generatedColliderHeight);
        generatedColliderCenterY = Mathf.Max(0f, generatedColliderCenterY);

        fractal ??= new FractalTreeRuleset();
        architecture ??= new FractalBranchingArchitecture();
        bark ??= new FractalBarkMeshSettings();
        foliage ??= new FractalFoliageSettings();
        foliage.clusters ??= new FractalLeafClusterSettings();
        foliage.pineShell ??= new FractalPineShellSettings();
        lod ??= new FractalTreeLodSettings();
        budget ??= new FractalGenerationBudgetSettings();

        fractal.Validate();
        architecture.Validate();
        bark.Validate();
        foliage.Validate();
        lod.Validate();
        budget.Validate();

        ProfileValidated?.Invoke(this);
    }

    private static Vector2 Normalize01Range(Vector2 value)
    {
        value.x = Mathf.Clamp01(value.x);
        value.y = Mathf.Clamp01(value.y);
        if (value.y < value.x)
            (value.x, value.y) = (value.y, value.x);
        return value;
    }

    private static Vector2 NormalizePositiveRange(Vector2 value, float minimum)
    {
        value.x = Mathf.Max(minimum, value.x);
        value.y = Mathf.Max(minimum, value.y);
        if (value.y < value.x)
            (value.x, value.y) = (value.y, value.x);
        return value;
    }
}

public enum FractalTreeFoliageMode
{
    None,
    TerminalClusterCanopy,
    PineShellAlongBranches
}

[Serializable]
public sealed class FractalTreeRuleset
{
    [Header("Trunk")]
    [Min(0.1f)] public float trunkLength = 9f;
    [Min(0.01f)] public float trunkRadius = 0.36f;
    [Range(0.05f, 0.95f)] public float trunkTipRadiusScale = 0.34f;

    [Header("Recursive Branching")]
    public Vector2 lengthDecay = new Vector2(0.52f, 0.76f);
    public Vector2 radiusDecay = new Vector2(0.42f, 0.62f);
    public Vector2 branchAngleDegrees = new Vector2(28f, 64f);
    public Vector2 azimuthJitterDegrees = new Vector2(-22f, 22f);
    public Vector2 childStartRange = new Vector2(0.32f, 0.92f);
    public Vector2Int childrenAtDepth0 = new Vector2Int(5, 8);
    public Vector2Int childrenAtDepthN = new Vector2Int(2, 4);

    [Header("Shape Forces")]
    [Range(0f, 1f)] public float radialOutTropism = 0.32f;
    [Range(0f, 1f)] public float gravityDroop = 0.08f;
    [Range(0f, 1f)] public float curvature = 0.26f;
    [Range(0f, 1f)] public float twist = 0.18f;
    [Range(0f, 1f)] public float noiseAmplitude = 0.12f;

    [Header("Termination")]
    [Min(0.001f)] public float terminalRadius = 0.018f;
    [Min(0.01f)] public float terminalLength = 0.22f;
    [Range(0.1f, 1f)] public float radiusConservation = 0.78f;

    public void Validate()
    {
        trunkLength = Mathf.Max(0.1f, trunkLength);
        trunkRadius = Mathf.Max(0.01f, trunkRadius);
        trunkTipRadiusScale = Mathf.Clamp(trunkTipRadiusScale, 0.05f, 0.95f);
        lengthDecay = NormalizeRange(lengthDecay, 0.05f, 0.98f);
        radiusDecay = NormalizeRange(radiusDecay, 0.05f, 0.95f);
        branchAngleDegrees = NormalizeRange(branchAngleDegrees, 0f, 89f);
        azimuthJitterDegrees = NormalizeRange(azimuthJitterDegrees, -180f, 180f);
        childStartRange = NormalizeRange(childStartRange, 0.02f, 0.98f);
        childrenAtDepth0 = NormalizeCountRange(childrenAtDepth0, 0, 32);
        childrenAtDepthN = NormalizeCountRange(childrenAtDepthN, 0, 24);
        terminalRadius = Mathf.Max(0.001f, terminalRadius);
        terminalLength = Mathf.Max(0.01f, terminalLength);
        radiusConservation = Mathf.Clamp(radiusConservation, 0.1f, 1f);
    }

    private static Vector2 NormalizeRange(Vector2 value, float min, float max)
    {
        value.x = Mathf.Clamp(value.x, min, max);
        value.y = Mathf.Clamp(value.y, min, max);
        if (value.y < value.x)
            (value.x, value.y) = (value.y, value.x);
        return value;
    }

    private static Vector2Int NormalizeCountRange(Vector2Int value, int min, int max)
    {
        value.x = Mathf.Clamp(value.x, min, max);
        value.y = Mathf.Clamp(value.y, min, max);
        if (value.y < value.x)
            (value.x, value.y) = (value.y, value.x);
        return value;
    }
}

[Serializable]
public sealed class FractalBarkMeshSettings
{
    [Range(4, 32)] public int trunkRadialSegments = 14;
    [Range(3, 24)] public int branchRadialSegments = 9;
    [Range(2, 32)] public int minSamplesPerBranch = 5;
    [Min(0.1f)] public float samplesPerMeter = 3.4f;
    [Min(0.01f)] public float uvMetersPerTile = 2.2f;
    public bool resetVPerBranch;

    [Header("Junction Collars")]
    [Min(0f)] public float branchCollarLength = 0.22f;
    [Range(1f, 2.5f)] public float branchCollarRadiusScale = 1.28f;

    public void Validate()
    {
        trunkRadialSegments = Mathf.Clamp(trunkRadialSegments, 4, 32);
        branchRadialSegments = Mathf.Clamp(branchRadialSegments, 3, 24);
        minSamplesPerBranch = Mathf.Clamp(minSamplesPerBranch, 2, 32);
        samplesPerMeter = Mathf.Max(0.1f, samplesPerMeter);
        uvMetersPerTile = Mathf.Max(0.01f, uvMetersPerTile);
        branchCollarLength = Mathf.Max(0f, branchCollarLength);
        branchCollarRadiusScale = Mathf.Clamp(branchCollarRadiusScale, 1f, 2.5f);
    }
}

[Serializable]
public sealed class FractalFoliageSettings
{
    public FractalTreeFoliageMode mode = FractalTreeFoliageMode.TerminalClusterCanopy;
    public FractalLeafClusterSettings clusters = new FractalLeafClusterSettings();
    public FractalPineShellSettings pineShell = new FractalPineShellSettings();

    public void Validate()
    {
        clusters ??= new FractalLeafClusterSettings();
        pineShell ??= new FractalPineShellSettings();
        clusters.Validate();
        pineShell.Validate();
    }
}

[Serializable]
public sealed class FractalLeafClusterSettings
{
    public Vector2 scaleRange = new Vector2(0.8f, 1.25f);
    public Vector2 radiusRange = new Vector2(0.45f, 0.95f);
    public Vector2Int cardsPerTerminal = new Vector2Int(7, 13);
    [Min(0.01f)] public float cardSize = 0.34f;
    [Range(0f, 1f)] public float sphericalNormalStrength = 0.92f;
    [Range(0f, 1f)] public float radialUpWeight = 0.48f;
    [Range(0f, 1f)] public float forwardWeight = 0.52f;
    [Min(0f)] public float terminalOffset = 0.08f;
    public Vector3 axisScale = new Vector3(1f, 0.72f, 1f);

    [Header("Cluster Material")]
    [Range(0f, 1f)] public float edgeFadeStrength = 0.75f;
    public Color interiorTint = new Color(0.035f, 0.12f, 0.09f, 1f);
    [Range(0f, 1f)] public float interiorTintStrength = 0.45f;

    public void Validate()
    {
        scaleRange = NormalizeRange(scaleRange, 0.001f, 20f);
        radiusRange = NormalizeRange(radiusRange, 0.001f, 20f);
        cardsPerTerminal.x = Mathf.Clamp(cardsPerTerminal.x, 1, 128);
        cardsPerTerminal.y = Mathf.Clamp(cardsPerTerminal.y, 1, 128);
        if (cardsPerTerminal.y < cardsPerTerminal.x)
            (cardsPerTerminal.x, cardsPerTerminal.y) = (cardsPerTerminal.y, cardsPerTerminal.x);
        cardSize = Mathf.Max(0.01f, cardSize);
        sphericalNormalStrength = Mathf.Clamp01(sphericalNormalStrength);
        radialUpWeight = Mathf.Clamp01(radialUpWeight);
        forwardWeight = Mathf.Clamp01(forwardWeight);
        terminalOffset = Mathf.Max(0f, terminalOffset);
        axisScale.x = Mathf.Max(0.001f, axisScale.x);
        axisScale.y = Mathf.Max(0.001f, axisScale.y);
        axisScale.z = Mathf.Max(0.001f, axisScale.z);
        edgeFadeStrength = Mathf.Clamp01(edgeFadeStrength);
        interiorTintStrength = Mathf.Clamp01(interiorTintStrength);
    }

    private static Vector2 NormalizeRange(Vector2 value, float min, float max)
    {
        value.x = Mathf.Clamp(value.x, min, max);
        value.y = Mathf.Clamp(value.y, min, max);
        if (value.y < value.x)
            (value.x, value.y) = (value.y, value.x);
        return value;
    }
}

[Serializable]
public sealed class FractalPineShellSettings
{
    [Range(0f, 1f)] public float startHeightNormalized = 0.18f;
    [Range(4, 32)] public int radialSegments = 12;
    [Min(0.01f)] public float needleLength = 0.46f;
    [Range(0.05f, 2.5f)] public float needleRadiusScale = 0.86f;
    [Min(0.01f)] public float uvMetersPerTile = 1.4f;
    [Range(0f, 1f)] public float trunkCoverage = 0.62f;
    [Range(0f, 1f)] public float branchCoverage = 1f;
    [Range(0f, 1f)] public float silhouetteNoise = 0.22f;
    [Range(0f, 1f)] public float normalOutwardBias = 0.86f;

    public void Validate()
    {
        startHeightNormalized = Mathf.Clamp01(startHeightNormalized);
        radialSegments = Mathf.Clamp(radialSegments, 4, 32);
        needleLength = Mathf.Max(0.01f, needleLength);
        needleRadiusScale = Mathf.Clamp(needleRadiusScale, 0.05f, 2.5f);
        uvMetersPerTile = Mathf.Max(0.01f, uvMetersPerTile);
        trunkCoverage = Mathf.Clamp01(trunkCoverage);
        branchCoverage = Mathf.Clamp01(branchCoverage);
        silhouetteNoise = Mathf.Clamp01(silhouetteNoise);
        normalOutwardBias = Mathf.Clamp01(normalOutwardBias);
    }
}

[Serializable]
public sealed class FractalTreeLodSettings
{
    [Range(0.1f, 1f)] public float lod0Quality = 1f;
    [Range(0.1f, 1f)] public float lod1Quality = 0.62f;
    [Range(0.1f, 1f)] public float lod2Quality = 0.38f;

    public float GetQuality(int lodIndex)
    {
        return lodIndex switch
        {
            0 => lod0Quality,
            1 => lod1Quality,
            _ => lod2Quality
        };
    }

    public void Validate()
    {
        lod0Quality = Mathf.Clamp(lod0Quality, 0.1f, 1f);
        lod1Quality = Mathf.Clamp(lod1Quality, 0.1f, 1f);
        lod2Quality = Mathf.Clamp(lod2Quality, 0.1f, 1f);
    }
}

[Serializable]
public sealed class FractalGenerationBudgetSettings
{
    [Min(64)] public int maxSegments = 2500;
    [Min(256)] public int maxNodes = 50000;
    [Min(1024)] public int maxMeshVertices = 450000;

    public void Validate()
    {
        maxSegments = Mathf.Max(64, maxSegments);
        maxNodes = Mathf.Max(256, maxNodes);
        maxMeshVertices = Mathf.Max(1024, maxMeshVertices);
    }
}
