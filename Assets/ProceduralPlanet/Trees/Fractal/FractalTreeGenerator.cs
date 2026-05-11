using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public static class FractalTreeGenerator
{
    public static FractalTreeAsset Generate(FractalTreeProfile profile, FractalTreeGenerationContext context)
    {
        if (profile == null)
            return null;

        context.Normalize();
        FractalTreeSkeleton skeleton = FractalTreeSkeletonGenerator.Build(profile, context);
        List<FractalBranchRing> rings = FractalBranchRingBuilder.Build(profile, skeleton, context);
        Mesh mesh = FractalTreeMeshBuilder.Build(profile, skeleton, rings, context, out int foliageSubmeshIndex);

        return new FractalTreeAsset
        {
            Mesh = mesh,
            Bounds = mesh != null ? mesh.bounds : default,
            BarkSubmeshIndex = 0,
            FoliageSubmeshIndex = foliageSubmeshIndex,
            FoliageMode = profile.foliage.mode
        };
    }
}

internal static class FractalTreeSkeletonGenerator
{
    private const float TwoPi = Mathf.PI * 2f;

    private struct PendingBranch
    {
        public Vector3 Start;
        public Vector3 Direction;
        public float Length;
        public float StartRadius;
        public float EndRadius;
        public float StartArclength;
        public int Depth;
        public int ParentNodeIndex;
        public int ParentSegmentIndex;
        public uint Seed;
    }

    public static FractalTreeSkeleton Build(FractalTreeProfile profile, FractalTreeGenerationContext context)
    {
        FractalTreeSkeleton skeleton = new FractalTreeSkeleton();
        FractalTreeRuleset rules = profile.fractal;
        float quality = profile.lod.GetQuality(context.LodIndex);
        int maxDepth = Mathf.Max(0, Mathf.RoundToInt(profile.maxDepth * Mathf.Lerp(0.62f, 1f, quality)));
        int maxSegments = Mathf.Max(1, profile.budget.maxSegments);
        int maxNodes = Mathf.Max(2, profile.budget.maxNodes);

        List<PendingBranch> stack = new List<PendingBranch>(256);
        SeedTrunks(profile, context, rules, stack);

        while (stack.Count > 0)
        {
            if (skeleton.Segments.Count >= maxSegments || skeleton.Nodes.Count >= maxNodes - 1)
                break;

            int stackIndex = stack.Count - 1;
            PendingBranch branch = stack[stackIndex];
            stack.RemoveAt(stackIndex);

            int segmentIndex = GenerateSegment(profile, context, branch, quality, maxNodes, skeleton);
            if (segmentIndex < 0)
                break;

            List<PendingBranch> children = CanCreateChildren(profile, branch, maxDepth)
                ? CreateChildren(profile, context, branch, segmentIndex, maxDepth, skeleton)
                : null;

            int remainingSegmentBudget = Mathf.Max(0, maxSegments - skeleton.Segments.Count - stack.Count);
            if (children != null && children.Count > remainingSegmentBudget)
                children.RemoveRange(remainingSegmentBudget, children.Count - remainingSegmentBudget);

            FractalTreeSegment segment = skeleton.Segments[segmentIndex];
            segment.HasChildren = children != null && children.Count > 0;
            skeleton.Segments[segmentIndex] = segment;

            if (children == null)
                continue;

            for (int i = children.Count - 1; i >= 0; i--)
                stack.Add(children[i]);
        }

        ComputeBoundsAndHeights(skeleton, context.GrowthUp);
        ExtractTerminals(profile, context, skeleton);
        return skeleton;
    }

    private static void SeedTrunks(
        FractalTreeProfile profile,
        FractalTreeGenerationContext context,
        FractalTreeRuleset rules,
        List<PendingBranch> stack)
    {
        FractalDepthBand seedBand = profile.architecture?.GetBandForDepth(0);
        uint baseSeed = FractalTreeMath.Hash(context.Seed, (uint)profile.seedOffset, 0xA11CEu);

        if (seedBand != null && seedBand.strategy == FractalBranchingStrategy.MultiStem)
        {
            FractalMultiStemSettings settings = seedBand.multiStem ?? new FractalMultiStemSettings();
            int stemCount = Mathf.Clamp(settings.stemCount, 2, 8);
            Vector3 up = context.GrowthUp;
            Vector3 axis0 = FractalTreeMath.AnyPerpendicular(up);
            FractalTreeRandom rng = new FractalTreeRandom(FractalTreeMath.Hash(baseSeed, 0xCABBA9Eu, 0xCAFE5u));

            for (int i = 0; i < stemCount; i++)
            {
                float azimuth = (360f / stemCount) * i + rng.Range(-12f, 12f);
                Vector3 radial = (Quaternion.AngleAxis(azimuth, up) * axis0).normalized;
                Vector3 baseOffset = radial * settings.baseClumpRadius * rules.trunkRadius;
                float spread = rng.Range(settings.stemSpreadDegrees.x, settings.stemSpreadDegrees.y);
                Vector3 dir = Vector3.Slerp(up, radial, Mathf.Clamp01(spread / 90f)).normalized;
                float lengthJitter = 1f + rng.Range(-settings.perStemLengthJitter, settings.perStemLengthJitter);
                float radiusFraction = settings.stemBaseRadiusFraction;

                stack.Add(new PendingBranch
                {
                    Start = baseOffset,
                    Direction = dir,
                    Length = rules.trunkLength * lengthJitter,
                    StartRadius = rules.trunkRadius * radiusFraction,
                    EndRadius = rules.trunkRadius * radiusFraction * rules.trunkTipRadiusScale,
                    StartArclength = 0f,
                    Depth = 0,
                    ParentNodeIndex = -1,
                    ParentSegmentIndex = -1,
                    Seed = FractalTreeMath.Hash(baseSeed, (uint)i, 0x57E115u)
                });
            }
            return;
        }

        stack.Add(new PendingBranch
        {
            Start = Vector3.zero,
            Direction = context.GrowthUp,
            Length = rules.trunkLength,
            StartRadius = rules.trunkRadius,
            EndRadius = rules.trunkRadius * rules.trunkTipRadiusScale,
            StartArclength = 0f,
            Depth = 0,
            ParentNodeIndex = -1,
            ParentSegmentIndex = -1,
            Seed = baseSeed
        });
    }

