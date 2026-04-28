using System;
using UnityEngine;

[CreateAssetMenu(menuName = "ForMankind/Procedural Vegetation/Tree Settings")]
public class TreeSettings : ScriptableObject
{
    [Header("Tree Type")]
    public TreeStyle style = TreeStyle.Pine;
    public PineLeafShape pineLeafShape = PineLeafShape.Cone;

    [Header("Global Variation")]
    public Vector2 heightScaleRange = new Vector2(0.9f, 1.12f);
    public Vector2 radiusScaleRange = new Vector2(0.9f, 1.1f);
    public Vector2 widthScaleRange = new Vector2(0.9f, 1.15f);
    [Range(0f, 8f)] public float maxTiltDegrees = 3f;

    [Header("Legacy Trunk Defaults")]
    [Min(0.01f)] public float trunkHeight = 1.2f;
    [Min(0.01f)] public float trunkBottomRadius = 0.12f;
    [Min(0.01f)] public float trunkTopRadius = 0.08f;
    [Range(3, 12)] public int trunkSegments = 6;

    [Header("Legacy Pine Leaves")]
    public Vector2Int pineLayerCountRange = new Vector2Int(3, 5);
    [Min(0.01f)] public float pineBaseRadius = 0.75f;
    [Min(0.01f)] public float pineLayerHeight = 0.85f;
    [Range(0.1f, 1f)] public float pineRadiusFalloff = 0.72f;
    [Min(0.01f)] public float pineVerticalSpacing = 0.45f;
    [Range(0f, 1f)] public float pineLeafStartHeightRatio = 0.35f;
    [Range(3, 12)] public int pineLeafSegments = 6;

    [Header("Legacy Blocky Leaves")]
    [Range(1, 24)] public int blockyClusterCount = 7;
    public Vector2 blockyClusterSizeRange = new Vector2(0.35f, 0.6f);
    [Min(0.01f)] public float blockyClusterRadius = 0.45f;
    [Min(0f)] public float blockyVerticalSpread = 0.35f;

    [Header("Structural Trunk")]
    public TreeTrunkSettings trunk = new TreeTrunkSettings();

    [Header("Structural Branches")]
    public TreeBranchSettings branches = new TreeBranchSettings();

    [Header("Structural Roots")]
    public TreeRootSettings roots = new TreeRootSettings();

    [Header("Structural Foliage")]
    public TreeFoliageSettings foliage = new TreeFoliageSettings();

    [Header("Hybrid Detail")]
    public TreeDetailProfile detailProfile = TreeDetailProfile.Hybrid;
    public TreeGeometryDetailSettings geometryDetail = new TreeGeometryDetailSettings();
    public TreeShadingSettings shading = new TreeShadingSettings();
    public TreeGenerationSettings generation = new TreeGenerationSettings();

    [Header("LOD")]
    public TreeLODSettings lod = new TreeLODSettings();

    [Header("Advanced Variation")]
    public TreeVariationSettings variation = new TreeVariationSettings();

    [Header("Colors")]
    public Color trunkColor = new Color(0.42f, 0.23f, 0.1f, 1f);
    public Color rootColor = new Color(0.34f, 0.18f, 0.08f, 1f);
    public Color leafColor = new Color(0.08f, 0.42f, 0.14f, 1f);
    [Range(0f, 0.35f)] public float trunkColorVariation = 0.08f;
    [Range(0f, 0.35f)] public float leafColorVariation = 0.12f;

    [ContextMenu("Apply Current Style Preset")]
    public void ApplyCurrentStylePreset()
    {
        ApplyPreset(style);
    }

    public void ApplyPreset(TreeStyle treeStyle)
    {
        style = treeStyle;
        trunk = new TreeTrunkSettings();
        branches = new TreeBranchSettings();
        roots = new TreeRootSettings();
        foliage = new TreeFoliageSettings();
        detailProfile = TreeDetailProfile.Hybrid;
        geometryDetail = new TreeGeometryDetailSettings();
        shading = new TreeShadingSettings();
        generation = new TreeGenerationSettings();
        lod = new TreeLODSettings();
        variation = new TreeVariationSettings();

        switch (treeStyle)
        {
            case TreeStyle.Blocky:
                ApplyBlockyPreset();
                break;
            case TreeStyle.Broadleaf:
                ApplyBroadleafPreset();
                break;
            case TreeStyle.Dead:
                ApplyDeadPreset();
                break;
            case TreeStyle.Shrub:
                ApplyShrubPreset();
                break;
            case TreeStyle.AlienFantasy:
                ApplyAlienPreset();
                break;
            case TreeStyle.Pine:
            default:
                ApplyPinePreset();
                break;
        }
    }

