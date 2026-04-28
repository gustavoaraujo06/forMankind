using System.Collections.Generic;
using UnityEngine;

public sealed class TreeSkeleton
{
    public readonly List<BranchNode> branches = new List<BranchNode>();
    public readonly List<RootNode> roots = new List<RootNode>();
    public readonly List<LeafClusterPoint> leafPoints = new List<LeafClusterPoint>();
}

public struct BranchNode
{
    public Vector3 start;
    public Vector3 end;
    public Vector3 direction;
    public float startRadius;
    public float endRadius;
    public int depth;
    public int parentIndex;
    public int segmentIndex;
    public bool isTrunk;

    public Vector3 Midpoint => (start + end) * 0.5f;
    public float Length => Vector3.Distance(start, end);
}

public struct RootNode
{
    public Vector3 start;
    public Vector3 end;
    public Vector3 direction;
    public float startRadius;
    public float endRadius;
    public int parentIndex;
    public int segmentIndex;
}

public struct LeafClusterPoint
{
    public Vector3 position;
    public Vector3 normal;
    public float radius;
    public int branchIndex;
    public int branchDepth;
    public Color color;
}

public struct TreeGenerationVariant
{
    public float heightScale;
    public float radiusScale;
    public float widthScale;
    public float curvatureScale;
    public Vector3 asymmetryDirection;
    public Color trunkColor;
    public Color rootColor;
    public Color leafColor;
    public Matrix4x4 rootTransform;
}
