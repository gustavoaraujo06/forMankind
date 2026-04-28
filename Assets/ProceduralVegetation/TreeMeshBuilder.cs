using System.Collections.Generic;
using UnityEngine;

public static class TreeMeshBuilder
{
    public static Mesh BuildMesh(
        TreeSettings settings,
        TreeSkeleton skeleton,
        TreeGenerationVariant variant,
        TreeLODLevelSettings lod,
        int seed)
    {
        settings = settings != null ? settings : TreeSettings.CreateRuntimeDefault();
        skeleton = skeleton ?? new TreeSkeleton();
        lod = lod ?? new TreeLODLevelSettings();

        MeshBuilder builder = new MeshBuilder();
        bool[] keptBranches = BuildKeptBranchLookup(skeleton, lod, seed);

        AddBranches(builder, settings, skeleton, variant, lod, keptBranches, seed);

        if (lod.includeRoots)
            AddRoots(builder, settings, skeleton, variant, seed);

        AddFoliage(builder, settings, skeleton, variant, lod, keptBranches, seed);

        builder.Transform(variant.rootTransform);
        return builder.BuildMesh($"Procedural {settings.style} Tree {lod.name} {seed}");
    }

    private static void AddBranches(
        MeshBuilder builder,
        TreeSettings settings,
        TreeSkeleton skeleton,
        TreeGenerationVariant variant,
        TreeLODLevelSettings lod,
        bool[] keptBranches,
        int seed)
    {
        if (settings.trunk.useContinuousBranchMeshes)
        {
            AddBranchChains(builder, settings, skeleton, variant, lod, keptBranches, seed);
            AddBranchJointCollars(builder, settings, skeleton, variant, keptBranches, seed);
            return;
        }

        bool[] branchHasKeptChild = BuildKeptChildLookup(skeleton, keptBranches);
        for (int i = 0; i < skeleton.branches.Count; i++)
        {
            if (!keptBranches[i])
                continue;

            BranchNode branch = skeleton.branches[i];
            int radialSegments = branch.isTrunk ? lod.trunkRadialSegments : lod.branchRadialSegments;
            radialSegments = Mathf.Max(3, radialSegments);
            float irregularity = branch.isTrunk ? settings.trunk.irregularity : settings.trunk.irregularity * 0.35f;
            bool capStart = branch.parentIndex < 0 || branch.parentIndex >= keptBranches.Length || !keptBranches[branch.parentIndex];
            bool capEnd = !branchHasKeptChild[i];

            AddTaperedTube(
                builder,
                branch.start,
                branch.end,
                branch.startRadius,
                branch.endRadius,
                radialSegments,
                variant.trunkColor,
                capStart,
                capEnd,
                irregularity,
                settings.trunk.twist * (branch.segmentIndex + branch.depth) * 35f,
                seed + i * 17);
        }
    }

    private static void AddRoots(
        MeshBuilder builder,
        TreeSettings settings,
        TreeSkeleton skeleton,
        TreeGenerationVariant variant,
        int seed)
    {
        bool[] processed = new bool[skeleton.roots.Count];
        Color rootColor = Color.Lerp(variant.rootColor, variant.trunkColor, 0.72f);

        for (int i = 0; i < skeleton.roots.Count; i++)
        {
            if (processed[i] || skeleton.roots[i].parentIndex >= 0)
                continue;

            List<RootNode> chain = CollectRootChain(skeleton, i, processed);
            if (chain.Count == 0)
                continue;

            AddRootFlare(builder, settings, chain[0], variant.trunkColor, seed + i * 43);
            AddTaperedRootChain(builder, settings, chain, rootColor, seed + i * 31);
        }
    }

