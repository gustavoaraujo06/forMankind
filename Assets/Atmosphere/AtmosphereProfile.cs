using UnityEngine;

[CreateAssetMenu(menuName = "ForMankind/Atmosphere Profile")]
public class AtmosphereProfile : ScriptableObject
{
    [Header("Dimensions")]
    public float atmosphereHeight = 180f;

    [Header("Space Background")]
    public Color   spaceColor  = Color.black;
    public Cubemap spaceSkybox;

    [Header("Scattering")]
    [Min(0f)] public float atmosphereDensity = 0.22f;
    [Min(0f)] public float exposure = 0.8f;
    [Range(0f, 1f)] public float aerialPerspectiveStrength = 0.06f;

    [Header("Rayleigh")]
    public Vector3 rayleighCoef        = new Vector3(0.0012f, 0.0030f, 0.0080f);
    public float   rayleighScaleHeight = 55f;
    [Min(0f)] public float rayleighStrength = 0.45f;

    [Header("Mie")]
    public float mieCoef        = 0.0020f;
    public float mieScaleHeight = 18f;
    [Range(-0.999f, 0.999f)]
    public float mieG           = 0.76f;
    public float mieAbsorption  = 1.05f;
    [Min(0f)] public float mieStrength = 0.04f;
    [Min(0f)] public float sunGlareStrength = 0.35f;

    [Header("Sun")]
    public float sunIntensity = 3.5f;

    [Header("Quality")]
    [Range(4, 32)] public int primarySamplesPC     = 16;
    [Range(2, 16)] public int lightSamplesPC       = 8;
    [Range(4, 16)] public int primarySamplesMobile = 8;
    [Range(2, 8)]  public int lightSamplesMobile   = 4;
}
