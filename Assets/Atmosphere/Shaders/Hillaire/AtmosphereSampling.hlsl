#ifndef FORMANKIND_ATMOSPHERE_SAMPLING_INCLUDED
#define FORMANKIND_ATMOSPHERE_SAMPLING_INCLUDED

#include "AtmosphereCommon.hlsl"

// All UV mappings here follow Sébastien Hillaire's "A Scalable and Production
// Ready Sky and Atmosphere Rendering Technique" (2020) parametrizations.

// ── Transmittance LUT (u=mu, v=altitude) ─────────────────────────────────────
// r in [Rp, Ra], mu = cos(view zenith).
float2 TransmittanceLUT_UV(float r, float mu)
{
    float Rp = _AtmoPlanetRadius;
    float Ra = _AtmoTopRadius;
    float H  = sqrt(max(Ra * Ra - Rp * Rp, 0.0));
    float rho = sqrt(max(r * r - Rp * Rp, 0.0));
    float discriminant = r * r * (mu * mu - 1.0) + Ra * Ra;
    float d   = max(0.0, (-r * mu + sqrt(max(discriminant, 0.0))));
    float dMin = Ra - r;
    float dMax = rho + H;
    float uMu = (dMax - dMin) > 1e-5 ? saturate((d - dMin) / (dMax - dMin)) : 0.0;
    float vR  = saturate(rho / max(H, 1e-5));
    return float2(uMu, vR);
}

void TransmittanceLUT_RMu(float2 uv, out float r, out float mu)
{
    float Rp = _AtmoPlanetRadius;
    float Ra = _AtmoTopRadius;
    float H  = sqrt(max(Ra * Ra - Rp * Rp, 0.0));
    float rho = H * uv.y;
    r = sqrt(rho * rho + Rp * Rp);
    float dMin = Ra - r;
    float dMax = rho + H;
    float d   = dMin + uv.x * (dMax - dMin);
    if (d < 1e-5) { mu = 1.0; return; }
    mu = (Ra * Ra - r * r - d * d) / (2.0 * r * d);
    mu = clamp(mu, -1.0, 1.0);
}

float3 SampleTransmittance(float r, float mu)
{
    float2 uv = TransmittanceLUT_UV(r, mu);
    return SAMPLE_TEXTURE2D_LOD(_AtmoTransmittanceLUT, sampler_AtmoTransmittanceLUT, uv, 0).rgb;
}

// ── Multi-scatter LUT (u=mu_sun, v=altitude) ─────────────────────────────────
float2 MultiScatterLUT_UV(float r, float muSun)
{
    float u = saturate(muSun * 0.5 + 0.5);
    float v = saturate((r - _AtmoPlanetRadius) / max(_AtmoTopRadius - _AtmoPlanetRadius, 1e-5));
    return float2(u, v);
}

void MultiScatterLUT_RMu(float2 uv, out float r, out float muSun)
{
    muSun = clamp(uv.x * 2.0 - 1.0, -1.0, 1.0);
    r = _AtmoPlanetRadius + uv.y * (_AtmoTopRadius - _AtmoPlanetRadius);
}

float3 SampleMultiScatter(float r, float muSun)
{
    float2 uv = MultiScatterLUT_UV(r, muSun);
    return SAMPLE_TEXTURE2D_LOD(_AtmoMultiScatterLUT, sampler_AtmoMultiScatterLUT, uv, 0).rgb;
}

// ── Sky-View LUT (u=azimuth, v=zenith with horizon emphasis) ─────────────────
// Hillaire's non-linear vertical parametrization that puts the horizon at v=0.5.

float2 SkyViewLUT_UV(float r, float3 viewDir, float3 up)
{
    float Rp = _AtmoPlanetRadius;
    float cosViewZenith = clamp(dot(viewDir, up), -1.0, 1.0);
    float viewZenith    = acos(cosViewZenith);

    // Horizon angle from camera position.
    float sinH = saturate(Rp / max(r, 1e-3));
    float cosH = -sqrt(max(1.0 - sinH * sinH, 0.0));
    float horizonAngle = acos(cosH);

    float v;
    if (viewZenith < horizonAngle)
    {
        float c = 1.0 - viewZenith / max(horizonAngle, 1e-5);
        c = sqrt(saturate(c));
        v = (1.0 - c) * 0.5;
    }
    else
    {
        float c = (viewZenith - horizonAngle) / max(ATMO_PI - horizonAngle, 1e-5);
        c = sqrt(saturate(c));
        v = c * 0.5 + 0.5;
    }

    // Azimuth around 'up'. Project sun direction onto tangent plane for stable U.
    float3 sunTangent = _AtmoSunDirectionWS - up * dot(_AtmoSunDirectionWS, up);
    float sunTangentLen = length(sunTangent);
    float3 azXAxis = sunTangentLen > 1e-3 ? sunTangent / sunTangentLen : float3(1, 0, 0);
    float3 azYAxis = cross(up, azXAxis);

    float3 viewTangent = viewDir - up * dot(viewDir, up);
    float viewTangentLen = length(viewTangent);
    float u;
    if (viewTangentLen < 1e-4)
    {
        u = 0.0;
    }
    else
    {
        float3 viewT = viewTangent / viewTangentLen;
        float cosA = dot(viewT, azXAxis);
        float sinA = dot(viewT, azYAxis);
        float az = atan2(sinA, cosA); // [-pi, pi]
        u = az / (2.0 * ATMO_PI) + 0.5;
    }

    return float2(u, v);
}

float3 SampleSkyView(float r, float3 viewDir, float3 up)
{
    float2 uv = SkyViewLUT_UV(r, viewDir, up);
    return SAMPLE_TEXTURE2D_LOD(_AtmoSkyViewLUT, sampler_AtmoSkyViewLUT, uv, 0).rgb;
}

#endif