    private static void AddBranchChains(
        MeshBuilder builder,
        TreeSettings settings,
        TreeSkeleton skeleton,
        TreeGenerationVariant variant,
        TreeLODLevelSettings lod,
        bool[] keptBranches,
        int seed)
    {
        bool[] processed = new bool[skeleton.branches.Count];
        for (int i = 0; i < skeleton.branches.Count; i++)
        {
            if (processed[i] || !keptBranches[i] || !IsBranchChainStart(skeleton, keptBranches, i))
                continue;

            List<BranchNode> chain = CollectBranchChain(skeleton, keptBranches, i, processed);
            if (chain.Count == 0)
                continue;

            BranchNode first = chain[0];
            int radialSegments = first.isTrunk ? lod.trunkRadialSegments : lod.branchRadialSegments;
            float irregularity = first.isTrunk ? settings.trunk.irregularity : settings.trunk.irregularity * 0.35f;
            float twist = settings.trunk.twist * Mathf.Lerp(20f, 70f, first.isTrunk ? 1f : 0.35f);

            AddTaperedBranchChain(
                builder,
                chain,
                Mathf.Max(3, radialSegments),
                variant.trunkColor,
                first.parentIndex < 0 || !IsKeptParent(keptBranches, first.parentIndex),
                true,
                irregularity,
                twist,
                seed + i * 17);
        }
    }

    private static void AddBranchJointCollars(
        MeshBuilder builder,
        TreeSettings settings,
        TreeSkeleton skeleton,
        TreeGenerationVariant variant,
        bool[] keptBranches,
        int seed)
    {
        if (settings.trunk.jointBlendRadius <= 1f)
            return;

        for (int i = 0; i < skeleton.branches.Count; i++)
        {
            if (!keptBranches[i])
                continue;

            BranchNode branch = skeleton.branches[i];
            if (branch.isTrunk || branch.parentIndex < 0 || !IsKeptParent(keptBranches, branch.parentIndex))
                continue;

            BranchNode parent = skeleton.branches[branch.parentIndex];
            if (!parent.isTrunk && parent.depth == branch.depth && branch.segmentIndex > 0)
                continue;

            AddBranchCollar(builder, parent, branch, variant.trunkColor, settings.trunk.jointBlendRadius, seed + i * 53);
        }
    }

    private static void AddBranchCollar(
        MeshBuilder builder,
        BranchNode parent,
        BranchNode branch,
        Color color,
        float blendRadius,
        int seed)
    {
        Vector3 branchDirection = (branch.end - branch.start).normalized;
        Vector3 parentDirection = (parent.end - parent.start).normalized;
        Vector3 radial = branch.start - ClosestPointOnSegment(parent.start, parent.end, branch.start);
        if (radial.sqrMagnitude < 0.0001f)
            radial = Vector3.Cross(parentDirection, branchDirection);
        if (radial.sqrMagnitude < 0.0001f)
            radial = Vector3.right;
        radial.Normalize();

        Vector3 side = Vector3.Cross(branchDirection, radial).normalized;
        if (side.sqrMagnitude < 0.0001f)
            side = Vector3.Cross(parentDirection, radial).normalized;

        float radius = Mathf.Max(branch.startRadius * blendRadius, branch.startRadius + 0.01f);
        Vector3 baseCenter = branch.start - branchDirection * radius * 0.35f;
        Vector3 tipCenter = branch.start + branchDirection * radius * 0.95f;
        Vector3 parentPad = radial * radius * 0.7f;
        Vector3 a = baseCenter + side * radius + parentPad;
        Vector3 b = baseCenter - side * radius + parentPad;
        Vector3 c = tipCenter - side * radius * 0.55f;
        Vector3 d = tipCenter + side * radius * 0.55f;
        Vector3 crown = branch.start + radial * radius * 1.15f + branchDirection * radius * 0.25f;

        AddQuadFacingNormal(builder, a, b, c, d, radial, color);
        AddTriangleFacingAway(builder, branch.start, a, crown, d, color);
        AddTriangleFacingAway(builder, branch.start, b, c, crown, color);
    }

