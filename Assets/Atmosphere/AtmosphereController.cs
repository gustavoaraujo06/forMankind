using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(Camera))]
public class AtmosphereController : MonoBehaviour
{
    [SerializeField] CelestialBody currentBody;
    [SerializeField] Light sunOverride;

    static readonly int s_PlanetCenter   = Shader.PropertyToID("_AtmoPlanetCenter");
    static readonly int s_PlanetRadius   = Shader.PropertyToID("_AtmoPlanetRadius");
    static readonly int s_TopRadius      = Shader.PropertyToID("_AtmoTopRadius");
    static readonly int s_SunDir         = Shader.PropertyToID("_AtmoSunDir");
    static readonly int s_SunColor       = Shader.PropertyToID("_AtmoSunColor");
    static readonly int s_BetaR          = Shader.PropertyToID("_AtmoBetaR");
    static readonly int s_BetaM          = Shader.PropertyToID("_AtmoBetaM");
    static readonly int s_BetaMExt       = Shader.PropertyToID("_AtmoBetaMExt");
    static readonly int s_Hr             = Shader.PropertyToID("_AtmoHr");
    static readonly int s_Hm             = Shader.PropertyToID("_AtmoHm");
    static readonly int s_MieG           = Shader.PropertyToID("_AtmoMieG");
    static readonly int s_SpaceColor     = Shader.PropertyToID("_AtmoSpaceColor");
    static readonly int s_Exposure       = Shader.PropertyToID("_AtmoExposure");
    static readonly int s_AerialStrength = Shader.PropertyToID("_AtmoAerialPerspectiveStrength");
    static readonly int s_SunGlare       = Shader.PropertyToID("_AtmoSunGlareStrength");
    static readonly int s_HasCubemap     = Shader.PropertyToID("_AtmosphereHasCubemap");
    static readonly int s_Cubemap        = Shader.PropertyToID("_AtmosphereSpaceCubemap");
    static readonly int s_SamplesPrimary = Shader.PropertyToID("_AtmoSamplesPrimary");
    static readonly int s_SamplesLight   = Shader.PropertyToID("_AtmoSamplesLight");
    static readonly int s_UseMobile      = Shader.PropertyToID("_AtmoUseMobileQuality");

    Camera _cam;
    Volume _localVolume;
    AtmosphereVolumeComponent _volumeComp;
    Light _sun;

    void Awake()
    {
        _cam = GetComponent<Camera>();

        _localVolume          = gameObject.AddComponent<Volume>();
        _localVolume.isGlobal = true;
        _localVolume.priority = 10;
        _localVolume.weight   = 1f;
        _localVolume.profile  = ScriptableObject.CreateInstance<VolumeProfile>();
        _volumeComp           = _localVolume.profile.Add<AtmosphereVolumeComponent>(true);
    }

    void LateUpdate()
    {
        if (currentBody == null || currentBody.atmosphere == null)
        {
            _volumeComp.active = false;
            return;
        }

        AtmosphereProfile p       = currentBody.atmosphere;
        Vector3           center  = currentBody.transform.position;
        float             planetR = Mathf.Max(currentBody.radius, 0.001f);
        float             atmoH   = Mathf.Max(p.atmosphereHeight, 0.001f);
        float             atmoR   = planetR + atmoH;

        CacheSun();
        bool useMobile = Shader.GetGlobalInt(s_UseMobile) == 1;
        int  nPrimary  = useMobile ? p.primarySamplesMobile : p.primarySamplesPC;
        int  nLight    = useMobile ? p.lightSamplesMobile   : p.lightSamplesPC;

        Vector3 sunDir;
        Vector3 sunColor;
        if (_sun != null)
        {
            if (_sun.type == LightType.Directional)
                sunDir = -_sun.transform.forward;
            else
                sunDir = (_sun.transform.position - center).normalized;

            Color c = _sun.color.linear;
            sunColor = new Vector3(c.r, c.g, c.b) * (_sun.intensity * p.sunIntensity);
        }
        else
        {
            sunDir   = Vector3.up;
            sunColor = Vector3.one * p.sunIntensity;
        }

        _volumeComp.active = true;

        Shader.SetGlobalVector(s_PlanetCenter,   new Vector4(center.x,  center.y,  center.z,  0f));
        Shader.SetGlobalFloat(s_PlanetRadius,    planetR);
        Shader.SetGlobalFloat(s_TopRadius,       atmoR);
        Shader.SetGlobalVector(s_SunDir,         new Vector4(sunDir.x,   sunDir.y,   sunDir.z,   0f));
        Shader.SetGlobalVector(s_SunColor,       new Vector4(sunColor.x, sunColor.y, sunColor.z, 0f));
        float density = Mathf.Max(p.atmosphereDensity, 0f);
        Vector3 betaR = p.rayleighCoef * Mathf.Max(p.rayleighStrength, 0f) * density;
        float betaM = Mathf.Max(p.mieCoef, 0f) * Mathf.Max(p.mieStrength, 0f) * density;

        Shader.SetGlobalVector(s_BetaR,          new Vector4(betaR.x, betaR.y, betaR.z, 0f));
        Shader.SetGlobalFloat(s_BetaM,           betaM);
        Shader.SetGlobalFloat(s_BetaMExt,        betaM * Mathf.Max(p.mieAbsorption, 0f));
        Shader.SetGlobalFloat(s_Hr,              Mathf.Max(p.rayleighScaleHeight, 0.001f));
        Shader.SetGlobalFloat(s_Hm,              Mathf.Max(p.mieScaleHeight, 0.001f));
        Shader.SetGlobalFloat(s_MieG,            p.mieG);
        Shader.SetGlobalColor(s_SpaceColor,      p.spaceColor);
        Shader.SetGlobalFloat(s_Exposure,        Mathf.Max(p.exposure, 0f));
        Shader.SetGlobalFloat(s_AerialStrength, Mathf.Clamp01(p.aerialPerspectiveStrength));
        Shader.SetGlobalFloat(s_SunGlare,        Mathf.Max(p.sunGlareStrength, 0f));
        Shader.SetGlobalInt(s_SamplesPrimary,    nPrimary);
        Shader.SetGlobalInt(s_SamplesLight,      nLight);

        if (p.spaceSkybox != null)
        {
            Shader.SetGlobalTexture(s_Cubemap,   p.spaceSkybox);
            Shader.SetGlobalFloat(s_HasCubemap,  1f);
        }
        else
        {
            Shader.SetGlobalFloat(s_HasCubemap,  0f);
        }
    }

    void CacheSun()
    {
        if (_sun != null) return;
        _sun = sunOverride;
        if (_sun != null) return;
        _sun = RenderSettings.sun;
        if (_sun != null) return;

        Light fallbackPoint = null;
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (l.type == LightType.Directional) { _sun = l; return; }

            if (fallbackPoint == null && (l.type == LightType.Point || l.type == LightType.Spot))
            {
                if (l.name.Contains("Sun") || l.transform.parent != null && l.transform.parent.name.Contains("Sun"))
                    fallbackPoint = l;
            }
        }

        if (fallbackPoint != null)
            _sun = fallbackPoint;
    }

    void OnDestroy()
    {
        if (_localVolume != null && _localVolume.profile != null)
            Destroy(_localVolume.profile);
    }

    public void SetCurrentBody(CelestialBody body) => currentBody = body;
}
