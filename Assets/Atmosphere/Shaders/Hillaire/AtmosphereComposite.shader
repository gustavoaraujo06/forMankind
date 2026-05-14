Shader "Hidden/FullScreen/AtmosphereComposite"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "AtmosphereComposite"

            HLSLPROGRAM
            #pragma vertex   Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "AtmosphereCommon.hlsl"
            #include "StarfieldCommon.hlsl"

            #define ATMOSPHERE_MAX_VIEW_STEPS 128
            #define ATMOSPHERE_LIGHT_STEPS 8
            #define ATMOSPHERE_DISTANCE_EPSILON 1e-3

            struct AtmosphereResult
            {
                float3 luminance;
                float3 transmittance;
            };

            bool IsSkyDepth(float rawDepth)
            {
                #if UNITY_REVERSED_Z
                return rawDepth < 1e-4;
                #else
                return rawDepth > (1.0 - 1e-4);
                #endif
            }

            float StableInterleavedNoise(float2 pixel)
            {
                return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
            }

            float ComputeStarTwinkleAmp(float chordThroughAtmosphere)
            {
                float atmoThickness = max(_AtmoTopRadius - _AtmoPlanetRadius, 1e-3);
                float normalized = saturate(chordThroughAtmosphere / (atmoThickness * 2.0));
                return normalized * _StarfieldTwinkleAmp;
            }

            float3 SampleSpaceBackground(float3 viewRayWS, float twinkleAmp)
            {
                float3 base = _AtmosphereHasCubemap > 0.5
                    ? SAMPLE_TEXTURECUBE_LOD(_AtmosphereSpaceCubemap, sampler_AtmosphereSpaceCubemap, viewRayWS, 0).rgb
                    : _AtmoSpaceColor.rgb;
                float3 stars = SampleStarfield(viewRayWS, twinkleAmp, _Time.y) * _StarfieldIntensity;
                return base + stars;
            }

            float3 SampleSunDisk(float3 viewRayWS)
            {
                float cosTheta = dot(viewRayWS, _AtmoSunDirectionWS);
                float cosRadius = cos(_AtmoSunAngularRadius);
                float disk = smoothstep(cosRadius, 1.0, cosTheta);
                return _AtmoSunIlluminance * disk * 50.0;
            }

            float GetSceneRayDistance(float2 uv, float rawDepth, float3 rayOriginWS, float3 rayDirectionWS)
            {
                float3 scenePositionWS = ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);
                return max(dot(scenePositionWS - rayOriginWS, rayDirectionWS), 0.0);
            }

            float SunVisibility(float3 positionWS)
            {
                float3 biasedPosition = positionWS + _AtmoSunDirectionWS * 0.05;
                float2 groundHit = RaySphere(biasedPosition, _AtmoSunDirectionWS, _AtmoPlanetCenter, _AtmoPlanetRadius);
                return groundHit.x > 0.0 ? 0.0 : 1.0;
            }

            float3 IntegrateSunOpticalDepth(float3 positionWS)
            {
                float3 rayOriginWS = positionWS + _AtmoSunDirectionWS * 0.05;
                float2 atmosphereHit = RaySphere(rayOriginWS, _AtmoSunDirectionWS, _AtmoPlanetCenter, _AtmoTopRadius);
                if (atmosphereHit.y <= 0.0)
                    return 0.0;

                float rayLength = max(atmosphereHit.y, 0.0);
                float segmentLength = rayLength / float(ATMOSPHERE_LIGHT_STEPS);
                float3 opticalDepth = 0.0;

                [unroll]
                for (int i = 0; i < ATMOSPHERE_LIGHT_STEPS; i++)
                {
                    float t = (float(i) + 0.5) * segmentLength;
                    float3 samplePositionWS = rayOriginWS + _AtmoSunDirectionWS * t;
                    float altitude = max(length(samplePositionWS - _AtmoPlanetCenter) - _AtmoPlanetRadius, 0.0);
                    MediumSample medium = SampleMedium(altitude);
                    opticalDepth += medium.extinction * segmentLength;
                }

                return opticalDepth;
            }

            AtmosphereResult RaymarchAtmosphere(float3 rayOriginWS, float3 rayDirectionWS, float rayStart, float rayEnd, float jitter)
            {
                AtmosphereResult result;
                result.luminance = 0.0;
                result.transmittance = 1.0;

                float rayLength = rayEnd - rayStart;
                if (rayLength <= ATMOSPHERE_DISTANCE_EPSILON)
                    return result;

                int stepCount = _AtmoRaymarchStepCount;
                stepCount = stepCount < 1 ? 1 : stepCount;
                stepCount = stepCount > ATMOSPHERE_MAX_VIEW_STEPS ? ATMOSPHERE_MAX_VIEW_STEPS : stepCount;

                float segmentLength = rayLength / float(stepCount);
                float cosTheta = dot(rayDirectionWS, _AtmoSunDirectionWS);
                float phaseRayleigh = PhaseRayleigh(cosTheta);
                float phaseMie = PhaseMieCornetteShanks(cosTheta, _AtmoMieAnisotropy);

                [loop]
                for (int i = 0; i < ATMOSPHERE_MAX_VIEW_STEPS; i++)
                {
                    if (i >= stepCount)
                        break;

                    float t = rayStart + (float(i) + jitter) * segmentLength;
                    float3 samplePositionWS = rayOriginWS + rayDirectionWS * t;
                    float altitude = max(length(samplePositionWS - _AtmoPlanetCenter) - _AtmoPlanetRadius, 0.0);
                    MediumSample medium = SampleMedium(altitude);

                    float3 stepOpticalDepth = medium.extinction * segmentLength;
                    float3 stepTransmittance = exp(-stepOpticalDepth);
                    float3 safeExtinction = max(medium.extinction, float3(1e-6, 1e-6, 1e-6));

                    float visibility = SunVisibility(samplePositionWS);
                    float3 sunTransmittance = 0.0;
                    if (visibility > 0.0)
                        sunTransmittance = exp(-IntegrateSunOpticalDepth(samplePositionWS));

                    float3 directSource =
                        (medium.scatteringRayleigh * phaseRayleigh + medium.scatteringMie * phaseMie)
                        * _AtmoSunIlluminance * sunTransmittance * visibility;

                    float3 nightSource =
                        (medium.scatteringRayleigh + medium.scatteringMie) * _AtmoNightLuminance.rgb;

                    float3 stepScatter = (directSource + nightSource) * (1.0 - stepTransmittance) / safeExtinction;
                    result.luminance += result.transmittance * stepScatter;
                    result.transmittance *= stepTransmittance;
                }

                return result;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;
                float4 sceneColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);

                float rawDepth = SampleSceneDepth(uv);
                bool isSky = IsSkyDepth(rawDepth);

                float3 cameraPositionWS = _WorldSpaceCameraPos;
                float3 worldPositionFar = ComputeWorldSpacePosition(uv, UNITY_RAW_FAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                float3 rayDirectionWS = normalize(worldPositionFar - cameraPositionWS);

                float2 atmosphereHit = RaySphere(cameraPositionWS, rayDirectionWS, _AtmoPlanetCenter, _AtmoTopRadius);
                float3 finalColor = sceneColor.rgb;

                if (atmosphereHit.y <= 0.0)
                {
                    if (isSky)
                        finalColor = SampleSpaceBackground(rayDirectionWS, 0.0) + SampleSunDisk(rayDirectionWS) * _AtmoExposure;

                    return float4(max(finalColor, 0.0), sceneColor.a);
                }

                float rayStart = max(atmosphereHit.x, 0.0);
                float rayEnd = atmosphereHit.y;
                if (!isSky)
                    rayEnd = min(rayEnd, GetSceneRayDistance(uv, rawDepth, cameraPositionWS, rayDirectionWS));

                bool rayHitsGround = false;
                float2 groundHit = RaySphere(cameraPositionWS, rayDirectionWS, _AtmoPlanetCenter, _AtmoPlanetRadius);
                if (groundHit.x > 0.0)
                {
                    rayHitsGround = groundHit.x <= rayEnd;
                    rayEnd = min(rayEnd, groundHit.x);
                }

                if (rayEnd <= rayStart + ATMOSPHERE_DISTANCE_EPSILON)
                {
                    if (isSky)
                    {
                        float chordDeg = rayEnd - rayStart;
                        float twinkleDeg = ComputeStarTwinkleAmp(chordDeg);
                        finalColor = SampleSpaceBackground(rayDirectionWS, twinkleDeg) + SampleSunDisk(rayDirectionWS) * _AtmoExposure;
                    }

                    return float4(max(finalColor, 0.0), sceneColor.a);
                }

                float jitter = StableInterleavedNoise(uv * _ScreenParams.xy);
                AtmosphereResult atmosphere = RaymarchAtmosphere(cameraPositionWS, rayDirectionWS, rayStart, rayEnd, jitter);

                if (isSky)
                {
                    float chord = rayEnd - rayStart;
                    float twinkleAmp = ComputeStarTwinkleAmp(chord);
                    float3 background = rayHitsGround ? float3(0.0, 0.0, 0.0) : SampleSpaceBackground(rayDirectionWS, twinkleAmp);
                    float3 sunDisk = rayHitsGround ? float3(0.0, 0.0, 0.0) : SampleSunDisk(rayDirectionWS) * atmosphere.transmittance;
                    finalColor = background * atmosphere.transmittance + (atmosphere.luminance + sunDisk) * _AtmoExposure;
                }
                else
                {
                    finalColor = sceneColor.rgb * atmosphere.transmittance + atmosphere.luminance * _AtmoExposure;
                }

                return float4(max(finalColor, 0.0), sceneColor.a);
            }
            ENDHLSL
        }
    }
}