    private static void AddTaperedRootChain(MeshBuilder builder, TreeSettings settings, List<RootNode> chain, Color color, int seed)
    {
        if (chain.Count == 0)
            return;

        BranchNode[] branchLikeChain = new BranchNode[chain.Count];
        for (int i = 0; i < chain.Count; i++)
        {
            RootNode root = chain[i];
            branchLikeChain[i] = new BranchNode
            {
                start = root.start,
                end = root.end,
                direction = root.direction,
                startRadius = root.startRadius,
                endRadius = root.endRadius,
                depth = 0,
                parentIndex = root.parentIndex,
                segmentIndex = root.segmentIndex,
                isTrunk = false
            };
        }

        AddTaperedBranchChain(
            builder,
            branchLikeChain,
            Mathf.Max(3, settings.roots.radialSegments),
            color,
            false,
            true,
            settings.trunk.irregularity * 0.45f,
            10f,
            seed);
    }

    private static void AddFoliage(
        MeshBuilder builder,
        TreeSettings settings,
        TreeSkeleton skeleton,
        TreeGenerationVariant variant,
        TreeLODLevelSettings lod,
        bool[] keptBranches,
        int seed)
    {
        if (settings.foliage.type == TreeFoliageType.None)
            return;

        int added = 0;
        for (int i = 0; i < skeleton.leafPoints.Count; i++)
        {
            LeafClusterPoint point = skeleton.leafPoints[i];
            if (point.branchIndex >= 0 && point.branchIndex < keptBranches.Length && !keptBranches[point.branchIndex])
                continue;

            if (Hash01(seed + i * 101, 19) > lod.foliageKeepRatio)
                continue;

            float radius = point.radius * Mathf.Lerp(0.85f, 1.15f, Hash01(seed + i, 23));
            Color color = point.color == default ? variant.leafColor : point.color;

            switch (settings.foliage.type)
            {
                case TreeFoliageType.CubeCluster:
                    AddCubeCluster(builder, point.position, radius, color, seed + i * 47);
                    break;
                case TreeFoliageType.PineMass:
                    AddPineMass(builder, point.position, point.normal, radius, color, seed + i * 59);
                    break;
                case TreeFoliageType.LowPolyBlob:
                default:
                    AddLowPolyBlob(builder, point.position, radius, color, seed + i * 71);
                    break;
            }

            added++;
        }

        if (added == 0 && skeleton.leafPoints.Count > 0 && lod.foliageKeepRatio > 0f)
            AddFallbackCrown(builder, settings, skeleton, variant, seed);
    }

    private static void AddFallbackCrown(
        MeshBuilder builder,
        TreeSettings settings,
        TreeSkeleton skeleton,
        TreeGenerationVariant variant,
        int seed)
    {
        Vector3 center = Vector3.zero;
        float maxDistance = 0f;

        for (int i = 0; i < skeleton.leafPoints.Count; i++)
            center += skeleton.leafPoints[i].position;

        center /= skeleton.leafPoints.Count;

        for (int i = 0; i < skeleton.leafPoints.Count; i++)
            maxDistance = Mathf.Max(maxDistance, Vector3.Distance(center, skeleton.leafPoints[i].position) + skeleton.leafPoints[i].radius);

        if (settings.foliage.type == TreeFoliageType.CubeCluster)
            TreePrimitiveFactory.AddCube(builder, center, Vector3.one * maxDistance, variant.leafColor, Hash01(seed, 7) * 360f);
        else
            AddLowPolyBlob(builder, center, Mathf.Max(0.25f, maxDistance), variant.leafColor, seed);
    }

