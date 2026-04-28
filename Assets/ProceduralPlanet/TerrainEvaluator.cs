using Unity.Mathematics;
using UnityEngine;

public class TerrainEvaluator
{
    private const int OceanBiomeId = 0;
    private const int BeachBiomeId = 1;
    private const int WetPlainsBiomeId = 2;
    private const int PlateauBiomeId = 3;
    private const int CanyonBiomeId = 4;
    private const int MountainBiomeId = 5;
    private const int SnowBiomeId = 6;
    private const int DryPlainsBiomeId = 7;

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
        Vector3 warpedDirection = WarpDirection(sphereDirection);

        float continents = FractalNoise01(
            warpedDirection,
            settings.continentScale,
            settings.continentOctaves,
            settings.continentPersistence,
            settings.continentLacunarity,
            new float3(0f, 0f, 0f));

        continents = Mathf.Clamp01((continents - 0.5f) * settings.continentStrength + 0.5f);

        float coastMask = Smooth01(
            settings.seaLevel,
            settings.seaLevel + settings.coastBlend,
            continents);

        float baseLandHeight01 = Mathf.Clamp01(Mathf.InverseLerp(settings.seaLevel, 1f, continents));
        float mountainEnd = Mathf.Max(settings.mountainStart + 0.001f, Mathf.Clamp01(settings.mountainStart + settings.mountainBlend));
        float highlandMask = Smooth01(
            settings.mountainStart,
            mountainEnd,
            baseLandHeight01);

        float detail = FractalNoise01(
            warpedDirection,
            settings.detailScale,
            settings.detailOctaves,
            settings.detailPersistence,
            settings.detailLacunarity,
            new float3(19.37f, 73.11f, 31.89f));

        float centeredDetail = detail * 2f - 1f;
        float mountainMass = FractalNoise01(
            warpedDirection,
            settings.mountainChainScale * 0.42f,
            Mathf.Min(4, settings.mountainChainOctaves),
            0.46f,
            1.85f,
            new float3(81.2f, 203.6f, 47.9f));

        float mountainRidges = RidgedNoise01(
            warpedDirection,
            settings.mountainChainScale * 0.5f,
            Mathf.Min(2, settings.mountainChainOctaves),
            Mathf.Min(settings.mountainChainPersistence, 0.35f),
            Mathf.Min(settings.mountainChainLacunarity, 1.75f),
            new float3(101.5f, 17.3f, 211.9f));

        float broadMountains = Mathf.Clamp01(mountainMass * 0.9f + mountainRidges * 0.1f);
        float mountainMask = Smooth01(0.44f, 0.76f, broadMountains)
            * Smooth01(settings.mountainStart, mountainEnd, baseLandHeight01)
            * coastMask;

        mountainMask = Mathf.Clamp01(Mathf.Max(mountainMask, highlandMask * Smooth01(0.48f, 0.82f, broadMountains) * 0.35f));

        float mountainExponent = Mathf.Lerp(1.15f, 1.75f, Mathf.InverseLerp(0.5f, 8f, settings.mountainRidgeSharpness));
        float mountains = Mathf.Pow(Smooth01(0.42f, 1f, broadMountains), mountainExponent)
            * settings.mountainChainStrength
            * mountainMask;

        float plateauNoise = FractalNoise01(
            warpedDirection,
            settings.mountainChainScale * 0.72f,
            3,
            0.48f,
            2.05f,
            new float3(317.7f, 43.2f, 89.4f));

        float plateauMask = Smooth01(0.58f, 0.84f, plateauNoise)
            * Smooth01(0.25f, 0.78f, baseLandHeight01)
            * (1f - mountainMask * 0.65f)
            * coastMask;

        float plateauLift = Smooth01(0.54f, 0.9f, plateauNoise) * settings.plateauStrength * 0.28f;

        float canyonLines = RidgedNoise01(
            warpedDirection,
            settings.canyonScale,
            4,
            0.5f,
            2.2f,
            new float3(503.8f, 281.6f, 13.4f));

        float canyonMask = Smooth01(0.76f, 0.94f, canyonLines)
            * Smooth01(0.18f, 0.72f, baseLandHeight01)
            * (1f - mountainMask * 0.75f)
            * coastMask;

        float plainMask = coastMask
            * (1f - Mathf.Clamp01(mountainMask + plateauMask * 0.7f + canyonMask * 0.5f));

        float plainUndulation = centeredDetail
            * settings.plainUndulationStrength
            * plainMask
            * 0.35f;

        float cliffMask = Mathf.Clamp01(
            plateauMask * Smooth01(0.52f, 0.88f, plateauNoise) * settings.cliffStrength * 0.28f
            + mountainMask * 0.18f
            + canyonMask * 0.22f);

        float smoothBaseLand = Smooth01(0f, 1f, baseLandHeight01);
        float playableLowlands = smoothBaseLand * 0.18f + Mathf.Pow(smoothBaseLand, 2.35f) * 0.08f;

        float landShape = playableLowlands
            + plainUndulation
            + centeredDetail * settings.detailStrength * plainMask * 0.05f
            + mountains
            + plateauLift * plateauMask * 0.35f
            - canyonMask * settings.canyonStrength * 0.18f;

