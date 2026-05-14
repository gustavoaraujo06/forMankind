#ifndef FORMANKIND_ATMOSPHERE_COMMON_INCLUDED
#define FORMANKIND_ATMOSPHERE_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

// ── Globals (pushed by AtmosphereController) ─────────────────────────────────
float3 _AtmoPlanetCenter;
float  _AtmoPlanetRadius;
float  _AtmoTopRadius;

float3 _AtmoRayleighScattering;
float  _AtmoRayleighScaleHeight;
float  _AtmoDensityFalloffScale;
float3 _AtmoMieScattering;
float  _AtmoMieScatteringCoefficient;
float3 _AtmoMieExtinction;
float  _AtmoMieScaleHeight;
float  _AtmoMieAnisotropy;
float3 _AtmoOzoneAbsorption;
float  _AtmoOzoneCenter;
float  _AtmoOzoneWidth;
float  _AtmoGroundAlbedo;

float3 _AtmoSunDirectionWS;
float3 _AtmoSunIlluminance;
float  _AtmoSunAngularRadius;

float  _AtmoExposure;
float4 _AtmoNightLuminance;
float4 _AtmoSpaceColor;
float  _AtmosphereHasCubemap;
int    _AtmoRaymarchStepCount;

TEXTURECUBE(_AtmosphereSpaceCubemap);
SAMPLER(sampler_AtmosphereSpaceCubemap);

// ── LUTs (sampled at runtime) ────────────────────────────────────────────────
TEXTURE2D(_AtmoTransmittanceLUT);
SAMPLER(sampler_AtmoTransmittanceLUT);
TEXTURE2D(_AtmoMultiScatterLUT);
SAMPLER(sampler_AtmoMultiScatterLUT);
TEXTURE2D(_AtmoSkyViewLUT);
SAMPLER(sampler_AtmoSkyViewLUT);
TEXTURE3D(_AtmoAerialPerspectiveLUT);
SAMPLER(sampler_AtmoAerialPerspectiveLUT);

float2 _AtmoTransmittanceLUTSize; // (256, 64)
float2 _AtmoMultiScatterLUTSize;  // (32, 32)
float2 _AtmoSkyViewLUTSize;       // (192, 108)
float  _AtmoAPSliceCount;         // 32
float  _AtmoAPMaxDistance;

#ifndef ATMO_PI
#define ATMO_PI 3.14159265358979
#endif

// ── Geometry helpers ─────────────────────────────────────────────────────────

// Returns t for ray hit, or -1 on miss. Negative t means hit is behind origin.
float RaySphereNearest(float3 ro, float3 rd, float3 sc, float sr)
{
    float3 oc = ro - sc;
    float  b  = dot(oc, rd);
    float  c  = dot(oc, oc) - sr * sr;
    float  h  = b * b - c;
    if (h < 0.0) return -1.0;
    float sh = sqrt(h);
    float t0 = -b - sh;
    float t1 = -b + sh;
    if (t0 >= 0.0) return t0;
    return t1;
}

// Returns float2(tNear, tFar) or (-1,-1) on miss.
float2 RaySphere(float3 ro, float3 rd, float3 sc, float sr)
{
    float3 oc = ro - sc;
    float  b  = dot(oc, rd);
    float  c  = dot(oc, oc) - sr * sr;
    float  h  = b * b - c;
    if (h < 0.0) return float2(-1.0, -1.0);
    float sh = sqrt(h);
    return float2(-b - sh, -b + sh);
}

// Move ray origin onto the atmosphere shell if outside it.
// Returns false if the ray misses the atmosphere entirely.
bool MoveToTopAtmosphere(inout float3 ro, float3 rd, float3 pc, float Ra)
{
    float h = length(ro - pc);
    if (h <= Ra) return true;
    float2 t = RaySphere(ro, rd, pc, Ra);
    if (t.y < 0.0) return false;
    ro = ro + rd * max(t.x, 0.0) + (rd * 0.001); // small bias inside
    return true;
}

// ── Medium ───────────────────────────────────────────────────────────────────

struct MediumSample
{
    float3 scatteringRayleigh;
    float3 scatteringMie;
    float3 extinction;
};

MediumSample SampleMedium(float altitudeKm)
{
    float densR = exp(-altitudeKm / max(_AtmoDensityFalloffScale, 1e-3));
    float densM = exp(-altitudeKm / _AtmoMieScaleHeight);
    // Triangle ozone distribution centered at _AtmoOzoneCenter with half-width _AtmoOzoneWidth.
    float densO = max(0.0, 1.0 - abs(altitudeKm - _AtmoOzoneCenter) / _AtmoOzoneWidth);
    float3 mieCoefficient = float3(_AtmoMieScatteringCoefficient, _AtmoMieScatteringCoefficient, _AtmoMieScatteringCoefficient);

    MediumSample m;
    m.scatteringRayleigh = _AtmoRayleighScattering * densR;
    m.scatteringMie      = mieCoefficient * densM;
    float3 extR = _AtmoRayleighScattering * densR;
    float3 extM = mieCoefficient * densM;
    float3 extO = _AtmoOzoneAbsorption * densO;
    m.extinction         = extR + extM + extO;
    return m;
}

// ── Phase functions ──────────────────────────────────────────────────────────

float PhaseRayleigh(float cosTheta)
{
    return (3.0 / (16.0 * ATMO_PI)) * (1.0 + cosTheta * cosTheta);
}

float PhaseMieCornetteShanks(float cosTheta, float g)
{
    float g2 = g * g;
    float num = (1.0 - g2) * (1.0 + cosTheta * cosTheta);
    float den = (2.0 + g2) * pow(max(1.0 + g2 - 2.0 * g * cosTheta, 1e-4), 1.5);
    return (3.0 / (8.0 * ATMO_PI)) * (num / den);
}

float PhaseIsotropic() { return 1.0 / (4.0 * ATMO_PI); }

#endif
