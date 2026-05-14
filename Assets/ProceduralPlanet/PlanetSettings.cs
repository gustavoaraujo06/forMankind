using System;
using UnityEngine;

[System.Serializable]
public struct OrbitalElements
{
    [Min(0.001f)] public float semiMajorAxis;
    [Range(0f, 0.99f)] public float eccentricity;
    public float inclinationDegrees;
    public float longitudeOfAscendingNodeDegrees;
    public float argumentOfPeriapsisDegrees;
    [Min(0.001f)] public float orbitalPeriodSeconds;
    public float startMeanAnomalyDegrees;

    public void Validate()
    {
        semiMajorAxis = Mathf.Max(0.001f, semiMajorAxis);
        eccentricity = Mathf.Clamp(eccentricity, 0f, 0.99f);
        orbitalPeriodSeconds = Mathf.Max(0.001f, orbitalPeriodSeconds);
    }

    public Vector3 EvaluatePosition(float simulationTime)
    {
        float meanMotion = (2f * Mathf.PI) / orbitalPeriodSeconds;
        float meanAnomaly = Mathf.Deg2Rad * startMeanAnomalyDegrees + (simulationTime * meanMotion);
        float eccentricAnomaly = SolveKepler(meanAnomaly, eccentricity);
        float cosE = Mathf.Cos(eccentricAnomaly);
        float sinE = Mathf.Sin(eccentricAnomaly);

        float xOrbital = semiMajorAxis * (cosE - eccentricity);
        float zOrbital = semiMajorAxis * Mathf.Sqrt(1f - eccentricity * eccentricity) * sinE;
        Vector3 orbitalPlanePosition = new Vector3(xOrbital, 0f, zOrbital);

        Quaternion orientation =
            Quaternion.Euler(0f, longitudeOfAscendingNodeDegrees, 0f)
            * Quaternion.Euler(inclinationDegrees, 0f, 0f)
            * Quaternion.Euler(0f, argumentOfPeriapsisDegrees, 0f);

        return orientation * orbitalPlanePosition;
    }

    public Vector3d EvaluatePositionD(double simulationTime)
    {
        Validate();

        double meanMotion = (2d * Math.PI) / orbitalPeriodSeconds;
        double meanAnomaly = Mathf.Deg2Rad * startMeanAnomalyDegrees + simulationTime * meanMotion;
        double eccentricAnomaly = SolveKeplerD(meanAnomaly, eccentricity);
        double cosE = Math.Cos(eccentricAnomaly);
        double sinE = Math.Sin(eccentricAnomaly);
        double axis = semiMajorAxis;
        double eccentricityD = eccentricity;

        Vector3d orbitalPlanePosition = new Vector3d(
            axis * (cosE - eccentricityD),
            0d,
            axis * Math.Sqrt(1d - eccentricityD * eccentricityD) * sinE);

        return Vector3d.Rotate(GetOrientation(), orbitalPlanePosition);
    }

    public Vector3d EvaluateVelocityD(double simulationTime)
    {
        Validate();

        double meanMotion = (2d * Math.PI) / orbitalPeriodSeconds;
        double meanAnomaly = Mathf.Deg2Rad * startMeanAnomalyDegrees + simulationTime * meanMotion;
        double eccentricityD = eccentricity;
        double eccentricAnomaly = SolveKeplerD(meanAnomaly, eccentricityD);
        double cosE = Math.Cos(eccentricAnomaly);
        double sinE = Math.Sin(eccentricAnomaly);
        double dEdt = meanMotion / Math.Max(1e-9d, 1d - eccentricityD * cosE);
        double axis = semiMajorAxis;

        Vector3d orbitalPlaneVelocity = new Vector3d(
            -axis * sinE * dEdt,
            0d,
            axis * Math.Sqrt(1d - eccentricityD * eccentricityD) * cosE * dEdt);

        return Vector3d.Rotate(GetOrientation(), orbitalPlaneVelocity);
    }

