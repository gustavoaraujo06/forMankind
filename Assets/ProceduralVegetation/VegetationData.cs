using System.Collections.Generic;
using UnityEngine;

public struct PlanetSurfaceSample
{
    public Vector3 Direction;
    public Vector3 Position;
    public Vector3 Normal;

    public float Elevation;
    public float SlopeAngle;
    public float Slope01;
    public float Moisture01;
    public float Temperature01;

    public int BiomeId;
    public bool IsLand;
}

public struct VegetationInstanceData
{
    public TreeStyle Style;
    public int VariationIndex;
    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 Scale;
    public float Radius;
    public int Seed;
}

public sealed class VegetationChunk
{
    public int FaceIndex;
    public Vector2Int Coord;
    public Vector2 UvMin;
    public Vector2 UvMax;
    public Bounds Bounds;
    public readonly List<VegetationInstanceData> Instances = new List<VegetationInstanceData>();
}

public sealed class TreeVariation
{
    public TreeStyle Style;
    public int Seed;
    public Mesh[] LodMeshes;
    public Material Material;
    public Bounds Bounds;
    public float Height;
    public float Radius;
}

public struct VegetationGenerationStats
{
    public int Candidates;
    public int Accepted;
    public int RejectedNoRule;
    public int RejectedNoVariation;
    public int RejectedSpacing;
    public int RejectedOcean;
    public int RejectedElevation;
    public int RejectedSlope;
    public int RejectedBiome;
    public int RejectedMoisture;
    public int RejectedTemperature;
    public int RejectedDensity;
}