    public static TreeSettings CreateRuntimeDefault(TreeStyle treeStyle = TreeStyle.Pine)
    {
        TreeSettings settings = CreateInstance<TreeSettings>();
        settings.hideFlags = HideFlags.HideAndDontSave;
        settings.ApplyPreset(treeStyle);
        return settings;
    }

    private void ApplyPinePreset()
    {
        trunkHeight = 4.8f;
        trunkBottomRadius = 0.22f;
        trunkTopRadius = 0.08f;
        trunkSegments = 6;
        trunk.heightRange = new Vector2(4.2f, 6.5f);
        trunk.baseRadiusRange = new Vector2(0.18f, 0.32f);
        trunk.topRadiusScale = 0.18f;
        trunk.segmentCount = 8;
        trunk.radialSegments = 12;
        trunk.curvature = 0.08f;
        trunk.lean = 0.04f;
        trunk.jointBlendRadius = 1.04f;
        branches.primaryBranchCountRange = new Vector2Int(8, 14);
        branches.childBranchCountRange = new Vector2Int(0, 2);
        branches.maxDepth = 2;
        branches.heightPlacementRange = new Vector2(0.22f, 0.96f);
        branches.angleRange = new Vector2(62f, 88f);
        branches.lengthRange = new Vector2(0.65f, 1.45f);
        branches.lengthFalloff = 0.55f;
        branches.gravity = 0.36f;
        branches.upwardBias = 0.02f;
        branches.directionJitter = 0.12f;
        branches.enableBranchCollars = false;
        geometryDetail.trunkRadialSegments = 12;
        geometryDetail.primaryBranchRadialSegments = 8;
        geometryDetail.secondaryBranchRadialSegments = 5;
        geometryDetail.twigRadialSegments = 3;
        geometryDetail.rootRadialSegments = 6;
        roots.countRange = new Vector2Int(0, 3);
        roots.lengthRange = new Vector2(0.25f, 0.7f);
        roots.baseFlareMultiplier = 1.08f;
        roots.embedDistance = 0.025f;
        roots.flareWidth = 0.25f;
        roots.flareHeight = 0.025f;
        foliage.type = TreeFoliageType.PineMass;
        foliage.density = 0.92f;
        foliage.minBranchDepth = 1;
        foliage.clusterRadiusRange = new Vector2(0.35f, 0.75f);
        foliage.interiorPointChance = 0.45f;
        leafColor = new Color(0.08f, 0.34f, 0.13f, 1f);
    }

    private void ApplyBlockyPreset()
    {
        trunk.heightRange = new Vector2(2.6f, 4.1f);
        trunk.baseRadiusRange = new Vector2(0.2f, 0.38f);
        trunk.segmentCount = 5;
        trunk.radialSegments = 10;
        trunk.curvature = 0.1f;
        trunk.jointBlendRadius = 1.08f;
        branches.primaryBranchCountRange = new Vector2Int(5, 8);
        branches.childBranchCountRange = new Vector2Int(1, 3);
        branches.maxDepth = 3;
        branches.lengthRange = new Vector2(0.75f, 1.7f);
        branches.angleRange = new Vector2(38f, 68f);
        branches.upwardBias = 0.18f;
        geometryDetail.trunkRadialSegments = 10;
        geometryDetail.primaryBranchRadialSegments = 8;
        geometryDetail.secondaryBranchRadialSegments = 5;
        geometryDetail.twigRadialSegments = 3;
        roots.countRange = new Vector2Int(2, 5);
        roots.flareWidth = 0.9f;
        roots.flareHeight = 0.08f;
        foliage.type = TreeFoliageType.CubeCluster;
        foliage.density = 0.9f;
        foliage.minBranchDepth = 2;
        foliage.clusterRadiusRange = new Vector2(0.35f, 0.65f);
    }

