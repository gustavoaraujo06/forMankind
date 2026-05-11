using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

public sealed class FractalTreeLibrary : IDisposable
{
    public FractalTreeProfile Profile { get; private set; }
    public FractalTreeAsset[] Variants { get; private set; } = Array.Empty<FractalTreeAsset>();
    public Bounds[] LocalBounds { get; private set; } = Array.Empty<Bounds>();
    public float[] BoundsRadius { get; private set; } = Array.Empty<float>();
    public FractalTreeBurstBakeResult BurstBakeResult { get; private set; }

    public int VariantCount => Variants != null ? Variants.Length : 0;
    public int RenderLodCount => BurstBakeResult != null ? BurstBakeResult.LodCount + 1 : 1;

    public static uint GetVariantSeed(int baseSeed, int profileSeedOffset, int variantIndex)
    {
        return FractalTreeMath.Hash((uint)baseSeed, (uint)profileSeedOffset, (uint)variantIndex, 0xF7AC7A1u);
    }

    public static FractalTreeLibrary Bake(FractalTreeProfile profile, int baseSeed, Vector3 rootPosition, Vector3 radialOrigin, int lodIndex = 0)
    {
        FractalTreeLibrary[] libraries = BakeMany(
            new[] { profile },
            new[] { baseSeed },
            rootPosition,
            radialOrigin,
            lodIndex);
        return libraries != null && libraries.Length > 0 ? libraries[0] : null;
    }

    public static FractalTreeLibrary[] BakeMany(
        IReadOnlyList<FractalTreeProfile> profiles,
        IReadOnlyList<int> baseSeeds,
        Vector3 rootPosition,
        Vector3 radialOrigin,
        int lodIndex = 0)
    {
        if (profiles == null || profiles.Count == 0)
            return Array.Empty<FractalTreeLibrary>();
        if (baseSeeds == null || baseSeeds.Count != profiles.Count)
            throw new ArgumentException("baseSeeds.Count must match profiles.Count");

        int profileCount = profiles.Count;
        FractalTreeBurstProfileHandle[] handles = new FractalTreeBurstProfileHandle[profileCount];
        IReadOnlyList<FractalTreeGenerationContext>[] contextsPerProfile = new IReadOnlyList<FractalTreeGenerationContext>[profileCount];
        FractalTreeLibrary[] libraries = new FractalTreeLibrary[profileCount];

        try
        {
            for (int p = 0; p < profileCount; p++)
            {
                FractalTreeProfile profile = profiles[p];
                if (profile == null || !profile.enabled)
                    continue;

                int variantCount = Mathf.Max(1, profile.variantCount);
                int baseSeed = baseSeeds[p];

                FractalTreeBurstProfileHandle handle = FractalTreeBurstProfileHandle.Flatten(profile, baseSeed, Allocator.TempJob);
                if (handle == null)
                    continue;

                List<FractalTreeGenerationContext> contexts = new List<FractalTreeGenerationContext>(variantCount);
                for (int i = 0; i < variantCount; i++)
                {
                    uint seed = GetVariantSeed(baseSeed, profile.seedOffset, i);
                    contexts.Add(FractalTreeGenerationContext.CreateRadial(seed, rootPosition, radialOrigin, 0));
                }

                handles[p] = handle;
                contextsPerProfile[p] = contexts;
            }

            FractalTreeBurstBakeResult[] burstResults = FractalTreeBurstBaker.BakeMany(handles, contextsPerProfile);

            for (int p = 0; p < profileCount; p++)
            {
                FractalTreeProfile profile = profiles[p];
                FractalTreeBurstBakeResult burstResult = burstResults != null && p < burstResults.Length ? burstResults[p] : null;
                if (profile == null || burstResult == null || burstResult.VariantCount == 0)
                    continue;

                int variantCount = Mathf.Max(1, profile.variantCount);
                FractalTreeLibrary library = new FractalTreeLibrary
                {
                    Profile = profile,
                    Variants = new FractalTreeAsset[variantCount],
                    LocalBounds = new Bounds[variantCount],
                    BoundsRadius = new float[variantCount],
                    BurstBakeResult = burstResult
                };

                int clampedLod = Mathf.Max(0, Mathf.Min(lodIndex, burstResult.LodCount - 1));
                for (int i = 0; i < variantCount; i++)
                {
                    Mesh mesh = burstResult.GetLodMesh(i, clampedLod);
                    FractalTreeAsset asset = mesh != null
                        ? new FractalTreeAsset
                        {
                            Mesh = mesh,
                            Bounds = mesh.bounds,
                            BarkSubmeshIndex = 0,
                            FoliageSubmeshIndex = mesh.subMeshCount >= 2 ? 1 : -1,
                            FoliageMode = profile.foliage != null ? profile.foliage.mode : FractalTreeFoliageMode.None,
                            OwnsMesh = false
                        }
                        : null;
                    if (asset != null && asset.Mesh != null)
                    {
                        RenameBurstMeshes(profile, burstResult, i);
                        library.LocalBounds[i] = asset.Mesh.bounds;
                        library.BoundsRadius[i] = Mathf.Max(0.25f, asset.Mesh.bounds.extents.magnitude);
                    }

                    library.Variants[i] = asset;
                }

                libraries[p] = library;
            }
        }
        finally
        {
            for (int p = 0; p < profileCount; p++)
                handles[p]?.Dispose();
        }

        return libraries;
    }

