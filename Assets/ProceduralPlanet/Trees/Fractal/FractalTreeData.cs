using System;
using System.Collections.Generic;
using UnityEngine;

public struct FractalTreeGenerationContext
{
    public uint Seed;
    public Vector3 RootPosition;
    public Vector3 GrowthUp;
    public Vector3 RadialOrigin;
    public int LodIndex;

    public static FractalTreeGenerationContext CreateRadial(uint seed, Vector3 rootPosition, Vector3 radialOrigin, int lodIndex = 0)
    {
        Vector3 growthUp = rootPosition - radialOrigin;
        if (growthUp.sqrMagnitude < 1e-6f)
            growthUp = Vector3.up;

        return new FractalTreeGenerationContext
        {
            Seed = seed,
            RootPosition = rootPosition,
            GrowthUp = growthUp.normalized,
            RadialOrigin = radialOrigin,
            LodIndex = lodIndex
        };
    }

    public void Normalize()
    {
        if (GrowthUp.sqrMagnitude < 1e-6f)
            GrowthUp = Vector3.up;
        else
            GrowthUp.Normalize();

        LodIndex = Mathf.Max(0, LodIndex);
    }
}

public struct FractalTreeNode
{
    public Vector3 Position;
    public Vector3 Tangent;
    public float Radius;
    public float Arclength;
    public float NormalizedHeight;
    public int ParentIndex;
    public int Depth;
    public int SegmentIndex;
}

public struct FractalTreeSegment
{
    public int FirstNodeIndex;
    public int NodeCount;
    public int ParentSegmentIndex;
    public int Depth;
    public uint Seed;
    public float Length;
    public bool HasChildren;
    public int FirstRingIndex;
    public int RingCount;
}

public struct FractalBranchRing
{
    public Vector3 Center;
    public Vector3 Tangent;
    public Vector3 Normal;
    public Vector3 Binormal;
    public float Radius;
    public float Arclength;
    public float NormalizedHeight;
    public int SegmentIndex;
    public int Depth;
    public int RingIndexInSegment;
}

public struct FractalTerminalNode
{
    public Vector3 Position;
    public Vector3 Tangent;
    public Vector3 Normal;
    public float Radius;
    public float Scale;
    public int SegmentIndex;
}

public sealed class FractalTreeSkeleton
{
    public readonly List<FractalTreeNode> Nodes = new List<FractalTreeNode>();
    public readonly List<FractalTreeSegment> Segments = new List<FractalTreeSegment>();
    public readonly List<FractalTerminalNode> Terminals = new List<FractalTerminalNode>();

    public Bounds LocalBounds;
    public float Height;
    public float BoundsRadius;

    public void Clear()
    {
        Nodes.Clear();
        Segments.Clear();
        Terminals.Clear();
        LocalBounds = default;
        Height = 0f;
        BoundsRadius = 0f;
    }
}

public sealed class FractalTreeAsset : IDisposable
{
    public Mesh Mesh;
    public Bounds Bounds;
    public int BarkSubmeshIndex;
    public int FoliageSubmeshIndex = -1;
    public FractalTreeFoliageMode FoliageMode;
    public bool OwnsMesh = true;

    public bool HasFoliage => FoliageSubmeshIndex >= 0;

    public void Dispose()
    {
        if (Mesh == null)
            return;

        if (!OwnsMesh)
        {
            Mesh = null;
            return;
        }

        if (Application.isPlaying)
            UnityEngine.Object.Destroy(Mesh);
        else
            UnityEngine.Object.DestroyImmediate(Mesh);

        Mesh = null;
    }
}

internal struct FractalTreeRandom
{
    private uint state;

    public FractalTreeRandom(uint seed)
    {
        state = seed == 0u ? 0x6E624EB7u : seed;
    }

    public uint NextUInt()
    {
        unchecked
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }
    }

    public float NextFloat()
    {
        return (NextUInt() & 0x00FFFFFFu) / 16777216f;
    }

    public float Range(float min, float max)
    {
        return Mathf.Lerp(min, max, NextFloat());
    }

    public int RangeInt(int minInclusive, int maxInclusive)
    {
        if (maxInclusive <= minInclusive)
            return minInclusive;

        return minInclusive + (int)(NextUInt() % (uint)(maxInclusive - minInclusive + 1));
    }

    public Vector3 InsideUnitSphere()
    {
        return UnitVector() * Mathf.Pow(NextFloat(), 1f / 3f);
    }

    public Vector3 UnitVector()
    {
        float z = Range(-1f, 1f);
        float angle = Range(0f, Mathf.PI * 2f);
        float radius = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
        return new Vector3(Mathf.Cos(angle) * radius, z, Mathf.Sin(angle) * radius);
    }
}

internal static class FractalTreeMath
{
    public const float GoldenAngleDegrees = 137.507764f;

    public static uint Hash(uint a, uint b, uint c, uint d = 0u)
    {
        unchecked
        {
            uint h = 0x811C9DC5u;
            h = (h ^ (a + 0x9E3779B9u)) * 0x01000193u;
            h = (h ^ (b + 0x85EBCA6Bu)) * 0x01000193u;
            h = (h ^ (c + 0xC2B2AE35u)) * 0x01000193u;
            h = (h ^ (d + 0x27D4EB2Fu)) * 0x01000193u;
            h ^= h >> 16;
            h *= 0x7FEB352Du;
            h ^= h >> 15;
            h *= 0x846CA68Bu;
            h ^= h >> 16;
            return h == 0u ? 1u : h;
        }
    }

    public static Vector3 NormalizeOrFallback(Vector3 value, Vector3 fallback)
    {
        return value.sqrMagnitude > 1e-8f ? value.normalized : fallback.normalized;
    }

    public static Vector3 AnyPerpendicular(Vector3 direction)
    {
        Vector3 axis = Mathf.Abs(Vector3.Dot(direction.normalized, Vector3.up)) < 0.92f ? Vector3.up : Vector3.right;
        Vector3 perpendicular = Vector3.Cross(direction, axis);
        return perpendicular.sqrMagnitude > 1e-8f ? perpendicular.normalized : Vector3.forward;
    }

    public static Vector3 ProjectOnPlaneOrFallback(Vector3 value, Vector3 normal, Vector3 fallback)
    {
        Vector3 projected = Vector3.ProjectOnPlane(value, normal);
        if (projected.sqrMagnitude > 1e-8f)
            return projected.normalized;

        return AnyPerpendicular(fallback);
    }

    public static Quaternion SafeLookRotation(Vector3 forward, Vector3 up)
    {
        forward = NormalizeOrFallback(forward, Vector3.forward);
        up = Vector3.ProjectOnPlane(up, forward);
        if (up.sqrMagnitude < 1e-8f)
            up = AnyPerpendicular(forward);
        else
            up.Normalize();

        return Quaternion.LookRotation(forward, up);
    }

    public static float Smooth01(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }
}
