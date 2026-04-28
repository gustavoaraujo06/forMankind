using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

public static class TreeSkeletonGenerator
{
    public static TreeSkeleton Generate(TreeSettings settings, int seed, TreeGenerationVariant variant)
    {
        settings = settings != null ? settings : TreeSettings.CreateRuntimeDefault();
        EnsureSettings(settings);

        Random random = new Random(seed);
        TreeSkeleton skeleton = new TreeSkeleton();
        List<int> trunkIndices = GenerateTrunk(skeleton, settings, variant, random);

        GenerateRoots(skeleton, settings, variant, random);
        GeneratePrimaryBranches(skeleton, trunkIndices, settings, variant, random);
        GenerateLeafPoints(skeleton, settings, variant, random);

        return skeleton;
    }

    private static List<int> GenerateTrunk(TreeSkeleton skeleton, TreeSettings settings, TreeGenerationVariant variant, Random random)
    {
        TreeTrunkSettings trunk = settings.trunk;
        int segmentCount = Mathf.Max(2, settings.geometryDetail != null ? Mathf.Max(trunk.segmentCount, settings.geometryDetail.trunkLengthSegments) : trunk.segmentCount);
        float height = Mathf.Max(0.1f, Range(random, trunk.heightRange) * variant.heightScale);
        float baseRadius = Mathf.Max(0.02f, Range(random, trunk.baseRadiusRange) * variant.radiusScale);
        float topRadius = Mathf.Max(0.01f, baseRadius * Mathf.Clamp(trunk.topRadiusScale, 0.02f, 0.8f));

        Vector3 leanDirection = RandomHorizontalDirection(random);
        Vector3 curveDirection = (leanDirection + variant.asymmetryDirection * settings.variation.asymmetry).normalized;
        if (curveDirection.sqrMagnitude < 0.001f)
            curveDirection = Vector3.forward;

        Vector3 current = Vector3.zero;
        Vector3 direction = (Vector3.up + leanDirection * trunk.lean * variant.curvatureScale).normalized;
        List<int> trunkIndices = new List<int>(segmentCount);

        for (int i = 0; i < segmentCount; i++)
        {
            float t0 = i / (float)segmentCount;
            float t1 = (i + 1) / (float)segmentCount;
            float curve = Mathf.Sin(t1 * Mathf.PI) * trunk.curvature * variant.curvatureScale;
            Vector3 targetDirection = (Vector3.up + curveDirection * curve + leanDirection * trunk.lean).normalized;
            direction = Vector3.Slerp(direction, targetDirection, 0.55f).normalized;

            Vector3 next = current + direction * (height / segmentCount);
            float startRadius = Mathf.Lerp(baseRadius * settings.roots.baseFlareMultiplier, topRadius, Mathf.Pow(t0, 0.85f));
            float endRadius = Mathf.Lerp(baseRadius * settings.roots.baseFlareMultiplier, topRadius, Mathf.Pow(t1, 0.85f));

            BranchNode node = new BranchNode
            {
                start = current,
                end = next,
                direction = direction,
                startRadius = startRadius,
                endRadius = endRadius,
                depth = 0,
                parentIndex = trunkIndices.Count > 0 ? trunkIndices[trunkIndices.Count - 1] : -1,
                segmentIndex = i,
                isTrunk = true
            };

            int index = skeleton.branches.Count;
            skeleton.branches.Add(node);
            trunkIndices.Add(index);
            current = next;
        }

        if (settings.style == TreeStyle.Shrub)
            GenerateShrubBaseStems(skeleton, settings, variant, random);

        return trunkIndices;
    }