    private static int GenerateSegment(
        FractalTreeProfile profile,
        FractalTreeGenerationContext context,
        PendingBranch branch,
        float quality,
        int maxNodes,
        FractalTreeSkeleton skeleton)
    {
        FractalTreeRuleset rules = profile.fractal;
        int sampleCount = Mathf.Max(
            2,
            Mathf.CeilToInt(branch.Length * profile.bark.samplesPerMeter * quality) + 1,
            profile.bark.minSamplesPerBranch);
        sampleCount = Mathf.Min(sampleCount, maxNodes - skeleton.Nodes.Count);
        if (sampleCount < 2)
            return -1;

        int segmentIndex = skeleton.Segments.Count;
        int firstNodeIndex = skeleton.Nodes.Count;
        Vector3 direction = FractalTreeMath.NormalizeOrFallback(branch.Direction, context.GrowthUp);
        Vector3 side = FractalTreeMath.AnyPerpendicular(direction);
        Vector3 secondary = Vector3.Cross(direction, side).normalized;
        FractalTreeRandom rng = new FractalTreeRandom(branch.Seed);
        float phase = rng.Range(0f, TwoPi);
        float secondaryPhase = rng.Range(0f, TwoPi);
        float branchWeight = branch.Depth == 0 ? 0.42f : 1f;
        float curveStrength = rules.curvature * branch.Length * 0.16f * branchWeight;
        float noiseStrength = rules.noiseAmplitude * branch.Length * 0.08f * branchWeight;
        float radialBias = rules.radialOutTropism * branch.Length * 0.14f * (branch.Depth == 0 ? 0.18f : 1f);
        float droopBias = rules.gravityDroop * branch.Length * 0.18f * Mathf.Clamp01(branch.Depth / 4f);

        Vector3[] positions = new Vector3[sampleCount];
        float[] radii = new float[sampleCount];

        FractalWeepingModifier weeping = profile.architecture?.weeping;
        bool weepActive = weeping != null && weeping.enabled && branch.Depth >= weeping.minDepth;
        FractalCrownEnvelopeSettings envelopeSettings = profile.architecture?.crownEnvelope;
        bool envelopeActive = envelopeSettings != null && envelopeSettings.IsActive;
        Vector3 envelopeCenter = context.GrowthUp * (envelopeSettings != null ? envelopeSettings.targetHeight * envelopeSettings.verticalCenter : 0f);

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / (sampleCount - 1);
            float envelope = Mathf.Sin(t * Mathf.PI);
            Quaternion twist = Quaternion.AngleAxis((rules.twist * 240f * t) + rng.Range(-8f, 8f), direction);
            Vector3 twistedSide = twist * side;
            Vector3 twistedSecondary = twist * secondary;
            Vector3 position = branch.Start + direction * (branch.Length * t);

            position += twistedSide * (Mathf.Sin(t * Mathf.PI + phase) * curveStrength * envelope);
            position += twistedSecondary * (Mathf.Sin(t * TwoPi + secondaryPhase) * noiseStrength * envelope);
            position += context.GrowthUp * (radialBias * t * t);
            position -= context.GrowthUp * (droopBias * t * t);

            if (weepActive)
            {
                float past = Mathf.Clamp01((t - weeping.archThreshold) / Mathf.Max(0.05f, 1f - weeping.archThreshold));
                float arch = past * past * weeping.archCurvature;
                position -= context.GrowthUp * (arch * branch.Length * weeping.droopStrength);
            }

            if (envelopeActive)
            {
                Vector3 toCenter = envelopeCenter - position;
                Vector3 lateral = Vector3.ProjectOnPlane(toCenter, context.GrowthUp);
                float lateralLen = lateral.magnitude;
                if (lateralLen > envelopeSettings.targetRadius)
                {
                    Vector3 pullDir = lateral / lateralLen;
                    float excess = lateralLen - envelopeSettings.targetRadius;
                    position += pullDir * (excess * envelopeSettings.pullStrength * t * t);
                }
            }

            float taper = FractalTreeMath.Smooth01(t);
            float radius = Mathf.Lerp(branch.StartRadius, branch.EndRadius, taper);
            positions[i] = position;
            radii[i] = Mathf.Max(0.002f, radius);
        }

        float arclength = branch.StartArclength;
        for (int i = 0; i < sampleCount; i++)
        {
            if (i > 0)
                arclength += Vector3.Distance(positions[i - 1], positions[i]);

            Vector3 tangent;
            if (i == 0)
                tangent = positions[1] - positions[0];
            else if (i == sampleCount - 1)
                tangent = positions[i] - positions[i - 1];
            else
                tangent = positions[i + 1] - positions[i - 1];

            skeleton.Nodes.Add(new FractalTreeNode
            {
                Position = positions[i],
                Tangent = FractalTreeMath.NormalizeOrFallback(tangent, direction),
                Radius = radii[i],
                Arclength = arclength,
                NormalizedHeight = 0f,
                ParentIndex = i == 0 ? branch.ParentNodeIndex : firstNodeIndex + i - 1,
                Depth = branch.Depth,
                SegmentIndex = segmentIndex
            });
        }

        skeleton.Segments.Add(new FractalTreeSegment
        {
            FirstNodeIndex = firstNodeIndex,
            NodeCount = sampleCount,
            ParentSegmentIndex = branch.ParentSegmentIndex,
            Depth = branch.Depth,
            Seed = branch.Seed,
            Length = Mathf.Max(0.001f, arclength - branch.StartArclength),
            HasChildren = false,
            FirstRingIndex = -1,
            RingCount = 0
        });

