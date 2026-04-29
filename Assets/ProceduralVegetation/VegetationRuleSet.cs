using UnityEngine;

[CreateAssetMenu(menuName = "ForMankind/Procedural Vegetation/Vegetation Rule Set")]
public sealed class VegetationRuleSet : ScriptableObject
{
    [Header("Species")]
    public TreeStyle style = TreeStyle.Pine;
    public TreeSettings treeSettings;
    [Range(1, 12)] public int variationCount = 5;

    [Header("Biome")]
    public int[] allowedBiomeIds = { VegetationBiomeIds.WetPlains, VegetationBiomeIds.Plateau };

    [Header("Terrain")]
    public float minElevation = 0.5f;
    public float maxElevation = 500f;
    [Range(0f, 80f)] public float maxSlopeAngle = 28f;
    [Range(0f, 1f)] public float maxSlope01 = 0.45f;

    [Header("Climate")]
    [Range(0f, 1f)] public float minMoisture01 = 0.35f;
    [Range(0f, 1f)] public float maxMoisture01 = 1f;
    [Range(0f, 1f)] public float minTemperature01 = 0.2f;
    [Range(0f, 1f)] public float maxTemperature01 = 1f;

    [Header("Distribution")]
    [Range(0f, 1f)] public float density = 0.65f;
    [Min(0f)] public float minSpacing = 14f;

    [Header("Instance Variation")]
    [Min(0.01f)] public float minScale = 0.85f;
    [Min(0.01f)] public float maxScale = 1.2f;

    public bool AllowsBiome(int biomeId)
    {
        if (allowedBiomeIds == null || allowedBiomeIds.Length == 0)
            return true;

        for (int i = 0; i < allowedBiomeIds.Length; i++)
        {
            if (allowedBiomeIds[i] == biomeId)
                return true;
        }

        return false;
    }
}

public static class VegetationBiomeIds
{
    public const int Ocean = 0;
    public const int Beach = 1;
    public const int WetPlains = 2;
    public const int Plateau = 3;
    public const int Canyon = 4;
    public const int Mountain = 5;
    public const int Snow = 6;
    public const int DryPlains = 7;
}