    private static void GenerateShrubBaseStems(TreeSkeleton skeleton, TreeSettings settings, TreeGenerationVariant variant, Random random)
    {
        int stemCount = Mathf.Max(2, Range(random, 3, 6));
        for (int i = 0; i < stemCount; i++)
        {
            Vector3 radial = DirectionFromAngle((i / (float)stemCount) * 360f + Range(random, -25f, 25f));
            Vector3 direction = (Vector3.up * 0.75f + radial * 0.65f).normalized;
            float length = Range(random, settings.trunk.heightRange) * 0.55f * variant.heightScale;
            float radius = Range(random, settings.trunk.baseRadiusRange) * 0.62f * variant.radiusScale;
            CreateBranchChain(skeleton, -1, Vector3.zero, direction, length, radius, 1, settings, variant, random);
        }
    }

    private static void GenerateRoots(TreeSkeleton skeleton, TreeSettings settings, TreeGenerationVariant variant, Random random)
    {
        TreeRootSettings roots = settings.roots;
        int rootCount = Mathf.Max(0, Range(random, roots.countRange.x, roots.countRange.y));
        int segmentsPerRoot = Mathf.Max(1, settings.geometryDetail != null ? Mathf.Max(roots.segmentsPerRoot, settings.geometryDetail.rootCurveSegments) : roots.segmentsPerRoot);
        float rotationOffset = Range(random, 0f, 360f);

        for (int i = 0; i < rootCount; i++)
        {
            float angle = rotationOffset + i * (360f / Mathf.Max(1, rootCount)) + Range(random, -22f, 22f);
            Vector3 radial = DirectionFromAngle(angle);
            Vector3 current = radial * -Mathf.Max(0f, roots.embedDistance);
            Vector3 direction = (radial * Mathf.Max(0.1f, roots.spread) + Vector3.down * roots.downwardBias).normalized;
            float length = Mathf.Max(0.05f, Range(random, roots.lengthRange) * variant.widthScale);
            float startRadius = Mathf.Max(0.01f, Range(random, roots.thicknessRange) * variant.radiusScale * Mathf.Max(1f, roots.baseFlareMultiplier * 0.65f));

            int previous = -1;
            for (int segment = 0; segment < segmentsPerRoot; segment++)
            {
                float t0 = segment / (float)segmentsPerRoot;
                float t1 = (segment + 1) / (float)segmentsPerRoot;
                Vector3 curve = Vector3.Cross(Vector3.up, radial).normalized * Range(random, -roots.curvature, roots.curvature);
                Vector3 segmentDirection = (direction + curve * t1 + Vector3.down * roots.downwardBias * t1).normalized;
                Vector3 next = current + segmentDirection * (length / segmentsPerRoot);

                RootNode root = new RootNode
                {
                    start = current,
                    end = next,
                    direction = segmentDirection,
                    startRadius = Mathf.Lerp(startRadius, startRadius * roots.taper, t0),
                    endRadius = Mathf.Lerp(startRadius, startRadius * roots.taper, t1),
                    parentIndex = previous,
                    segmentIndex = segment
                };

                previous = skeleton.roots.Count;
                skeleton.roots.Add(root);
                current = next;
                direction = segmentDirection;
            }
        }
    }

    private static void GeneratePrimaryBranches(
        TreeSkeleton skeleton,
        List<int> trunkIndices,
        TreeSettings settings,
        TreeGenerationVariant variant,
        Random random)
    {
        if (settings.branches.maxDepth <= 0 || trunkIndices.Count == 0)
            return;

        int branchCount = Mathf.Max(0, Range(random, settings.branches.primaryBranchCountRange.x, settings.branches.primaryBranchCountRange.y));
        float startAngle = Range(random, 0f, 360f);

        for (int i = 0; i < branchCount; i++)
        {
            if (ShouldSkipBranch(settings, random))
                continue;

            float heightT = Range(random, settings.branches.heightPlacementRange);
            int trunkIndex = trunkIndices[Mathf.Clamp(Mathf.RoundToInt(heightT * (trunkIndices.Count - 1)), 0, trunkIndices.Count - 1)];
            BranchNode parent = skeleton.branches[trunkIndex];
            Vector3 start = Vector3.Lerp(parent.start, parent.end, Range(random, 0.15f, 0.95f));

            float angle = startAngle + i * (137.5f + Range(random, -18f, 18f));
            Vector3 radial = DirectionFromAngle(angle);
            Vector3 direction = ComputeBranchDirection(parent.direction, radial, 1, settings, variant, random);
            float length = Range(random, settings.branches.lengthRange) * variant.widthScale;
            float radius = Mathf.Max(0.012f, parent.endRadius * settings.branches.radiusFalloff);

            List<int> chain = CreateBranchChain(skeleton, trunkIndex, start, direction, length, radius, 1, settings, variant, random);
            GenerateChildBranches(skeleton, chain, 2, settings, variant, random);
        }
    }

