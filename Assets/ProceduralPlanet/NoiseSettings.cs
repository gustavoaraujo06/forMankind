using System;
using UnityEngine;

[Serializable]
public class NoiseSettings
{
    [Header("Seed")]
    public int seed = 1;

    [Header("Continents")]
    [Min(0.001f)] public float continentScale = 1.4f;
    [Range(1, 12)] public int continentOctaves = 4;
    [Range(0f, 1f)] public float continentPersistence = 0.5f;
    [Min(1f)] public float continentLacunarity = 2f;
    [Min(0f)] public float continentStrength = 1f;

    [Header("Warping")]
    [Min(0.001f)] public float warpScale = 2.1f;
    [Range(1, 8)] public int warpOctaves = 3;
    [Range(0f, 1f)] public float warpPersistence = 0.45f;
    [Min(1f)] public float warpLacunarity = 2f;
    [Range(0f, 1.25f)] public float warpStrength = 0.42f;

    [Header("Detail")]
    [Min(0.001f)] public float detailScale = 10f;
    [Range(1, 12)] public int detailOctaves = 3;
    [Range(0f, 1f)] public float detailPersistence = 0.35f;
    [Min(1f)] public float detailLacunarity = 2f;
    [Min(0f)] public float detailStrength = 0.12f;
    [Range(0f, 0.1f)] public float plainUndulationStrength = 0.01f;
    [Range(0f, 1f)] public float mountainStart = 0.55f;
    [Range(0.001f, 1f)] public float mountainBlend = 0.25f;
    [Range(0.5f, 6f)] public float mountainSharpness = 2.5f;

    [Header("Dramatic Features")]
    [Min(0.001f)] public float mountainChainScale = 4.4f;
    [Range(1, 12)] public int mountainChainOctaves = 5;
    [Range(0f, 1f)] public float mountainChainPersistence = 0.52f;
    [Min(1f)] public float mountainChainLacunarity = 2.15f;
    [Range(0f, 2f)] public float mountainChainStrength = 0.95f;
    [Range(0.5f, 8f)] public float mountainRidgeSharpness = 3.3f;
    [Range(0f, 1f)] public float plateauStrength = 0.32f;
    [Range(2f, 16f)] public float plateauSteps = 7f;
    [Range(0f, 1f)] public float cliffStrength = 0.65f;
    [Range(0f, 1f)] public float canyonStrength = 0.33f;
    [Min(0.001f)] public float canyonScale = 7.5f;

    [Header("Biomes")]
    [Min(0.001f)] public float moistureScale = 3.2f;
    [Min(0.001f)] public float temperatureScale = 2.4f;

    [Header("Elevation")]
    [Range(0f, 1f)] public float seaLevel = 0.52f;
    [Range(0.001f, 0.25f)] public float coastBlend = 0.08f;
    [Min(0f)] public float elevationStrength = 70f;
    [Min(0f)] public float oceanDepthStrength = 25f;
}
