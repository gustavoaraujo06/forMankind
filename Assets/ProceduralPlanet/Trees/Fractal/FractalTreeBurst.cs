using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

[StructLayout(LayoutKind.Sequential)]
public struct FractalRulesetBurst
{
    public float trunkLength;
    public float trunkRadius;
    public float trunkTipRadiusScale;

    public float2 lengthDecay;
    public float2 radiusDecay;
    public float2 branchAngleDeg;
    public float2 azimuthJitterDeg;
    public float2 childStartRange;
    public int2 childrenAtDepth0;
    public int2 childrenAtDepthN;

    public float radialOutTropism;
    public float gravityDroop;
    public float curvature;
    public float twist;
    public float noiseAmplitude;

    public float terminalRadius;
    public float terminalLength;
    public float radiusConservation;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalBarkSettingsBurst
{
    public int trunkRadialSegments;
    public int branchRadialSegments;
    public int minSamplesPerBranch;
    public float samplesPerMeter;
    public float uvMetersPerTile;
    public byte resetVPerBranch;
    public float branchCollarLength;
    public float branchCollarRadiusScale;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalLeafClusterBurst
{
    public float2 scaleRange;
    public float2 radiusRange;
    public int2 cardsPerTerminal;
    public float cardSize;
    public float sphericalNormalStrength;
    public float radialUpWeight;
    public float forwardWeight;
    public float terminalOffset;
    public float3 axisScale;
    public float edgeFadeStrength;
    public float4 interiorTint;
    public float interiorTintStrength;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalPineShellBurst
{
    public float startHeightNormalized;
    public int radialSegments;
    public float needleLength;
    public float needleRadiusScale;
    public float uvMetersPerTile;
    public float trunkCoverage;
    public float branchCoverage;
    public float silhouetteNoise;
    public float normalOutwardBias;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalFoliageBurst
{
    public FractalTreeFoliageMode mode;
    public FractalLeafClusterBurst clusters;
    public FractalPineShellBurst pineShell;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalSympodialBurst
{
    public int successorCount;
    public float dominanceRatio;
    public float2 forkAngleDeg;
    public float verticalReorientation;
    public byte coplanar;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalWhorledBurst
{
    public float whorlSpacingNormalized;
    public int branchesPerWhorl;
    public float2 whorlAngleDeg;
    public float2 azimuthJitterDeg;
    public float perWhorlAzimuthOffset;
    public float startHeightNormalized;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalMultiStemBurst
{
    public int stemCount;
    public float2 stemSpreadDeg;
    public float stemBaseRadiusFraction;
    public float baseClumpRadius;
    public float perStemLengthJitter;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalColumnarBurst
{
    public float narrowAngleDeg;
    public float2 lengthDecay;
    public float2 radiusDecay;
    public float verticalBias;
    public int2 childrenPerLevel;
    public float2 childStartRange;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalPalmateBurst
{
    public float crownRadius;
    public int frondCount;
    public float2 frondLength;
    public float frondPitchDeg;
    public float frondDroop;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalDepthBandBurst
{
    public int fromDepth;
    public int toDepth;
    public FractalBranchingStrategy strategy;
    public FractalSympodialBurst sympodial;
    public FractalWhorledBurst whorled;
    public FractalMultiStemBurst multiStem;
    public FractalColumnarBurst columnar;
    public FractalPalmateBurst palmate;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalWeepingBurst
{
    public byte enabled;
    public float archThreshold;
    public float droopStrength;
    public float archCurvature;
    public int minDepth;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalReiterationBurst
{
    public byte enabled;
    public float probabilityPerBranch;
    public int miniTreeDepth;
    public float miniTreeScale;
    public int minDepth;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalApicalGradientBurst
{
    public byte enabled;
    public float tipWeakening;
    public float baseStrengthening;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalCrownEnvelopeBurst
{
    public FractalCrownEnvelopeShape shape;
    public float pullStrength;
    public float targetHeight;
    public float targetRadius;
    public float verticalCenter;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalPhyllotaxisBurst
{
    public FractalPhyllotaxis mode;
    public int kForWhorled;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalLodBurst
{
    public float lod0Quality;
    public float lod1Quality;
    public float lod2Quality;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalBudgetBurst
{
    public int maxSegments;
    public int maxNodes;
    public int maxMeshVertices;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalTreeBurstProfile
{
    public uint baseSeed;
    public int variantCount;
    public int seedOffset;
    public int maxDepth;

    public FractalRulesetBurst ruleset;
    public FractalBarkSettingsBurst bark;
    public FractalFoliageBurst foliage;
    public FractalLodBurst lod;
    public FractalBudgetBurst budget;

    public FractalWeepingBurst weeping;
    public FractalReiterationBurst reiteration;
    public FractalApicalGradientBurst apicalGradient;
    public FractalCrownEnvelopeBurst crownEnvelope;
    public FractalPhyllotaxisBurst phyllotaxis;

    public int bandCount;
    public int leafMeshVertexCount;
    public int leafMeshIndexCount;
    public byte hasLeafMesh;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalTreeNodeBurst
{
    public float3 position;
    public float3 tangent;
    public float radius;
    public float arclength;
    public float normalizedHeight;
    public int parentIndex;
    public int depth;
    public int segmentIndex;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalTreeSegmentBurst
{
    public int firstNodeIndex;
    public int nodeCount;
    public int parentSegmentIndex;
    public int depth;
    public uint seed;
    public float length;
    public byte hasChildren;
    public int firstRingIndex;
    public int ringCount;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalBranchRingBurst
{
    public float3 center;
    public float3 tangent;
    public float3 normal;
    public float3 binormal;
    public float radius;
    public float arclength;
    public float normalizedHeight;
    public int segmentIndex;
    public int depth;
    public int ringIndexInSegment;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalTerminalNodeBurst
{
    public float3 position;
    public float3 tangent;
    public float3 normal;
    public float radius;
    public float scale;
    public int segmentIndex;
}

[StructLayout(LayoutKind.Sequential)]
public struct PendingBranchBurst
{
    public float3 start;
    public float3 direction;
    public float length;
    public float startRadius;
    public float endRadius;
    public float startArclength;
    public int depth;
    public int parentNodeIndex;
    public int parentSegmentIndex;
    public uint seed;
}

[StructLayout(LayoutKind.Sequential)]
public struct FractalTreeGenerationContextBurst
{
    public uint seed;
    public float3 rootPosition;
    public float3 growthUp;
    public float3 radialOrigin;
    public int lodIndex;

    public static FractalTreeGenerationContextBurst FromManaged(in FractalTreeGenerationContext ctx)
    {
        return new FractalTreeGenerationContextBurst
        {
            seed = ctx.Seed,
            rootPosition = ctx.RootPosition,
            growthUp = ctx.GrowthUp,
            radialOrigin = ctx.RadialOrigin,
            lodIndex = math.max(0, ctx.LodIndex)
        };
    }
}

public sealed class FractalTreeBurstProfileHandle : IDisposable
{
    public FractalTreeBurstProfile Data;
    public NativeArray<FractalDepthBandBurst> Bands;
    public NativeArray<float3> LeafMeshPositions;
    public NativeArray<float3> LeafMeshNormals;
    public NativeArray<float2> LeafMeshUVs;
    public NativeArray<float4> LeafMeshColors;
    public NativeArray<int> LeafMeshTriangles;
    public float3 LeafMeshCenter;
    public float3 LeafMeshFaceNormal;

    private bool _disposed;

    public bool HasLeafMesh => Data.hasLeafMesh != 0
                               && LeafMeshPositions.IsCreated
                               && LeafMeshTriangles.IsCreated;

    public static FractalTreeBurstProfileHandle Flatten(FractalTreeProfile profile, int baseSeed, Allocator allocator)
    {
        if (profile == null)
            return null;

        FractalTreeRuleset rules = profile.fractal ?? new FractalTreeRuleset();
        FractalBarkMeshSettings bark = profile.bark ?? new FractalBarkMeshSettings();
        FractalFoliageSettings foliage = profile.foliage ?? new FractalFoliageSettings();
        FractalLeafClusterSettings clusters = foliage.clusters ?? new FractalLeafClusterSettings();
        FractalPineShellSettings pineShell = foliage.pineShell ?? new FractalPineShellSettings();
        FractalBranchingArchitecture architecture = profile.architecture ?? new FractalBranchingArchitecture();
        FractalTreeLodSettings lod = profile.lod ?? new FractalTreeLodSettings();
        FractalGenerationBudgetSettings budget = profile.budget ?? new FractalGenerationBudgetSettings();

        FractalTreeBurstProfileHandle handle = new FractalTreeBurstProfileHandle();

        FractalTreeBurstProfile data = default;
        data.baseSeed = (uint)baseSeed;
        data.variantCount = math.max(1, profile.variantCount);
        data.seedOffset = profile.seedOffset;
        data.maxDepth = math.max(0, profile.maxDepth);

        data.ruleset = FlattenRuleset(rules);
        data.bark = FlattenBark(bark);
        data.foliage = FlattenFoliage(foliage, clusters, pineShell);
        data.lod = new FractalLodBurst
        {
            lod0Quality = lod.lod0Quality,
            lod1Quality = lod.lod1Quality,
            lod2Quality = lod.lod2Quality
        };
        data.budget = new FractalBudgetBurst
        {
            maxSegments = budget.maxSegments,
            maxNodes = budget.maxNodes,
            maxMeshVertices = budget.maxMeshVertices
        };

        data.weeping = FlattenWeeping(architecture.weeping);
        data.reiteration = FlattenReiteration(architecture.reiteration);
        data.apicalGradient = FlattenApical(architecture.apicalGradient);
        data.crownEnvelope = FlattenCrownEnvelope(architecture.crownEnvelope);
        data.phyllotaxis = FlattenPhyllotaxis(architecture.phyllotaxis);

        handle.Bands = FlattenBands(architecture.bands, allocator);
        data.bandCount = handle.Bands.Length;

        bool leafReady = TryFlattenLeafMesh(profile.leafMesh, allocator,
            out handle.LeafMeshPositions,
            out handle.LeafMeshNormals,
            out handle.LeafMeshUVs,
            out handle.LeafMeshColors,
            out handle.LeafMeshTriangles);

        if (leafReady && profile.leafMesh != null)
        {
            handle.LeafMeshCenter = profile.leafMesh.bounds.center;
            handle.LeafMeshFaceNormal = ComputeLeafFaceNormal(handle.LeafMeshPositions, handle.LeafMeshTriangles, handle.LeafMeshNormals);
        }
        else
        {
            handle.LeafMeshCenter = float3.zero;
            handle.LeafMeshFaceNormal = new float3(0f, 0f, 1f);
        }

        data.hasLeafMesh = (byte)(leafReady ? 1 : 0);
        data.leafMeshVertexCount = leafReady ? handle.LeafMeshPositions.Length : 0;
        data.leafMeshIndexCount = leafReady ? handle.LeafMeshTriangles.Length : 0;

        handle.Data = data;
        return handle;
    }

    private static FractalRulesetBurst FlattenRuleset(FractalTreeRuleset r)
    {
        return new FractalRulesetBurst
        {
            trunkLength = r.trunkLength,
            trunkRadius = r.trunkRadius,
            trunkTipRadiusScale = r.trunkTipRadiusScale,
            lengthDecay = r.lengthDecay,
            radiusDecay = r.radiusDecay,
            branchAngleDeg = r.branchAngleDegrees,
            azimuthJitterDeg = r.azimuthJitterDegrees,
            childStartRange = r.childStartRange,
            childrenAtDepth0 = new int2(r.childrenAtDepth0.x, r.childrenAtDepth0.y),
            childrenAtDepthN = new int2(r.childrenAtDepthN.x, r.childrenAtDepthN.y),
            radialOutTropism = r.radialOutTropism,
            gravityDroop = r.gravityDroop,
            curvature = r.curvature,
            twist = r.twist,
            noiseAmplitude = r.noiseAmplitude,
            terminalRadius = r.terminalRadius,
            terminalLength = r.terminalLength,
            radiusConservation = r.radiusConservation
        };
    }

    private static FractalBarkSettingsBurst FlattenBark(FractalBarkMeshSettings b)
    {
        return new FractalBarkSettingsBurst
        {
            trunkRadialSegments = b.trunkRadialSegments,
            branchRadialSegments = b.branchRadialSegments,
            minSamplesPerBranch = b.minSamplesPerBranch,
            samplesPerMeter = b.samplesPerMeter,
            uvMetersPerTile = b.uvMetersPerTile,
            resetVPerBranch = (byte)(b.resetVPerBranch ? 1 : 0),
            branchCollarLength = b.branchCollarLength,
            branchCollarRadiusScale = b.branchCollarRadiusScale
        };
    }

    private static FractalFoliageBurst FlattenFoliage(
        FractalFoliageSettings f,
        FractalLeafClusterSettings c,
        FractalPineShellSettings p)
    {
        return new FractalFoliageBurst
        {
            mode = f.mode,
            clusters = new FractalLeafClusterBurst
            {
                scaleRange = c.scaleRange,
                radiusRange = c.radiusRange,
                cardsPerTerminal = new int2(c.cardsPerTerminal.x, c.cardsPerTerminal.y),
                cardSize = c.cardSize,
                sphericalNormalStrength = c.sphericalNormalStrength,
                radialUpWeight = c.radialUpWeight,
                forwardWeight = c.forwardWeight,
                terminalOffset = c.terminalOffset,
                axisScale = c.axisScale,
                edgeFadeStrength = c.edgeFadeStrength,
                interiorTint = new float4(c.interiorTint.r, c.interiorTint.g, c.interiorTint.b, c.interiorTint.a),
                interiorTintStrength = c.interiorTintStrength
            },
            pineShell = new FractalPineShellBurst
            {
                startHeightNormalized = p.startHeightNormalized,
                radialSegments = p.radialSegments,
                needleLength = p.needleLength,
                needleRadiusScale = p.needleRadiusScale,
                uvMetersPerTile = p.uvMetersPerTile,
                trunkCoverage = p.trunkCoverage,
                branchCoverage = p.branchCoverage,
                silhouetteNoise = p.silhouetteNoise,
                normalOutwardBias = p.normalOutwardBias
            }
        };
    }

    private static FractalWeepingBurst FlattenWeeping(FractalWeepingModifier w)
    {
        if (w == null) return default;
        return new FractalWeepingBurst
        {
            enabled = (byte)(w.enabled ? 1 : 0),
            archThreshold = w.archThreshold,
            droopStrength = w.droopStrength,
            archCurvature = w.archCurvature,
            minDepth = w.minDepth
        };
    }

    private static FractalReiterationBurst FlattenReiteration(FractalReiterationModifier r)
    {
        if (r == null) return default;
        return new FractalReiterationBurst
        {
            enabled = (byte)(r.enabled ? 1 : 0),
            probabilityPerBranch = r.probabilityPerBranch,
            miniTreeDepth = r.miniTreeDepth,
            miniTreeScale = r.miniTreeScale,
            minDepth = r.minDepth
        };
    }

    private static FractalApicalGradientBurst FlattenApical(FractalApicalGradientModifier a)
    {
        if (a == null) return default;
        return new FractalApicalGradientBurst
        {
            enabled = (byte)(a.enabled ? 1 : 0),
            tipWeakening = a.tipWeakening,
            baseStrengthening = a.baseStrengthening
        };
    }

    private static FractalCrownEnvelopeBurst FlattenCrownEnvelope(FractalCrownEnvelopeSettings c)
    {
        if (c == null) return default;
        return new FractalCrownEnvelopeBurst
        {
            shape = c.shape,
            pullStrength = c.pullStrength,
            targetHeight = c.targetHeight,
            targetRadius = c.targetRadius,
            verticalCenter = c.verticalCenter
        };
    }

    private static FractalPhyllotaxisBurst FlattenPhyllotaxis(FractalPhyllotaxisSettings p)
    {
        if (p == null) return default;
        return new FractalPhyllotaxisBurst
        {
            mode = p.mode,
            kForWhorled = p.kForWhorled
        };
    }

    private static NativeArray<FractalDepthBandBurst> FlattenBands(
        System.Collections.Generic.List<FractalDepthBand> bands,
        Allocator allocator)
    {
        int count = bands?.Count ?? 0;
        NativeArray<FractalDepthBandBurst> result = new NativeArray<FractalDepthBandBurst>(count, allocator, NativeArrayOptions.UninitializedMemory);
        for (int i = 0; i < count; i++)
        {
            FractalDepthBand band = bands[i] ?? new FractalDepthBand();
            FractalSympodialSettings s = band.sympodial ?? new FractalSympodialSettings();
            FractalWhorledSettings w = band.whorled ?? new FractalWhorledSettings();
            FractalMultiStemSettings m = band.multiStem ?? new FractalMultiStemSettings();
            FractalColumnarSettings col = band.columnar ?? new FractalColumnarSettings();
            FractalPalmateSettings palm = band.palmate ?? new FractalPalmateSettings();

            result[i] = new FractalDepthBandBurst
            {
                fromDepth = band.fromDepth,
                toDepth = band.toDepth,
                strategy = band.strategy,
                sympodial = new FractalSympodialBurst
                {
                    successorCount = s.successorCount,
                    dominanceRatio = s.dominanceRatio,
                    forkAngleDeg = s.forkAngleDegrees,
                    verticalReorientation = s.verticalReorientation,
                    coplanar = (byte)(s.coplanar ? 1 : 0)
                },
                whorled = new FractalWhorledBurst
                {
                    whorlSpacingNormalized = w.whorlSpacingNormalized,
                    branchesPerWhorl = w.branchesPerWhorl,
                    whorlAngleDeg = w.whorlAngleDegrees,
                    azimuthJitterDeg = w.azimuthJitterDegrees,
                    perWhorlAzimuthOffset = w.perWhorlAzimuthOffset,
                    startHeightNormalized = w.startHeightNormalized
                },
                multiStem = new FractalMultiStemBurst
                {
                    stemCount = m.stemCount,
                    stemSpreadDeg = m.stemSpreadDegrees,
                    stemBaseRadiusFraction = m.stemBaseRadiusFraction,
                    baseClumpRadius = m.baseClumpRadius,
                    perStemLengthJitter = m.perStemLengthJitter
                },
                columnar = new FractalColumnarBurst
                {
                    narrowAngleDeg = col.narrowAngleDegrees,
                    lengthDecay = col.lengthDecay,
                    radiusDecay = col.radiusDecay,
                    verticalBias = col.verticalBias,
                    childrenPerLevel = new int2(col.childrenPerLevel.x, col.childrenPerLevel.y),
                    childStartRange = col.childStartRange
                },
                palmate = new FractalPalmateBurst
                {
                    crownRadius = palm.crownRadius,
                    frondCount = palm.frondCount,
                    frondLength = palm.frondLength,
                    frondPitchDeg = palm.frondPitchDegrees,
                    frondDroop = palm.frondDroop
                }
            };
        }
        return result;
    }

    private static float3 ComputeLeafFaceNormal(NativeArray<float3> positions, NativeArray<int> triangles, NativeArray<float3> normals)
    {
        for (int i = 0; i + 2 < triangles.Length; i += 3)
        {
            int a = triangles[i];
            int b = triangles[i + 1];
            int c = triangles[i + 2];
            if (a < 0 || a >= positions.Length || b < 0 || b >= positions.Length || c < 0 || c >= positions.Length)
                continue;
            float3 cross = math.cross(positions[b] - positions[a], positions[c] - positions[a]);
            if (math.lengthsq(cross) > 1e-8f)
                return math.normalize(cross);
        }
        if (normals.IsCreated && normals.Length > 0)
        {
            float3 sum = float3.zero;
            for (int i = 0; i < normals.Length; i++)
                sum += normals[i];
            if (math.lengthsq(sum) > 1e-8f)
                return math.normalize(sum);
        }
        return new float3(0f, 0f, 1f);
    }

    private static bool TryFlattenLeafMesh(
        Mesh mesh,
        Allocator allocator,
        out NativeArray<float3> positions,
        out NativeArray<float3> normals,
        out NativeArray<float2> uvs,
        out NativeArray<float4> colors,
        out NativeArray<int> triangles)
    {
        positions = default;
        normals = default;
        uvs = default;
        colors = default;
        triangles = default;

        if (mesh == null || mesh.vertexCount == 0)
            return false;

        Mesh.MeshDataArray dataArray = Mesh.AcquireReadOnlyMeshData(mesh);
        try
        {
            Mesh.MeshData data = dataArray[0];

            int vertexCount = data.vertexCount;
            positions = new NativeArray<float3>(vertexCount, allocator, NativeArrayOptions.UninitializedMemory);
            normals = new NativeArray<float3>(vertexCount, allocator, NativeArrayOptions.UninitializedMemory);
            uvs = new NativeArray<float2>(vertexCount, allocator, NativeArrayOptions.UninitializedMemory);
            colors = new NativeArray<float4>(vertexCount, allocator, NativeArrayOptions.UninitializedMemory);

            using (var posBuffer = new NativeArray<Vector3>(vertexCount, Allocator.Temp))
            {
                data.GetVertices(posBuffer);
                for (int i = 0; i < vertexCount; i++)
                    positions[i] = posBuffer[i];
            }

            if (data.HasVertexAttribute(VertexAttribute.Normal))
            {
                using (var nrmBuffer = new NativeArray<Vector3>(vertexCount, Allocator.Temp))
                {
                    data.GetNormals(nrmBuffer);
                    for (int i = 0; i < vertexCount; i++)
                        normals[i] = nrmBuffer[i];
                }
            }
            else
            {
                for (int i = 0; i < vertexCount; i++)
                    normals[i] = new float3(0f, 0f, 1f);
            }

            if (data.HasVertexAttribute(VertexAttribute.TexCoord0))
            {
                using (var uvBuffer = new NativeArray<Vector2>(vertexCount, Allocator.Temp))
                {
                    data.GetUVs(0, uvBuffer);
                    for (int i = 0; i < vertexCount; i++)
                        uvs[i] = uvBuffer[i];
                }
            }
            else
            {
                for (int i = 0; i < vertexCount; i++)
                    uvs[i] = new float2(0f, 0f);
            }

            Color[] meshColors = null;
            try
            {
                meshColors = mesh.colors;
            }
            catch (UnityException)
            {
                meshColors = null;
            }

            if (meshColors != null && meshColors.Length == vertexCount)
            {
                for (int i = 0; i < vertexCount; i++)
                {
                    Color color = meshColors[i];
                    colors[i] = new float4(color.r, color.g, color.b, color.a);
                }
            }
            else
            {
                for (int i = 0; i < vertexCount; i++)
                    colors[i] = new float4(1f, 1f, 1f, 1f);
            }

            int totalIndices = 0;
            for (int s = 0; s < data.subMeshCount; s++)
                totalIndices += (int)data.GetSubMesh(s).indexCount;

            triangles = new NativeArray<int>(totalIndices, allocator, NativeArrayOptions.UninitializedMemory);
            int writeOffset = 0;
            for (int s = 0; s < data.subMeshCount; s++)
            {
                SubMeshDescriptor sub = data.GetSubMesh(s);
                int count = (int)sub.indexCount;
                if (count == 0)
                    continue;

                using (var subIndices = new NativeArray<int>(count, Allocator.Temp))
                {
                    data.GetIndices(subIndices, s);
                    NativeArray<int>.Copy(subIndices, 0, triangles, writeOffset, count);
                }
                writeOffset += count;
            }

            return true;
        }
        catch (Exception)
        {
            if (positions.IsCreated) positions.Dispose();
            if (normals.IsCreated) normals.Dispose();
            if (uvs.IsCreated) uvs.Dispose();
            if (colors.IsCreated) colors.Dispose();
            if (triangles.IsCreated) triangles.Dispose();
            positions = default;
            normals = default;
            uvs = default;
            colors = default;
            triangles = default;
            return false;
        }
        finally
        {
            dataArray.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        if (Bands.IsCreated) Bands.Dispose();
        if (LeafMeshPositions.IsCreated) LeafMeshPositions.Dispose();
        if (LeafMeshNormals.IsCreated) LeafMeshNormals.Dispose();
        if (LeafMeshUVs.IsCreated) LeafMeshUVs.Dispose();
        if (LeafMeshColors.IsCreated) LeafMeshColors.Dispose();
        if (LeafMeshTriangles.IsCreated) LeafMeshTriangles.Dispose();
    }
}
