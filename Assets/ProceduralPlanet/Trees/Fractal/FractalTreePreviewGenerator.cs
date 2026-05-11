using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class FractalTreePreviewGenerator : MonoBehaviour
{
    private static readonly int GroundColorProperty = Shader.PropertyToID("_GroundColor");
    private static readonly int LeafColorProperty = Shader.PropertyToID("_LeafColor");
    private static readonly int TrunkColorProperty = Shader.PropertyToID("_TrunkColor");
    private static readonly int ClusterEdgeFadeStrengthProperty = Shader.PropertyToID("_ClusterEdgeFadeStrength");
    private static readonly int ClusterInteriorTintProperty = Shader.PropertyToID("_ClusterInteriorTint");
    private static readonly int ClusterInteriorTintStrengthProperty = Shader.PropertyToID("_ClusterInteriorTintStrength");

    [Header("Profile")]
    public FractalTreeProfile profile;
    public int seed = 12345;
    [Min(0)] public int variantIndex;
    [Min(0)] public int lodIndex;

    [Header("Radial Growth Context")]
    public bool useRadialOutFromOrigin = false;
    public Vector3 radialOrigin = Vector3.zero;

    [Header("Preview")]
    public bool regenerateOnEnable = true;
    public bool regenerateOnValidate = true;
    public Color previewGroundColor = new Color(0.16f, 0.42f, 0.16f, 1f);

    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private MaterialPropertyBlock propertyBlock;
    private FractalTreeAsset generatedAsset;

    private void OnEnable()
    {
        FractalTreeProfile.ProfileValidated += HandleProfileValidated;
        ResolveComponents();

        if (regenerateOnEnable)
            Regenerate();
    }

    private void OnDisable()
    {
        FractalTreeProfile.ProfileValidated -= HandleProfileValidated;
        Clear();
    }

    private void OnValidate()
    {
        seed = Mathf.Max(0, seed);
        variantIndex = Mathf.Max(0, variantIndex);
        lodIndex = Mathf.Max(0, lodIndex);

        if (!regenerateOnValidate || !isActiveAndEnabled)
            return;

        ResolveComponents();
        Regenerate();
    }

    [ContextMenu("Regenerate Fractal Tree")]
    public void Regenerate()
    {
        ResolveComponents();
        Clear();

        if (profile == null || !profile.enabled)
            return;

        uint variantSeed = FractalTreeLibrary.GetVariantSeed(seed, profile.seedOffset, variantIndex);
        Vector3 rootPosition = useRadialOutFromOrigin ? transform.position : Vector3.up;
        Vector3 origin = useRadialOutFromOrigin ? radialOrigin : Vector3.zero;
        FractalTreeGenerationContext context = useRadialOutFromOrigin
            ? FractalTreeGenerationContext.CreateRadial(variantSeed, rootPosition, origin, lodIndex)
            : new FractalTreeGenerationContext
            {
                Seed = variantSeed,
                RootPosition = Vector3.zero,
                GrowthUp = Vector3.up,
                RadialOrigin = Vector3.zero,
                LodIndex = lodIndex
            };

        generatedAsset = FractalTreeGenerator.Generate(profile, context);
        if (generatedAsset == null || generatedAsset.Mesh == null)
            return;

        meshFilter.sharedMesh = generatedAsset.Mesh;
        ApplyMaterials(generatedAsset);
    }

    [ContextMenu("Next Variant")]
    public void NextVariant()
    {
        variantIndex++;
        Regenerate();
    }

    [ContextMenu("Randomize Seed")]
    public void RandomizeSeed()
    {
        seed = Random.Range(1, int.MaxValue);
        Regenerate();
    }

    [ContextMenu("Clear Fractal Tree")]
    public void Clear()
    {
        ResolveComponents();
        if (meshFilter != null)
            meshFilter.sharedMesh = null;

        if (meshRenderer != null)
            meshRenderer.SetPropertyBlock(null);

        generatedAsset?.Dispose();
        generatedAsset = null;
    }

    private void ApplyMaterials(FractalTreeAsset asset)
    {
        if (meshRenderer == null || profile == null)
            return;

        if (asset.HasFoliage && profile.foliageMaterial != null)
        {
            meshRenderer.sharedMaterials = new[] { profile.barkMaterial, profile.foliageMaterial };
            ApplyPreviewPropertyBlock();
            return;
        }

        meshRenderer.sharedMaterial = profile.barkMaterial;
        ApplyPreviewPropertyBlock();
    }

    private void ApplyPreviewPropertyBlock()
    {
        if (meshRenderer == null || profile == null)
            return;

        propertyBlock ??= new MaterialPropertyBlock();
        uint variantSeed = FractalTreeLibrary.GetVariantSeed(seed, profile.seedOffset, variantIndex);
        propertyBlock.Clear();
        propertyBlock.SetColor(GroundColorProperty, previewGroundColor);
        propertyBlock.SetColor(LeafColorProperty, RandomColor(profile.leafColorMin, profile.leafColorMax, variantSeed ^ 0xB5297A4Du));
        propertyBlock.SetColor(TrunkColorProperty, profile.trunkColor);

        FractalLeafClusterSettings clusters = profile.foliage?.clusters;
        if (clusters != null)
        {
            propertyBlock.SetFloat(ClusterEdgeFadeStrengthProperty, clusters.edgeFadeStrength);
            propertyBlock.SetColor(ClusterInteriorTintProperty, clusters.interiorTint);
            propertyBlock.SetFloat(ClusterInteriorTintStrengthProperty, clusters.interiorTintStrength);
        }

        meshRenderer.SetPropertyBlock(propertyBlock);
    }

    private void ResolveComponents()
    {
        if (meshFilter == null)
            meshFilter = GetComponent<MeshFilter>();
        if (meshRenderer == null)
            meshRenderer = GetComponent<MeshRenderer>();
        propertyBlock ??= new MaterialPropertyBlock();
    }

    private void HandleProfileValidated(FractalTreeProfile changedProfile)
    {
        if (changedProfile == profile && regenerateOnValidate && isActiveAndEnabled)
            Regenerate();
    }

    private static Color RandomColor(Color min, Color max, uint seed)
    {
        float t = Hash01(seed);
        return new Color(
            Mathf.Lerp(min.r, max.r, t),
            Mathf.Lerp(min.g, max.g, t),
            Mathf.Lerp(min.b, max.b, t),
            Mathf.Lerp(min.a, max.a, t));
    }

    private static uint Hash(uint value)
    {
        unchecked
        {
            value ^= value >> 16;
            value *= 0x7FEB352Du;
            value ^= value >> 15;
            value *= 0x846CA68Bu;
            value ^= value >> 16;
            return value;
        }
    }

    private static float Hash01(uint value)
    {
        return (Hash(value) & 0x00FFFFFFu) / 16777216f;
    }
}
