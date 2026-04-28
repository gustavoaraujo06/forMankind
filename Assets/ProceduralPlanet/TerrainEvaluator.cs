using Unity.Mathematics;
using UnityEngine;

public class TerrainEvaluator
{
    private readonly NoiseSettings settings;
    private readonly float3 seedOffset;

    public TerrainEvaluator(NoiseSettings settings)
    {
        this.settings = settings ?? new NoiseSettings();
        seedOffset = new float3(
            this.settings.seed * 13.17f,
            this.settings.seed * 37.91f,
            this.settings.seed * 91.43f);
    }

    public TerrainSample Evaluate(Vector3 sphereDirection)
    {
        float continents = FractalNoise01(
            sphereDirection,
            settings.continentScale,
            settings.continentOctaves,
            settings.continentPersistence,
            settings.continentLacunarity);

        continents = Mathf.Clamp01(continents * settings.continentStrength);

        float coastMask = Mathf.SmoothStep(
            settings.seaLevel,
            settings.seaLevel + settings.coastBlend,
            continents);

        float baseLandHeight01 = Mathf.InverseLerp(settings.seaLevel, 1f, continents);
        float mountainEnd = Mathf.Max(settings.mountainStart + 0.001f, Mathf.Clamp01(settings.mountainStart + settings.mountainBlend));
        float mountainMask = Mathf.SmoothStep(
            settings.mountainStart,
            mountainEnd,
            baseLandHeight01);

        float detail = FractalNoise01(
            sphereDirection,
            settings.detailScale,
            settings.detailOctaves,
            settings.detailPersistence,
            settings.detailLacunarity);

        float centeredDetail = detail * 2f - 1f;
        float plainUndulation = centeredDetail
            * settings.plainUndulationStrength
            * coastMask
            * (1f - mountainMask);

        float ridgedDetail = 1f - Mathf.Abs(centeredDetail);
        ridgedDetail = Mathf.Pow(Mathf.Clamp01(ridgedDetail), settings.mountainSharpness);

        float mountains = ridgedDetail
            * settings.detailStrength
            * coastMask
            * mountainMask;

        float height01 = Mathf.Clamp01(continents + plainUndulation + mountains);
        bool isLand = height01 >= settings.seaLevel;
        float landHeight01 = Mathf.InverseLerp(settings.seaLevel, 1f, height01);
        float coast01 = Mathf.InverseLerp(settings.seaLevel - settings.coastBlend, settings.seaLevel + settings.coastBlend, height01);

        float elevation = isLand
            ? landHeight01 * settings.elevationStrength
            : -Mathf.InverseLerp(settings.seaLevel, 0f, height01) * settings.oceanDepthStrength;

        return new TerrainSample
        {
            RawHeight01 = height01,
            LandHeight01 = landHeight01,
            Elevation = elevation,
            IsLand = isLand,
            Coast01 = coast01
        };
    }

    private float FractalNoise01(Vector3 direction, float scale, int octaves, float persistence, float lacunarity)
    {
        float amplitude = 1f;
        float frequency = 1f;
        float value = 0f;
        float amplitudeSum = 0f;
        int octaveCount = Mathf.Max(1, octaves);

        for (int i = 0; i < octaveCount; i++)
        {
            float3 samplePoint = new float3(direction.x, direction.y, direction.z) * scale * frequency + seedOffset;
            value += noise.snoise(samplePoint) * amplitude;
            amplitudeSum += amplitude;
            amplitude *= persistence;
            frequency *= lacunarity;
        }

        if (amplitudeSum <= 0f)
            return 0.5f;

        value /= amplitudeSum;
        return value * 0.5f + 0.5f;
    }
}