        return segmentIndex;
    }

    private static bool CanCreateChildren(FractalTreeProfile profile, PendingBranch branch, int maxDepth)
    {
        FractalTreeRuleset rules = profile.fractal;
        return branch.Depth < maxDepth
            && branch.Length > rules.terminalLength * 1.8f
            && branch.EndRadius > rules.terminalRadius;
    }

    private static List<PendingBranch> CreateChildren(
        FractalTreeProfile profile,
        FractalTreeGenerationContext context,
        PendingBranch branch,
        int segmentIndex,
        int maxDepth,
        FractalTreeSkeleton skeleton)
    {
        FractalBranchingStrategy strategy = profile.architecture != null
            ? profile.architecture.GetStrategyForDepth(branch.Depth)
            : FractalBranchingStrategy.Monopodial;
        FractalDepthBand band = profile.architecture != null
            ? profile.architecture.GetBandForDepth(branch.Depth)
            : null;

        switch (strategy)
        {
            case FractalBranchingStrategy.Sympodial:
                return CreateChildren_Sympodial(profile, context, branch, segmentIndex, skeleton, band?.sympodial, dichotomous: false);
            case FractalBranchingStrategy.Dichotomous:
                return CreateChildren_Sympodial(profile, context, branch, segmentIndex, skeleton, band?.sympodial, dichotomous: true);
            case FractalBranchingStrategy.Whorled:
                return CreateChildren_Whorled(profile, context, branch, segmentIndex, skeleton, band?.whorled);
            case FractalBranchingStrategy.Columnar:
                return CreateChildren_Columnar(profile, context, branch, segmentIndex, skeleton, band?.columnar);
            case FractalBranchingStrategy.MultiStem:
                return CreateChildren_Monopodial(profile, context, branch, segmentIndex, maxDepth, skeleton);
            case FractalBranchingStrategy.Palmate:
                return null;
            case FractalBranchingStrategy.Monopodial:
            default:
                return CreateChildren_Monopodial(profile, context, branch, segmentIndex, maxDepth, skeleton);
        }
    }

    private static List<PendingBranch> CreateChildren_Columnar(
        FractalTreeProfile profile,
        FractalTreeGenerationContext context,
        PendingBranch branch,
        int segmentIndex,
        FractalTreeSkeleton skeleton,
        FractalColumnarSettings settings)
    {
        FractalTreeRuleset rules = profile.fractal;
        FractalTreeSegment segment = skeleton.Segments[segmentIndex];
        settings ??= new FractalColumnarSettings();

        FractalTreeRandom rng = new FractalTreeRandom(FractalTreeMath.Hash(branch.Seed, (uint)segmentIndex, 0xC014Au));
        int requestedCount = rng.RangeInt(settings.childrenPerLevel.x, settings.childrenPerLevel.y);
        if (requestedCount <= 0)
            return null;

        List<PendingBranch> children = new List<PendingBranch>(requestedCount);

        for (int i = 0; i < requestedCount; i++)
        {
            float distributedT = ((float)i + 0.5f) / requestedCount;
            float hostT = Mathf.Lerp(settings.childStartRange.x, settings.childStartRange.y, distributedT);
            hostT = Mathf.Clamp01(hostT + rng.Range(-0.05f, 0.05f));
            int localHostIndex = Mathf.Clamp(Mathf.RoundToInt(hostT * (segment.NodeCount - 1)), 1, segment.NodeCount - 1);
            int hostNodeIndex = segment.FirstNodeIndex + localHostIndex;
            FractalTreeNode host = skeleton.Nodes[hostNodeIndex];
            Vector3 parentTangent = FractalTreeMath.NormalizeOrFallback(host.Tangent, branch.Direction);
            Vector3 baseNormal = FractalTreeMath.AnyPerpendicular(parentTangent);
            float azimuth = i * FractalTreeMath.GoldenAngleDegrees + rng.Range(-18f, 18f) + branch.Depth * 23.7f;
            Vector3 radial = (Quaternion.AngleAxis(azimuth, parentTangent) * baseNormal).normalized;
            float angle = Mathf.Max(2f, settings.narrowAngleDegrees + rng.Range(-3f, 3f));
            Vector3 angledDirection = Vector3.Slerp(parentTangent, radial, Mathf.Clamp01(angle / 90f)).normalized;
            Vector3 childDirection = FractalTreeMath.NormalizeOrFallback(
                Vector3.Slerp(angledDirection, context.GrowthUp, settings.verticalBias),
                angledDirection);

            float length = branch.Length * rng.Range(settings.lengthDecay.x, settings.lengthDecay.y);
            float startRadius = host.Radius * rng.Range(settings.radiusDecay.x, settings.radiusDecay.y);
            float endRadius = Mathf.Max(rules.terminalRadius * 0.7f, startRadius * rng.Range(0.18f, 0.32f));

            children.Add(new PendingBranch
            {
                Start = host.Position,
                Direction = childDirection,
                Length = length,
                StartRadius = startRadius,
                EndRadius = endRadius,
                StartArclength = host.Arclength,
                Depth = branch.Depth + 1,
                ParentNodeIndex = hostNodeIndex,
                ParentSegmentIndex = segmentIndex,
                Seed = FractalTreeMath.Hash(branch.Seed, (uint)i, (uint)segmentIndex, 0xC01F1Eu)
            });
        }

        ApplyRadiusConservation(children, Mathf.Max(branch.EndRadius, branch.StartRadius), rules.radiusConservation);
        for (int i = children.Count - 1; i >= 0; i--)
        {
            PendingBranch child = children[i];
            if (child.Length <= rules.terminalLength || child.StartRadius <= rules.terminalRadius)
                children.RemoveAt(i);
        }

        return children.Count > 0 ? children : null;
    }

    private static List<PendingBranch> CreateChildren_Sympodial(
        FractalTreeProfile profile,
        FractalTreeGenerationContext context,
        PendingBranch branch,
        int segmentIndex,
        FractalTreeSkeleton skeleton,
        FractalSympodialSettings settings,
        bool dichotomous)
    {
        FractalTreeRuleset rules = profile.fractal;
        FractalTreeSegment segment = skeleton.Segments[segmentIndex];
        settings ??= new FractalSympodialSettings();

        int successorCount = dichotomous ? 2 : Mathf.Clamp(settings.successorCount, 2, 5);
        bool coplanar = dichotomous || settings.coplanar;
        float dominance = dichotomous ? 1f : Mathf.Clamp(settings.dominanceRatio, 0.5f, 1f);

        int hostNodeIndex = segment.FirstNodeIndex + segment.NodeCount - 1;
        FractalTreeNode host = skeleton.Nodes[hostNodeIndex];
        Vector3 parentTangent = FractalTreeMath.NormalizeOrFallback(host.Tangent, branch.Direction);
        Vector3 baseNormal = FractalTreeMath.AnyPerpendicular(parentTangent);

        FractalTreeRandom rng = new FractalTreeRandom(FractalTreeMath.Hash(branch.Seed, (uint)segmentIndex, 0x5717D04Du));

        Vector3 planeAxis = baseNormal;
        if (coplanar)
        {
            float planeRotation = rng.Range(0f, 360f);
            planeAxis = (Quaternion.AngleAxis(planeRotation, parentTangent) * baseNormal).normalized;
        }

        List<PendingBranch> children = new List<PendingBranch>(successorCount);
        for (int i = 0; i < successorCount; i++)
        {
            Vector3 radial;
            if (coplanar && successorCount == 2)
            {
                radial = (planeAxis * (i == 0 ? 1f : -1f)).normalized;
            }
            else if (coplanar)
            {
                float spread = ((float)i / Mathf.Max(1, successorCount - 1)) * 2f - 1f;
                radial = (planeAxis * spread + baseNormal * (1f - Mathf.Abs(spread)) * 0.001f).normalized;
            }
            else
            {
                float azimuth = (360f / successorCount) * i + rng.Range(-12f, 12f);
                radial = (Quaternion.AngleAxis(azimuth, parentTangent) * baseNormal).normalized;
            }

            float forkAngle = rng.Range(settings.forkAngleDegrees.x, settings.forkAngleDegrees.y);
            Vector3 angledDirection = Vector3.Slerp(parentTangent, radial, Mathf.Clamp01(forkAngle / 90f)).normalized;
            Vector3 childDirection = FractalTreeMath.NormalizeOrFallback(
                Vector3.Slerp(angledDirection, context.GrowthUp, settings.verticalReorientation),
                angledDirection);

            float strengthFactor = (successorCount == 1)
                ? 1f
                : Mathf.Lerp(1f, dominance, (float)i / (successorCount - 1));
            float length = branch.Length * strengthFactor * rng.Range(0.85f, 1.0f);
            float startRadius = branch.EndRadius * Mathf.Sqrt(strengthFactor) * rng.Range(0.78f, 0.95f);
            float endRadius = Mathf.Max(rules.terminalRadius * 0.7f, startRadius * rng.Range(0.4f, 0.55f));

            children.Add(new PendingBranch
            {
                Start = host.Position,
                Direction = childDirection,
                Length = length,
                StartRadius = startRadius,
                EndRadius = endRadius,
                StartArclength = host.Arclength,
                Depth = branch.Depth + 1,
                ParentNodeIndex = hostNodeIndex,
                ParentSegmentIndex = segmentIndex,
                Seed = FractalTreeMath.Hash(branch.Seed, (uint)i, (uint)segmentIndex, 0x57317u)
            });
        }

        ApplyRadiusConservation(children, Mathf.Max(branch.EndRadius, branch.StartRadius), rules.radiusConservation);
        for (int i = children.Count - 1; i >= 0; i--)
        {
            PendingBranch child = children[i];
            if (child.Length <= rules.terminalLength * 0.5f || child.StartRadius <= rules.terminalRadius)
                children.RemoveAt(i);
        }

        return children.Count > 0 ? children : null;
    }

    private static List<PendingBranch> CreateChildren_Monopodial(
        FractalTreeProfile profile,
        FractalTreeGenerationContext context,
        PendingBranch branch,
        int segmentIndex,
        int maxDepth,
        FractalTreeSkeleton skeleton)
    {
        FractalTreeRuleset rules = profile.fractal;
        FractalTreeSegment segment = skeleton.Segments[segmentIndex];
        Vector2Int countRange = branch.Depth == 0 ? rules.childrenAtDepth0 : rules.childrenAtDepthN;
        FractalTreeRandom rng = new FractalTreeRandom(FractalTreeMath.Hash(branch.Seed, (uint)segmentIndex, 0xB4A7C4u));
        int requestedCount = rng.RangeInt(countRange.x, countRange.y);
        if (requestedCount <= 0)
            return null;

        float depthAttenuation = Mathf.Lerp(1f, 0.72f, Mathf.Clamp01((branch.Depth + 1f) / Mathf.Max(1f, maxDepth)));
        FractalApicalGradientModifier apical = profile.architecture?.apicalGradient;
        bool apicalActive = apical != null && apical.enabled;
        List<PendingBranch> children = new List<PendingBranch>(requestedCount);

        for (int i = 0; i < requestedCount; i++)
        {
            float distributedT = ((float)i + 0.5f) / requestedCount;
            float hostT = Mathf.Lerp(rules.childStartRange.x, rules.childStartRange.y, distributedT);
            hostT = Mathf.Clamp01(hostT + rng.Range(-0.08f, 0.08f));
            int localHostIndex = Mathf.Clamp(Mathf.RoundToInt(hostT * (segment.NodeCount - 1)), 1, segment.NodeCount - 1);
            int hostNodeIndex = segment.FirstNodeIndex + localHostIndex;
            FractalTreeNode host = skeleton.Nodes[hostNodeIndex];
            Vector3 parentTangent = FractalTreeMath.NormalizeOrFallback(host.Tangent, branch.Direction);
            Vector3 baseNormal = FractalTreeMath.AnyPerpendicular(parentTangent);
            FractalPhyllotaxisSettings phyllotaxis = profile.architecture?.phyllotaxis;
            float baseAzimuth = phyllotaxis != null ? phyllotaxis.StepDegrees(i) : i * FractalTreeMath.GoldenAngleDegrees;
            float azimuth = baseAzimuth
                + rng.Range(rules.azimuthJitterDegrees.x, rules.azimuthJitterDegrees.y)
                + branch.Depth * 31.7f;
            Vector3 radial = (Quaternion.AngleAxis(azimuth, parentTangent) * baseNormal).normalized;
            float angle = rng.Range(rules.branchAngleDegrees.x, rules.branchAngleDegrees.y);
            Vector3 angledDirection = Vector3.Slerp(parentTangent, radial, Mathf.Clamp01(angle / 90f)).normalized;
            Vector3 childDirection = FractalTreeMath.NormalizeOrFallback(
                angledDirection + context.GrowthUp * (rules.radialOutTropism * 0.82f),
                angledDirection);

            float apicalScale = 1f;
            if (apicalActive)
                apicalScale = Mathf.Lerp(1f + apical.baseStrengthening, 1f - apical.tipWeakening, hostT);

            float length = branch.Length * rng.Range(rules.lengthDecay.x, rules.lengthDecay.y) * depthAttenuation * apicalScale;
            float startRadius = host.Radius * rng.Range(rules.radiusDecay.x, rules.radiusDecay.y) * Mathf.Sqrt(Mathf.Max(0.2f, apicalScale));
            float endRadius = Mathf.Max(rules.terminalRadius * 0.7f, startRadius * rng.Range(0.13f, 0.28f));

            children.Add(new PendingBranch
            {
                Start = host.Position,
                Direction = childDirection,
                Length = length,
                StartRadius = startRadius,
                EndRadius = endRadius,
                StartArclength = host.Arclength,
                Depth = branch.Depth + 1,
                ParentNodeIndex = hostNodeIndex,
                ParentSegmentIndex = segmentIndex,
                Seed = FractalTreeMath.Hash(branch.Seed, (uint)i, (uint)segmentIndex, 0x51A7EEDu)
            });
        }

        FractalReiterationModifier reiteration = profile.architecture?.reiteration;
        if (reiteration != null && reiteration.enabled && branch.Depth >= reiteration.minDepth
            && rng.Range(0f, 1f) < reiteration.probabilityPerBranch)
        {
            float hostT = rng.Range(0.18f, 0.55f);
            int localHostIndex = Mathf.Clamp(Mathf.RoundToInt(hostT * (segment.NodeCount - 1)), 1, segment.NodeCount - 1);
            int hostNodeIndex = segment.FirstNodeIndex + localHostIndex;
            FractalTreeNode host = skeleton.Nodes[hostNodeIndex];
            Vector3 parentTangent = FractalTreeMath.NormalizeOrFallback(host.Tangent, branch.Direction);
            Vector3 baseNormal = FractalTreeMath.AnyPerpendicular(parentTangent);
            float azimuth = rng.Range(0f, 360f);
            Vector3 radial = (Quaternion.AngleAxis(azimuth, parentTangent) * baseNormal).normalized;
            Vector3 dir = Vector3.Slerp(parentTangent, context.GrowthUp, 0.65f).normalized;
            dir = FractalTreeMath.NormalizeOrFallback(Vector3.Slerp(dir, radial, 0.18f), dir);

            children.Add(new PendingBranch
            {
                Start = host.Position,
                Direction = dir,
                Length = branch.Length * reiteration.miniTreeScale,
                StartRadius = host.Radius * 0.55f * reiteration.miniTreeScale,
                EndRadius = Mathf.Max(rules.terminalRadius * 0.9f, host.Radius * 0.18f * reiteration.miniTreeScale),
                StartArclength = host.Arclength,
                Depth = Mathf.Max(0, branch.Depth + 1 - reiteration.miniTreeDepth),
                ParentNodeIndex = hostNodeIndex,
                ParentSegmentIndex = segmentIndex,
                Seed = FractalTreeMath.Hash(branch.Seed, (uint)segmentIndex, 0x7E17E5u)
            });
        }

        ApplyRadiusConservation(children, Mathf.Max(branch.EndRadius, branch.StartRadius), rules.radiusConservation);
        for (int i = children.Count - 1; i >= 0; i--)
        {
            PendingBranch child = children[i];
            if (child.Length <= rules.terminalLength || child.StartRadius <= rules.terminalRadius)
                children.RemoveAt(i);
        }

        return children.Count > 0 ? children : null;
    }

    private static List<PendingBranch> CreateChildren_Whorled(
        FractalTreeProfile profile,
        FractalTreeGenerationContext context,
        PendingBranch branch,
        int segmentIndex,
        FractalTreeSkeleton skeleton,
        FractalWhorledSettings settings)
    {
        FractalTreeRuleset rules = profile.fractal;
        FractalTreeSegment segment = skeleton.Segments[segmentIndex];
        settings ??= new FractalWhorledSettings();

        int branchesPerWhorl = Mathf.Clamp(settings.branchesPerWhorl, 2, 8);
        float spacing = Mathf.Clamp(settings.whorlSpacingNormalized, 0.05f, 0.5f);
        float startT = Mathf.Clamp01(settings.startHeightNormalized);

        int whorlCount = Mathf.FloorToInt((1f - startT) / spacing);
        if (whorlCount <= 0)
            return null;

        FractalTreeRandom rng = new FractalTreeRandom(FractalTreeMath.Hash(branch.Seed, (uint)segmentIndex, 0xC44A1u));
        float perWhorlAzStep = (360f / branchesPerWhorl) * Mathf.Clamp01(settings.perWhorlAzimuthOffset);
        List<PendingBranch> children = new List<PendingBranch>(whorlCount * branchesPerWhorl);

        for (int w = 0; w < whorlCount; w++)
        {
            float hostT = startT + (w + 1) * spacing;
            if (hostT >= 1f)
                break;
            int localHostIndex = Mathf.Clamp(Mathf.RoundToInt(hostT * (segment.NodeCount - 1)), 1, segment.NodeCount - 1);
            int hostNodeIndex = segment.FirstNodeIndex + localHostIndex;
            FractalTreeNode host = skeleton.Nodes[hostNodeIndex];
            Vector3 parentTangent = FractalTreeMath.NormalizeOrFallback(host.Tangent, branch.Direction);
            Vector3 baseNormal = FractalTreeMath.AnyPerpendicular(parentTangent);

            float verticalT = (whorlCount > 1) ? (float)w / (whorlCount - 1) : 0f;
            float lengthScale = Mathf.Lerp(1f, 0.35f, verticalT);

            for (int k = 0; k < branchesPerWhorl; k++)
            {
                float azimuth = (360f / branchesPerWhorl) * k + perWhorlAzStep * w
                    + rng.Range(settings.azimuthJitterDegrees.x, settings.azimuthJitterDegrees.y);
                Vector3 radial = (Quaternion.AngleAxis(azimuth, parentTangent) * baseNormal).normalized;
                float angle = rng.Range(settings.whorlAngleDegrees.x, settings.whorlAngleDegrees.y);
                Vector3 angledDirection = Vector3.Slerp(parentTangent, radial, Mathf.Clamp01(angle / 90f)).normalized;

                float length = branch.Length * rng.Range(rules.lengthDecay.x, rules.lengthDecay.y) * lengthScale;
                float startRadius = host.Radius * rng.Range(rules.radiusDecay.x, rules.radiusDecay.y);
                float endRadius = Mathf.Max(rules.terminalRadius * 0.7f, startRadius * rng.Range(0.13f, 0.28f));

                children.Add(new PendingBranch
                {
                    Start = host.Position,
                    Direction = angledDirection,
                    Length = length,
                    StartRadius = startRadius,
                    EndRadius = endRadius,
                    StartArclength = host.Arclength,
                    Depth = branch.Depth + 1,
                    ParentNodeIndex = hostNodeIndex,
                    ParentSegmentIndex = segmentIndex,
                    Seed = FractalTreeMath.Hash(branch.Seed, (uint)(w * 31 + k), (uint)segmentIndex, 0x117D5u)
                });
            }
        }

        ApplyRadiusConservation(children, Mathf.Max(branch.EndRadius, branch.StartRadius), rules.radiusConservation);
        for (int i = children.Count - 1; i >= 0; i--)
        {
            PendingBranch child = children[i];
            if (child.Length <= rules.terminalLength || child.StartRadius <= rules.terminalRadius)
                children.RemoveAt(i);
        }

        return children.Count > 0 ? children : null;
    }

    private static void ApplyRadiusConservation(List<PendingBranch> children, float parentRadius, float conservation)
    {
        float sum = 0f;
        for (int i = 0; i < children.Count; i++)
            sum += children[i].StartRadius * children[i].StartRadius;

        float allowed = parentRadius * parentRadius * conservation;
        if (sum <= allowed || sum <= 1e-8f)
            return;

        float scale = Mathf.Sqrt(allowed / sum);
        for (int i = 0; i < children.Count; i++)
        {
            PendingBranch child = children[i];
            child.StartRadius *= scale;
            child.EndRadius *= scale;
            children[i] = child;
        }
    }

    private static void ComputeBoundsAndHeights(FractalTreeSkeleton skeleton, Vector3 growthUp)
    {
        if (skeleton.Nodes.Count == 0)
        {
            skeleton.LocalBounds = new Bounds(Vector3.zero, Vector3.zero);
            return;
        }

        Bounds bounds = new Bounds(skeleton.Nodes[0].Position, Vector3.zero);
        float minHeight = float.PositiveInfinity;
        float maxHeight = float.NegativeInfinity;

        for (int i = 0; i < skeleton.Nodes.Count; i++)
        {
            FractalTreeNode node = skeleton.Nodes[i];
            bounds.Encapsulate(new Bounds(node.Position, Vector3.one * node.Radius * 2f));
            float projectedHeight = Vector3.Dot(node.Position, growthUp);
            minHeight = Mathf.Min(minHeight, projectedHeight);
            maxHeight = Mathf.Max(maxHeight, projectedHeight);
        }

        float height = Mathf.Max(0.001f, maxHeight - minHeight);
        for (int i = 0; i < skeleton.Nodes.Count; i++)
        {
            FractalTreeNode node = skeleton.Nodes[i];
            node.NormalizedHeight = Mathf.Clamp01((Vector3.Dot(node.Position, growthUp) - minHeight) / height);
            skeleton.Nodes[i] = node;
        }

        skeleton.LocalBounds = bounds;
        skeleton.Height = height;
        skeleton.BoundsRadius = bounds.extents.magnitude;
    }

    private static void ExtractTerminals(FractalTreeProfile profile, FractalTreeGenerationContext context, FractalTreeSkeleton skeleton)
    {
        FractalLeafClusterSettings clusterSettings = profile.foliage.clusters;
        bool palmateAtRoot = profile.architecture != null
            && profile.architecture.GetStrategyForDepth(0) == FractalBranchingStrategy.Palmate;

        for (int i = 0; i < skeleton.Segments.Count; i++)
        {
            FractalTreeSegment segment = skeleton.Segments[i];
            if (segment.HasChildren)
                continue;
            if (segment.Depth == 0 && skeleton.Segments.Count > 1 && !palmateAtRoot)
                continue;

            FractalTreeNode tip = skeleton.Nodes[segment.FirstNodeIndex + segment.NodeCount - 1];
            FractalTreeRandom rng = new FractalTreeRandom(FractalTreeMath.Hash(segment.Seed, (uint)i, 0x7EAFu));
            Vector3 jitter = FractalTreeMath.ProjectOnPlaneOrFallback(rng.UnitVector(), tip.Tangent, context.GrowthUp) * 0.18f;
            Vector3 normal = FractalTreeMath.NormalizeOrFallback(
                tip.Tangent * clusterSettings.forwardWeight + context.GrowthUp * clusterSettings.radialUpWeight + jitter,
                context.GrowthUp);

            float scale;
            if (segment.Depth == 0 && palmateAtRoot)
            {
                FractalDepthBand band = profile.architecture.GetBandForDepth(0);
                FractalPalmateSettings palm = band?.palmate ?? new FractalPalmateSettings();
                normal = context.GrowthUp;
                scale = Mathf.Max(1f, palm.crownRadius);
            }
            else
            {
                scale = rng.Range(clusterSettings.scaleRange.x, clusterSettings.scaleRange.y);
            }

            skeleton.Terminals.Add(new FractalTerminalNode
            {
                Position = tip.Position,
                Tangent = tip.Tangent,
                Normal = normal,
                Radius = tip.Radius,
                Scale = scale,
                SegmentIndex = i
            });
        }
    }
}