    private static void AddTaperedBranchChain(
        MeshBuilder builder,
        IList<BranchNode> chain,
        int radialSegments,
        Color color,
        bool capStart,
        bool capEnd,
        float irregularity,
        float twistDegrees,
        int seed)
    {
        if (chain == null || chain.Count == 0)
            return;

        radialSegments = Mathf.Max(3, radialSegments);
        int ringCount = chain.Count + 1;
        Vector3[] centers = new Vector3[ringCount];
        float[] radii = new float[ringCount];
        Vector3[] axes = new Vector3[ringCount];
        Vector3[][] rings = new Vector3[ringCount][];

        centers[0] = chain[0].start;
        radii[0] = chain[0].startRadius;

        for (int i = 0; i < chain.Count; i++)
        {
            centers[i + 1] = chain[i].end;
            radii[i + 1] = chain[i].endRadius;
        }

        for (int i = 0; i < ringCount; i++)
        {
            if (i == 0)
                axes[i] = SafeDirection(chain[0].end - chain[0].start, Vector3.up);
            else if (i == ringCount - 1)
                axes[i] = SafeDirection(chain[chain.Count - 1].end - chain[chain.Count - 1].start, axes[i - 1]);
            else
                axes[i] = SafeDirection((chain[i - 1].end - chain[i - 1].start).normalized + (chain[i].end - chain[i].start).normalized, axes[i - 1]);
        }

        BuildBasis(axes[0], out Vector3 right, out Vector3 up);
        Vector3 previousAxis = axes[0];

        for (int ring = 0; ring < ringCount; ring++)
        {
            Vector3 axis = axes[ring];
            if (ring > 0)
            {
                Quaternion transport = Quaternion.FromToRotation(previousAxis, axis);
                right = transport * right;
                right = (right - axis * Vector3.Dot(right, axis)).normalized;
                if (right.sqrMagnitude < 0.0001f)
                    BuildBasis(axis, out right, out up);
                else
                    up = Vector3.Cross(axis, right).normalized;
            }

            rings[ring] = BuildRing(
                centers[ring],
                right,
                up,
                Mathf.Max(0.0001f, radii[ring]),
                radialSegments,
                twistDegrees * (ring / (float)Mathf.Max(1, ringCount - 1)),
                irregularity,
                seed + ring * 193);

            previousAxis = axis;
        }

        for (int ring = 0; ring < ringCount - 1; ring++)
        {
            Vector3 segmentAxis = SafeDirection(centers[ring + 1] - centers[ring], axes[ring]);
            for (int side = 0; side < radialSegments; side++)
            {
                int next = (side + 1) % radialSegments;
                AddTubeSideQuad(builder, centers[ring], segmentAxis, rings[ring][side], rings[ring][next], rings[ring + 1][next], rings[ring + 1][side], color);
            }
        }

        if (capStart)
            AddRingCap(builder, centers[0], rings[0], -axes[0], color);

        if (capEnd)
            AddRingCap(builder, centers[ringCount - 1], rings[ringCount - 1], axes[ringCount - 1], color);
    }

