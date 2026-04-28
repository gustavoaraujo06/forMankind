using System;
using UnityEngine;
using Random = System.Random;

public static class ProceduralTreeGenerator
{
    private static TreeSettings runtimeDefaultSettings;

    public static Mesh GenerateMesh(TreeSettings settings, int seed)
    {
        TreeSettings sourceSettings = ResolveSettings(settings);
        TreeSettings generationSettings = CreateGenerationSettings(sourceSettings, out bool destroyGenerationSettings);

        try
        {
            TreeGenerationVariant variant = ResolveVariant(generationSettings, seed);
            WarnIfRuntimeGenerationDisabled(generationSettings);
            TreeSkeleton skeleton = TreeSkeletonGenerator.Generate(generationSettings, SafeSeed(seed + 101), variant);
            TreeLODLevelSettings lod = GetLOD(generationSettings, 0);
            return TreeMeshBuilder.BuildMesh(generationSettings, skeleton, variant, lod, seed);
        }
        finally
        {
            DestroyGenerationSettings(generationSettings, destroyGenerationSettings);
        }
    }

    public static Mesh[] GenerateLODMeshes(TreeSettings settings, int seed)
    {
        TreeSettings sourceSettings = ResolveSettings(settings);
        TreeSettings generationSettings = CreateGenerationSettings(sourceSettings, out bool destroyGenerationSettings);

        try
        {
            TreeGenerationVariant variant = ResolveVariant(generationSettings, seed);
            WarnIfRuntimeGenerationDisabled(generationSettings);
            TreeSkeleton skeleton = TreeSkeletonGenerator.Generate(generationSettings, SafeSeed(seed + 101), variant);
            TreeLODLevelSettings[] levels = generationSettings.lod != null && generationSettings.lod.levels != null && generationSettings.lod.levels.Length > 0
                ? generationSettings.lod.levels
                : new TreeLODSettings().levels;

            Mesh[] meshes = new Mesh[levels.Length];
            for (int i = 0; i < levels.Length; i++)
                meshes[i] = TreeMeshBuilder.BuildMesh(generationSettings, skeleton, variant, levels[i], seed + i * 7919);

            return meshes;
        }
        finally
        {
            DestroyGenerationSettings(generationSettings, destroyGenerationSettings);
        }
    }

    public static TreeSkeleton GenerateSkeleton(TreeSettings settings, int seed)
    {
        TreeSettings sourceSettings = ResolveSettings(settings);
        TreeSettings generationSettings = CreateGenerationSettings(sourceSettings, out bool destroyGenerationSettings);

        try
        {
            TreeGenerationVariant variant = ResolveVariant(generationSettings, seed);
            WarnIfRuntimeGenerationDisabled(generationSettings);
            return TreeSkeletonGenerator.Generate(generationSettings, SafeSeed(seed + 101), variant);
        }
        finally
        {
            DestroyGenerationSettings(generationSettings, destroyGenerationSettings);
        }
    }

    public static Mesh[] GenerateMeshVariants(TreeSettings settings, int variantCount, int baseSeed)
    {
        variantCount = Mathf.Max(1, variantCount);
        Mesh[] meshes = new Mesh[variantCount];

        for (int i = 0; i < variantCount; i++)
            meshes[i] = GenerateMesh(settings, baseSeed + i * 9973);

        return meshes;
    }

    public static TreeSettings CreatePreset(TreeStyle style)
    {
        return TreeSettings.CreateRuntimeDefault(style);
    }

    private static TreeGenerationVariant ResolveVariant(TreeSettings settings, int seed)
    {
        Random random = new Random(SafeSeed(seed));
        float yaw = Range(random, 0f, 360f);
        float tilt = Range(random, 0f, Mathf.Max(0f, settings.maxTiltDegrees));
        Vector3 tiltAxis = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        Quaternion rotation = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(tilt, tiltAxis);
        Vector3 asymmetry = Quaternion.Euler(0f, Range(random, 0f, 360f), 0f) * Vector3.forward;

        float variationStrength = settings.variation != null ? Mathf.Max(0f, settings.variation.globalVariationStrength) : 1f;

        return new TreeGenerationVariant
        {
            heightScale = Mathf.Max(0.01f, Range(random, settings.heightScaleRange.x, settings.heightScaleRange.y)),
            radiusScale = Mathf.Max(0.01f, Range(random, settings.radiusScaleRange.x, settings.radiusScaleRange.y)),
            widthScale = Mathf.Max(0.01f, Range(random, settings.widthScaleRange.x, settings.widthScaleRange.y)),
            curvatureScale = Mathf.Lerp(1f, Range(random, 0.75f, 1.35f), variationStrength),
            asymmetryDirection = asymmetry.normalized,
            trunkColor = VaryColor(settings.trunkColor, settings.trunkColorVariation, random),
            rootColor = VaryColor(settings.rootColor, settings.trunkColorVariation, random),
            leafColor = VaryColor(settings.leafColor, settings.leafColorVariation, random),
            rootTransform = Matrix4x4.Rotate(rotation)
        };
    }

    private static TreeLODLevelSettings GetLOD(TreeSettings settings, int index)
    {
        if (settings.lod == null || settings.lod.levels == null || settings.lod.levels.Length == 0)
            return new TreeLODSettings().levels[0];

        return settings.lod.levels[Mathf.Clamp(index, 0, settings.lod.levels.Length - 1)] ?? new TreeLODLevelSettings();
    }

