using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

public struct FractalTreeBakeStatsBurst
{
    public float3 boundsMin;
    public float3 boundsMax;
    public float boundsRadius;
    public float height;
    public int nodeCount;
    public int segmentCount;
    public int ringCount;
    public int terminalCount;
}

public struct FractalTreeBakeOutputs : IDisposable
{
    public NativeArray<UnsafeList<FractalTreeNodeBurst>> nodesPerVariant;
    public NativeArray<UnsafeList<FractalTreeSegmentBurst>> segmentsPerVariant;
    public NativeArray<UnsafeList<FractalTerminalNodeBurst>> terminalsPerVariant;
    public NativeArray<UnsafeList<FractalBranchRingBurst>> ringsPerVariant;
    public NativeArray<FractalTreeBakeStatsBurst> statsPerVariant;

    private bool _allocated;

    public static FractalTreeBakeOutputs Allocate(in FractalTreeBurstProfile profile, int variantCount, Allocator allocator)
    {
        FractalTreeBakeOutputs outputs = new FractalTreeBakeOutputs
        {
            nodesPerVariant = new NativeArray<UnsafeList<FractalTreeNodeBurst>>(variantCount, allocator, NativeArrayOptions.UninitializedMemory),
            segmentsPerVariant = new NativeArray<UnsafeList<FractalTreeSegmentBurst>>(variantCount, allocator, NativeArrayOptions.UninitializedMemory),
            terminalsPerVariant = new NativeArray<UnsafeList<FractalTerminalNodeBurst>>(variantCount, allocator, NativeArrayOptions.UninitializedMemory),
            ringsPerVariant = new NativeArray<UnsafeList<FractalBranchRingBurst>>(variantCount, allocator, NativeArrayOptions.UninitializedMemory),
            statsPerVariant = new NativeArray<FractalTreeBakeStatsBurst>(variantCount, allocator, NativeArrayOptions.ClearMemory),
            _allocated = true
        };

        int nodeCap = math.max(64, profile.budget.maxNodes);
        int segmentCap = math.max(16, profile.budget.maxSegments);
        int ringCap = math.max(64, profile.budget.maxNodes);
        const int terminalCap = 256;

        for (int i = 0; i < variantCount; i++)
        {
            outputs.nodesPerVariant[i] = new UnsafeList<FractalTreeNodeBurst>(nodeCap, allocator);
            outputs.segmentsPerVariant[i] = new UnsafeList<FractalTreeSegmentBurst>(segmentCap, allocator);
            outputs.terminalsPerVariant[i] = new UnsafeList<FractalTerminalNodeBurst>(terminalCap, allocator);
            outputs.ringsPerVariant[i] = new UnsafeList<FractalBranchRingBurst>(ringCap, allocator);
        }

        return outputs;
    }

    public void Dispose()
    {
        if (!_allocated)
            return;

        if (nodesPerVariant.IsCreated)
        {
            for (int i = 0; i < nodesPerVariant.Length; i++)
            {
                var list = nodesPerVariant[i];
                if (list.IsCreated) list.Dispose();
            }
            nodesPerVariant.Dispose();
        }
        if (segmentsPerVariant.IsCreated)
        {
            for (int i = 0; i < segmentsPerVariant.Length; i++)
            {
                var list = segmentsPerVariant[i];
                if (list.IsCreated) list.Dispose();
            }
            segmentsPerVariant.Dispose();
        }
        if (terminalsPerVariant.IsCreated)
        {
            for (int i = 0; i < terminalsPerVariant.Length; i++)
            {
                var list = terminalsPerVariant[i];
                if (list.IsCreated) list.Dispose();
            }
            terminalsPerVariant.Dispose();
        }
        if (ringsPerVariant.IsCreated)
        {
            for (int i = 0; i < ringsPerVariant.Length; i++)
            {
                var list = ringsPerVariant[i];
                if (list.IsCreated) list.Dispose();
            }
            ringsPerVariant.Dispose();
        }
        if (statsPerVariant.IsCreated)
            statsPerVariant.Dispose();

        _allocated = false;
    }
}

[BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
public struct BuildSkeletonJob : IJobFor
{
    [ReadOnly] public FractalTreeBurstProfile profile;
    [ReadOnly] public NativeArray<FractalDepthBandBurst> bands;
    [ReadOnly] public NativeArray<FractalTreeGenerationContextBurst> contextsPerVariant;

    [NativeDisableParallelForRestriction] public NativeArray<UnsafeList<FractalTreeNodeBurst>> nodesPerVariant;
    [NativeDisableParallelForRestriction] public NativeArray<UnsafeList<FractalTreeSegmentBurst>> segmentsPerVariant;
    [NativeDisableParallelForRestriction] public NativeArray<UnsafeList<FractalTerminalNodeBurst>> terminalsPerVariant;
    [NativeDisableParallelForRestriction] public NativeArray<FractalTreeBakeStatsBurst> statsPerVariant;

    public void Execute(int variantIndex)
    {
        var ctx = contextsPerVariant[variantIndex];
        var nodes = nodesPerVariant[variantIndex];
        var segments = segmentsPerVariant[variantIndex];
        var terminals = terminalsPerVariant[variantIndex];

        nodes.Clear();
        segments.Clear();
        terminals.Clear();

        var stack = new UnsafeList<PendingBranchBurst>(256, Allocator.Temp);
        SeedTrunks(in profile, in bands, in ctx, ref stack);

        float quality = GetLodQuality(in profile.lod, ctx.lodIndex);
        int maxDepth = (int)math.round(profile.maxDepth * math.lerp(0.62f, 1f, quality));
        maxDepth = math.max(0, maxDepth);
        int maxSegments = math.max(1, profile.budget.maxSegments);
        int maxNodes = math.max(2, profile.budget.maxNodes);

        var scratchPositions = new UnsafeList<float3>(256, Allocator.Temp);
        var scratchRadii = new UnsafeList<float>(256, Allocator.Temp);
        var scratchChildren = new UnsafeList<PendingBranchBurst>(32, Allocator.Temp);

        while (stack.Length > 0)
        {
            if (segments.Length >= maxSegments || nodes.Length >= maxNodes - 1)
                break;

            PendingBranchBurst branch = stack[stack.Length - 1];
            stack.RemoveAt(stack.Length - 1);

            int segmentIndex = GenerateSegment(in profile, in ctx, in branch, quality, maxNodes, ref nodes, ref segments,
                ref scratchPositions, ref scratchRadii, in bands);
            if (segmentIndex < 0)
                break;

            scratchChildren.Clear();
            bool canCreate = CanCreateChildren(in profile.ruleset, in branch, maxDepth);
            if (canCreate)
                CreateChildren(in profile, in bands, in ctx, in branch, segmentIndex, maxDepth,
                    in nodes, in segments, ref scratchChildren);

            int remainingSegmentBudget = math.max(0, maxSegments - segments.Length - stack.Length);
            int childCount = math.min(scratchChildren.Length, remainingSegmentBudget);

            var seg = segments[segmentIndex];
            seg.hasChildren = (byte)(childCount > 0 ? 1 : 0);
            segments[segmentIndex] = seg;

            for (int i = childCount - 1; i >= 0; i--)
                stack.Add(scratchChildren[i]);
        }

        ComputeBoundsAndHeights(ref nodes, ctx.growthUp, out float3 boundsMin, out float3 boundsMax, out float height);
        ExtractTerminals(in profile, in bands, in ctx, in nodes, in segments, ref terminals);

        nodesPerVariant[variantIndex] = nodes;
        segmentsPerVariant[variantIndex] = segments;
        terminalsPerVariant[variantIndex] = terminals;

        FractalTreeBakeStatsBurst stats = default;
        stats.boundsMin = boundsMin;
        stats.boundsMax = boundsMax;
        stats.height = height;
        float3 extents = (boundsMax - boundsMin) * 0.5f;
        stats.boundsRadius = math.length(extents);
        stats.nodeCount = nodes.Length;
        stats.segmentCount = segments.Length;
        stats.terminalCount = terminals.Length;
        stats.ringCount = 0;
        statsPerVariant[variantIndex] = stats;

        stack.Dispose();
        scratchPositions.Dispose();
        scratchRadii.Dispose();
        scratchChildren.Dispose();
    }

    private static float GetLodQuality(in FractalLodBurst lod, int lodIndex)
    {
        switch (lodIndex)
        {
            case 0: return lod.lod0Quality;
            case 1: return lod.lod1Quality;
            default: return lod.lod2Quality;
        }
    }

    private static int FindBandIndexForDepth(in NativeArray<FractalDepthBandBurst> bands, int depth)
    {
        for (int i = 0; i < bands.Length; i++)
        {
            FractalDepthBandBurst band = bands[i];
            if (depth >= band.fromDepth && depth <= band.toDepth)
                return i;
        }
        return -1;
    }

    private static FractalBranchingStrategy GetStrategyForDepth(in NativeArray<FractalDepthBandBurst> bands, int depth)
    {
        int idx = FindBandIndexForDepth(in bands, depth);
        return idx >= 0 ? bands[idx].strategy : FractalBranchingStrategy.Monopodial;
    }

    private static void SeedTrunks(
        in FractalTreeBurstProfile profile,
        in NativeArray<FractalDepthBandBurst> bands,
        in FractalTreeGenerationContextBurst ctx,
        ref UnsafeList<PendingBranchBurst> stack)
    {
        FractalRulesetBurst rules = profile.ruleset;
        uint baseSeed = FractalTreeBurstMath.Hash(ctx.seed, (uint)profile.seedOffset, 0xA11CEu);

        int seedBandIndex = FindBandIndexForDepth(in bands, 0);
        bool isMultiStem = seedBandIndex >= 0 && bands[seedBandIndex].strategy == FractalBranchingStrategy.MultiStem;

        if (isMultiStem)
        {
            FractalMultiStemBurst settings = bands[seedBandIndex].multiStem;
            int stemCount = math.clamp(settings.stemCount, 2, 8);
            float3 up = ctx.growthUp;
            float3 axis0 = FractalTreeBurstMath.AnyPerpendicular(up);
            FractalTreeBurstRandom rng = new FractalTreeBurstRandom(FractalTreeBurstMath.Hash(baseSeed, 0xCABBA9Eu, 0xCAFE5u));

            for (int i = 0; i < stemCount; i++)
            {
                float azimuth = (360f / stemCount) * i + rng.Range(-12f, 12f);
                float3 radial = math.normalize(FractalTreeBurstMath.RotateAroundAxisDegrees(axis0, up, azimuth));
                float3 baseOffset = radial * settings.baseClumpRadius * rules.trunkRadius;
                float spread = rng.Range(settings.stemSpreadDeg.x, settings.stemSpreadDeg.y);
                float3 dir = math.normalize(FractalTreeBurstMath.Slerp(up, radial, math.saturate(spread / 90f)));
                float lengthJitter = 1f + rng.Range(-settings.perStemLengthJitter, settings.perStemLengthJitter);
                float radiusFraction = settings.stemBaseRadiusFraction;

                stack.Add(new PendingBranchBurst
                {
                    start = baseOffset,
                    direction = dir,
                    length = rules.trunkLength * lengthJitter,
                    startRadius = rules.trunkRadius * radiusFraction,
                    endRadius = rules.trunkRadius * radiusFraction * rules.trunkTipRadiusScale,
                    startArclength = 0f,
                    depth = 0,
                    parentNodeIndex = -1,
                    parentSegmentIndex = -1,
                    seed = FractalTreeBurstMath.Hash(baseSeed, (uint)i, 0x57E115u)
                });
            }
            return;
        }

        stack.Add(new PendingBranchBurst
        {
            start = float3.zero,
            direction = ctx.growthUp,
            length = rules.trunkLength,
            startRadius = rules.trunkRadius,
            endRadius = rules.trunkRadius * rules.trunkTipRadiusScale,
            startArclength = 0f,
            depth = 0,
            parentNodeIndex = -1,
            parentSegmentIndex = -1,
            seed = baseSeed
        });
    }

    private static int GenerateSegment(
        in FractalTreeBurstProfile profile,
        in FractalTreeGenerationContextBurst ctx,
        in PendingBranchBurst branch,
        float quality,
        int maxNodes,
        ref UnsafeList<FractalTreeNodeBurst> nodes,
        ref UnsafeList<FractalTreeSegmentBurst> segments,
        ref UnsafeList<float3> scratchPositions,
        ref UnsafeList<float> scratchRadii,
        in NativeArray<FractalDepthBandBurst> bands)
    {
        FractalRulesetBurst rules = profile.ruleset;
        int requested = math.max(2,
            math.max((int)math.ceil(branch.length * profile.bark.samplesPerMeter * quality) + 1,
                     profile.bark.minSamplesPerBranch));
        int sampleCount = math.min(requested, maxNodes - nodes.Length);
        if (sampleCount < 2)
            return -1;

        scratchPositions.Resize(sampleCount, NativeArrayOptions.UninitializedMemory);
        scratchRadii.Resize(sampleCount, NativeArrayOptions.UninitializedMemory);

        int segmentIndex = segments.Length;
        int firstNodeIndex = nodes.Length;
        float3 direction = FractalTreeBurstMath.NormalizeOrFallback(branch.direction, ctx.growthUp);
        float3 side = FractalTreeBurstMath.AnyPerpendicular(direction);
        float3 secondary = math.normalize(math.cross(direction, side));
        FractalTreeBurstRandom rng = new FractalTreeBurstRandom(branch.seed);
        float phase = rng.Range(0f, FractalTreeBurstMath.TwoPi);
        float secondaryPhase = rng.Range(0f, FractalTreeBurstMath.TwoPi);
        float branchWeight = branch.depth == 0 ? 0.42f : 1f;
        float curveStrength = rules.curvature * branch.length * 0.16f * branchWeight;
        float noiseStrength = rules.noiseAmplitude * branch.length * 0.08f * branchWeight;
        float radialBias = rules.radialOutTropism * branch.length * 0.14f * (branch.depth == 0 ? 0.18f : 1f);
        float droopBias = rules.gravityDroop * branch.length * 0.18f * math.saturate(branch.depth / 4f);

        FractalWeepingBurst weeping = profile.weeping;
        bool weepActive = weeping.enabled != 0 && branch.depth >= weeping.minDepth;
        FractalCrownEnvelopeBurst envelope = profile.crownEnvelope;
        bool envelopeActive = envelope.shape != FractalCrownEnvelopeShape.None && envelope.pullStrength > 0f;
        float3 envelopeCenter = ctx.growthUp * (envelope.targetHeight * envelope.verticalCenter);

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / (sampleCount - 1);
            float envSin = math.sin(t * math.PI);
            float twistAngleDeg = rules.twist * 240f * t + rng.Range(-8f, 8f);
            quaternion twistQ = quaternion.AxisAngle(direction, math.radians(twistAngleDeg));
            float3 twistedSide = math.mul(twistQ, side);
            float3 twistedSecondary = math.mul(twistQ, secondary);
            float3 position = branch.start + direction * (branch.length * t);

            position += twistedSide * (math.sin(t * math.PI + phase) * curveStrength * envSin);
            position += twistedSecondary * (math.sin(t * FractalTreeBurstMath.TwoPi + secondaryPhase) * noiseStrength * envSin);
            position += ctx.growthUp * (radialBias * t * t);
            position -= ctx.growthUp * (droopBias * t * t);

            if (weepActive)
            {
                float past = math.saturate((t - weeping.archThreshold) / math.max(0.05f, 1f - weeping.archThreshold));
                float arch = past * past * weeping.archCurvature;
                position -= ctx.growthUp * (arch * branch.length * weeping.droopStrength);
            }

            if (envelopeActive)
            {
                float3 toCenter = envelopeCenter - position;
                float3 lateral = FractalTreeBurstMath.ProjectOnPlane(toCenter, ctx.growthUp);
                float lateralLen = math.length(lateral);
                if (lateralLen > envelope.targetRadius)
                {
                    float3 pullDir = lateral / lateralLen;
                    float excess = lateralLen - envelope.targetRadius;
                    position += pullDir * (excess * envelope.pullStrength * t * t);
                }
            }

            float taper = FractalTreeBurstMath.Smooth01(t);
            float radius = math.lerp(branch.startRadius, branch.endRadius, taper);
            scratchPositions[i] = position;
            scratchRadii[i] = math.max(0.002f, radius);
        }

        float arclength = branch.startArclength;
        for (int i = 0; i < sampleCount; i++)
        {
            if (i > 0)
                arclength += math.distance(scratchPositions[i - 1], scratchPositions[i]);

            float3 tangent;
            if (i == 0)
                tangent = scratchPositions[1] - scratchPositions[0];
            else if (i == sampleCount - 1)
                tangent = scratchPositions[i] - scratchPositions[i - 1];
            else
                tangent = scratchPositions[i + 1] - scratchPositions[i - 1];

            nodes.Add(new FractalTreeNodeBurst
            {
                position = scratchPositions[i],
                tangent = FractalTreeBurstMath.NormalizeOrFallback(tangent, direction),
                radius = scratchRadii[i],
                arclength = arclength,
                normalizedHeight = 0f,
                parentIndex = i == 0 ? branch.parentNodeIndex : firstNodeIndex + i - 1,
                depth = branch.depth,
                segmentIndex = segmentIndex
            });
        }

        segments.Add(new FractalTreeSegmentBurst
        {
            firstNodeIndex = firstNodeIndex,
            nodeCount = sampleCount,
            parentSegmentIndex = branch.parentSegmentIndex,
            depth = branch.depth,
            seed = branch.seed,
            length = math.max(0.001f, arclength - branch.startArclength),
            hasChildren = 0,
            firstRingIndex = -1,
            ringCount = 0
        });

        return segmentIndex;
    }

    private static bool CanCreateChildren(in FractalRulesetBurst rules, in PendingBranchBurst branch, int maxDepth)
    {
        return branch.depth < maxDepth
            && branch.length > rules.terminalLength * 1.8f
            && branch.endRadius > rules.terminalRadius;
    }

    private static void CreateChildren(
        in FractalTreeBurstProfile profile,
        in NativeArray<FractalDepthBandBurst> bands,
        in FractalTreeGenerationContextBurst ctx,
        in PendingBranchBurst branch,
        int segmentIndex,
        int maxDepth,
        in UnsafeList<FractalTreeNodeBurst> nodes,
        in UnsafeList<FractalTreeSegmentBurst> segments,
        ref UnsafeList<PendingBranchBurst> children)
    {
        int bandIdx = FindBandIndexForDepth(in bands, branch.depth);
        FractalBranchingStrategy strategy = bandIdx >= 0 ? bands[bandIdx].strategy : FractalBranchingStrategy.Monopodial;

        switch (strategy)
        {
            case FractalBranchingStrategy.Sympodial:
                CreateChildren_Sympodial(in profile, in ctx, in branch, segmentIndex, in nodes, in segments,
                    bandIdx >= 0 ? bands[bandIdx].sympodial : default, false, ref children);
                break;
            case FractalBranchingStrategy.Dichotomous:
                CreateChildren_Sympodial(in profile, in ctx, in branch, segmentIndex, in nodes, in segments,
                    bandIdx >= 0 ? bands[bandIdx].sympodial : default, true, ref children);
                break;
            case FractalBranchingStrategy.Whorled:
                CreateChildren_Whorled(in profile, in ctx, in branch, segmentIndex, in nodes, in segments,
                    bandIdx >= 0 ? bands[bandIdx].whorled : default, ref children);
                break;
            case FractalBranchingStrategy.Columnar:
                CreateChildren_Columnar(in profile, in ctx, in branch, segmentIndex, in nodes, in segments,
                    bandIdx >= 0 ? bands[bandIdx].columnar : default, ref children);
                break;
            case FractalBranchingStrategy.Palmate:
                return;
            case FractalBranchingStrategy.MultiStem:
            case FractalBranchingStrategy.Monopodial:
            default:
                CreateChildren_Monopodial(in profile, in bands, in ctx, in branch, segmentIndex, maxDepth,
                    in nodes, in segments, ref children);
                break;
        }
    }

    private static void CreateChildren_Monopodial(
        in FractalTreeBurstProfile profile,
        in NativeArray<FractalDepthBandBurst> bands,
        in FractalTreeGenerationContextBurst ctx,
        in PendingBranchBurst branch,
        int segmentIndex,
        int maxDepth,
        in UnsafeList<FractalTreeNodeBurst> nodes,
        in UnsafeList<FractalTreeSegmentBurst> segments,
        ref UnsafeList<PendingBranchBurst> children)
    {
        FractalRulesetBurst rules = profile.ruleset;
        FractalTreeSegmentBurst segment = segments[segmentIndex];
        int2 countRange = branch.depth == 0 ? rules.childrenAtDepth0 : rules.childrenAtDepthN;
        FractalTreeBurstRandom rng = new FractalTreeBurstRandom(FractalTreeBurstMath.Hash(branch.seed, (uint)segmentIndex, 0xB4A7C4u));
        int requestedCount = rng.RangeInt(countRange.x, countRange.y);
        if (requestedCount <= 0)
            return;

        float depthAttenuation = math.lerp(1f, 0.72f, math.saturate((branch.depth + 1f) / math.max(1f, maxDepth)));
        FractalApicalGradientBurst apical = profile.apicalGradient;
        bool apicalActive = apical.enabled != 0;

        for (int i = 0; i < requestedCount; i++)
        {
            float distributedT = ((float)i + 0.5f) / requestedCount;
            float hostT = math.lerp(rules.childStartRange.x, rules.childStartRange.y, distributedT);
            hostT = math.saturate(hostT + rng.Range(-0.08f, 0.08f));
            int localHostIndex = math.clamp((int)math.round(hostT * (segment.nodeCount - 1)), 1, segment.nodeCount - 1);
            int hostNodeIndex = segment.firstNodeIndex + localHostIndex;
            FractalTreeNodeBurst host = nodes[hostNodeIndex];
            float3 parentTangent = FractalTreeBurstMath.NormalizeOrFallback(host.tangent, branch.direction);
            float3 baseNormal = FractalTreeBurstMath.AnyPerpendicular(parentTangent);

            float baseAzimuth = PhyllotaxisStep(in profile.phyllotaxis, i);
            float azimuth = baseAzimuth
                + rng.Range(rules.azimuthJitterDeg.x, rules.azimuthJitterDeg.y)
                + branch.depth * 31.7f;
            float3 radial = math.normalize(FractalTreeBurstMath.RotateAroundAxisDegrees(baseNormal, parentTangent, azimuth));
            float angle = rng.Range(rules.branchAngleDeg.x, rules.branchAngleDeg.y);
            float3 angledDirection = math.normalize(FractalTreeBurstMath.Slerp(parentTangent, radial, math.saturate(angle / 90f)));
            float3 childDirection = FractalTreeBurstMath.NormalizeOrFallback(
                angledDirection + ctx.growthUp * (rules.radialOutTropism * 0.82f),
                angledDirection);

            float apicalScale = 1f;
            if (apicalActive)
                apicalScale = math.lerp(1f + apical.baseStrengthening, 1f - apical.tipWeakening, hostT);

            float length = branch.length * rng.Range(rules.lengthDecay.x, rules.lengthDecay.y) * depthAttenuation * apicalScale;
            float startRadius = host.radius * rng.Range(rules.radiusDecay.x, rules.radiusDecay.y) * math.sqrt(math.max(0.2f, apicalScale));
            float endRadius = math.max(rules.terminalRadius * 0.7f, startRadius * rng.Range(0.13f, 0.28f));

            children.Add(new PendingBranchBurst
            {
                start = host.position,
                direction = childDirection,
                length = length,
                startRadius = startRadius,
                endRadius = endRadius,
                startArclength = host.arclength,
                depth = branch.depth + 1,
                parentNodeIndex = hostNodeIndex,
                parentSegmentIndex = segmentIndex,
                seed = FractalTreeBurstMath.Hash(branch.seed, (uint)i, (uint)segmentIndex, 0x51A7EEDu)
            });
        }

        FractalReiterationBurst reiteration = profile.reiteration;
        if (reiteration.enabled != 0 && branch.depth >= reiteration.minDepth
            && rng.Range(0f, 1f) < reiteration.probabilityPerBranch)
        {
            float hostT = rng.Range(0.18f, 0.55f);
            int localHostIndex = math.clamp((int)math.round(hostT * (segment.nodeCount - 1)), 1, segment.nodeCount - 1);
            int hostNodeIndex = segment.firstNodeIndex + localHostIndex;
            FractalTreeNodeBurst host = nodes[hostNodeIndex];
            float3 parentTangent = FractalTreeBurstMath.NormalizeOrFallback(host.tangent, branch.direction);
            float3 baseNormal = FractalTreeBurstMath.AnyPerpendicular(parentTangent);
            float azimuth = rng.Range(0f, 360f);
            float3 radial = math.normalize(FractalTreeBurstMath.RotateAroundAxisDegrees(baseNormal, parentTangent, azimuth));
            float3 dir = math.normalize(FractalTreeBurstMath.Slerp(parentTangent, ctx.growthUp, 0.65f));
            dir = FractalTreeBurstMath.NormalizeOrFallback(FractalTreeBurstMath.Slerp(dir, radial, 0.18f), dir);

            children.Add(new PendingBranchBurst
            {
                start = host.position,
                direction = dir,
                length = branch.length * reiteration.miniTreeScale,
                startRadius = host.radius * 0.55f * reiteration.miniTreeScale,
                endRadius = math.max(rules.terminalRadius * 0.9f, host.radius * 0.18f * reiteration.miniTreeScale),
                startArclength = host.arclength,
                depth = math.max(0, branch.depth + 1 - reiteration.miniTreeDepth),
                parentNodeIndex = hostNodeIndex,
                parentSegmentIndex = segmentIndex,
                seed = FractalTreeBurstMath.Hash(branch.seed, (uint)segmentIndex, 0x7E17E5u)
            });
        }

        ApplyRadiusConservation(ref children, math.max(branch.endRadius, branch.startRadius), rules.radiusConservation);
        FilterTooSmall(ref children, rules.terminalLength, rules.terminalRadius, halfLength: false);
    }

    private static void CreateChildren_Sympodial(
        in FractalTreeBurstProfile profile,
        in FractalTreeGenerationContextBurst ctx,
        in PendingBranchBurst branch,
        int segmentIndex,
        in UnsafeList<FractalTreeNodeBurst> nodes,
        in UnsafeList<FractalTreeSegmentBurst> segments,
        FractalSympodialBurst settings,
        bool dichotomous,
        ref UnsafeList<PendingBranchBurst> children)
    {
        FractalRulesetBurst rules = profile.ruleset;
        FractalTreeSegmentBurst segment = segments[segmentIndex];

        int successorCount = dichotomous ? 2 : math.clamp(settings.successorCount, 2, 5);
        bool coplanar = dichotomous || settings.coplanar != 0;
        float dominance = dichotomous ? 1f : math.clamp(settings.dominanceRatio, 0.5f, 1f);

        int hostNodeIndex = segment.firstNodeIndex + segment.nodeCount - 1;
        FractalTreeNodeBurst host = nodes[hostNodeIndex];
        float3 parentTangent = FractalTreeBurstMath.NormalizeOrFallback(host.tangent, branch.direction);
        float3 baseNormal = FractalTreeBurstMath.AnyPerpendicular(parentTangent);

        FractalTreeBurstRandom rng = new FractalTreeBurstRandom(FractalTreeBurstMath.Hash(branch.seed, (uint)segmentIndex, 0x5717D04Du));

        float3 planeAxis = baseNormal;
        if (coplanar)
        {
            float planeRotation = rng.Range(0f, 360f);
            planeAxis = math.normalize(FractalTreeBurstMath.RotateAroundAxisDegrees(baseNormal, parentTangent, planeRotation));
        }

        for (int i = 0; i < successorCount; i++)
        {
            float3 radial;
            if (coplanar && successorCount == 2)
            {
                radial = math.normalize(planeAxis * (i == 0 ? 1f : -1f));
            }
            else if (coplanar)
            {
                float spread = ((float)i / math.max(1, successorCount - 1)) * 2f - 1f;
                radial = math.normalize(planeAxis * spread + baseNormal * (1f - math.abs(spread)) * 0.001f);
            }
            else
            {
                float azimuth = (360f / successorCount) * i + rng.Range(-12f, 12f);
                radial = math.normalize(FractalTreeBurstMath.RotateAroundAxisDegrees(baseNormal, parentTangent, azimuth));
            }

            float forkAngle = rng.Range(settings.forkAngleDeg.x, settings.forkAngleDeg.y);
            float3 angledDirection = math.normalize(FractalTreeBurstMath.Slerp(parentTangent, radial, math.saturate(forkAngle / 90f)));
            float3 childDirection = FractalTreeBurstMath.NormalizeOrFallback(
                FractalTreeBurstMath.Slerp(angledDirection, ctx.growthUp, settings.verticalReorientation),
                angledDirection);

            float strengthFactor = (successorCount == 1)
                ? 1f
                : math.lerp(1f, dominance, (float)i / (successorCount - 1));
            float length = branch.length * strengthFactor * rng.Range(0.85f, 1.0f);
            float startRadius = branch.endRadius * math.sqrt(strengthFactor) * rng.Range(0.78f, 0.95f);
            float endRadius = math.max(rules.terminalRadius * 0.7f, startRadius * rng.Range(0.4f, 0.55f));

            children.Add(new PendingBranchBurst
            {
                start = host.position,
                direction = childDirection,
                length = length,
                startRadius = startRadius,
                endRadius = endRadius,
                startArclength = host.arclength,
                depth = branch.depth + 1,
                parentNodeIndex = hostNodeIndex,
                parentSegmentIndex = segmentIndex,
                seed = FractalTreeBurstMath.Hash(branch.seed, (uint)i, (uint)segmentIndex, 0x57317u)
            });
        }

        ApplyRadiusConservation(ref children, math.max(branch.endRadius, branch.startRadius), rules.radiusConservation);
        FilterTooSmall(ref children, rules.terminalLength, rules.terminalRadius, halfLength: true);
    }

    private static void CreateChildren_Whorled(
        in FractalTreeBurstProfile profile,
        in FractalTreeGenerationContextBurst ctx,
        in PendingBranchBurst branch,
        int segmentIndex,
        in UnsafeList<FractalTreeNodeBurst> nodes,
        in UnsafeList<FractalTreeSegmentBurst> segments,
        FractalWhorledBurst settings,
        ref UnsafeList<PendingBranchBurst> children)
    {
        FractalRulesetBurst rules = profile.ruleset;
        FractalTreeSegmentBurst segment = segments[segmentIndex];

        int branchesPerWhorl = math.clamp(settings.branchesPerWhorl, 2, 8);
        float spacing = math.clamp(settings.whorlSpacingNormalized, 0.05f, 0.5f);
        float startT = math.saturate(settings.startHeightNormalized);

        int whorlCount = (int)math.floor((1f - startT) / spacing);
        if (whorlCount <= 0)
            return;

        FractalTreeBurstRandom rng = new FractalTreeBurstRandom(FractalTreeBurstMath.Hash(branch.seed, (uint)segmentIndex, 0xC44A1u));
        float perWhorlAzStep = (360f / branchesPerWhorl) * math.saturate(settings.perWhorlAzimuthOffset);

        for (int w = 0; w < whorlCount; w++)
        {
            float hostT = startT + (w + 1) * spacing;
            if (hostT >= 1f)
                break;
            int localHostIndex = math.clamp((int)math.round(hostT * (segment.nodeCount - 1)), 1, segment.nodeCount - 1);
            int hostNodeIndex = segment.firstNodeIndex + localHostIndex;
            FractalTreeNodeBurst host = nodes[hostNodeIndex];
            float3 parentTangent = FractalTreeBurstMath.NormalizeOrFallback(host.tangent, branch.direction);
            float3 baseNormal = FractalTreeBurstMath.AnyPerpendicular(parentTangent);

            float verticalT = (whorlCount > 1) ? (float)w / (whorlCount - 1) : 0f;
            float lengthScale = math.lerp(1f, 0.35f, verticalT);

            for (int k = 0; k < branchesPerWhorl; k++)
            {
                float azimuth = (360f / branchesPerWhorl) * k + perWhorlAzStep * w
                    + rng.Range(settings.azimuthJitterDeg.x, settings.azimuthJitterDeg.y);
                float3 radial = math.normalize(FractalTreeBurstMath.RotateAroundAxisDegrees(baseNormal, parentTangent, azimuth));
                float angle = rng.Range(settings.whorlAngleDeg.x, settings.whorlAngleDeg.y);
                float3 angledDirection = math.normalize(FractalTreeBurstMath.Slerp(parentTangent, radial, math.saturate(angle / 90f)));

                float length = branch.length * rng.Range(rules.lengthDecay.x, rules.lengthDecay.y) * lengthScale;
                float startRadius = host.radius * rng.Range(rules.radiusDecay.x, rules.radiusDecay.y);
                float endRadius = math.max(rules.terminalRadius * 0.7f, startRadius * rng.Range(0.13f, 0.28f));

                children.Add(new PendingBranchBurst
                {
                    start = host.position,
                    direction = angledDirection,
                    length = length,
                    startRadius = startRadius,
                    endRadius = endRadius,
                    startArclength = host.arclength,
                    depth = branch.depth + 1,
                    parentNodeIndex = hostNodeIndex,
                    parentSegmentIndex = segmentIndex,
                    seed = FractalTreeBurstMath.Hash(branch.seed, (uint)(w * 31 + k), (uint)segmentIndex, 0x117D5u)
                });
            }
        }

        ApplyRadiusConservation(ref children, math.max(branch.endRadius, branch.startRadius), rules.radiusConservation);
        FilterTooSmall(ref children, rules.terminalLength, rules.terminalRadius, halfLength: false);
    }

    private static void CreateChildren_Columnar(
        in FractalTreeBurstProfile profile,
        in FractalTreeGenerationContextBurst ctx,
        in PendingBranchBurst branch,
        int segmentIndex,
        in UnsafeList<FractalTreeNodeBurst> nodes,
        in UnsafeList<FractalTreeSegmentBurst> segments,
        FractalColumnarBurst settings,
        ref UnsafeList<PendingBranchBurst> children)
    {
        FractalRulesetBurst rules = profile.ruleset;
        FractalTreeSegmentBurst segment = segments[segmentIndex];

        FractalTreeBurstRandom rng = new FractalTreeBurstRandom(FractalTreeBurstMath.Hash(branch.seed, (uint)segmentIndex, 0xC014Au));
        int requestedCount = rng.RangeInt(settings.childrenPerLevel.x, settings.childrenPerLevel.y);
        if (requestedCount <= 0)
            return;

        for (int i = 0; i < requestedCount; i++)
        {
            float distributedT = ((float)i + 0.5f) / requestedCount;
            float hostT = math.lerp(settings.childStartRange.x, settings.childStartRange.y, distributedT);
            hostT = math.saturate(hostT + rng.Range(-0.05f, 0.05f));
            int localHostIndex = math.clamp((int)math.round(hostT * (segment.nodeCount - 1)), 1, segment.nodeCount - 1);
            int hostNodeIndex = segment.firstNodeIndex + localHostIndex;
            FractalTreeNodeBurst host = nodes[hostNodeIndex];
            float3 parentTangent = FractalTreeBurstMath.NormalizeOrFallback(host.tangent, branch.direction);
            float3 baseNormal = FractalTreeBurstMath.AnyPerpendicular(parentTangent);
            float azimuth = i * FractalTreeBurstMath.GoldenAngleDegrees + rng.Range(-18f, 18f) + branch.depth * 23.7f;
            float3 radial = math.normalize(FractalTreeBurstMath.RotateAroundAxisDegrees(baseNormal, parentTangent, azimuth));
            float angle = math.max(2f, settings.narrowAngleDeg + rng.Range(-3f, 3f));
            float3 angledDirection = math.normalize(FractalTreeBurstMath.Slerp(parentTangent, radial, math.saturate(angle / 90f)));
            float3 childDirection = FractalTreeBurstMath.NormalizeOrFallback(
                FractalTreeBurstMath.Slerp(angledDirection, ctx.growthUp, settings.verticalBias),
                angledDirection);

            float length = branch.length * rng.Range(settings.lengthDecay.x, settings.lengthDecay.y);
            float startRadius = host.radius * rng.Range(settings.radiusDecay.x, settings.radiusDecay.y);
            float endRadius = math.max(rules.terminalRadius * 0.7f, startRadius * rng.Range(0.18f, 0.32f));

            children.Add(new PendingBranchBurst
            {
                start = host.position,
                direction = childDirection,
                length = length,
                startRadius = startRadius,
                endRadius = endRadius,
                startArclength = host.arclength,
                depth = branch.depth + 1,
                parentNodeIndex = hostNodeIndex,
                parentSegmentIndex = segmentIndex,
                seed = FractalTreeBurstMath.Hash(branch.seed, (uint)i, (uint)segmentIndex, 0xC01F1Eu)
            });
        }

        ApplyRadiusConservation(ref children, math.max(branch.endRadius, branch.startRadius), rules.radiusConservation);
        FilterTooSmall(ref children, rules.terminalLength, rules.terminalRadius, halfLength: false);
    }

    private static void ApplyRadiusConservation(
        ref UnsafeList<PendingBranchBurst> children,
        float parentRadius,
        float conservation)
    {
        float sum = 0f;
        for (int i = 0; i < children.Length; i++)
            sum += children[i].startRadius * children[i].startRadius;

        float allowed = parentRadius * parentRadius * conservation;
        if (sum <= allowed || sum <= 1e-8f)
            return;

        float scale = math.sqrt(allowed / sum);
        for (int i = 0; i < children.Length; i++)
        {
            PendingBranchBurst child = children[i];
            child.startRadius *= scale;
            child.endRadius *= scale;
            children[i] = child;
        }
    }

    private static void FilterTooSmall(
        ref UnsafeList<PendingBranchBurst> children,
        float terminalLength,
        float terminalRadius,
        bool halfLength)
    {
        float minLen = halfLength ? terminalLength * 0.5f : terminalLength;
        for (int i = children.Length - 1; i >= 0; i--)
        {
            PendingBranchBurst c = children[i];
            if (c.length <= minLen || c.startRadius <= terminalRadius)
                children.RemoveAt(i);
        }
    }

    private static float PhyllotaxisStep(in FractalPhyllotaxisBurst phyllo, int childIndex)
    {
        switch (phyllo.mode)
        {
            case FractalPhyllotaxis.Alternate: return 180f * childIndex;
            case FractalPhyllotaxis.Opposite: return (childIndex % 2 == 0 ? 0f : 180f);
            case FractalPhyllotaxis.WhorledK: return (360f / math.max(2, phyllo.kForWhorled)) * childIndex;
            case FractalPhyllotaxis.Golden:
            default: return FractalTreeBurstMath.GoldenAngleDegrees * childIndex;
        }
    }

    private static void ComputeBoundsAndHeights(
        ref UnsafeList<FractalTreeNodeBurst> nodes,
        float3 growthUp,
        out float3 boundsMin,
        out float3 boundsMax,
        out float height)
    {
        if (nodes.Length == 0)
        {
            boundsMin = float3.zero;
            boundsMax = float3.zero;
            height = 0f;
            return;
        }

        float3 first = nodes[0].position;
        boundsMin = first;
        boundsMax = first;
        float minHeight = float.PositiveInfinity;
        float maxHeight = float.NegativeInfinity;

        for (int i = 0; i < nodes.Length; i++)
        {
            FractalTreeNodeBurst node = nodes[i];
            float3 r = new float3(node.radius);
            boundsMin = math.min(boundsMin, node.position - r);
            boundsMax = math.max(boundsMax, node.position + r);
            float projectedHeight = math.dot(node.position, growthUp);
            minHeight = math.min(minHeight, projectedHeight);
            maxHeight = math.max(maxHeight, projectedHeight);
        }

        height = math.max(0.001f, maxHeight - minHeight);
        for (int i = 0; i < nodes.Length; i++)
        {
            FractalTreeNodeBurst node = nodes[i];
            node.normalizedHeight = math.saturate((math.dot(node.position, growthUp) - minHeight) / height);
            nodes[i] = node;
        }
    }

    private static void ExtractTerminals(
        in FractalTreeBurstProfile profile,
        in NativeArray<FractalDepthBandBurst> bands,
        in FractalTreeGenerationContextBurst ctx,
        in UnsafeList<FractalTreeNodeBurst> nodes,
        in UnsafeList<FractalTreeSegmentBurst> segments,
        ref UnsafeList<FractalTerminalNodeBurst> terminals)
    {
        FractalLeafClusterBurst clusterSettings = profile.foliage.clusters;
        bool palmateAtRoot = GetStrategyForDepth(in bands, 0) == FractalBranchingStrategy.Palmate;

        for (int i = 0; i < segments.Length; i++)
        {
            FractalTreeSegmentBurst segment = segments[i];
            if (segment.hasChildren != 0)
                continue;
            if (segment.depth == 0 && segments.Length > 1 && !palmateAtRoot)
                continue;

            FractalTreeNodeBurst tip = nodes[segment.firstNodeIndex + segment.nodeCount - 1];
            FractalTreeBurstRandom rng = new FractalTreeBurstRandom(FractalTreeBurstMath.Hash(segment.seed, (uint)i, 0x7EAFu));
            float3 jitter = FractalTreeBurstMath.ProjectOnPlaneOrFallback(rng.UnitVector(), tip.tangent, ctx.growthUp) * 0.18f;
            float3 normal = FractalTreeBurstMath.NormalizeOrFallback(
                tip.tangent * clusterSettings.forwardWeight + ctx.growthUp * clusterSettings.radialUpWeight + jitter,
                ctx.growthUp);

            float scale;
            if (segment.depth == 0 && palmateAtRoot)
            {
                int bandIdx = FindBandIndexForDepth(in bands, 0);
                FractalPalmateBurst palm = bandIdx >= 0 ? bands[bandIdx].palmate : default;
                normal = ctx.growthUp;
                scale = math.max(1f, palm.crownRadius);
            }
            else
            {
                scale = rng.Range(clusterSettings.scaleRange.x, clusterSettings.scaleRange.y);
            }

            terminals.Add(new FractalTerminalNodeBurst
            {
                position = tip.position,
                tangent = tip.tangent,
                normal = normal,
                radius = tip.radius,
                scale = scale,
                segmentIndex = i
            });
        }
    }
}

[BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
public struct BuildRingsJob : IJobFor
{
    [ReadOnly] public NativeArray<FractalTreeGenerationContextBurst> contextsPerVariant;
    [NativeDisableParallelForRestriction] public NativeArray<UnsafeList<FractalTreeNodeBurst>> nodesPerVariant;
    [NativeDisableParallelForRestriction] public NativeArray<UnsafeList<FractalTreeSegmentBurst>> segmentsPerVariant;
    [NativeDisableParallelForRestriction] public NativeArray<UnsafeList<FractalBranchRingBurst>> ringsPerVariant;
    [NativeDisableParallelForRestriction] public NativeArray<FractalTreeBakeStatsBurst> statsPerVariant;

    public void Execute(int variantIndex)
    {
        var ctx = contextsPerVariant[variantIndex];
        var nodes = nodesPerVariant[variantIndex];
        var segments = segmentsPerVariant[variantIndex];
        var rings = ringsPerVariant[variantIndex];

        rings.Clear();

        for (int segmentIndex = 0; segmentIndex < segments.Length; segmentIndex++)
        {
            FractalTreeSegmentBurst segment = segments[segmentIndex];
            if (segment.nodeCount <= 0)
                continue;

            int firstRingIndex = rings.Length;
            FractalTreeNodeBurst firstNode = nodes[segment.firstNodeIndex];
            float3 previousTangent = FractalTreeBurstMath.NormalizeOrFallback(firstNode.tangent, ctx.growthUp);
            float3 normal = FractalTreeBurstMath.ProjectOnPlaneOrFallback(ctx.growthUp, previousTangent, previousTangent);
            float3 binormal = math.normalize(math.cross(normal, previousTangent));

            for (int localNodeIndex = 0; localNodeIndex < segment.nodeCount; localNodeIndex++)
            {
                FractalTreeNodeBurst node = nodes[segment.firstNodeIndex + localNodeIndex];
                float3 tangent = FractalTreeBurstMath.NormalizeOrFallback(node.tangent, previousTangent);
                if (localNodeIndex > 0)
                {
                    quaternion transport = FractalTreeBurstMath.FromToRotation(previousTangent, tangent);
                    normal = math.mul(transport, normal);
                    normal = FractalTreeBurstMath.ProjectOnPlane(normal, tangent);
                    if (math.lengthsq(normal) < 1e-8f)
                        normal = FractalTreeBurstMath.AnyPerpendicular(tangent);
                    else
                        normal = math.normalize(normal);

                    binormal = math.normalize(math.cross(normal, tangent));
                }

                rings.Add(new FractalBranchRingBurst
                {
                    center = node.position,
                    tangent = tangent,
                    normal = normal,
                    binormal = binormal,
                    radius = node.radius,
                    arclength = node.arclength,
                    normalizedHeight = node.normalizedHeight,
                    segmentIndex = segmentIndex,
                    depth = segment.depth,
                    ringIndexInSegment = localNodeIndex
                });

                previousTangent = tangent;
            }

            segment.firstRingIndex = firstRingIndex;
            segment.ringCount = rings.Length - firstRingIndex;
            segments[segmentIndex] = segment;
        }

        ringsPerVariant[variantIndex] = rings;
        segmentsPerVariant[variantIndex] = segments;

        FractalTreeBakeStatsBurst stats = statsPerVariant[variantIndex];
        stats.ringCount = rings.Length;
        statsPerVariant[variantIndex] = stats;
    }
}
