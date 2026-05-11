using Unity.Mathematics;

public static class PlanetNoiseJobSettingsFactory
{
    public static PlanetNoiseJobSettings Create(NoiseSettings settings)
    {
        settings ??= new NoiseSettings();

        return new PlanetNoiseJobSettings
        {
            Seed = settings.seed,
            ContinentScale = settings.continentScale,
            ContinentOctaves = settings.continentOctaves,
            ContinentPersistence = settings.continentPersistence,
            ContinentLacunarity = settings.continentLacunarity,
            ContinentStrength = settings.continentStrength,
            WarpScale = settings.warpScale,
            WarpOctaves = settings.warpOctaves,
            WarpPersistence = settings.warpPersistence,
            WarpLacunarity = settings.warpLacunarity,
            WarpStrength = settings.warpStrength,
            DetailScale = settings.detailScale,
            DetailOctaves = settings.detailOctaves,
            DetailPersistence = settings.detailPersistence,
            DetailLacunarity = settings.detailLacunarity,
            DetailStrength = settings.detailStrength,
            PlainUndulationStrength = settings.plainUndulationStrength,
            MountainStart = settings.mountainStart,
            MountainBlend = settings.mountainBlend,
            MountainChainScale = settings.mountainChainScale,
            MountainChainOctaves = settings.mountainChainOctaves,
            MountainChainPersistence = settings.mountainChainPersistence,
            MountainChainLacunarity = settings.mountainChainLacunarity,
            MountainChainStrength = settings.mountainChainStrength,
            MountainRidgeSharpness = settings.mountainRidgeSharpness,
            PlateauStrength = settings.plateauStrength,
            CliffStrength = settings.cliffStrength,
            CanyonStrength = settings.canyonStrength,
            CanyonScale = settings.canyonScale,
            MoistureScale = settings.moistureScale,
            TemperatureScale = settings.temperatureScale,
            SeaLevel = settings.seaLevel,
            CoastBlend = settings.coastBlend,
            ElevationStrength = settings.elevationStrength,
            OceanDepthStrength = settings.oceanDepthStrength,
            SeedOffset = new float3(
                settings.seed * 13.17f,
                settings.seed * 37.91f,
                settings.seed * 91.43f)
        };
    }
}