    private static TreeSettings ResolveSettings(TreeSettings settings)
    {
        return settings != null ? settings : GetRuntimeDefaultSettings();
    }

    private static TreeSettings CreateGenerationSettings(TreeSettings source, out bool destroyGenerationSettings)
    {
        destroyGenerationSettings = false;
        if (!HasMissingStructuralSettings(source))
            return source;

        TreeSettings preset = TreeSettings.CreateRuntimeDefault(source.style);
        TreeSettings clone = ScriptableObject.CreateInstance<TreeSettings>();
        clone.hideFlags = HideFlags.HideAndDontSave;

        clone.style = source.style;
        clone.pineLeafShape = source.pineLeafShape;
        clone.heightScaleRange = source.heightScaleRange;
        clone.radiusScaleRange = source.radiusScaleRange;
        clone.widthScaleRange = source.widthScaleRange == Vector2.zero ? preset.widthScaleRange : source.widthScaleRange;
        clone.maxTiltDegrees = source.maxTiltDegrees;
        clone.trunkHeight = source.trunkHeight;
        clone.trunkBottomRadius = source.trunkBottomRadius;
        clone.trunkTopRadius = source.trunkTopRadius;
        clone.trunkSegments = source.trunkSegments;
        clone.pineLayerCountRange = source.pineLayerCountRange;
        clone.pineBaseRadius = source.pineBaseRadius;
        clone.pineLayerHeight = source.pineLayerHeight;
        clone.pineRadiusFalloff = source.pineRadiusFalloff;
        clone.pineVerticalSpacing = source.pineVerticalSpacing;
        clone.pineLeafStartHeightRatio = source.pineLeafStartHeightRatio;
        clone.pineLeafSegments = source.pineLeafSegments;
        clone.blockyClusterCount = source.blockyClusterCount;
        clone.blockyClusterSizeRange = source.blockyClusterSizeRange;
        clone.blockyClusterRadius = source.blockyClusterRadius;
        clone.blockyVerticalSpread = source.blockyVerticalSpread;
        clone.trunk = source.trunk ?? preset.trunk;
        clone.branches = source.branches ?? preset.branches;
        clone.roots = source.roots ?? preset.roots;
        clone.foliage = source.foliage ?? preset.foliage;
        clone.detailProfile = source.detailProfile;
        clone.geometryDetail = source.geometryDetail ?? preset.geometryDetail;
        clone.shading = source.shading ?? preset.shading;
        clone.generation = source.generation ?? preset.generation;
        clone.lod = source.lod ?? preset.lod;
        clone.variation = source.variation ?? preset.variation;
        clone.trunkColor = source.trunkColor;
        clone.rootColor = source.rootColor == default ? preset.rootColor : source.rootColor;
        clone.leafColor = source.leafColor;
        clone.trunkColorVariation = source.trunkColorVariation;
        clone.leafColorVariation = source.leafColorVariation;

        if (clone.lod.levels == null || clone.lod.levels.Length == 0)
            clone.lod = preset.lod;

        DestroyGenerationSettings(preset, true);
        destroyGenerationSettings = true;
        return clone;
    }

    private static bool HasMissingStructuralSettings(TreeSettings settings)
    {
        return settings.trunk == null
            || settings.branches == null
            || settings.roots == null
            || settings.foliage == null
            || settings.geometryDetail == null
            || settings.shading == null
            || settings.generation == null
            || settings.lod == null
            || settings.lod.levels == null
            || settings.lod.levels.Length == 0
            || settings.variation == null;
    }

    private static void WarnIfRuntimeGenerationDisabled(TreeSettings settings)
    {
        if (!Application.isPlaying || settings == null || settings.generation == null)
            return;

        if (settings.generation.generateInEditorOnly && !settings.generation.allowRuntimeGeneration)
            Debug.LogWarning("Tree mesh generation is configured for editor-only use. Generate and cache tree variations before entering Play mode for production content.");
    }

    private static void DestroyGenerationSettings(TreeSettings settings, bool shouldDestroy)
    {
        if (!shouldDestroy || settings == null)
            return;

        if (Application.isPlaying)
            UnityEngine.Object.Destroy(settings);
        else
            UnityEngine.Object.DestroyImmediate(settings);
    }

    private static TreeSettings GetRuntimeDefaultSettings()
    {
        if (runtimeDefaultSettings == null)
            runtimeDefaultSettings = TreeSettings.CreateRuntimeDefault();

        return runtimeDefaultSettings;
    }

    private static int SafeSeed(int seed)
    {
        return seed == int.MinValue ? 1 : seed;
    }

    private static Color VaryColor(Color color, float amount, Random random)
    {
        if (amount <= 0f)
            return color;

        Color.RGBToHSV(color, out float h, out float s, out float v);
        h = Mathf.Repeat(h + Range(random, -amount * 0.08f, amount * 0.08f), 1f);
        s = Mathf.Clamp01(s + Range(random, -amount, amount));
        v = Mathf.Clamp01(v + Range(random, -amount, amount));
        Color varied = Color.HSVToRGB(h, s, v);
        varied.a = color.a;
        return varied;
    }

    private static float Range(Random random, float min, float max)
    {
        if (max < min)
            (min, max) = (max, min);

        return Mathf.Lerp(min, max, (float)random.NextDouble());
    }
}