    private static Vector3[] BuildRing(
        Vector3 center,
        Vector3 right,
        Vector3 up,
        float radius,
        int radialSegments,
        float twistDegrees,
        float irregularity,
        int seed)
    {
        Vector3[] ring = new Vector3[radialSegments];
        float angleStep = 360f / radialSegments;

        for (int i = 0; i < radialSegments; i++)
        {
            float angle = (i * angleStep + twistDegrees) * Mathf.Deg2Rad;
            float jitter = 1f + (Hash01(seed + i, 3) * 2f - 1f) * irregularity;
            ring[i] = center + (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * radius * jitter;
        }

        return ring;
    }

    private static void AddRingCap(MeshBuilder builder, Vector3 center, Vector3[] ring, Vector3 normal, Color color)
    {
        for (int i = 0; i < ring.Length; i++)
        {
            int next = (i + 1) % ring.Length;
            AddTriangleFacingNormal(builder, center, ring[i], ring[next], normal, color);
        }
    }

    private static void AddRootFlare(MeshBuilder builder, TreeSettings settings, RootNode root, Color color, int seed)
    {
        if (settings.roots.flareWidth <= 0f || settings.roots.flareHeight <= 0f)
            return;

        Vector3 radial = root.direction;
        radial.y = 0f;
        radial = SafeDirection(radial, Vector3.forward);
        Vector3 side = Vector3.Cross(Vector3.up, radial).normalized;
        float width = Mathf.Max(0.01f, root.startRadius * settings.roots.flareWidth);
        float height = settings.roots.flareHeight;
        float length = Mathf.Max(root.startRadius * 2.5f, settings.roots.embedDistance + root.startRadius * 1.4f);

        Vector3 trunkCenter = Vector3.up * height * 0.25f;
        Vector3 outerCenter = radial * length - Vector3.up * height * 0.2f;
        Vector3 crown = radial * length * 0.45f + Vector3.up * height;
        Vector3 trunkLeft = trunkCenter + side * width * 0.5f;
        Vector3 trunkRight = trunkCenter - side * width * 0.5f;
        Vector3 outerLeft = outerCenter + side * width;
        Vector3 outerRight = outerCenter - side * width;

        AddQuadFacingNormal(builder, trunkLeft, trunkRight, outerRight, outerLeft, Vector3.up + radial * 0.25f, color);
        AddTriangleFacingAway(builder, Vector3.zero, trunkLeft, crown, outerLeft, color);
        AddTriangleFacingAway(builder, Vector3.zero, trunkRight, outerRight, crown, color);
    }

    private static void AddTaperedTube(
        MeshBuilder builder,
        Vector3 start,
        Vector3 end,
        float startRadius,
        float endRadius,
        int radialSegments,
        Color color,
        bool capStart,
        bool capEnd,
        float irregularity,
        float twistDegrees,
        int seed)
    {
        Vector3 axis = end - start;
        if (axis.sqrMagnitude < 0.000001f)
            return;

        axis.Normalize();
        radialSegments = Mathf.Max(3, radialSegments);
        BuildBasis(axis, out Vector3 right, out Vector3 up);

        Vector3[] startRing = new Vector3[radialSegments];
        Vector3[] endRing = new Vector3[radialSegments];
        float angleStep = 360f / radialSegments;

        for (int i = 0; i < radialSegments; i++)
        {
            float startAngle = (i * angleStep + twistDegrees) * Mathf.Deg2Rad;
            float endAngle = (i * angleStep + twistDegrees + 7f) * Mathf.Deg2Rad;
            float startJitter = 1f + (Hash01(seed + i, 3) * 2f - 1f) * irregularity;
            float endJitter = 1f + (Hash01(seed + i, 5) * 2f - 1f) * irregularity;

            startRing[i] = start + (right * Mathf.Cos(startAngle) + up * Mathf.Sin(startAngle)) * startRadius * startJitter;
            endRing[i] = end + (right * Mathf.Cos(endAngle) + up * Mathf.Sin(endAngle)) * endRadius * endJitter;
        }

        for (int i = 0; i < radialSegments; i++)
        {
            int next = (i + 1) % radialSegments;
            AddTubeSideQuad(builder, start, axis, startRing[i], startRing[next], endRing[next], endRing[i], color);
        }

        if (capStart)
        {
            for (int i = 0; i < radialSegments; i++)
            {
                int next = (i + 1) % radialSegments;
                AddTriangleFacingNormal(builder, start, startRing[i], startRing[next], -axis, color);
            }
        }

        if (capEnd)
        {
            for (int i = 0; i < radialSegments; i++)
            {
                int next = (i + 1) % radialSegments;
                AddTriangleFacingNormal(builder, end, endRing[next], endRing[i], axis, color);
            }
        }
    }

    private static void AddLowPolyBlob(MeshBuilder builder, Vector3 center, float radius, Color color, int seed)
    {
        float x = radius * Mathf.Lerp(0.82f, 1.25f, Hash01(seed, 11));
        float y = radius * Mathf.Lerp(0.75f, 1.35f, Hash01(seed, 13));
        float z = radius * Mathf.Lerp(0.82f, 1.25f, Hash01(seed, 17));
        Quaternion rotation = Quaternion.Euler(Hash01(seed, 19) * 35f, Hash01(seed, 23) * 360f, Hash01(seed, 29) * 25f);

        Vector3 top = center + rotation * new Vector3(0f, y, 0f);
        Vector3 bottom = center + rotation * new Vector3(0f, -y, 0f);
        Vector3 east = center + rotation * new Vector3(x, 0f, 0f);
        Vector3 west = center + rotation * new Vector3(-x, 0f, 0f);
        Vector3 north = center + rotation * new Vector3(0f, 0f, z);
        Vector3 south = center + rotation * new Vector3(0f, 0f, -z);

        AddTriangleFacingAway(builder, center, top, north, east, color);
        AddTriangleFacingAway(builder, center, top, east, south, color);
        AddTriangleFacingAway(builder, center, top, south, west, color);
        AddTriangleFacingAway(builder, center, top, west, north, color);
        AddTriangleFacingAway(builder, center, bottom, east, north, color);
        AddTriangleFacingAway(builder, center, bottom, south, east, color);
        AddTriangleFacingAway(builder, center, bottom, west, south, color);
        AddTriangleFacingAway(builder, center, bottom, north, west, color);

        if (Hash01(seed, 31) > 0.45f)
        {
            Vector3 offset = rotation * new Vector3(radius * 0.35f, radius * 0.1f, -radius * 0.22f);
            AddLowPolyBlobCore(builder, center + offset, radius * 0.62f, color, seed + 97);
        }
    }

    private static void AddLowPolyBlobCore(MeshBuilder builder, Vector3 center, float radius, Color color, int seed)
    {
        Vector3 scale = new Vector3(
            radius * Mathf.Lerp(0.7f, 1.1f, Hash01(seed, 2)),
            radius * Mathf.Lerp(0.7f, 1.1f, Hash01(seed, 3)),
            radius * Mathf.Lerp(0.7f, 1.1f, Hash01(seed, 5)));

        Vector3 top = center + Vector3.up * scale.y;
        Vector3 bottom = center - Vector3.up * scale.y;
        Vector3 east = center + Vector3.right * scale.x;
        Vector3 west = center - Vector3.right * scale.x;
        Vector3 north = center + Vector3.forward * scale.z;
        Vector3 south = center - Vector3.forward * scale.z;

        AddTriangleFacingAway(builder, center, top, north, east, color);
        AddTriangleFacingAway(builder, center, top, east, south, color);
        AddTriangleFacingAway(builder, center, top, south, west, color);
        AddTriangleFacingAway(builder, center, top, west, north, color);
        AddTriangleFacingAway(builder, center, bottom, east, north, color);
        AddTriangleFacingAway(builder, center, bottom, south, east, color);
        AddTriangleFacingAway(builder, center, bottom, west, south, color);
        AddTriangleFacingAway(builder, center, bottom, north, west, color);
    }

    private static void AddCubeCluster(MeshBuilder builder, Vector3 center, float radius, Color color, int seed)
    {
        int count = 2 + Mathf.FloorToInt(Hash01(seed, 3) * 4f);
        TreePrimitiveFactory.AddCube(builder, center, Vector3.one * radius * 1.35f, color, Hash01(seed, 5) * 360f);

        for (int i = 0; i < count; i++)
        {
            Vector3 offset = HashDirection(seed + i * 13) * radius * Mathf.Lerp(0.25f, 0.72f, Hash01(seed + i, 7));
            float size = radius * Mathf.Lerp(0.55f, 0.95f, Hash01(seed + i, 11));
            TreePrimitiveFactory.AddCube(builder, center + offset, Vector3.one * size, color, Hash01(seed + i, 17) * 360f);
        }
    }

    private static void AddPineMass(MeshBuilder builder, Vector3 center, Vector3 normal, float radius, Color color, int seed)
    {
        Vector3 axis = (normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.forward) + Vector3.down * 1.4f;
        axis.Normalize();
        Vector3 baseCenter = center - axis * radius * 0.35f;
        Vector3 tip = center + axis * radius * 1.25f;
        int segments = 5;
        BuildBasis(axis, out Vector3 right, out Vector3 up);

        for (int i = 0; i < segments; i++)
        {
            float angleA = i * (360f / segments) * Mathf.Deg2Rad;
            float angleB = (i + 1) * (360f / segments) * Mathf.Deg2Rad;
            Vector3 a = baseCenter + (right * Mathf.Cos(angleA) + up * Mathf.Sin(angleA)) * radius;
            Vector3 b = baseCenter + (right * Mathf.Cos(angleB) + up * Mathf.Sin(angleB)) * radius;
            AddTriangleFacingAway(builder, center, b, a, tip, color);
            AddTriangleFacingNormal(builder, baseCenter, a, b, -axis, color);
        }
    }

    private static void AddTubeSideQuad(
        MeshBuilder builder,
        Vector3 axisStart,
        Vector3 axisDirection,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Color color)
    {
        Vector3 faceCenter = (a + b + c + d) * 0.25f;
        Vector3 closestAxisPoint = axisStart + axisDirection * Vector3.Dot(faceCenter - axisStart, axisDirection);
        Vector3 expectedNormal = faceCenter - closestAxisPoint;
        AddQuadFacingNormal(builder, a, b, c, d, expectedNormal, color);
    }

    private static void AddQuadFacingNormal(
        MeshBuilder builder,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Vector3 expectedNormal,
        Color color)
    {
        Vector3 normal = Vector3.Cross(b - a, c - a);
        if (expectedNormal.sqrMagnitude > 0.000001f && Vector3.Dot(normal, expectedNormal) < 0f)
            builder.AddQuad(a, d, c, b, color);
        else
            builder.AddQuad(a, b, c, d, color);
    }

    private static void AddTriangleFacingAway(
        MeshBuilder builder,
        Vector3 center,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Color color)
    {
        Vector3 expectedNormal = ((a + b + c) / 3f) - center;
        AddTriangleFacingNormal(builder, a, b, c, expectedNormal, color);
    }

    private static void AddTriangleFacingNormal(
        MeshBuilder builder,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 expectedNormal,
        Color color)
    {
        Vector3 normal = Vector3.Cross(b - a, c - a);
        if (expectedNormal.sqrMagnitude > 0.000001f && Vector3.Dot(normal, expectedNormal) < 0f)
            builder.AddTriangle(a, c, b, color);
        else
            builder.AddTriangle(a, b, c, color);
    }

    private static bool IsBranchChainStart(TreeSkeleton skeleton, bool[] keptBranches, int index)
    {
        BranchNode branch = skeleton.branches[index];
        int parentIndex = branch.parentIndex;
        if (!IsKeptParent(keptBranches, parentIndex))
            return true;

        BranchNode parent = skeleton.branches[parentIndex];
        return parent.isTrunk != branch.isTrunk
            || parent.depth != branch.depth
            || branch.segmentIndex != parent.segmentIndex + 1;
    }

    private static List<BranchNode> CollectBranchChain(TreeSkeleton skeleton, bool[] keptBranches, int startIndex, bool[] processed)
    {
        List<BranchNode> chain = new List<BranchNode>();
        int current = startIndex;

        while (current >= 0 && current < skeleton.branches.Count && keptBranches[current] && !processed[current])
        {
            BranchNode branch = skeleton.branches[current];
            chain.Add(branch);
            processed[current] = true;

            int next = FindContinuationChild(skeleton, keptBranches, current, branch);
            if (next < 0)
                break;

            current = next;
        }

        return chain;
    }

    private static int FindContinuationChild(TreeSkeleton skeleton, bool[] keptBranches, int parentIndex, BranchNode parent)
    {
        for (int i = 0; i < skeleton.branches.Count; i++)
        {
            if (!keptBranches[i])
                continue;

            BranchNode child = skeleton.branches[i];
            if (child.parentIndex == parentIndex
                && child.isTrunk == parent.isTrunk
                && child.depth == parent.depth
                && child.segmentIndex == parent.segmentIndex + 1)
            {
                return i;
            }
        }

        return -1;
    }

    private static bool IsKeptParent(bool[] keptBranches, int parentIndex)
    {
        return parentIndex >= 0 && parentIndex < keptBranches.Length && keptBranches[parentIndex];
    }

    private static List<RootNode> CollectRootChain(TreeSkeleton skeleton, int startIndex, bool[] processed)
    {
        List<RootNode> chain = new List<RootNode>();
        int current = startIndex;

        while (current >= 0 && current < skeleton.roots.Count && !processed[current])
        {
            RootNode root = skeleton.roots[current];
            chain.Add(root);
            processed[current] = true;

            int next = -1;
            for (int i = 0; i < skeleton.roots.Count; i++)
            {
                if (!processed[i] && skeleton.roots[i].parentIndex == current)
                {
                    next = i;
                    break;
                }
            }

            if (next < 0)
                break;

            current = next;
        }

        return chain;
    }

    private static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 point)
    {
        Vector3 ab = b - a;
        float denominator = ab.sqrMagnitude;
        if (denominator <= 0.000001f)
            return a;

        float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / denominator);
        return a + ab * t;
    }

    private static Vector3 SafeDirection(Vector3 value, Vector3 fallback)
    {
        if (value.sqrMagnitude > 0.000001f)
            return value.normalized;

        if (fallback.sqrMagnitude > 0.000001f)
            return fallback.normalized;

        return Vector3.up;
    }

    private static bool[] BuildKeptBranchLookup(TreeSkeleton skeleton, TreeLODLevelSettings lod, int seed)
    {
        bool[] kept = new bool[skeleton.branches.Count];
        for (int i = 0; i < skeleton.branches.Count; i++)
        {
            BranchNode branch = skeleton.branches[i];
            if (branch.isTrunk)
            {
                kept[i] = true;
                continue;
            }

            if (branch.depth > lod.maxBranchDepth)
                continue;

            if (!lod.includeSmallBranches && branch.depth > 1)
                continue;

            kept[i] = Hash01(seed + i * 37, 41) <= lod.branchKeepRatio;
        }

        return kept;
    }

    private static bool[] BuildKeptChildLookup(TreeSkeleton skeleton, bool[] keptBranches)
    {
        bool[] hasChild = new bool[skeleton.branches.Count];
        for (int i = 0; i < skeleton.branches.Count; i++)
        {
            if (!keptBranches[i])
                continue;

            int parent = skeleton.branches[i].parentIndex;
            if (parent >= 0 && parent < hasChild.Length && keptBranches[parent])
                hasChild[parent] = true;
        }

        return hasChild;
    }

    private static bool[] BuildRootChildLookup(TreeSkeleton skeleton)
    {
        bool[] hasChild = new bool[skeleton.roots.Count];
        for (int i = 0; i < skeleton.roots.Count; i++)
        {
            int parent = skeleton.roots[i].parentIndex;
            if (parent >= 0 && parent < hasChild.Length)
                hasChild[parent] = true;
        }

        return hasChild;
    }

    private static void BuildBasis(Vector3 axis, out Vector3 right, out Vector3 up)
    {
        Vector3 reference = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > 0.92f ? Vector3.forward : Vector3.up;
        right = Vector3.Cross(reference, axis).normalized;
        up = Vector3.Cross(axis, right).normalized;
    }

    private static Vector3 HashDirection(int seed)
    {
        float z = Hash01(seed, 2) * 2f - 1f;
        float angle = Hash01(seed, 3) * Mathf.PI * 2f;
        float radius = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
        return new Vector3(Mathf.Cos(angle) * radius, z, Mathf.Sin(angle) * radius);
    }

    private static float Hash01(int seed, int salt)
    {
        unchecked
        {
            uint value = (uint)seed;
            value ^= (uint)(salt * 374761393);
            value *= 668265263;
            value ^= value >> 13;
            value *= 1274126177;
            value ^= value >> 16;
            return (value & 0x00FFFFFF) / 16777215f;
        }
    }
}