internal static class FractalBranchRingBuilder
{
    public static List<FractalBranchRing> Build(FractalTreeProfile profile, FractalTreeSkeleton skeleton, FractalTreeGenerationContext context)
    {
        List<FractalBranchRing> rings = new List<FractalBranchRing>(skeleton.Nodes.Count);

        for (int segmentIndex = 0; segmentIndex < skeleton.Segments.Count; segmentIndex++)
        {
            FractalTreeSegment segment = skeleton.Segments[segmentIndex];
            if (segment.NodeCount <= 0)
                continue;

            int firstRingIndex = rings.Count;
            FractalTreeNode firstNode = skeleton.Nodes[segment.FirstNodeIndex];
            Vector3 previousTangent = FractalTreeMath.NormalizeOrFallback(firstNode.Tangent, context.GrowthUp);
            Vector3 normal = FractalTreeMath.ProjectOnPlaneOrFallback(context.GrowthUp, previousTangent, previousTangent);
            Vector3 binormal = Vector3.Cross(normal, previousTangent).normalized;

            for (int localNodeIndex = 0; localNodeIndex < segment.NodeCount; localNodeIndex++)
            {
                FractalTreeNode node = skeleton.Nodes[segment.FirstNodeIndex + localNodeIndex];
                Vector3 tangent = FractalTreeMath.NormalizeOrFallback(node.Tangent, previousTangent);
                if (localNodeIndex > 0)
                {
                    Quaternion transport = Quaternion.FromToRotation(previousTangent, tangent);
                    normal = transport * normal;
                    normal = Vector3.ProjectOnPlane(normal, tangent);
                    if (normal.sqrMagnitude < 1e-8f)
                        normal = FractalTreeMath.AnyPerpendicular(tangent);
                    else
                        normal.Normalize();

                    binormal = Vector3.Cross(normal, tangent).normalized;
                }

                rings.Add(new FractalBranchRing
                {
                    Center = node.Position,
                    Tangent = tangent,
                    Normal = normal,
                    Binormal = binormal,
                    Radius = node.Radius,
                    Arclength = node.Arclength,
                    NormalizedHeight = node.NormalizedHeight,
                    SegmentIndex = segmentIndex,
                    Depth = segment.Depth,
                    RingIndexInSegment = localNodeIndex
                });

                previousTangent = tangent;
            }

            segment.FirstRingIndex = firstRingIndex;
            segment.RingCount = rings.Count - firstRingIndex;
            skeleton.Segments[segmentIndex] = segment;
        }

        return rings;
    }
}

