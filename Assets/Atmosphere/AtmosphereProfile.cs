using UnityEngine;

[CreateAssetMenu(menuName = "ForMankind/Atmosphere Profile")]
public class AtmosphereProfile : ScriptableObject
{
    [Header("Dimensions")]
    [Min(1f)] public float atmosphereHeight = 100f;

    [Header("Density")]
    [Min(0.1f)] public float densityFalloffScale = 8f;
    [Range(8, 128)] public int raymarchStepCount = 32;

    [Header("Space Background")]
    public Color   spaceColor  = Color.black;
    public Cubemap spaceSkybox;

    [Header("Rayleigh (per km, RGB)")]
    public Vector3 rayleighScattering = new Vector3(5.802e-3f, 13.558e-3f, 33.100e-3f);

    [HideInInspector] public float rayleighScaleHeight = 8f;

    [Header("Mie (per km)")]
    [Min(0f)] public float mieScatteringCoefficient = 3.996e-3f;
    [Min(0.1f)] public float mieScaleHeight = 1.2f;
    [Range(-0.999f, 0.999f)] public float mieAnisotropy = 0.8f;

    [HideInInspector] public Vector3 mieScattering = new Vector3(3.996e-3f, 3.996e-3f, 3.996e-3f);
    [HideInInspector] public Vector3 mieExtinction = new Vector3(3.996e-3f, 3.996e-3f, 3.996e-3f);

    [Header("Ozone (per km, absorption)")]
    public Vector3 ozoneAbsorption = new Vector3(0.65e-3f, 1.881e-3f, 0.085e-3f);
    [Min(0f)] public float ozoneCenterAltitude = 25f;
    [Min(0.1f)] public float ozoneWidth = 15f;

    [Header("Ground / Sun")]
    [Range(0f, 1f)] public float groundAlbedo = 0.3f;
    [Min(0f)] public float sunIlluminanceLux = 120000f;
    [Min(0f)] public float sunIntensity = 20f;
    [Range(0.05f, 5f)] public float sunAngularRadiusDeg = 0.27f;
    [Range(0f, 1f)] public float sunWrap = 0.35f;

    [Header("Tonemapping")]
    [Min(0f)] public float exposure = 10f;

    [Header("Night")]
    [ColorUsage(false, true)] public Color nightLuminance = new Color(0.004f, 0.005f, 0.008f, 1f);

    [Header("Starfield")]
    [Min(0f)] public float starfieldIntensity = 1f;
    [Range(0f, 2f)] public float starfieldDensity = 1f;
    [Range(0f, 1f)] public float starfieldTwinkleAmp = 0.4f;
    [Range(0f, 4f)] public float milkyWayBoost = 1.8f;
    public Vector3 galacticPoleWS = new Vector3(0.4f, 1f, 0.2f);
    [Min(0f)] public float nebulaIntensity = 1f;

    [SerializeField, HideInInspector] int _version;
    public int Version => _version;

    void OnValidate()
    {
        atmosphereHeight     = Mathf.Max(1f, atmosphereHeight);
        densityFalloffScale  = Mathf.Max(0.1f, densityFalloffScale);
        raymarchStepCount    = Mathf.Clamp(raymarchStepCount, 8, 128);
        rayleighScaleHeight  = densityFalloffScale;
        mieScatteringCoefficient = Mathf.Max(0f, mieScatteringCoefficient);
        mieScattering        = Vector3.one * mieScatteringCoefficient;
        mieExtinction        = Vector3.one * mieScatteringCoefficient;
        mieScaleHeight       = Mathf.Max(0.1f, mieScaleHeight);
        ozoneCenterAltitude  = Mathf.Max(0f, ozoneCenterAltitude);
        ozoneWidth           = Mathf.Max(0.1f, ozoneWidth);
        sunIlluminanceLux    = Mathf.Max(0f, sunIlluminanceLux);
        sunIntensity         = Mathf.Max(0f, sunIntensity);
        sunAngularRadiusDeg  = Mathf.Clamp(sunAngularRadiusDeg, 0.05f, 5f);
        sunWrap              = Mathf.Clamp01(sunWrap);
        exposure             = Mathf.Max(0f, exposure);
        starfieldIntensity   = Mathf.Max(0f, starfieldIntensity);
        starfieldDensity     = Mathf.Clamp(starfieldDensity, 0f, 2f);
        starfieldTwinkleAmp  = Mathf.Clamp01(starfieldTwinkleAmp);
        milkyWayBoost        = Mathf.Clamp(milkyWayBoost, 0f, 4f);
        nebulaIntensity      = Mathf.Max(0f, nebulaIntensity);
        if (galacticPoleWS.sqrMagnitude < 1e-8f)
            galacticPoleWS = Vector3.up;
        else
            galacticPoleWS = galacticPoleWS.normalized;
        _version++;
    }
}