    private void ApplyBroadleafPreset()
    {
        trunk.heightRange = new Vector2(3.2f, 5.1f);
        trunk.baseRadiusRange = new Vector2(0.32f, 0.58f);
        trunk.topRadiusScale = 0.12f;
        trunk.segmentCount = 7;
        trunk.radialSegments = 12;
        trunk.curvature = 0.22f;
        trunk.lean = 0.12f;
        trunk.irregularity = 0.1f;
        trunk.jointBlendRadius = 1.16f;
        branches.primaryBranchCountRange = new Vector2Int(6, 10);
        branches.childBranchCountRange = new Vector2Int(2, 4);
        branches.maxDepth = 4;
        branches.heightPlacementRange = new Vector2(0.28f, 0.88f);
        branches.angleRange = new Vector2(35f, 68f);
        branches.lengthRange = new Vector2(1.1f, 2.5f);
        branches.lengthFalloff = 0.68f;
        branches.radiusFalloff = 0.55f;
        branches.curvature = 0.26f;
        branches.gravity = 0.08f;
        branches.upwardBias = 0.28f;
        branches.directionJitter = 0.25f;
        branches.enableBranchCollars = true;
        branches.collarsOnlyForPrimaryBranches = true;
        branches.disableCollarsBelowLOD0 = true;
        branches.collarSize = 1.18f;
        branches.branchSinkAmount = 0.08f;
        geometryDetail.trunkRadialSegments = 12;
        geometryDetail.primaryBranchRadialSegments = 10;
        geometryDetail.secondaryBranchRadialSegments = 7;
        geometryDetail.twigRadialSegments = 4;
        geometryDetail.rootRadialSegments = 8;
        roots.countRange = new Vector2Int(4, 8);
        roots.lengthRange = new Vector2(0.75f, 1.7f);
        roots.thicknessRange = new Vector2(0.11f, 0.23f);
        roots.flareWidth = 1.45f;
        roots.flareHeight = 0.15f;
        foliage.type = TreeFoliageType.LowPolyBlob;
        foliage.blobNormalMode = TreeNormalMode.Smooth;
        foliage.clusterResolution = 2;
        foliage.density = 0.86f;
        foliage.minBranchDepth = 2;
        foliage.clusterRadiusRange = new Vector2(0.42f, 0.85f);
        foliage.interiorPointChance = 0.22f;
        variation.asymmetry = 0.42f;
    }

    private void ApplyDeadPreset()
    {
        trunk.heightRange = new Vector2(3.3f, 5.7f);
        trunk.baseRadiusRange = new Vector2(0.22f, 0.42f);
        trunk.topRadiusScale = 0.08f;
        trunk.segmentCount = 9;
        trunk.radialSegments = 11;
        trunk.curvature = 0.35f;
        trunk.lean = 0.18f;
        trunk.twist = 0.35f;
        trunk.jointBlendRadius = 1.1f;
        branches.primaryBranchCountRange = new Vector2Int(4, 8);
        branches.childBranchCountRange = new Vector2Int(0, 2);
        branches.maxDepth = 3;
        branches.angleRange = new Vector2(28f, 78f);
        branches.lengthRange = new Vector2(0.75f, 2.2f);
        branches.lengthFalloff = 0.72f;
        branches.radiusFalloff = 0.48f;
        branches.curvature = 0.35f;
        branches.gravity = 0.08f;
        branches.upwardBias = 0.12f;
        branches.directionJitter = 0.38f;
        branches.missingBranchChance = 0.28f;
        branches.enableBranchCollars = true;
        branches.collarsOnlyForPrimaryBranches = false;
        geometryDetail.trunkRadialSegments = 11;
        geometryDetail.primaryBranchRadialSegments = 8;
        geometryDetail.secondaryBranchRadialSegments = 5;
        geometryDetail.twigRadialSegments = 3;
        roots.countRange = new Vector2Int(2, 5);
        roots.lengthRange = new Vector2(0.45f, 1.1f);
        roots.flareWidth = 1.0f;
        roots.flareHeight = 0.1f;
        foliage.type = TreeFoliageType.None;
        trunkColor = new Color(0.28f, 0.25f, 0.21f, 1f);
        rootColor = new Color(0.22f, 0.19f, 0.16f, 1f);
    }

