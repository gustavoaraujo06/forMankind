#ifndef FORMANKIND_STARFIELD_COMMON_INCLUDED
#define FORMANKIND_STARFIELD_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

// ── Globals (pushed by AtmosphereController) ─────────────────────────────────
float  _StarfieldIntensity;
float  _StarfieldDensity;
float  _StarfieldTwinkleAmp;
float  _StarfieldMilkyWayBoost;
float3 _StarfieldGalacticPoleWS;
float  _StarfieldNebulaIntensity;

#ifndef STARFIELD_PI
#define STARFIELD_PI 3.14159265358979
#endif
#ifndef STARFIELD_TWO_PI
#define STARFIELD_TWO_PI 6.28318530717958
#endif

// ── Hash helpers ─────────────────────────────────────────────────────────────

float Hash13(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.yzx + 19.19);
    return frac((p.x + p.y) * p.z);
}

float3 Hash33(float3 p)
{
    p = float3(
        dot(p, float3(127.1, 311.7,  74.7)),
        dot(p, float3(269.5, 183.3, 246.1)),
        dot(p, float3(113.5, 271.9, 124.6)));
    return frac(sin(p) * 43758.5453123);
}

// ── Cube-face mapping ─────────────────────────────────────────────────────────
//
// Project a unit direction to its dominant axis face, returning a face id [0,5]
// and uv in [-1,1]^2 on that face. Avoids the polar singularity of equirect.
int DirectionToCubeFace(float3 dir, out float2 uv)
{
    float3 a = abs(dir);
    int face;
    float invMax;

    if (a.x >= a.y && a.x >= a.z)
    {
        invMax = 1.0 / max(a.x, 1e-6);
        if (dir.x > 0) { face = 0; uv = float2(-dir.z,  dir.y) * invMax; }
        else           { face = 1; uv = float2( dir.z,  dir.y) * invMax; }
    }
    else if (a.y >= a.z)
    {
        invMax = 1.0 / max(a.y, 1e-6);
        if (dir.y > 0) { face = 2; uv = float2( dir.x, -dir.z) * invMax; }
        else           { face = 3; uv = float2( dir.x,  dir.z) * invMax; }
    }
    else
    {
        invMax = 1.0 / max(a.z, 1e-6);
        if (dir.z > 0) { face = 4; uv = float2( dir.x,  dir.y) * invMax; }
        else           { face = 5; uv = float2(-dir.x,  dir.y) * invMax; }
    }
    return face;
}

// ── Star color from temperature parameter (0=red, 1=blue) ─────────────────────
float3 StarColorFromTemp(float t)
{
    float3 red       = float3(1.00, 0.55, 0.35);
    float3 yellow    = float3(1.00, 0.92, 0.72);
    float3 white     = float3(1.00, 1.00, 1.00);
    float3 bluewhite = float3(0.82, 0.90, 1.00);
    float3 blue      = float3(0.58, 0.72, 1.00);

    if (t < 0.15) return lerp(red,       yellow,    t / 0.15);
    if (t < 0.55) return lerp(yellow,    white,     (t - 0.15) / 0.40);
    if (t < 0.85) return lerp(white,     bluewhite, (t - 0.55) / 0.30);
                  return lerp(bluewhite, blue,      (t - 0.85) / 0.15);
}