internal static class FractalTreeMeshBuilder
{
    private static readonly Color DefaultColor = Color.white;

    public static Mesh Build(
        FractalTreeProfile profile,
        FractalTreeSkeleton skeleton,
        List<FractalBranchRing> rings,
        FractalTreeGenerationContext context,
        out int foliageSubmeshIndex)
    {
        List<Vector3> vertices = new List<Vector3>(rings.Count * 12);
        List<Vector3> normals = new List<Vector3>(rings.Count * 12);
        List<Vector2> uvs = new List<Vector2>(rings.Count * 12);
        List<Vector4> data = new List<Vector4>(rings.Count * 12);
        List<Color> colors = new List<Color>(rings.Count * 12);
        List<Vector4> tangents = new List<Vector4>(rings.Count * 12);
        List<int> barkTriangles = new List<int>(rings.Count * 48);
        List<int> foliageTriangles = new List<int>();

        float quality = profile.lod.GetQuality(context.LodIndex);
        AddBark(profile, skeleton, rings, quality, vertices, normals, uvs, data, colors, tangents, barkTriangles);

        switch (profile.foliage.mode)
        {
            case FractalTreeFoliageMode.TerminalClusterCanopy:
                AddTerminalClusters(profile, skeleton, context, vertices, normals, uvs, data, colors, tangents, foliageTriangles);
                break;
            case FractalTreeFoliageMode.PineShellAlongBranches:
                AddPineShell(profile, skeleton, rings, quality, vertices, normals, uvs, data, colors, tangents, foliageTriangles);
                break;
        }

        Mesh mesh = new Mesh
        {
            name = profile.displayName + " Fractal Tree",
            indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
            hideFlags = HideFlags.DontSave
        };

        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTangents(tangents);
        mesh.SetColors(colors);
        mesh.SetUVs(0, uvs);
        mesh.SetUVs(1, data);

        bool hasFoliage = foliageTriangles.Count > 0;
        foliageSubmeshIndex = hasFoliage ? 1 : -1;
        mesh.subMeshCount = hasFoliage ? 2 : 1;
        mesh.SetTriangles(barkTriangles, 0, true);
        if (hasFoliage)
            mesh.SetTriangles(foliageTriangles, 1, true);

        mesh.RecalculateBounds();
        return mesh;
    }

