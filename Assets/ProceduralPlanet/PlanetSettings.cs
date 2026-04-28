using UnityEngine;

[CreateAssetMenu(menuName = "ForMankind/Procedural Planet/Planet Settings")]
public class PlanetSettings : ScriptableObject
{
    [Header("Shape")]
    [Min(1f)] public float radius = 2000f;
    [Range(1, 256)] public int terrainResolution = 128;

    [Header("Terrain")]
    public NoiseSettings noise = new NoiseSettings();
    public Material terrainMaterial;

    [Header("Terrain Colors")]
    public Color deepOceanColor = new Color(0.01f, 0.05f, 0.18f, 1f);
    public Color shallowOceanColor = new Color(0.05f, 0.32f, 0.48f, 1f);
    public Color beachColor = new Color(0.95f, 0.78f, 0.32f, 1f);
    public Color lowlandColor = new Color(0.16f, 0.42f, 0.16f, 1f);
    public Color dryLowlandColor = new Color(0.88f, 0.55f, 0.16f, 1f);
    public Color wetLowlandColor = new Color(0.05f, 0.7f, 0.24f, 1f);
    public Color plateauColor = new Color(0.63f, 0.28f, 0.82f, 1f);
    public Color cliffColor = new Color(0.95f, 0.34f, 0.28f, 1f);
    public Color canyonColor = new Color(0.72f, 0.2f, 0.1f, 1f);
    public Color mountainColor = new Color(0.38f, 0.32f, 0.25f, 1f);
    public Color snowColor = new Color(0.88f, 0.9f, 0.88f, 1f);

    [Header("Water")]
    public bool generateWater = true;
    [Range(1, 256)] public int waterResolution = 128;
    [Min(0f)] public float waterLevelOffset = 0.25f;
    public Material waterMaterial;

    [Header("World Integration")]
    public bool configureCelestialBody = true;
    [Min(0.001f)] public float bodyMass = 1000000f;
    public AtmosphereProfile atmosphereProfile;
    public bool addTerrainColliders = true;
    [Range(0, 31)] public int terrainLayer = 0;
    public bool configureAtmosphereControllers = true;
    public bool addAtmosphereControllerToMainCamera = true;
    public bool autoWireSceneReferences = true;

    [Header("Generation")]
    public bool generateOnStart = true;
    public bool autoRegenerateInEditor = false;
}