// ── Voronoi star tier ────────────────────────────────────────────────────────
//
// Returns accumulated star color for one density tier. Each cell may contain
// at most one star whose existence is gated by `spawnProb`. Star kernel is a
// SHARP linear cone in screen pixels — gives true 1-pixel pinpricks with only
// minimal AA when the center falls between pixels (no soft blob).
float3 VoronoiStarTier(
    float2 cellSpace,        // direction projected to face uv * cellsPerFace
    float  faceId,           // 0..5, used as 3rd hash dim so faces differ
    float  spawnProb,        // probability a cell hosts a star (0..1)
    float  coreRadiusPixels, // hard cutoff radius of the AA cone (≈ 0.7 px)
    float  brightness,       // overall HDR multiplier for this tier
    float  brightnessExp,    // power-law exponent (higher = more dim, fewer bright)
    float  saturation,       // color tint depth (1=full, 0=white)
    float  twinkleAmp,       // per-pixel atmospheric twinkle scale
    float  time,
    float  pixelSizeCells,   // ~one screen pixel measured in cell units
    float  galaxyBoost)      // milky-way density multiplier (already evaluated)
{
    float2 cellId = floor(cellSpace);
    float3 acc = 0.0;

    // Anti-flicker floor: 0.7 px is the sweet spot — large enough to reach a
    // neighbor pixel for sub-pixel anti-aliasing, small enough to never look
    // soft. The kernel is a linear cone, NOT a gaussian.
    float radiusPx    = max(coreRadiusPixels, 0.7);
    float radiusCells = radiusPx * pixelSizeCells;
    float invRadius   = 1.0 / max(radiusCells, 1e-12);

    [unroll]
    for (int dy = -1; dy <= 1; dy++)
    {
        [unroll]
        for (int dx = -1; dx <= 1; dx++)
        {
            float2 nId = cellId + float2(dx, dy);
            float3 seed = float3(nId, faceId);
            float3 h1 = Hash33(seed);
            float3 h2 = Hash33(seed + 17.31);

            float prob = saturate(spawnProb * galaxyBoost);
            if (h1.x > prob) continue;

            float2 jitter  = h1.yz * 0.7 + 0.15;
            float2 starPos = nId + jitter;
            float2 toStar  = cellSpace - starPos;
            float  dist    = length(toStar);
            float  distNorm = dist * invRadius;
            if (distNorm >= 1.0) continue;

            // Sharp linear cone, raised to a power for an even tighter point.
            float falloff = 1.0 - distNorm;
            falloff *= falloff;

            // Power-law magnitude: stars cluster heavily near dim, with rare bright ones.
            float mag = pow(h2.x, brightnessExp);

            float phase = h2.z * STARFIELD_TWO_PI;
            float freq  = lerp(0.4, 1.6, h1.x);
            float tw    = 1.0 + twinkleAmp * sin(time * freq + phase);

            float3 tint = StarColorFromTemp(h2.y);
            tint = lerp(float3(1, 1, 1), tint, saturation);

            acc += tint * (mag * brightness * falloff * tw);
        }
    }

    return acc;
}

// ── Diffraction spike for the very brightest stars ───────────────────────────
//
// Tight cross hint sized in pixels. Only the top-magnitude L2 stars get spikes
// so they don't smear the field.
float3 BrightStarSpike(float2 toStar, float pixelSizeCells, float mag, float3 tint)
{
    float lengthPx = 6.0;                   // half-length of spike in pixels
    float widthPx  = 0.45;                  // perpendicular width in pixels
    float ax = abs(toStar.x) / pixelSizeCells;
    float ay = abs(toStar.y) / pixelSizeCells;
    float spikeH = exp(-(ay * ay) / (widthPx * widthPx)) * exp(-ax / lengthPx);
    float spikeV = exp(-(ax * ax) / (widthPx * widthPx)) * exp(-ay / lengthPx);
    float gate = smoothstep(0.7, 1.0, mag); // only the brightest 30% of L2
    return tint * (spikeH + spikeV) * gate * 0.6;
}

// ── 3D value noise & fbm (for nebula) ────────────────────────────────────────

float ValueNoise3D(float3 p)
{
    float3 i = floor(p);
    float3 f = frac(p);
    float3 u = f * f * (3.0 - 2.0 * f);

    float n000 = Hash13(i + float3(0, 0, 0));
    float n100 = Hash13(i + float3(1, 0, 0));
    float n010 = Hash13(i + float3(0, 1, 0));
    float n110 = Hash13(i + float3(1, 1, 0));
    float n001 = Hash13(i + float3(0, 0, 1));
    float n101 = Hash13(i + float3(1, 0, 1));
    float n011 = Hash13(i + float3(0, 1, 1));
    float n111 = Hash13(i + float3(1, 1, 1));

    float n00 = lerp(n000, n100, u.x);
    float n10 = lerp(n010, n110, u.x);
    float n01 = lerp(n001, n101, u.x);
    float n11 = lerp(n011, n111, u.x);
    float n0  = lerp(n00,  n10,  u.y);
    float n1  = lerp(n01,  n11,  u.y);
    return lerp(n0, n1, u.z);
}