    private static void GenerateChildBranches(
        TreeSkeleton skeleton,
        List<int> parentChain,
        int depth,
        TreeSettings settings,
        TreeGenerationVariant variant,
        Random random)
    {
        if (depth > settings.branches.maxDepth || parentChain == null || parentChain.Count == 0)
            return;

        int childCount = Mathf.Max(0, Range(random, settings.branches.childBranchCountRange.x, settings.branches.childBranchCountRange.y));
        for (int i = 0; i < childCount; i++)
        {
            if (ShouldSkipBranch(settings, random))
                continue;

            int parentIndex = parentChain[Mathf.Clamp(Range(random, 0, parentChain.Count - 1), 0, parentChain.Count - 1)];
            BranchNode parent = skeleton.branches[parentIndex];
            Vector3 parentRadial = ProjectHorizontal(parent.direction);
            if (parentRadial.sqrMagnitude < 0.001f)
                parentRadial = RandomHorizontalDirection(random);

            float side = Range(random, 0, 1) == 0 ? -1f : 1f;
            Vector3 radial = Quaternion.AngleAxis(side * Range(random, 32f, 110f), Vector3.up) * parentRadial.normalized;
            Vector3 start = Vector3.Lerp(parent.start, parent.end, Range(random, 0.35f, 0.95f));
            Vector3 direction = ComputeBranchDirection(parent.direction, radial, depth, settings, variant, random);
            float depthScale = Mathf.Pow(settings.branches.lengthFalloff, depth - 1);
            float length = Range(random, settings.branches.lengthRange) * depthScale * variant.widthScale;
            float radius = Mathf.Max(0.006f, parent.endRadius * settings.branches.radiusFalloff);

            List<int> chain = CreateBranchChain(skeleton, parentIndex, start, direction, length, radius, depth, settings, variant, random);
            GenerateChildBranches(skeleton, chain, depth + 1, settings, variant, random);
        }
    }

    private static List<int> CreateBranchChain(
        TreeSkeleton skeleton,
        int parentIndex,
        Vector3 start,
        Vector3 initialDirection,
        float length,
        float startRadius,
        int depth,
        TreeSettings settings,
        TreeGenerationVariant variant,
        Random random)
    {
        int segmentCount = GetBranchCurveSegments(settings, depth);
        List<int> indices = new List<int>(segmentCount);
        Vector3 current = start;
        Vector3 direction = initialDirection.normalized;
        Vector3 curveSide = RandomHorizontalDirection(random) * Range(random, -1f, 1f);
        int previous = parentIndex;

        for (int i = 0; i < segmentCount; i++)
        {
            float t0 = i / (float)segmentCount;
            float t1 = (i + 1) / (float)segmentCount;
            Vector3 bias = curveSide * settings.branches.curvature * variant.curvatureScale * Mathf.Sin(t1 * Mathf.PI);
            bias += Vector3.down * settings.branches.gravity * t1;
            bias += Vector3.up * settings.branches.upwardBias * Mathf.Max(0f, 1f - t1 * 0.65f);
            bias += variant.asymmetryDirection * settings.variation.asymmetry * 0.18f;
            bias += RandomUnitVector(random) * settings.branches.directionJitter * 0.2f;

            Vector3 nextDirection = (direction + bias).normalized;
            Vector3 next = current + nextDirection * (Mathf.Max(0.05f, length) / segmentCount);
            float endScale = Mathf.Pow(settings.branches.radiusFalloff, depth + t1);

            BranchNode node = new BranchNode
            {
                start = current,
                end = next,
                direction = nextDirection,
                startRadius = Mathf.Max(0.002f, Mathf.Lerp(startRadius, startRadius * endScale, t0)),
                endRadius = Mathf.Max(0.001f, Mathf.Lerp(startRadius, startRadius * endScale, t1)),
                depth = depth,
                parentIndex = previous,
                segmentIndex = i,
                isTrunk = false
            };

            int index = skeleton.branches.Count;
            skeleton.branches.Add(node);
            indices.Add(index);
            previous = index;
            current = next;
            direction = nextDirection;
        }

        return indices;
    }