    private void ApplyShrubPreset()
    {
        trunk.heightRange = new Vector2(1.0f, 2.0f);
        trunk.baseRadiusRange = new Vector2(0.12f, 0.24f);
        trunk.segmentCount = 4;
        trunk.radialSegments = 8;
        trunk.curvature = 0.24f;
        trunk.lean = 0.16f;
        trunk.jointBlendRadius = 1.08f;
        branches.primaryBranchCountRange = new Vector2Int(6, 12);
        branches.childBranchCountRange = new Vector2Int(1, 3);
        branches.maxDepth = 3;
        branches.heightPlacementRange = new Vector2(0.02f, 0.72f);
        branches.angleRange = new Vector2(38f, 82f);
        branches.lengthRange = new Vector2(0.55f, 1.25f);
        branches.lengthFalloff = 0.62f;
        branches.upwardBias = 0.3f;
        roots.countRange = new Vector2Int(0, 2);
        roots.flareWidth = 0.45f;
        roots.flareHeight = 0.04f;
        foliage.type = TreeFoliageType.LowPolyBlob;
        foliage.blobNormalMode = TreeNormalMode.Smooth;
        foliage.density = 0.96f;
        foliage.minBranchDepth = 1;
        foliage.clusterRadiusRange = new Vector2(0.32f, 0.62f);
        foliage.interiorPointChance = 0.55f;
    }

    private void ApplyAlienPreset()
    {
        trunk.heightRange = new Vector2(3.4f, 6.4f);
        trunk.baseRadiusRange = new Vector2(0.28f, 0.55f);
        trunk.segmentCount = 9;
        trunk.radialSegments = 12;
        trunk.curvature = 0.5f;
        trunk.lean = 0.25f;
        trunk.twist = 0.45f;
        trunk.irregularity = 0.16f;
        trunk.jointBlendRadius = 1.22f;
        branches.primaryBranchCountRange = new Vector2Int(5, 11);
        branches.childBranchCountRange = new Vector2Int(1, 4);
        branches.maxDepth = 4;
        branches.angleRange = new Vector2(18f, 92f);
        branches.lengthRange = new Vector2(0.9f, 2.6f);
        branches.curvature = 0.42f;
        branches.gravity = -0.06f;
        branches.upwardBias = 0.38f;
        branches.directionJitter = 0.36f;
        branches.enableBranchCollars = true;
        branches.collarsOnlyForPrimaryBranches = false;
        geometryDetail.trunkRadialSegments = 12;
        geometryDetail.primaryBranchRadialSegments = 10;
        geometryDetail.secondaryBranchRadialSegments = 7;
        geometryDetail.twigRadialSegments = 4;
        geometryDetail.rootRadialSegments = 10;
        roots.countRange = new Vector2Int(5, 10);
        roots.lengthRange = new Vector2(0.9f, 2.2f);
        roots.thicknessRange = new Vector2(0.14f, 0.32f);
        roots.baseFlareMultiplier = 1.75f;
        roots.flareWidth = 1.9f;
        roots.flareHeight = 0.22f;
        foliage.type = TreeFoliageType.LowPolyBlob;
        foliage.blobNormalMode = TreeNormalMode.Smooth;
        foliage.density = 0.82f;
        foliage.clusterRadiusRange = new Vector2(0.45f, 1.05f);
        leafColor = new Color(0.42f, 0.14f, 0.75f, 1f);
        variation.asymmetry = 0.55f;
    }
}

[Serializable]
public class TreeTrunkSettings
{
    public Vector2 heightRange = new Vector2(3.5f, 5.5f);
    public Vector2 baseRadiusRange = new Vector2(0.22f, 0.42f);
    [Range(0.02f, 0.8f)] public float topRadiusScale = 0.16f;
    [Range(2, 16)] public int segmentCount = 7;
    [Range(3, 14)] public int radialSegments = 12;
    [Range(0f, 1f)] public float curvature = 0.18f;
    [Range(0f, 0.6f)] public float lean = 0.08f;
    [Range(0f, 1f)] public float twist = 0.08f;
    [Range(0f, 0.35f)] public float irregularity = 0.06f;
    public bool useContinuousBranchMeshes = true;
    [Range(1f, 1.8f)] public float jointBlendRadius = 1.1f;
}

