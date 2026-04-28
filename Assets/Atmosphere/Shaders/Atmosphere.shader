Shader "Hidden/FullScreen/Atmosphere"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "AtmosphereEffect"

            HLSLPROGRAM
            #pragma vertex   Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            // ── Globals set by AtmosphereController each frame ───────────────
            TEXTURECUBE(_AtmosphereSpaceCubemap);
            SAMPLER(sampler_AtmosphereSpaceCubemap);

            float4 _AtmoPlanetCenter;
            float  _AtmoPlanetRadius;
            float  _AtmoTopRadius;
            float3 _AtmoSunDir;
            float3 _AtmoSunColor;
            float3 _AtmoBetaR;
            float  _AtmoBetaM;
            float  _AtmoBetaMExt;
            float  _AtmoHr;
            float  _AtmoHm;
            float  _AtmoMieG;
            float4 _AtmoSpaceColor;
            float  _AtmoExposure;
            float  _AtmoAerialPerspectiveStrength;
            float  _AtmoSunGlareStrength;
            float  _AtmosphereHasCubemap;
            int    _AtmoSamplesPrimary;
            int    _AtmoSamplesLight;

            // ── Helpers ──────────────────────────────────────────────────────

            // Returns (tNear, tFar) of ray-sphere intersection, or (-1,-1) on miss.
            float2 RaySphere(float3 ro, float3 rd, float3 sc, float sr)
            {
                float3 oc = ro - sc;
                float  b  = dot(oc, rd);
                float  c  = dot(oc, oc) - sr * sr;
                float  h  = b * b - c;
                if (h < 0.0) return float2(-1.0, -1.0);
                h = sqrt(h);
                return float2(-b - h, -b + h);
            }

            float3 SampleSpace(float3 viewRayWS)
            {
                if (_AtmosphereHasCubemap > 0.5)
                    return SAMPLE_TEXTURECUBE(_AtmosphereSpaceCubemap, sampler_AtmosphereSpaceCubemap, viewRayWS).rgb;

                return _AtmoSpaceColor.rgb;
            }

            // ── Fragment ─────────────────────────────────────────────────────
            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;

                float4 sceneColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);

                // Reconstruct world-space view ray
                float2 ndc = uv * 2.0 - 1.0;
                float3 viewRayVS = float3(
                    ndc.x / unity_CameraProjection._m00,
                    ndc.y / unity_CameraProjection._m11,
                    -1.0
                );
                float  viewRayVSLen = length(viewRayVS);
                float3 viewRayWS    = normalize(mul((float3x3)UNITY_MATRIX_I_V, viewRayVS));
                float3 camPos       = _WorldSpaceCameraPos;

                // Depth
                float rawDepth       = SampleSceneDepth(uv);
                float linearEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float sceneT         = linearEyeDepth * viewRayVSLen;
                #if UNITY_REVERSED_Z
                bool  isSky = rawDepth < 1e-4;
                #else
                bool  isSky = rawDepth > (1.0 - 1e-4);
                #endif

                float3 C  = _AtmoPlanetCenter.xyz;
                float  Rp = _AtmoPlanetRadius;
                float  Ra = _AtmoTopRadius;

                // Atmosphere shell intersection
                float2 atmoHit = RaySphere(camPos, viewRayWS, C, Ra);
                if (atmoHit.y < 0.0)
                {
                    float3 background = isSky ? SampleSpace(viewRayWS) : sceneColor.rgb;
                    return float4(background, sceneColor.a);
                }

                float tStart = max(atmoHit.x, 0.0);
                float tEnd   = atmoHit.y;

                // Planet surface clips march end
                float2 planetHit  = RaySphere(camPos, viewRayWS, C, Rp);
                bool   hitsPlanet = (planetHit.x > 0.0 && planetHit.y > 0.0);
                if (hitsPlanet)  tEnd = min(tEnd, planetHit.x);
                // Opaque geometry clips march end for non-sky pixels
                if (!isSky)      tEnd = min(tEnd, sceneT);

                if (tEnd <= tStart + 1e-5)
                {
                    float3 background = isSky ? SampleSpace(viewRayWS) : sceneColor.rgb;
                    return float4(background, sceneColor.a);
                }

                // Phase functions (constant over march)
                float mu     = dot(viewRayWS, _AtmoSunDir);
                float phaseR = (3.0 / (16.0 * PI)) * (1.0 + mu * mu);
                float g      = _AtmoMieG;
                float g2     = g * g;
                float denom  = max(1.0 + g2 - 2.0 * g * mu, 1e-4);
                float phaseM = (3.0 / (8.0 * PI)) *
                               ((1.0 - g2) * (1.0 + mu * mu)) /
                               ((2.0 + g2) * pow(denom, 1.5));

                // Primary ray march — single-scattering Rayleigh + Mie integral
                int    N   = clamp(_AtmoSamplesPrimary, 4, 32);
                float  seg = (tEnd - tStart) / float(N);

                float3 sumR = (float3)0.0;
                float3 sumM = (float3)0.0;
                float  odR  = 0.0;
                float  odM  = 0.0;

                float Hr = max(_AtmoHr, 0.001);
                float Hm = max(_AtmoHm, 0.001);

                [loop]
                for (int i = 0; i < N; i++)
                {
                    float3 P = camPos + viewRayWS * (tStart + (i + 0.5) * seg);
                    float  h = max(length(P - C) - Rp, 0.0);

                    float dR = exp(-h / Hr) * seg;
                    float dM = exp(-h / Hm) * seg;
                    odR += dR;
                    odM += dM;

                    // Skip contribution if P is in planet's shadow (sun ray hits planet surface)
                    float2 shadowHit = RaySphere(P, _AtmoSunDir, C, Rp);
                    if (shadowHit.x > 0.0) continue;

                    // Optical depth along the light ray from P to top of atmosphere
                    float2 lightAtmo = RaySphere(P, _AtmoSunDir, C, Ra);
                    float  lLen      = max(lightAtmo.y, 0.0);
                    int    M         = clamp(_AtmoSamplesLight, 2, 16);
                    float  lSeg      = lLen / float(M);
                    float  lOdR = 0.0;
                    float  lOdM = 0.0;

                    [loop]
                    for (int j = 0; j < M; j++)
                    {
                        float3 Pl = P + _AtmoSunDir * ((j + 0.5) * lSeg);
                        float  hl = max(length(Pl - C) - Rp, 0.0);
                        lOdR += exp(-hl / Hr) * lSeg;
                        lOdM += exp(-hl / Hm) * lSeg;
                    }

                    // Transmittance: sun→P→camera combined optical depth
                    float3 tau = _AtmoBetaR * (odR + lOdR) + _AtmoBetaMExt * (odM + lOdM);
                    float3 T   = exp(-tau);

                    sumR += T * dR;
                    sumM += T * dM;
                }

                float3 inscatter = _AtmoSunColor * (phaseR * _AtmoBetaR * sumR +
                                                    phaseM * _AtmoBetaM * _AtmoSunGlareStrength * sumM);
                inscatter *= _AtmoExposure;

                // View-ray transmittance: extinction applied to background through atmosphere
                float3 viewT = exp(-(_AtmoBetaR * odR + _AtmoBetaMExt * odM));

                // Sky pixels are generated by this pass so Unity's procedural skybox cannot leak through.
                float3 background = isSky ? SampleSpace(viewRayWS) : sceneColor.rgb;
                float  atmosphereBlend = isSky ? 1.0 : saturate(_AtmoAerialPerspectiveStrength);
                float3 transmittance = lerp((float3)1.0, viewT, atmosphereBlend);

                return float4(max(background * transmittance + inscatter * atmosphereBlend, 0.0), sceneColor.a);
            }
            ENDHLSL
        }
    }
}