    private static void GenerateLeafPoints(TreeSkeleton skeleton, TreeSettings settings, TreeGenerationVariant variant, Random random)
    {
        if (settings.foliage.type == TreeFoliageType.None)
            return;

        bool[] hasChild = BuildChildLookup(skeleton.branches);
        for (int i = 0; i < skeleton.branches.Count; i++)
        {
            BranchNode branch = skeleton.branches[i];
            if (branch.isTrunk || branch.depth < settings.foliage.minBranchDepth)
                continue;

            bool isTip = !hasChild[i];
            bool interiorPoint = Range(random, 0f, 1f) < settings.foliage.interiorPointChance;
            if (!isTip && !interiorPoint)
                continue;

            if (Range(random, 0f, 1f) > settings.foliage.density)
                continue;

            int clusterCount = Mathf.Max(1, Range(random, settings.foliage.clusterCountRange.x, settings.foliage.clusterCountRange.y));
            for (int cluster = 0; cluster < clusterCount; cluster++)
            {
                float radius = Mathf.Max(0.03f, Range(random, settings.foliage.clusterRadiusRange) * variant.radiusScale);
                float offsetAmount = settings.foliage.positionJitter * radius;
                Vector3 offset = RandomUnitVector(random) * offsetAmount;
                float heightBias = Mathf.Clamp01(branch.end.y / Mathf.Max(0.01f, EstimateHeight(skeleton.branches)));
                float scaledRadius = radius * Mathf.Lerp(0.75f, 1.18f, heightBias);

                skeleton.leafPoints.Add(new LeafClusterPoint
                {
                    position = branch.end + offset,
                    normal = branch.direction,
                    radius = scaledRadius,
                    branchIndex = i,
                    branchDepth = branch.depth,
                    color = VaryColor(variant.leafColor, settings.leafColorVariation * 0.65f, random)
                });
            }
        }
    }

    private static Vector3 ComputeBranchDirection(
        Vector3 parentDirection,
        Vector3 radial,
        int depth,
        TreeSettings settings,
        TreeGenerationVariant variant,
        Random random)
    {
        parentDirection = parentDirection.sqrMagnitude > 0.001f ? parentDirection.normalized : Vector3.up;
        radial = radial.sqrMagnitude > 0.001f ? radial.normalized : RandomHorizontalDirection(random);
        float angle = Range(random, settings.branches.angleRange);
        Vector3 axis = Vector3.Cross(parentDirection, radial);
        if (axis.sqrMagnitude < 0.001f)
            axis = Vector3.Cross(parentDirection, Vector3.right);
        if (axis.sqrMagnitude < 0.001f)
            axis = Vector3.forward;

        Vector3 direction = Quaternion.AngleAxis(angle, axis.normalized) * parentDirection;
        float depthUpBias = settings.branches.upwardBias / Mathf.Max(1, depth);
        direction += Vector3.up * depthUpBias;
        direction += variant.asymmetryDirection * settings.variation.asymmetry * 0.2f;
        direction += RandomUnitVector(random) * settings.branches.directionJitter * 0.15f;
        return direction.normalized;
    }

    private static bool ShouldSkipBranch(TreeSettings settings, Random random)
    {
        float chance = Mathf.Clamp01(settings.branches.missingBranchChance + settings.variation.randomMissingBranches * 0.5f);
        return Range(random, 0f, 1f) < chance;
    }

