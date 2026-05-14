#ifndef FORMANKIND_PLANET_SUN_LIGHTING_INCLUDED
#define FORMANKIND_PLANET_SUN_LIGHTING_INCLUDED

// Unified day/night lighting for every ForMankind surface shader.
// Published once per frame by SolarSystem (direction, color) and AtmosphereController (night, exposure).
// All sun-lit surfaces (planet, water, grass, trees) read from these same globals so terminators stay locked.

float4 _PlanetSunDirectionWS;  // xyz = direction FROM surface TO sun (same convention as URP Light.direction)
float4 _PlanetSunColor;        // rgb = linear color pre-multiplied by render-space radiance (lux / 1e5 * exposure)
float  _PlanetSunEnabled;      // 1 when a star drives the system, 0 otherwise
float  _PlanetSunWrap;         // 0..1, wraps NdotL toward the shadow side for a soft terminator

float4 _AtmoNightLuminance;    // night-side floor (set by AtmosphereController)

bool IsPlanetSunEnabled()
{
    return _PlanetSunEnabled > 0.5;
}

half3 GetPlanetSunDirection()
{
    return (half3)_PlanetSunDirectionWS.xyz;
}

half3 GetPlanetSunColor()
{
    return (half3)_PlanetSunColor.rgb;
}

half GetPlanetSunWrap()
{
    return (half)_PlanetSunWrap;
}

// Wrap-Lambert with smoothstep S-curve. The single canonical terminator curve for the project.
half3 PlanetWrapDiffuse(half3 N, half3 L, half3 lightColor, half wrap)
{
    half ndl = dot(N, L);
    half wrapped = saturate((ndl + wrap) / (1.0h + wrap));
    wrapped = wrapped * wrapped * (3.0h - 2.0h * wrapped);
    return lightColor * wrapped;
}

// Default-wrap convenience that pulls direction, color, and wrap from globals.
half3 ComputePlanetDirectLight(half3 N)
{
    if (!IsPlanetSunEnabled())
        return 0;
    return PlanetWrapDiffuse(N, GetPlanetSunDirection(), GetPlanetSunColor(), GetPlanetSunWrap());
}

// Variant with caller-supplied wrap (e.g. water can run softer).
half3 ComputePlanetDirectLight(half3 N, half wrap)
{
    if (!IsPlanetSunEnabled())
        return 0;
    return PlanetWrapDiffuse(N, GetPlanetSunDirection(), GetPlanetSunColor(), wrap);
}

// SH probe + night floor. Use on surfaces without a planet-up reference (trees, leaves).
half3 ComputePlanetAmbient(half3 N)
{
    return (half3)SampleSH(N) + (half3)_AtmoNightLuminance.rgb;
}

// Hemispheric sky/ground ambient + SH + night floor. radialN is the surface-up direction
// in world space (i.e. (positionWS - planetCenter) normalized).
half3 ComputePlanetAmbientHemi(half3 N, half3 radialN, half3 skyColor, half3 groundColor, half hemiStrength, half shStrength)
{
    half3 L = GetPlanetSunDirection();
    half hemi = saturate(0.5h + 0.5h * dot(radialN, L));
    half3 ambHemi = lerp(groundColor, skyColor, hemi);
    half3 ambSH = (half3)SampleSH(N);
    return ambHemi * hemiStrength + ambSH * shStrength + (half3)_AtmoNightLuminance.rgb;
}

#endif // FORMANKIND_PLANET_SUN_LIGHTING_INCLUDED