float Fbm3D(float3 p, int octaves)
{
    float result = 0.0;
    float amp    = 0.5;
    float freq   = 1.0;
    [unroll]
    for (int i = 0; i < 6; i++)
    {
        if (i >= octaves) break;
        result += amp * ValueNoise3D(p * freq);
        amp    *= 0.5;
        freq   *= 2.03;
    }
    return result;
}

// IQ's cosine palette: a + b * cos(2π (c t + d))
float3 NebulaPalette(float t)
{
    float3 a = float3(0.40, 0.30, 0.45);
    float3 b = float3(0.45, 0.30, 0.55);
    float3 c = float3(1.00, 1.00, 1.00);
    float3 d = float3(0.00, 0.20, 0.55);
    return a + b * cos(STARFIELD_TWO_PI * (c * t + d));
}

// ── Milky-way density along the galactic equator ─────────────────────────────
float MilkyWayBand(float3 dir)
{
    float3 pole = normalize(_StarfieldGalacticPoleWS + float3(0, 1e-6, 0));
    float  b    = abs(dot(dir, pole));        // 0 = on equator, 1 = at pole
    float  sigma = 0.28;
    float  band  = exp(-(b * b) / (sigma * sigma));

    // Chunky density variation along the band — reuse the unit ray as the
    // domain so the pattern is fixed in inertial space.
    float bandNoise = Fbm3D(dir * 3.5, 4);
    return band * (0.6 + 0.8 * bandNoise);
}

// ── Procedural nebula clouds ─────────────────────────────────────────────────
float3 SampleNebula(float3 dir)
{
    float mask = smoothstep(0.45, 0.85, Fbm3D(dir * 1.4 + 11.7, 3));
    if (mask <= 0.0) return 0.0;

    float density = Fbm3D(dir * 3.2 + 5.3, 4);
    float hue     = Fbm3D(dir * 0.7 - 7.1, 2);
    float3 color  = NebulaPalette(hue);

    float intensity = pow(density, 1.6) * mask;
    return color * intensity;
}