        float landHeight01 = Mathf.Clamp01(landShape);
        bool isLand = continents >= settings.seaLevel;
        float height01 = isLand ? Mathf.Lerp(settings.seaLevel, 1f, landHeight01) : continents;
        float coast01 = Mathf.InverseLerp(settings.seaLevel - settings.coastBlend, settings.seaLevel + settings.coastBlend, height01);

        float elevation = isLand
            ? landHeight01 * settings.elevationStrength
            : -Mathf.Clamp01(Mathf.InverseLerp(settings.seaLevel, 0f, height01)) * settings.oceanDepthStrength;

        float moisture01 = FractalNoise01(
            warpedDirection,
            settings.moistureScale,
            4,
            0.52f,
            2f,
            new float3(719.2f, 151.8f, 607.4f));

        float temperatureNoise = FractalNoise01(
            warpedDirection,
            settings.temperatureScale,
            3,
            0.5f,
            2f,
            new float3(53.5f, 941.3f, 409.1f));

        float latitudeWarmth = 1f - Mathf.Abs(sphereDirection.y);
        float temperature01 = Mathf.Clamp01(latitudeWarmth * 1.18f + (temperatureNoise - 0.5f) * 0.32f - landHeight01 * 0.22f);
        float slope01 = Mathf.Clamp01(cliffMask + mountainMask * 0.55f + canyonMask * 0.35f);
        int biomeId = DetermineBiomeId(isLand, landHeight01, mountainMask, plateauMask, canyonMask, moisture01, temperature01);

        return new TerrainSample
        {
            RawHeight01 = height01,
            LandHeight01 = landHeight01,
            Elevation = elevation,
            IsLand = isLand,
            Coast01 = coast01,
            Continent01 = continents,
            MountainMask = mountainMask,
            PlainMask = plainMask,
            PlateauMask = plateauMask,
            CliffMask = cliffMask,
            CanyonMask = canyonMask,
            Moisture01 = moisture01,
            Temperature01 = temperature01,
            Slope01 = slope01,
            BiomeId = biomeId
        };
    }

    private int DetermineBiomeId(bool isLand, float landHeight01, float mountainMask, float plateauMask, float canyonMask, float moisture01, float temperature01)
    {
        if (!isLand)
            return OceanBiomeId;

        if (landHeight01 < 0.12f)
            return BeachBiomeId;

        if (landHeight01 > 0.78f && temperature01 < 0.48f)
            return SnowBiomeId;

        if (mountainMask > 0.48f)
            return MountainBiomeId;

        if (canyonMask > 0.5f)
            return CanyonBiomeId;

        if (plateauMask > 0.45f)
            return PlateauBiomeId;

        return moisture01 > 0.52f && temperature01 > 0.32f ? WetPlainsBiomeId : DryPlainsBiomeId;
    }

    private Vector3 WarpDirection(Vector3 direction)
    {
        if (settings.warpStrength <= 0f)
            return direction;

        Vector3 warp = new Vector3(
            FractalNoise01(direction, settings.warpScale, settings.warpOctaves, settings.warpPersistence, settings.warpLacunarity, new float3(23.1f, 11.7f, 97.4f)) * 2f - 1f,
            FractalNoise01(direction, settings.warpScale, settings.warpOctaves, settings.warpPersistence, settings.warpLacunarity, new float3(149.9f, 283.2f, 37.5f)) * 2f - 1f,
            FractalNoise01(direction, settings.warpScale, settings.warpOctaves, settings.warpPersistence, settings.warpLacunarity, new float3(401.4f, 67.6f, 191.8f)) * 2f - 1f);

        return (direction + warp * settings.warpStrength).normalized;
    }

    private float Smooth01(float from, float to, float value)
    {
        if (Mathf.Approximately(from, to))
            return value >= to ? 1f : 0f;

        float t = Mathf.Clamp01((value - from) / (to - from));
        return t * t * (3f - 2f * t);
    }

    private float RidgedNoise01(Vector3 direction, float scale, int octaves, float persistence, float lacunarity, float3 offset)
    {
        float amplitude = 1f;
        float frequency = 1f;
        float value = 0f;
        float amplitudeSum = 0f;
        int octaveCount = Mathf.Max(1, octaves);

        for (int i = 0; i < octaveCount; i++)
        {
            float3 samplePoint = new float3(direction.x, direction.y, direction.z) * scale * frequency + seedOffset + offset;
            float ridge = 1f - Mathf.Abs(noise.snoise(samplePoint));
            value += ridge * amplitude;
            amplitudeSum += amplitude;
            amplitude *= persistence;
            frequency *= lacunarity;
        }

        if (amplitudeSum <= 0f)
            return 0f;

        return Mathf.Clamp01(value / amplitudeSum);
    }

    private float FractalNoise01(Vector3 direction, float scale, int octaves, float persistence, float lacunarity, float3 offset)
    {
        float amplitude = 1f;
        float frequency = 1f;
        float value = 0f;
        float amplitudeSum = 0f;
        int octaveCount = Mathf.Max(1, octaves);

        for (int i = 0; i < octaveCount; i++)
        {
            float3 samplePoint = new float3(direction.x, direction.y, direction.z) * scale * frequency + seedOffset + offset;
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