    public Mesh GetRenderMesh(int variantIndex, int lodIndex)
    {
        variantIndex = NormalizeVariantIndex(variantIndex);
        if (variantIndex < 0)
            return null;

        if (BurstBakeResult == null)
            return Variants[variantIndex]?.Mesh;

        lodIndex = Mathf.Max(0, lodIndex);
        if (lodIndex < BurstBakeResult.LodCount)
            return BurstBakeResult.GetLodMesh(variantIndex, lodIndex);

        return BurstBakeResult.BillboardMeshes[variantIndex];
    }

    public Mesh GetShadowProxyMesh(int variantIndex)
    {
        variantIndex = NormalizeVariantIndex(variantIndex);
        if (variantIndex < 0 || BurstBakeResult == null)
            return null;

        return BurstBakeResult.ShadowProxyMeshes[variantIndex];
    }

    public FractalTreeAsset GetVariant(int index)
    {
        if (Variants == null || Variants.Length == 0)
            return null;

        index = NormalizeVariantIndex(index);
        if (index < 0)
            return null;

        return Variants[index];
    }

    private int NormalizeVariantIndex(int index)
    {
        if (Variants == null || Variants.Length == 0)
            return -1;

        index %= Variants.Length;
        if (index < 0)
            index += Variants.Length;
        return index;
    }

    private static void RenameBurstMeshes(FractalTreeProfile profile, FractalTreeBurstBakeResult burstResult, int variantIndex)
    {
        string displayName = string.IsNullOrWhiteSpace(profile.displayName) ? profile.name : profile.displayName;
        for (int lod = 0; lod < burstResult.LodCount; lod++)
        {
            Mesh lodMesh = burstResult.GetLodMesh(variantIndex, lod);
            if (lodMesh != null)
            {
                lodMesh.name = $"{displayName} Fractal Variant {variantIndex} LOD{lod}";
                lodMesh.hideFlags = HideFlags.DontSave;
            }
        }

        Mesh billboard = burstResult.BillboardMeshes[variantIndex];
        if (billboard != null)
        {
            billboard.name = $"{displayName} Fractal Variant {variantIndex} Billboard";
            billboard.hideFlags = HideFlags.DontSave;
        }

        Mesh shadowProxy = burstResult.ShadowProxyMeshes[variantIndex];
        if (shadowProxy != null)
        {
            shadowProxy.name = $"{displayName} Fractal Variant {variantIndex} Shadow Proxy";
            shadowProxy.hideFlags = HideFlags.DontSave;
        }
    }

    public void Dispose()
    {
        if (Variants != null)
        {
            for (int i = 0; i < Variants.Length; i++)
                Variants[i]?.Dispose();
        }

        BurstBakeResult?.Dispose();
        BurstBakeResult = null;

        Variants = Array.Empty<FractalTreeAsset>();
        LocalBounds = Array.Empty<Bounds>();
        BoundsRadius = Array.Empty<float>();
        Profile = null;
    }
}