// ── Master entry point ───────────────────────────────────────────────────────
//
// `viewRayWS`     normalized world-space view direction
// `twinkleAmp`    in [0,1], scales per-star sin twinkle (0 from space, ~1 near horizon)
// `time`          seconds (pass _Time.y)
float3 SampleStarfield(float3 viewRayWS, float twinkleAmp, float time)
{
    float2 faceUV;
    int    faceI = DirectionToCubeFace(viewRayWS, faceUV);
    float  faceId = (float) faceI;

    // Map [-1,1] → [0,1] for tiling.
    float2 uv = faceUV * 0.5 + 0.5;

    // Milky way mask (in inertial frame; same for every tier).
    float mw   = MilkyWayBand(viewRayWS);
    float mwBoost = 1.0 + _StarfieldMilkyWayBoost * mw;

    float density = max(_StarfieldDensity, 0.0);

    // Pixel size estimator computed from the WORLD-SPACE view ray, not from
    // cube uv. fwidth on uv explodes at face seams (dominant axis switches);
    // viewRayWS is continuous everywhere on the sphere, so derived pixel size
    // is stable and the previously-visible white seams disappear.
    //
    // length(fwidth(viewRayWS)) ≈ angular size of one screen pixel in radians.
    // One face uv-unit (after *0.5+0.5 → [0,1] range) ≈ π/2 radians at face
    // center. So pxSizeUV ≈ pxAngular / (π/2). Clamp to bound runaway values
    // at extreme grazing angles where derivatives can still spike.
    float pxAngular = max(length(fwidth(viewRayWS)), 1e-6);
    float pxSizeUV  = saturate(pxAngular * (2.0 / 1.5707963));

    // ── L0 dense field — pinprick "carpet" of faint stars ───────────────────
    // Brightness range engineered as HDR: most stars peak at ~0.4 (clean
    // white pixel), a tail goes well above 1.0 to feed bloom.
    float l0Cells = 80.0;
    float2 c0 = uv * l0Cells;
    float  px0 = max(pxSizeUV * l0Cells, 1e-5);
    float3 l0 = VoronoiStarTier(
        c0, faceId,
        /*spawnProb*/         0.07 * density,
        /*coreRadiusPixels*/  0.7,
        /*brightness*/        2.5,
        /*brightnessExp*/     2.8,
        /*saturation*/        0.35,
        twinkleAmp, time, px0, mwBoost);

    // ── L1 medium stars — peak ~3, occasional bright ones ───────────────────
    float l1Cells = 28.0;
    float2 c1 = uv * l1Cells;
    float  px1 = max(pxSizeUV * l1Cells, 1e-5);
    float3 l1 = VoronoiStarTier(
        c1, faceId + 7.0,
        /*spawnProb*/         0.05 * density,
        /*coreRadiusPixels*/  0.85,
        /*brightness*/        4.5,
        /*brightnessExp*/     2.0,
        /*saturation*/        0.65,
        twinkleAmp * 1.2, time, px1, mwBoost);

    // ── L2 bright headliner stars (rare, with halo + spikes) ────────────────
    float l2Cells = 9.0;
    float2 c2 = uv * l2Cells;
    float  px2 = max(pxSizeUV * l2Cells, 1e-5);
    float3 l2 = VoronoiStarTier(
        c2, faceId + 13.0,
        /*spawnProb*/         0.035 * density,
        /*coreRadiusPixels*/  1.10,
        /*brightness*/        9.0,
        /*brightnessExp*/     1.5,
        /*saturation*/        0.92,
        twinkleAmp * 1.5, time, px2, 1.0);

    // Bright-star halo + diffraction spike pass. Re-evaluates only the
    // current L2 cell (cheap) to add a soft chromatic glow around the
    // brightest headliner stars — the visual element that makes a starfield
    // feel cinematic rather than just "dotted".
    float2 cell2Id   = floor(c2);
    float2 cell2Frac = frac(c2);
    float3 seed2     = float3(cell2Id, faceId + 13.0);
    float3 h1        = Hash33(seed2);
    float3 h2        = Hash33(seed2 + 17.31);
    if (h1.x < 0.04 * density)
    {
        float2 jitter = h1.yz * 0.7 + 0.15;
        float2 toStar = cell2Frac - jitter;
        float  mag    = pow(h2.x, 2.2);
        float3 tint   = lerp(float3(1, 1, 1), StarColorFromTemp(h2.y), 0.92);

        // Tight chromatic halo — ~2.5 px, only the brightest 40% of L2.
        // Kept small and dim so it reads as the star's own light, not a glow.
        float distPx2  = dot(toStar, toStar) / max(px2 * px2, 1e-12);
        float haloSig  = 2.5;
        float halo     = exp(-distPx2 / (haloSig * haloSig));
        float haloGate = smoothstep(0.6, 1.0, mag);
        l2 += tint * halo * haloGate * 0.6;

        // Diffraction spike (only top 30%).
        l2 += BrightStarSpike(toStar, px2, mag, tint) * 2.5;
    }

    float3 stars = l0 + l1 + l2;

    // Optional patchy nebulae — kept very faint and gated; user can dial via
    // _StarfieldNebulaIntensity (0 = pure starfield, no painted background).
    float3 nebula = SampleNebula(viewRayWS) * 0.006 * _StarfieldNebulaIntensity;

    return stars + nebula;
}

#endif // FORMANKIND_STARFIELD_COMMON_INCLUDED