    private static int GetBranchCurveSegments(TreeSettings settings, int depth)
    {
        int fallback = Mathf.Max(1, settings.branches.segmentsPerBranch);
        if (settings.geometryDetail == null)
            return fallback;

        if (depth <= 1)
            return Mathf.Max(fallback, settings.geometryDetail.primaryBranchCurveSegments);

        if (depth == 2)
            return Mathf.Max(fallback, settings.geometryDetail.secondaryBranchCurveSegments);

        return Mathf.Max(1, settings.geometryDetail.twigCurveSegments);
    }

    private static bool[] BuildChildLookup(List<BranchNode> branches)
    {
        bool[] hasChild = new bool[branches.Count];
        for (int i = 0; i < branches.Count; i++)
        {
            int parent = branches[i].parentIndex;
            if (parent >= 0 && parent < hasChild.Length)
                hasChild[parent] = true;
        }

        return hasChild;
    }

    private static float EstimateHeight(List<BranchNode> branches)
    {
        float height = 0.01f;
        for (int i = 0; i < branches.Count; i++)
            height = Mathf.Max(height, branches[i].end.y);

        return height;
    }

    private static void EnsureSettings(TreeSettings settings)
    {
        TreeSettings preset = null;
        if (settings.trunk == null)
            settings.trunk = GetStylePreset(settings, ref preset).trunk;
        if (settings.branches == null)
            settings.branches = GetStylePreset(settings, ref preset).branches;
        if (settings.roots == null)
            settings.roots = GetStylePreset(settings, ref preset).roots;
        if (settings.foliage == null)
            settings.foliage = GetStylePreset(settings, ref preset).foliage;
        if (settings.geometryDetail == null)
            settings.geometryDetail = GetStylePreset(settings, ref preset).geometryDetail;
        if (settings.shading == null)
            settings.shading = GetStylePreset(settings, ref preset).shading;
        if (settings.generation == null)
            settings.generation = GetStylePreset(settings, ref preset).generation;
        if (settings.variation == null)
            settings.variation = GetStylePreset(settings, ref preset).variation;
        if (settings.lod == null)
            settings.lod = GetStylePreset(settings, ref preset).lod;
        if (settings.lod.levels == null || settings.lod.levels.Length == 0)
            settings.lod = GetStylePreset(settings, ref preset).lod;

        if (preset != null)
        {
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(preset);
            else
                UnityEngine.Object.DestroyImmediate(preset);
        }
    }

    private static TreeSettings GetStylePreset(TreeSettings settings, ref TreeSettings preset)
    {
        if (preset == null)
            preset = TreeSettings.CreateRuntimeDefault(settings.style);

        return preset;
    }

    private static Vector3 ProjectHorizontal(Vector3 value)
    {
        value.y = 0f;
        return value;
    }

    private static Vector3 RandomHorizontalDirection(Random random)
    {
        return DirectionFromAngle(Range(random, 0f, 360f));
    }

    private static Vector3 DirectionFromAngle(float degrees)
    {
        float radians = degrees * Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(radians), 0f, Mathf.Sin(radians));
    }

    private static Vector3 RandomUnitVector(Random random)
    {
        float z = Range(random, -1f, 1f);
        float angle = Range(random, 0f, Mathf.PI * 2f);
        float radius = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
        return new Vector3(Mathf.Cos(angle) * radius, z, Mathf.Sin(angle) * radius);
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

    private static float Range(Random random, Vector2 range)
    {
        return Range(random, range.x, range.y);
    }

    private static float Range(Random random, float min, float max)
    {
        if (max < min)
            (min, max) = (max, min);

        return Mathf.Lerp(min, max, (float)random.NextDouble());
    }

    private static int Range(Random random, int min, int maxInclusive)
    {
        if (maxInclusive < min)
            (min, maxInclusive) = (maxInclusive, min);

        return random.Next(min, maxInclusive + 1);
    }
}