    private static void AddBark(
        FractalTreeProfile profile,
        FractalTreeSkeleton skeleton,
        List<FractalBranchRing> rings,
        float quality,
        List<Vector3> vertices,
        List<Vector3> normals,
        List<Vector2> uvs,
        List<Vector4> data,
        List<Color> colors,
        List<Vector4> tangents,
        List<int> triangles)
    {
        for (int segmentIndex = 0; segmentIndex < skeleton.Segments.Count; segmentIndex++)
        {
            FractalTreeSegment segment = skeleton.Segments[segmentIndex];
            if (segment.RingCount < 2)
                continue;

            int baseRadialSegments = segment.Depth == 0 ? profile.bark.trunkRadialSegments : profile.bark.branchRadialSegments;
            int radialSegments = Mathf.Max(3, Mathf.RoundToInt(baseRadialSegments * quality));
            int ringStride = radialSegments + 1;
            int estimatedVertices = segment.RingCount * ringStride + (radialSegments + 2) * 2;
            if (!HasVertexBudget(profile, vertices.Count, estimatedVertices))
                break;

            int firstVertex = vertices.Count;
            FractalBranchRing firstRing = rings[segment.FirstRingIndex];

            for (int localRingIndex = 0; localRingIndex < segment.RingCount; localRingIndex++)
            {
                FractalBranchRing ring = rings[segment.FirstRingIndex + localRingIndex];
                float radius = ring.Radius * GetCollarScale(profile.bark, ring, firstRing, segment);
                float arclength = profile.bark.resetVPerBranch ? ring.Arclength - firstRing.Arclength : ring.Arclength;
                float v = arclength / profile.bark.uvMetersPerTile;

                for (int s = 0; s <= radialSegments; s++)
                {
                    float u = (float)s / radialSegments;
                    float angle = u * Mathf.PI * 2f;
                    Vector3 radial = ring.Normal * Mathf.Cos(angle) + ring.Binormal * Mathf.Sin(angle);
                    AddVertex(
                        ring.Center + radial * radius,
                        radial,
                        new Vector4(ring.Tangent.x, ring.Tangent.y, ring.Tangent.z, 1f),
                        new Vector2(u, v),
                        new Vector4(segment.Depth, ring.NormalizedHeight, ring.Radius, 0f),
                        DefaultColor,
                        vertices,
                        normals,
                        uvs,
                        data,
                        colors,
                        tangents);
                }
            }

            for (int localRingIndex = 0; localRingIndex < segment.RingCount - 1; localRingIndex++)
            {
                int r0 = firstVertex + localRingIndex * ringStride;
                int r1 = firstVertex + (localRingIndex + 1) * ringStride;
                for (int s = 0; s < radialSegments; s++)
                {
                    int a = r0 + s;
                    int b = r0 + s + 1;
                    int c = r1 + s;
                    int d = r1 + s + 1;
                    triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    triangles.Add(b); triangles.Add(c); triangles.Add(d);
                }
            }

            if (segment.Depth == 0 && segment.ParentSegmentIndex < 0)
                AddCap(rings[segment.FirstRingIndex], firstVertex, radialSegments, -firstRing.Tangent, true, vertices, normals, uvs, data, colors, tangents, triangles);

            if (!segment.HasChildren)
            {
                int lastRingStart = firstVertex + (segment.RingCount - 1) * ringStride;
                FractalBranchRing lastRing = rings[segment.FirstRingIndex + segment.RingCount - 1];
                AddCap(lastRing, lastRingStart, radialSegments, lastRing.Tangent, false, vertices, normals, uvs, data, colors, tangents, triangles);
            }
        }
    }

    private static float GetCollarScale(FractalBarkMeshSettings settings, FractalBranchRing ring, FractalBranchRing firstRing, FractalTreeSegment segment)
    {
        if (segment.Depth == 0 || settings.branchCollarLength <= 0f)
            return 1f;

        float distanceFromBase = Mathf.Max(0f, ring.Arclength - firstRing.Arclength);
        float t = Mathf.Clamp01(distanceFromBase / settings.branchCollarLength);
        return Mathf.Lerp(settings.branchCollarRadiusScale, 1f, FractalTreeMath.Smooth01(t));
    }

    private static void AddCap(
        FractalBranchRing ring,
        int ringStart,
        int radialSegments,
        Vector3 capNormal,
        bool bottom,
        List<Vector3> vertices,
        List<Vector3> normals,
        List<Vector2> uvs,
        List<Vector4> data,
        List<Color> colors,
        List<Vector4> tangents,
        List<int> triangles)
    {
        int centerIndex = vertices.Count;
        AddVertex(
            ring.Center,
            capNormal,
            new Vector4(ring.Tangent.x, ring.Tangent.y, ring.Tangent.z, 1f),
            new Vector2(0.5f, 0.5f),
            new Vector4(ring.Depth, ring.NormalizedHeight, ring.Radius, 0f),
            DefaultColor,
            vertices,
            normals,
            uvs,
            data,
            colors,
            tangents);

        int capRingStart = vertices.Count;
        for (int s = 0; s <= radialSegments; s++)
        {
            vertices.Add(vertices[ringStart + s]);
            normals.Add(capNormal);
            tangents.Add(new Vector4(ring.Tangent.x, ring.Tangent.y, ring.Tangent.z, 1f));
            uvs.Add(new Vector2((float)s / radialSegments, 0.5f));
            data.Add(new Vector4(ring.Depth, ring.NormalizedHeight, ring.Radius, 0f));
            colors.Add(DefaultColor);
        }

        for (int s = 0; s < radialSegments; s++)
        {
            int a = capRingStart + s;
            int b = capRingStart + s + 1;
            if (bottom)
            {
                triangles.Add(centerIndex); triangles.Add(b); triangles.Add(a);
            }
            else
            {
                triangles.Add(centerIndex); triangles.Add(a); triangles.Add(b);
            }
        }
    }

