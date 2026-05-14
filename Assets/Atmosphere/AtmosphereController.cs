using UnityEngine;
using UnityEngine.Rendering;

public static class AtmosphereSystem
{
    public static AtmosphereProfile CurrentProfile;
    public static CelestialBody     CurrentBody;
    public static float             CurrentAerialPerspectiveMaxDistance;
}

[RequireComponent(typeof(Camera))]
public class AtmosphereController : MonoBehaviour
{
    [SerializeField] CelestialBody currentBody;
    [SerializeField] Light sunOverride;

    // 100 000 lux ≈ Earth noon. Authoring sun strength in lux gives a physical reference;
    // dividing by this normalizes a noon-day sun to ~1.0 of render brightness before exposure.
    const float ReferenceIlluminanceLux = 100000f;

    static readonly int s_PlanetCenter        = Shader.PropertyToID("_AtmoPlanetCenter");
    static readonly int s_PlanetRadius        = Shader.PropertyToID("_AtmoPlanetRadius");
    static readonly int s_TopRadius           = Shader.PropertyToID("_AtmoTopRadius");

    static readonly int s_DensityFalloffScale = Shader.PropertyToID("_AtmoDensityFalloffScale");
    static readonly int s_RaymarchStepCount   = Shader.PropertyToID("_AtmoRaymarchStepCount");
    static readonly int s_RayleighScattering  = Shader.PropertyToID("_AtmoRayleighScattering");
    static readonly int s_RayleighScaleHeight = Shader.PropertyToID("_AtmoRayleighScaleHeight");
    static readonly int s_MieScattering       = Shader.PropertyToID("_AtmoMieScattering");
    static readonly int s_MieScatteringCoefficient = Shader.PropertyToID("_AtmoMieScatteringCoefficient");
    static readonly int s_MieExtinction       = Shader.PropertyToID("_AtmoMieExtinction");
    static readonly int s_MieScaleHeight      = Shader.PropertyToID("_AtmoMieScaleHeight");
    static readonly int s_MieAnisotropy       = Shader.PropertyToID("_AtmoMieAnisotropy");
    static readonly int s_OzoneAbsorption     = Shader.PropertyToID("_AtmoOzoneAbsorption");
    static readonly int s_OzoneCenter         = Shader.PropertyToID("_AtmoOzoneCenter");
    static readonly int s_OzoneWidth          = Shader.PropertyToID("_AtmoOzoneWidth");
    static readonly int s_GroundAlbedo        = Shader.PropertyToID("_AtmoGroundAlbedo");

    static readonly int s_SunDirectionWS      = Shader.PropertyToID("_AtmoSunDirectionWS");
    static readonly int s_SunIlluminance      = Shader.PropertyToID("_AtmoSunIlluminance");
    static readonly int s_SurfaceSunColor     = Shader.PropertyToID("_AtmoSurfaceSunColor");
    static readonly int s_SunAngularRadius    = Shader.PropertyToID("_AtmoSunAngularRadius");
    static readonly int s_Exposure            = Shader.PropertyToID("_AtmoExposure");
    static readonly int s_NightLuminance      = Shader.PropertyToID("_AtmoNightLuminance");
    static readonly int s_SpaceColor          = Shader.PropertyToID("_AtmoSpaceColor");
    static readonly int s_APMaxDistance       = Shader.PropertyToID("_AtmoAPMaxDistance");
    static readonly int s_HasCubemap          = Shader.PropertyToID("_AtmosphereHasCubemap");
    static readonly int s_Cubemap             = Shader.PropertyToID("_AtmosphereSpaceCubemap");

    static readonly int s_PlanetSunColor      = Shader.PropertyToID("_PlanetSunColor");
    static readonly int s_PlanetSunWrap       = Shader.PropertyToID("_PlanetSunWrap");

    static readonly int s_StarIntensity       = Shader.PropertyToID("_StarfieldIntensity");
    static readonly int s_StarDensity         = Shader.PropertyToID("_StarfieldDensity");
    static readonly int s_StarTwinkleAmp      = Shader.PropertyToID("_StarfieldTwinkleAmp");
    static readonly int s_StarMilkyWayBoost   = Shader.PropertyToID("_StarfieldMilkyWayBoost");
    static readonly int s_StarGalacticPole    = Shader.PropertyToID("_StarfieldGalacticPoleWS");
    static readonly int s_StarNebulaIntensity = Shader.PropertyToID("_StarfieldNebulaIntensity");

    Volume _localVolume;
    AtmosphereVolumeComponent _volumeComp;

    void Awake()
    {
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
            AtmosphereSystem.CurrentProfile = null;
            AtmosphereSystem.CurrentBody = null;
            AtmosphereSystem.CurrentAerialPerspectiveMaxDistance = 0f;
            return;
        }

        AtmosphereProfile p = currentBody.atmosphere;
        Vector3 center  = currentBody.transform.position;
        float   planetR = Mathf.Max(currentBody.radius, 0.001f);
        float   atmoH   = Mathf.Max(p.atmosphereHeight, 0.001f);
        float   atmoR   = planetR + atmoH;
        float   cameraAltitude = Mathf.Max(0f, Vector3.Distance(transform.position, center) - planetR);
        float   apMaxDistance = Mathf.Max(Mathf.Max(planetR, atmoH * 4f), cameraAltitude + atmoH * 2f);

        Light sun = ResolveSun();