[Serializable]
public class TreeBranchSettings
{
    [Range(0, 5)] public int maxDepth = 3;
    public Vector2Int primaryBranchCountRange = new Vector2Int(5, 9);
    public Vector2Int childBranchCountRange = new Vector2Int(1, 3);
    public Vector2 heightPlacementRange = new Vector2(0.25f, 0.9f);
    public Vector2 angleRange = new Vector2(35f, 68f);
    public Vector2 lengthRange = new Vector2(0.8f, 2.0f);
    [Range(0.25f, 0.95f)] public float lengthFalloff = 0.64f;
    [Range(0.25f, 0.9f)] public float radiusFalloff = 0.55f;
    [Range(1, 6)] public int segmentsPerBranch = 3;
    [Range(0f, 1f)] public float curvature = 0.22f;
    [Range(-0.5f, 0.8f)] public float gravity = 0.12f;
    [Range(0f, 0.8f)] public float upwardBias = 0.2f;
    [Range(0f, 0.8f)] public float directionJitter = 0.2f;
    [Range(0f, 0.8f)] public float missingBranchChance = 0.08f;
    public bool enableBranchCollars = true;
    public bool collarsOnlyForPrimaryBranches = true;
    public bool disableCollarsBelowLOD0 = true;
    [Range(0f, 0.3f)] public float branchSinkAmount = 0.08f;
    [Range(1f, 1.8f)] public float collarSize = 1.18f;
}

[Serializable]
public class TreeRootSettings
{
    public Vector2Int countRange = new Vector2Int(3, 6);
    public Vector2 lengthRange = new Vector2(0.55f, 1.45f);
    public Vector2 thicknessRange = new Vector2(0.08f, 0.2f);
    [Range(0.02f, 0.6f)] public float taper = 0.18f;
    [Range(0f, 2f)] public float spread = 1f;
    [Range(0f, 1f)] public float downwardBias = 0.24f;
    [Range(0f, 1f)] public float curvature = 0.18f;
    [Range(1f, 2.5f)] public float baseFlareMultiplier = 1.35f;
    [Range(3, 10)] public int radialSegments = 8;
    [Range(1, 5)] public int segmentsPerRoot = 2;
    [Range(0f, 0.4f)] public float embedDistance = 0.06f;
    [Range(0f, 2.5f)] public float flareWidth = 1.35f;
    [Range(0f, 0.5f)] public float flareHeight = 0.12f;
}

[Serializable]
public class TreeFoliageSettings
{
    public TreeFoliageType type = TreeFoliageType.LowPolyBlob;
    public TreeNormalMode blobNormalMode = TreeNormalMode.Faceted;
    [Range(1, 4)] public int clusterResolution = 2;
    [Range(0f, 1f)] public float density = 0.85f;
    [Range(0, 5)] public int minBranchDepth = 2;
    public Vector2 clusterRadiusRange = new Vector2(0.35f, 0.75f);
    public Vector2Int clusterCountRange = new Vector2Int(1, 3);
    [Range(0f, 0.8f)] public float positionJitter = 0.16f;
    [Range(0f, 0.8f)] public float scaleJitter = 0.22f;
    [Range(0f, 1f)] public float interiorPointChance = 0.2f;
}

[Serializable]
public class TreeGeometryDetailSettings
{
    [Range(3, 14)] public int trunkRadialSegments = 12;
    [Range(3, 12)] public int primaryBranchRadialSegments = 10;
    [Range(3, 8)] public int secondaryBranchRadialSegments = 6;
    [Range(3, 5)] public int twigRadialSegments = 4;
    [Range(3, 10)] public int rootRadialSegments = 8;

    [Range(2, 16)] public int trunkLengthSegments = 8;
    [Range(1, 8)] public int primaryBranchCurveSegments = 5;
    [Range(1, 6)] public int secondaryBranchCurveSegments = 3;
    [Range(1, 3)] public int twigCurveSegments = 1;
    [Range(1, 6)] public int rootCurveSegments = 4;

    [Range(0.1f, 1f)] public float lod1ResolutionMultiplier = 0.65f;
    [Range(0.1f, 1f)] public float lod2ResolutionMultiplier = 0.4f;
    [Range(0.05f, 1f)] public float lod3ResolutionMultiplier = 0.15f;
}

[Serializable]
public class TreeShadingSettings
{
    public TreeNormalMode barkNormalMode = TreeNormalMode.Smooth;
    public TreeNormalMode foliageNormalMode = TreeNormalMode.Faceted;
    public bool smoothPrimaryBranches = true;
    public bool smoothRoots = true;
}

[Serializable]
public class TreeGenerationSettings
{
    public bool generateInEditorOnly = true;
    public bool allowRuntimeGeneration;
}

