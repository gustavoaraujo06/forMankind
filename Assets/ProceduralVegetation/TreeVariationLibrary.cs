using System.Collections.Generic;
using UnityEngine;

public sealed class TreeVariationLibrary
{
    private readonly Dictionary<TreeStyle, List<TreeVariation>> variationsByStyle = new Dictionary<TreeStyle, List<TreeVariation>>();
    private readonly List<Mesh> generatedMeshes = new List<Mesh>();

    public void Generate(VegetationRuleSet[] rules, int seed, Material defaultMaterial)
    {
        Clear();

        if (rules == null)
            return;

        for (int ruleIndex = 0; ruleIndex < rules.Length; ruleIndex++)
        {
            VegetationRuleSet rule = rules[ruleIndex];
            if (rule == null)
                continue;

            if (!variationsByStyle.TryGetValue(rule.style, out List<TreeVariation> variations))
            {
                variations = new List<TreeVariation>();
                variationsByStyle.Add(rule.style, variations);
            }

            int variationCount = Mathf.Max(1, rule.variationCount);
            for (int variationIndex = 0; variationIndex < variationCount; variationIndex++)
            {
                int variationSeed = VegetationHash.Combine(seed, ruleIndex, variationIndex, 9137);
                TreeSettings generationSettings = CreateRuntimeGenerationSettings(rule.treeSettings, rule.style);
                Mesh[] lodMeshes;

                try
                {
                    lodMeshes = ProceduralTreeGenerator.GenerateLODMeshes(generationSettings, variationSeed);
                }
                finally
                {
                    DestroyGeneratedObject(generationSettings);
                }

                RegisterMeshes(lodMeshes);

                Bounds bounds = CalculateBounds(lodMeshes);
                variations.Add(new TreeVariation
                {
                    Style = rule.style,
                    Seed = variationSeed,
                    LodMeshes = lodMeshes,
                    Material = defaultMaterial,
                    Bounds = bounds,
                    Height = bounds.size.y,
                    Radius = Mathf.Max(bounds.extents.x, bounds.extents.z)
                });
            }
        }
    }

    private TreeSettings CreateRuntimeGenerationSettings(TreeSettings sourceSettings, TreeStyle fallbackStyle)
    {
        TreeSettings generationSettings = sourceSettings != null
            ? Object.Instantiate(sourceSettings)
            : TreeSettings.CreateRuntimeDefault(fallbackStyle);

        generationSettings.hideFlags = HideFlags.HideAndDontSave;

        if (generationSettings.generation == null)
            generationSettings.generation = new TreeGenerationSettings();

        generationSettings.generation.generateInEditorOnly = false;
        generationSettings.generation.allowRuntimeGeneration = true;
        return generationSettings;
    }

    public TreeVariation GetVariation(TreeStyle style, int index)
    {
        if (!variationsByStyle.TryGetValue(style, out List<TreeVariation> variations) || variations.Count == 0)
            return null;

        index = Mathf.Abs(index) % variations.Count;
        return variations[index];
    }

    public void Clear()
    {
        variationsByStyle.Clear();

        for (int i = 0; i < generatedMeshes.Count; i++)
            DestroyGeneratedObject(generatedMeshes[i]);

        generatedMeshes.Clear();
    }

    private void RegisterMeshes(Mesh[] meshes)
    {
        if (meshes == null)
            return;

        for (int i = 0; i < meshes.Length; i++)
        {
            if (meshes[i] != null)
                generatedMeshes.Add(meshes[i]);
        }
    }

    private Bounds CalculateBounds(Mesh[] meshes)
    {
        bool hasBounds = false;
        Bounds bounds = default;

        if (meshes == null)
            return bounds;

        for (int i = 0; i < meshes.Length; i++)
        {
            if (meshes[i] == null)
                continue;

            if (!hasBounds)
            {
                bounds = meshes[i].bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(meshes[i].bounds);
            }
        }

        return bounds;
    }

    private void DestroyGeneratedObject(Object target)
    {
        if (target == null)
            return;

        if (Application.isPlaying)
            Object.Destroy(target);
        else
            Object.DestroyImmediate(target);
    }
}