    private static float SolveKepler(float meanAnomaly, float eccentricity)
    {
        float normalizedMeanAnomaly = Mathf.Repeat(meanAnomaly + Mathf.PI, 2f * Mathf.PI) - Mathf.PI;
        float eccentricAnomaly = eccentricity < 0.8f ? normalizedMeanAnomaly : Mathf.PI;

        for (int i = 0; i < 6; i++)
        {
            float f = eccentricAnomaly - eccentricity * Mathf.Sin(eccentricAnomaly) - normalizedMeanAnomaly;
            float fPrime = 1f - eccentricity * Mathf.Cos(eccentricAnomaly);
            eccentricAnomaly -= f / fPrime;
        }

        return eccentricAnomaly;
    }

    private static double SolveKeplerD(double meanAnomaly, double eccentricity)
    {
        double normalizedMeanAnomaly = Repeat(meanAnomaly + Math.PI, 2d * Math.PI) - Math.PI;
        double eccentricAnomaly = eccentricity < 0.8d ? normalizedMeanAnomaly : Math.PI;

        for (int i = 0; i < 8; i++)
        {
            double f = eccentricAnomaly - eccentricity * Math.Sin(eccentricAnomaly) - normalizedMeanAnomaly;
            double fPrime = 1d - eccentricity * Math.Cos(eccentricAnomaly);
            eccentricAnomaly -= f / fPrime;
        }

        return eccentricAnomaly;
    }

    private static double Repeat(double value, double length)
    {
        return value - Math.Floor(value / length) * length;
    }

    private Quaternion GetOrientation()
    {
        return Quaternion.Euler(0f, longitudeOfAscendingNodeDegrees, 0f)
            * Quaternion.Euler(inclinationDegrees, 0f, 0f)
            * Quaternion.Euler(0f, argumentOfPeriapsisDegrees, 0f);
    }
}

[System.Serializable]
public class ChildBodyDefinition
{
    public PlanetSettings body;
    public OrbitalElements orbit;
}

[CreateAssetMenu(menuName = "ForMankind/Procedural Planet/Planet Settings")]
public class PlanetSettings : ScriptableObject
{
    public enum BodyKind
    {
        RockyPlanet,
        GasGiant,
        Star
    }

    [Header("Celestial Body")]
    public BodyKind bodyKind = BodyKind.RockyPlanet;
    [Min(0.01f)] public float displayRadius = 2000f;
    [Min(0f)] public float dayDurationSeconds = 120f;
    public float axialTiltDegrees = 23.5f;
    public Material bodyMaterial;
    public Color bodyColor = Color.white;

    [Header("Star")]
    public Color emissiveColor = new Color(1f, 0.95f, 0.8f, 1f);
    [Min(0f)] public float emissiveIntensity = 2f;
    public Color lightColor = new Color(1f, 0.95f, 0.85f, 1f);
    [Min(0f)] public float lightIntensity = 2f;
    [Min(0f)] public float lightRange = 500000f;

    [Header("Hierarchy")]
    public ChildBodyDefinition[] childBodies;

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

    [Header("Vegetation")]
    public PlanetGrassProfile grassProfile;
    public PlanetTreeProfile treeProfile;
    public bool generateGrass = true;
    public bool generateTrees = true;

    [Header("World Integration")]
    public bool configureCelestialBody = true;
    [Min(0.001f)] public float bodyMass = 1000000f;
    [Min(0f)] public float soiRadius = 0f;
    public AtmosphereProfile atmosphereProfile;
    public bool addTerrainColliders = true;
    [Range(0, 31)] public int terrainLayer = 0;
    public bool configureAtmosphereControllers = true;
    public bool addAtmosphereControllerToMainCamera = true;
    public bool autoWireSceneReferences = true;

    [Header("Generation")]
    public bool generateOnStart = true;
    public bool autoRegenerateInEditor = false;

    private void OnValidate()
    {
        displayRadius = Mathf.Max(0.01f, displayRadius);
        dayDurationSeconds = Mathf.Max(0f, dayDurationSeconds);
        emissiveIntensity = Mathf.Max(0f, emissiveIntensity);
        lightIntensity = Mathf.Max(0f, lightIntensity);
        lightRange = Mathf.Max(0f, lightRange);
        soiRadius = Mathf.Max(0f, soiRadius);

        if (childBodies == null)
            return;

        for (int i = 0; i < childBodies.Length; i++)
        {
            if (childBodies[i] == null)
                continue;

            childBodies[i].orbit.Validate();
        }
    }
}