[Serializable]
public class TreeVariationSettings
{
    [Range(0f, 2f)] public float globalVariationStrength = 1f;
    [Range(0f, 1f)] public float asymmetry = 0.28f;
    [Range(0f, 1f)] public float randomMissingBranches = 0.08f;
    [Range(0f, 1f)] public float colorOffset = 0.12f;
}

[Serializable]
public class TreeLODSettings
{
    public TreeLODLevelSettings[] levels =
    {
        new TreeLODLevelSettings("LOD0", 0.55f, 5, 1f, 1f, 12, 10, true, true, 8, 7, 4, false, true, true, 6000),
        new TreeLODLevelSettings("LOD1", 0.28f, 3, 0.72f, 0.65f, 8, 7, true, true, 6, 5, 3, false, true, true, 3000),
        new TreeLODLevelSettings("LOD2", 0.12f, 1, 0.38f, 0.35f, 5, 4, false, false, 4, 4, 3, false, false, true, 900),
        new TreeLODLevelSettings("LOD3", 0.04f, 0, 0.18f, 0.05f, 4, 3, false, false, 3, 3, 3, true, false, true, 200)
    };
}

[Serializable]
public class TreeLODLevelSettings
{
    public string name = "LOD";
    [Range(0.01f, 1f)] public float screenRelativeTransitionHeight = 0.5f;
    [Range(0, 5)] public int maxBranchDepth = 5;
    [Range(0f, 1f)] public float branchKeepRatio = 1f;
    [Range(0f, 1f)] public float foliageKeepRatio = 1f;
    [Range(3, 14)] public int trunkRadialSegments = 12;
    [Range(3, 12)] public int branchRadialSegments = 10;
    [Range(3, 10)] public int rootRadialSegments = 8;
    [Range(3, 8)] public int secondaryBranchRadialSegments = 6;
    [Range(3, 5)] public int twigRadialSegments = 4;
    public bool includeRoots = true;
    public bool includeSmallBranches = true;
    public bool useGeometricSilhouette;
    public bool useBranchCollars = true;
    public bool includeFoliage = true;
    [Min(0)] public int maxTriangleBudget = 6000;

    public TreeLODLevelSettings()
    {
    }

    public TreeLODLevelSettings(
        string name,
        float screenRelativeTransitionHeight,
        int maxBranchDepth,
        float branchKeepRatio,
        float foliageKeepRatio,
        int trunkRadialSegments,
        int branchRadialSegments,
        bool includeRoots,
        bool includeSmallBranches)
        : this(
            name,
            screenRelativeTransitionHeight,
            maxBranchDepth,
            branchKeepRatio,
            foliageKeepRatio,
            trunkRadialSegments,
            branchRadialSegments,
            includeRoots,
            includeSmallBranches,
            branchRadialSegments,
            branchRadialSegments,
            3,
            false,
            true,
            true,
            6000)
    {
    }

    public TreeLODLevelSettings(
        string name,
        float screenRelativeTransitionHeight,
        int maxBranchDepth,
        float branchKeepRatio,
        float foliageKeepRatio,
        int trunkRadialSegments,
        int branchRadialSegments,
        bool includeRoots,
        bool includeSmallBranches,
        int rootRadialSegments,
        int secondaryBranchRadialSegments,
        int twigRadialSegments,
        bool useGeometricSilhouette,
        bool useBranchCollars,
        bool includeFoliage,
        int maxTriangleBudget)
    {
        this.name = name;
        this.screenRelativeTransitionHeight = screenRelativeTransitionHeight;
        this.maxBranchDepth = maxBranchDepth;
        this.branchKeepRatio = branchKeepRatio;
        this.foliageKeepRatio = foliageKeepRatio;
        this.trunkRadialSegments = trunkRadialSegments;
        this.branchRadialSegments = branchRadialSegments;
        this.includeRoots = includeRoots;
        this.includeSmallBranches = includeSmallBranches;
        this.rootRadialSegments = rootRadialSegments;
        this.secondaryBranchRadialSegments = secondaryBranchRadialSegments;
        this.twigRadialSegments = twigRadialSegments;
        this.useGeometricSilhouette = useGeometricSilhouette;
        this.useBranchCollars = useBranchCollars;
        this.includeFoliage = includeFoliage;
        this.maxTriangleBudget = maxTriangleBudget;
    }
}