    private static void AddTerminalClusters(
        FractalTreeProfile profile,
        FractalTreeSkeleton skeleton,
        FractalTreeGenerationContext context,
        List<Vector3> vertices,
        List<Vector3> normals,
        List<Vector2> uvs,
        List<Vector4> data,
        List<Color> colors,
        List<Vector4> tangents,
        List<int> triangles)
    {
        FractalLeafClusterSettings settings = profile.foliage.clusters;
        bool hasLeafMesh = TryReadLeafMesh(
            profile.leafMesh,
            out Vector3[] leafVertices,
            out int[] leafTriangles,
            out Vector3[] leafNormals,
            out Vector2[] leafUvs,
            out Color[] leafColors,
            out bool leafHasNormals,
            out bool leafHasUvs,
            out bool leafHasColors,
            out Vector3 leafCenter,
            out Vector3 leafFaceNormal);
        float maxAxisScale = Mathf.Max(settings.axisScale.x, Mathf.Max(settings.axisScale.y, settings.axisScale.z));

        for (int terminalIndex = 0; terminalIndex < skeleton.Terminals.Count; terminalIndex++)
        {
            FractalTerminalNode terminal = skeleton.Terminals[terminalIndex];
            FractalTreeRandom rng = new FractalTreeRandom(FractalTreeMath.Hash(context.Seed, (uint)terminalIndex, 0x1EAFu));
            Quaternion frame = FractalTreeMath.SafeLookRotation(terminal.Tangent, terminal.Normal);
            Vector3 clusterCenter = terminal.Position + terminal.Tangent * settings.terminalOffset;
            float clusterRadius = rng.Range(settings.radiusRange.x, settings.radiusRange.y) * terminal.Scale;
            float clusterDataRadius = Mathf.Max(0.001f, clusterRadius * maxAxisScale);
            int cardCount = rng.RangeInt(settings.cardsPerTerminal.x, settings.cardsPerTerminal.y);

            for (int cardIndex = 0; cardIndex < cardCount; cardIndex++)
            {
                int additionalVertexCount = hasLeafMesh ? leafVertices.Length : 4;
                if (!HasVertexBudget(profile, vertices.Count, additionalVertexCount))
                    return;

                Vector3 localOffset = Vector3.Scale(rng.InsideUnitSphere(), settings.axisScale) * clusterRadius;
                Vector3 cardCenter = clusterCenter + frame * localOffset;
                Vector3 outward = FractalTreeMath.NormalizeOrFallback(cardCenter - clusterCenter, terminal.Normal);
                Vector3 cardNormal = Vector3.Slerp(terminal.Normal, outward, settings.sphericalNormalStrength).normalized;
                cardNormal = FractalTreeMath.NormalizeOrFallback(
                    cardNormal + context.GrowthUp * (settings.radialUpWeight * 0.22f) + terminal.Tangent * (settings.forwardWeight * 0.18f),
                    cardNormal);
                Quaternion cardTwist = Quaternion.AngleAxis(rng.Range(0f, 360f), cardNormal);
                Vector3 right = cardTwist * FractalTreeMath.AnyPerpendicular(cardNormal);
                Vector3 up = Vector3.Cross(cardNormal, right).normalized;
                float halfSize = settings.cardSize * terminal.Scale * rng.Range(0.72f, 1.28f) * 0.5f;

                if (hasLeafMesh)
                {
                    Quaternion normalRotation = Quaternion.FromToRotation(leafFaceNormal, cardNormal);
                    Quaternion finalRotation = Quaternion.AngleAxis(rng.Range(0f, 360f), cardNormal) * normalRotation;
                    float meshScale = settings.cardSize * terminal.Scale * rng.Range(settings.scaleRange.x, settings.scaleRange.y) * rng.Range(0.72f, 1.28f);
                    AddLeafMeshCard(
                        cardCenter,
                        clusterCenter,
                        clusterDataRadius,
                        finalRotation,
                        meshScale,
                        leafVertices,
                        leafTriangles,
                        leafNormals,
                        leafUvs,
                        leafColors,
                        leafHasNormals,
                        leafHasUvs,
                        leafHasColors,
                        leafCenter,
                        leafFaceNormal,
                        vertices,
                        normals,
                        uvs,
                        data,
                        colors,
                        tangents,
                        triangles);
                    continue;
                }

                int baseIndex = vertices.Count;
                AddClusterVertex(cardCenter - right * halfSize - up * halfSize, clusterCenter, clusterDataRadius, cardNormal, new Vector2(0f, 0f), settings, vertices, normals, uvs, data, colors, tangents);
                AddClusterVertex(cardCenter + right * halfSize - up * halfSize, clusterCenter, clusterDataRadius, cardNormal, new Vector2(1f, 0f), settings, vertices, normals, uvs, data, colors, tangents);
                AddClusterVertex(cardCenter + right * halfSize + up * halfSize, clusterCenter, clusterDataRadius, cardNormal, new Vector2(1f, 1f), settings, vertices, normals, uvs, data, colors, tangents);
                AddClusterVertex(cardCenter - right * halfSize + up * halfSize, clusterCenter, clusterDataRadius, cardNormal, new Vector2(0f, 1f), settings, vertices, normals, uvs, data, colors, tangents);

                triangles.Add(baseIndex); triangles.Add(baseIndex + 1); triangles.Add(baseIndex + 2);
                triangles.Add(baseIndex); triangles.Add(baseIndex + 2); triangles.Add(baseIndex + 3);
            }
        }
    }

    private static void AddClusterVertex(
        Vector3 position,
        Vector3 clusterCenter,
        float clusterDataRadius,
        Vector3 cardNormal,
        Vector2 uv,
        FractalLeafClusterSettings settings,
        List<Vector3> vertices,
        List<Vector3> normals,
        List<Vector2> uvs,
        List<Vector4> data,
        List<Color> colors,
        List<Vector4> tangents)
    {
        Vector3 sphericalNormal = FractalTreeMath.NormalizeOrFallback(position - clusterCenter, cardNormal);
        Vector3 normal = Vector3.Slerp(cardNormal, sphericalNormal, settings.sphericalNormalStrength).normalized;
        AddVertex(
            position,
            normal,
            new Vector4(cardNormal.x, cardNormal.y, cardNormal.z, 1f),
            uv,
            new Vector4(clusterCenter.x, clusterCenter.y, clusterCenter.z, clusterDataRadius),
            DefaultColor,
            vertices,
            normals,
            uvs,
            data,
            colors,
            tangents);
    }

    private static void AddLeafMeshCard(
        Vector3 cardCenter,
        Vector3 clusterCenter,
        float clusterDataRadius,
        Quaternion rotation,
        float scale,
        Vector3[] leafVertices,
        int[] leafTriangles,
        Vector3[] leafNormals,
        Vector2[] leafUvs,
        Color[] leafColors,
        bool hasNormals,
        bool hasUvs,
        bool hasColors,
        Vector3 leafCenter,
        Vector3 leafFaceNormal,
        List<Vector3> vertices,
        List<Vector3> normals,
        List<Vector2> uvs,
        List<Vector4> data,
        List<Color> colors,
        List<Vector4> tangents,
        List<int> triangles)
    {
        int baseIndex = vertices.Count;
        Vector3 faceNormal = FractalTreeMath.NormalizeOrFallback(rotation * leafFaceNormal, Vector3.up);
        Vector4 faceTangent = new Vector4(faceNormal.x, faceNormal.y, faceNormal.z, 1f);
        Vector4 clusterData = new Vector4(clusterCenter.x, clusterCenter.y, clusterCenter.z, clusterDataRadius);

        for (int i = 0; i < leafVertices.Length; i++)
        {
            Vector3 position = cardCenter + rotation * ((leafVertices[i] - leafCenter) * scale);
            Vector3 normal = hasNormals ? rotation * leafNormals[i] : faceNormal;
            AddVertex(
                position,
                normal,
                faceTangent,
                hasUvs ? leafUvs[i] : Vector2.zero,
                clusterData,
                hasColors ? leafColors[i] : DefaultColor,
                vertices,
                normals,
                uvs,
                data,
                colors,
                tangents);
        }

        for (int i = 0; i < leafTriangles.Length; i++)
            triangles.Add(baseIndex + leafTriangles[i]);
    }