        Vector3 sunDir;
        Color linearColor;
        if (sun != null)
        {
            if (sun.type == LightType.Directional)
                sunDir = -sun.transform.forward;
            else
                sunDir = (sun.transform.position - center).normalized;
            linearColor = sun.color.linear;
        }
        else
        {
            sunDir = Vector3.up;
            linearColor = Color.white;
        }

        // Single conversion from authored lux to render space, applied uniformly to surface and atmosphere.
        // Surface shaders receive `surfaceSunColor` directly; the atmosphere multiplies by `sunIntensity`
        // as a scattering boost to bring extinction-thin integrals into a visible range.
        float surfaceMultiplier = (p.sunIlluminanceLux / ReferenceIlluminanceLux) * p.exposure;
        Vector3 surfaceSunColor = new Vector3(linearColor.r, linearColor.g, linearColor.b) * surfaceMultiplier;
        Vector3 sunIlluminance = surfaceSunColor * p.sunIntensity;

        _volumeComp.active = true;
        AtmosphereSystem.CurrentProfile = p;
        AtmosphereSystem.CurrentBody = currentBody;
        AtmosphereSystem.CurrentAerialPerspectiveMaxDistance = apMaxDistance;

        Shader.SetGlobalVector(s_PlanetCenter, center);
        Shader.SetGlobalFloat(s_PlanetRadius, planetR);
        Shader.SetGlobalFloat(s_TopRadius, atmoR);

        float mieScatteringCoefficient = Mathf.Max(p.mieScatteringCoefficient, 0f);
        Vector3 mieScattering = Vector3.one * mieScatteringCoefficient;

        Shader.SetGlobalFloat (s_DensityFalloffScale, Mathf.Max(p.densityFalloffScale, 0.001f));
        Shader.SetGlobalInt   (s_RaymarchStepCount, Mathf.Clamp(p.raymarchStepCount, 8, 128));
        Shader.SetGlobalVector(s_RayleighScattering, p.rayleighScattering);
        Shader.SetGlobalFloat (s_RayleighScaleHeight, Mathf.Max(p.densityFalloffScale, 0.001f));
        Shader.SetGlobalVector(s_MieScattering, mieScattering);
        Shader.SetGlobalFloat (s_MieScatteringCoefficient, mieScatteringCoefficient);
        Shader.SetGlobalVector(s_MieExtinction, mieScattering);
        Shader.SetGlobalFloat (s_MieScaleHeight, Mathf.Max(p.mieScaleHeight, 0.001f));
        Shader.SetGlobalFloat (s_MieAnisotropy, p.mieAnisotropy);
        Shader.SetGlobalVector(s_OzoneAbsorption, p.ozoneAbsorption);
        Shader.SetGlobalFloat (s_OzoneCenter, p.ozoneCenterAltitude);
        Shader.SetGlobalFloat (s_OzoneWidth, Mathf.Max(p.ozoneWidth, 0.001f));
        Shader.SetGlobalFloat (s_GroundAlbedo, p.groundAlbedo);

        Shader.SetGlobalVector(s_SunDirectionWS, sunDir);
        Shader.SetGlobalVector(s_SunIlluminance, sunIlluminance);
        Shader.SetGlobalVector(s_SurfaceSunColor, surfaceSunColor);

        // Override the SolarSystem default with profile-driven values: surface shaders that read
        // `_PlanetSunColor` / `_PlanetSunWrap` now reflect this planet's atmosphere authoring.
        Shader.SetGlobalVector(s_PlanetSunColor, new Vector4(surfaceSunColor.x, surfaceSunColor.y, surfaceSunColor.z, 1f));
        Shader.SetGlobalFloat(s_PlanetSunWrap, p.sunWrap);
        Shader.SetGlobalFloat (s_SunAngularRadius, p.sunAngularRadiusDeg * Mathf.Deg2Rad);
        Shader.SetGlobalFloat (s_Exposure, Mathf.Max(p.exposure, 0f));
        Shader.SetGlobalColor (s_NightLuminance, p.nightLuminance.linear);
        Shader.SetGlobalColor (s_SpaceColor, p.spaceColor.linear);
        Shader.SetGlobalFloat (s_APMaxDistance, apMaxDistance);

        if (p.spaceSkybox != null)
        {
            Shader.SetGlobalTexture(s_Cubemap, p.spaceSkybox);
            Shader.SetGlobalFloat(s_HasCubemap, 1f);
        }
        else
        {
            Shader.SetGlobalFloat(s_HasCubemap, 0f);
        }

        Vector3 pole = p.galacticPoleWS.sqrMagnitude < 1e-8f ? Vector3.up : p.galacticPoleWS.normalized;
        Shader.SetGlobalFloat (s_StarIntensity,       p.starfieldIntensity);
        Shader.SetGlobalFloat (s_StarDensity,         p.starfieldDensity);
        Shader.SetGlobalFloat (s_StarTwinkleAmp,      p.starfieldTwinkleAmp);
        Shader.SetGlobalFloat (s_StarMilkyWayBoost,   p.milkyWayBoost);
        Shader.SetGlobalVector(s_StarGalacticPole,    pole);
        Shader.SetGlobalFloat (s_StarNebulaIntensity, p.nebulaIntensity);
    }

    Light ResolveSun()
    {
        // Resolve every frame so that whichever sun SolarSystem registered as RenderSettings.sun
        // wins, even if the active body or solar system gets rebuilt at runtime.
        if (sunOverride != null) return sunOverride;
        return RenderSettings.sun;
    }

    void OnDestroy()
    {
        if (_localVolume != null && _localVolume.profile != null)
            Destroy(_localVolume.profile);
    }

    public void SetCurrentBody(CelestialBody body) => currentBody = body;
}