    private static bool TryReadLeafMesh(
        Mesh leafMesh,
        out Vector3[] vertices,
        out int[] triangles,
        out Vector3[] normals,
        out Vector2[] uvs,
        out Color[] colors,
        out bool hasNormals,
        out bool hasUvs,
        out bool hasColors,
        out Vector3 center,
        out Vector3 faceNormal)
    {
        vertices = null;
        triangles = null;
        normals = null;
        uvs = null;
        colors = null;
        hasNormals = false;
        hasUvs = false;
        hasColors = false;
        center = Vector3.zero;
        faceNormal = Vector3.forward;

        if (leafMesh == null)
            return false;

        try
        {
            vertices = leafMesh.vertices;
            triangles = leafMesh.triangles;
            if (vertices == null || vertices.Length == 0 || triangles == null || triangles.Length == 0)
                return false;

            normals = leafMesh.normals;
            uvs = leafMesh.uv;
            colors = leafMesh.colors;
            hasNormals = normals != null && normals.Length == vertices.Length;
            hasUvs = uvs != null && uvs.Length == vertices.Length;
            hasColors = colors != null && colors.Length == vertices.Length;
            center = leafMesh.bounds.center;
            faceNormal = CalculateLeafFaceNormal(vertices, triangles, normals, hasNormals);
            return true;
        }
        catch (UnityException)
        {
            vertices = null;
            triangles = null;
            normals = null;
            uvs = null;
            colors = null;
            hasNormals = false;
            hasUvs = false;
            hasColors = false;
            center = Vector3.zero;
            faceNormal = Vector3.forward;
            return false;
        }
    }

    private static Vector3 CalculateLeafFaceNormal(Vector3[] vertices, int[] triangles, Vector3[] normals, bool hasNormals)
    {
        for (int i = 0; i <= triangles.Length - 3; i += 3)
        {
            int a = triangles[i];
            int b = triangles[i + 1];
            int c = triangles[i + 2];
            if (a < 0 || a >= vertices.Length || b < 0 || b >= vertices.Length || c < 0 || c >= vertices.Length)
                continue;

            Vector3 normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            if (normal.sqrMagnitude > 1e-8f)
                return normal.normalized;
        }

        if (hasNormals)
        {
            Vector3 normalSum = Vector3.zero;
            for (int i = 0; i < normals.Length; i++)
                normalSum += normals[i];
            if (normalSum.sqrMagnitude > 1e-8f)
                return normalSum.normalized;
        }

        return Vector3.forward;
    }

    private static void AddPineShell(
        FractalTreeProfile profile,
        FractalTreeSkeleton skeleton,
        List<FractalBranchRing> rings,
        float quality,
        List<Vector3> vertices,
        List<Vector3> normals,
        List<Vector2> uvs,
        List<Vector4> data,
        List<Color> colors,
        List<Vector4> tangents,
        List<int> triangles)
    {
        FractalPineShellSettings settings = profile.foliage.pineShell;
        int radialSegments = Mathf.Max(4, Mathf.RoundToInt(settings.radialSegments * quality));
        int ringStride = radialSegments + 1;

        for (int segmentIndex = 0; segmentIndex < skeleton.Segments.Count; segmentIndex++)
        {
            FractalTreeSegment segment = skeleton.Segments[segmentIndex];
            if (segment.RingCount < 2)
                continue;

            List<int> shellRingStarts = new List<int>(segment.RingCount);
            List<int> shellRingIndices = new List<int>(segment.RingCount);
            for (int localRingIndex = 0; localRingIndex < segment.RingCount; localRingIndex++)
            {
                FractalBranchRing ring = rings[segment.FirstRingIndex + localRingIndex];
                float coverage = segment.Depth == 0 ? settings.trunkCoverage : settings.branchCoverage;
                float heightT = Mathf.InverseLerp(settings.startHeightNormalized, Mathf.Min(1f, settings.startHeightNormalized + 0.18f), ring.NormalizedHeight);
                float heightMask = FractalTreeMath.Smooth01(heightT);
                float shellMask = Mathf.Clamp01(heightMask * coverage);
                if (shellMask <= 0.01f)
                    continue;
                if (!HasVertexBudget(profile, vertices.Count, ringStride))
                    return;

                int ringStart = vertices.Count;
                shellRingStarts.Add(ringStart);
                shellRingIndices.Add(localRingIndex);
                float v = ring.Arclength / settings.uvMetersPerTile;
                float shellBaseRadius = ring.Radius + settings.needleLength * settings.needleRadiusScale * shellMask;

                for (int s = 0; s <= radialSegments; s++)
                {
                    float u = (float)s / radialSegments;
                    float angle = u * Mathf.PI * 2f;
                    Vector3 radial = ring.Normal * Mathf.Cos(angle) + ring.Binormal * Mathf.Sin(angle);
                    float noise = 1f + Mathf.Sin(segmentIndex * 17.17f + localRingIndex * 2.31f + s * 4.77f) * settings.silhouetteNoise;
                    Vector3 position = ring.Center + radial * (shellBaseRadius * noise);
                    Vector3 normal = Vector3.Slerp(ring.Tangent, radial, settings.normalOutwardBias).normalized;
                    Color color = new Color(1f, 1f, 1f, shellMask);
                    AddVertex(
                        position,
                        normal,
                        new Vector4(ring.Tangent.x, ring.Tangent.y, ring.Tangent.z, 1f),
                        new Vector2(u, v),
                        new Vector4(segment.Depth, ring.NormalizedHeight, shellMask, 0f),
                        color,
                        vertices,
                        normals,
                        uvs,
                        data,
                        colors,
                        tangents);
                }
            }

            for (int ringIndex = 0; ringIndex < shellRingStarts.Count - 1; ringIndex++)
            {
                if (shellRingIndices[ringIndex + 1] != shellRingIndices[ringIndex] + 1)
                    continue;

                int r0 = shellRingStarts[ringIndex];
                int r1 = shellRingStarts[ringIndex + 1];
                if (r1 - r0 != ringStride)
                    continue;

                for (int s = 0; s < radialSegments; s++)
                {
                    int a = r0 + s;
                    int b = r0 + s + 1;
                    int c = r1 + s;
                    int d = r1 + s + 1;
                    triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    triangles.Add(b); triangles.Add(c); triangles.Add(d);
                }
            }
        }
    }

    private static void AddVertex(
        Vector3 position,
        Vector3 normal,
        Vector4 tangent,
        Vector2 uv,
        Vector4 packedData,
        Color color,
        List<Vector3> vertices,
        List<Vector3> normals,
        List<Vector2> uvs,
        List<Vector4> data,
        List<Color> colors,
        List<Vector4> tangents)
    {
        vertices.Add(position);
        normals.Add(FractalTreeMath.NormalizeOrFallback(normal, Vector3.up));
        tangents.Add(tangent);
        uvs.Add(uv);
        data.Add(packedData);
        colors.Add(color);
    }

    private static bool HasVertexBudget(FractalTreeProfile profile, int currentVertexCount, int additionalVertexCount)
    {
        return currentVertexCount + additionalVertexCount <= profile.budget.maxMeshVertices;
    }
}
