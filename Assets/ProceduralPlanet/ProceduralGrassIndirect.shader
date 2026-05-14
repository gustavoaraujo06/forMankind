Shader "ForMankind/Procedural Grass Indirect"
{
    Properties
    {
        [Header(Rendering)]
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode("Cull Mode", Float) = 2

        [Header(Color)]
        _ColorWindStrength("Wind Darkening Strength", Range(0, 1)) = 0.36

        [Header(Wind)]
        _WindNoiseMap("Wind Noise", 2D) = "gray" {}
        _WindDirection("Wind Direction (World XYZ)", Vector) = (1, 0, 0, 0)
        _WindStrength("Wind Bend Strength", Range(0, 1)) = 0.18
        _WindSpeed("Wind Speed", Range(0, 5)) = 0.45
        _WindScale("Wind Scale", Range(0.001, 0.2)) = 0.024
        _WindBendExponent("Wind Bend Exponent", Range(1, 6)) = 2.0

        [Header(Shading)]
        _GrassRadialNormalBlend("Radial Normal Blend", Range(0, 1)) = 0.65
        _GrassWrap("Wrap-Lambert Width", Range(0, 1)) = 0.45

        [Header(Transmission)]
        _GrassTransmissionColor("Transmission Color", Color) = (0.85, 1.0, 0.45, 1)
        _GrassTransmissionPower("Transmission Power", Range(1, 16)) = 6.0
        _GrassTransmissionDistortion("Transmission Distortion", Range(0, 1)) = 0.2

        [Header(Ambient)]
        _GrassAmbientSky("Ambient Sky", Color) = (0.45, 0.55, 0.65, 1)
        _GrassAmbientGround("Ambient Ground", Color) = (0.10, 0.09, 0.07, 1)
        _GrassAmbientStrength("Ambient Strength", Range(0, 2)) = 0.35
        _GrassSHWeight("SH Ambient Weight", Range(0, 2)) = 0.5

        [Header(Color Gradient)]
        _GrassRootTint("Root Tint", Color) = (0.55, 0.50, 0.40, 1)
        _GrassTipColor("Tip Color", Color) = (0.42, 0.62, 0.20, 1)
        _GrassRootBlendPow("Root Blend Power", Range(0.1, 5)) = 1.5

        [Header(Variation)]
        _GrassVariationDarkTint("Variation Dark Tint", Color) = (0.85, 0.95, 0.85, 1)
        _GrassVariationBrightTint("Variation Bright Tint", Color) = (1.05, 1.05, 0.95, 1)
        _GrassMacroVariation("Macro Variation", Range(0, 1)) = 0.6
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        LOD 100
        Cull [_CullMode]
        ZWrite On

        HLSLINCLUDE
        #pragma target 4.5

        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        struct VisibleGrassBladeGpu
        {
            float4 PositionScale;
            float4 NormalYaw;
            float4 ColorFade;
            float4 VariationPhase;
        };

        StructuredBuffer<VisibleGrassBladeGpu> _VisibleGrassBlades;
        float4x4 _PlanetLocalToWorld;
        float4x4 _GrassMeshToBladeLocal;

        CBUFFER_START(UnityPerMaterial)
            half _ColorWindStrength;
            float4 _WindDirection;
            half _WindStrength;
            half _WindSpeed;
            half _WindScale;
            half _WindBendExponent;
            half _GrassRadialNormalBlend;
            half _GrassWrap;
            half4 _GrassTransmissionColor;
            half _GrassTransmissionPower;
            half _GrassTransmissionDistortion;
            half4 _GrassAmbientSky;
            half4 _GrassAmbientGround;
            half _GrassAmbientStrength;
            half _GrassSHWeight;
            half4 _GrassRootTint;
            half4 _GrassTipColor;
            half _GrassRootBlendPow;
            half4 _GrassVariationDarkTint;
            half4 _GrassVariationBrightTint;
            half _GrassMacroVariation;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            half4 color : COLOR;
            uint instanceID : SV_InstanceID;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            half3 normalWS : TEXCOORD0;
            half heightRatio : TEXCOORD1;
            half4 terrainColor : TEXCOORD2;
            float3 positionWS : TEXCOORD3;
            half3 surfaceNormalWS : TEXCOORD4;
            half bladeHash : TEXCOORD5;
        };

        float3 NormalizeOrFallback(float3 value, float3 fallback)
        {
            float lenSq = dot(value, value);
            return lenSq > 1e-6 ? value * rsqrt(lenSq) : normalize(fallback);
        }

        float3 ComputeGrassWindOffset(half vertexRed, float3 basePositionWS, float3 surfaceNormal, float3 fallbackTangent, float phase, float scale)
        {
            half windMask = saturate(vertexRed);
            half bendStrength = pow(windMask, _WindBendExponent);
            float wave = sin(_Time.y * _WindSpeed + phase * 6.28318530718 + dot(basePositionWS.xz, _WindDirection.xz) * _WindScale);
            half bendSignal = saturate((half)(wave * 0.5 + 0.5));
            float3 windDir = NormalizeOrFallback(_WindDirection.xyz, fallbackTangent);
            float3 bladeBendAxis = NormalizeOrFallback(windDir - surfaceNormal * dot(windDir, surfaceNormal), fallbackTangent);
            return bladeBendAxis * (bendSignal * _WindStrength * bendStrength * scale);
        }

        void TransformGrassVertex(Attributes input, out float3 positionWS, out half3 normalWS, out half3 surfaceNormalOut, out half4 terrainColor, out half bladeHash)
        {
            VisibleGrassBladeGpu blade = _VisibleGrassBlades[input.instanceID];
            bladeHash = (half)blade.VariationPhase.x;
            float3 correctedPositionOS = mul(_GrassMeshToBladeLocal, float4(input.positionOS.xyz, 1.0)).xyz;
            float3 correctedNormalOS = NormalizeOrFallback(mul((float3x3)_GrassMeshToBladeLocal, input.normalOS), float3(0, 1, 0));
            float3 basePositionWS = mul(_PlanetLocalToWorld, float4(blade.PositionScale.xyz, 1.0)).xyz;
            float3 surfaceNormal = NormalizeOrFallback(mul((float3x3)_PlanetLocalToWorld, blade.NormalYaw.xyz), float3(0, 1, 0));
            float scale = blade.PositionScale.w * blade.ColorFade.w;
            float yaw = blade.NormalYaw.w;

            float3 reference = abs(surfaceNormal.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0);
            float3 tangent = NormalizeOrFallback(cross(reference, surfaceNormal), float3(1, 0, 0));
            float3 bitangent = NormalizeOrFallback(cross(surfaceNormal, tangent), float3(0, 0, 1));

            float yawSin;
            float yawCos;
            sincos(yaw, yawSin, yawCos);

            float3 rotatedTangent = tangent * yawCos + bitangent * yawSin;
            float3 rotatedBitangent = -tangent * yawSin + bitangent * yawCos;

            float3 localOffsetWS = (rotatedTangent * correctedPositionOS.x
                + surfaceNormal * correctedPositionOS.y
                + rotatedBitangent * correctedPositionOS.z) * scale;

            normalWS = NormalizeOrFallback(rotatedTangent * correctedNormalOS.x
                + surfaceNormal * correctedNormalOS.y
                + rotatedBitangent * correctedNormalOS.z, surfaceNormal);

            float3 windOffset = ComputeGrassWindOffset(input.color.r, basePositionWS, surfaceNormal, rotatedTangent, blade.VariationPhase.y, scale);
            
            float localLength = length(localOffsetWS);
            float3 displacedOffsetWS = localOffsetWS + windOffset;
            displacedOffsetWS = NormalizeOrFallback(displacedOffsetWS, localOffsetWS) * localLength;

            positionWS = basePositionWS + displacedOffsetWS;

            float3 windTilt = displacedOffsetWS - localOffsetWS;
            float bendAmount = saturate(length(windTilt) / max(scale, 1e-4));
            float3 bendAxis = NormalizeOrFallback(windTilt, rotatedTangent);
            normalWS = NormalizeOrFallback(normalWS * (1.0 - bendAmount) + bendAxis * bendAmount, normalWS);

            terrainColor = half4(saturate(blade.ColorFade.rgb), 1.0h);
            surfaceNormalOut = (half3)surfaceNormal;
        }

        Varyings GrassVert(Attributes input)
        {
            Varyings output;
            float3 positionWS;
            half3 normalWS;
            half3 surfaceNormalWS;
            half4 terrainColor;
            half bladeHash;
            TransformGrassVertex(input, positionWS, normalWS, surfaceNormalWS, terrainColor, bladeHash);
            output.positionCS = TransformWorldToHClip(positionWS);
            output.positionWS = positionWS;
            output.normalWS = normalWS;
            output.surfaceNormalWS = surfaceNormalWS;
            output.heightRatio = saturate(input.color.r);
            output.terrainColor = terrainColor;
            output.bladeHash = bladeHash;
            return output;
        }

        float4 GrassDepthVert(Attributes input) : SV_POSITION
        {
            VisibleGrassBladeGpu blade = _VisibleGrassBlades[input.instanceID];
            float3 correctedPositionOS = mul(_GrassMeshToBladeLocal, float4(input.positionOS.xyz, 1.0)).xyz;
            float3 surfaceNormal = NormalizeOrFallback(mul((float3x3)_PlanetLocalToWorld, blade.NormalYaw.xyz), float3(0, 1, 0));
            float scale = blade.PositionScale.w * blade.ColorFade.w;
            float3 basePositionWS = mul(_PlanetLocalToWorld, float4(blade.PositionScale.xyz, 1.0)).xyz;
            float3 reference = abs(surfaceNormal.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0);
            float3 tangent = NormalizeOrFallback(cross(reference, surfaceNormal), float3(1, 0, 0));
            float3 bitangent = NormalizeOrFallback(cross(surfaceNormal, tangent), float3(0, 0, 1));
            float yaw = blade.NormalYaw.w;
            float yawSin;
            float yawCos;
            sincos(yaw, yawSin, yawCos);
            float3 rotatedTangent = tangent * yawCos + bitangent * yawSin;
            float3 rotatedBitangent = -tangent * yawSin + bitangent * yawCos;
            float3 localOffsetWS = (rotatedTangent * correctedPositionOS.x
                + surfaceNormal * correctedPositionOS.y
                + rotatedBitangent * correctedPositionOS.z) * scale;
            
            float3 windOffset = ComputeGrassWindOffset(input.color.r, basePositionWS, surfaceNormal, rotatedTangent, blade.VariationPhase.y, scale);
            
            float localLength = length(localOffsetWS);
            float3 displacedOffsetWS = localOffsetWS + windOffset;
            displacedOffsetWS = NormalizeOrFallback(displacedOffsetWS, localOffsetWS) * localLength;

            float3 positionWS = basePositionWS + displacedOffsetWS;
            return TransformWorldToHClip(positionWS);
        }

        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex GrassVert
            #pragma fragment GrassFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/ProceduralPlanet/Shaders/PlanetSunLighting.hlsl"

            float4 _AtmoPlanetCenter;
            float4 _GrassPlanetCenter;

            half3 ApplyTransmission(half3 N, half3 L, half3 V, half3 lightColor, half thickness)
            {
                half3 Lt = L + N * _GrassTransmissionDistortion;
                half vDotL = saturate(dot(V, -Lt));
                half lobe = pow(vDotL, _GrassTransmissionPower) * thickness;
                half backNdL = saturate(dot(-N, L));
                half transmission = lobe * (0.5h + 0.5h * backNdL);
                return lightColor * _GrassTransmissionColor.rgb * transmission;
            }

            half4 GrassFrag(Varyings input) : SV_Target
            {
                // ── Sample inputs ────────────────────────────────────────────
                half  heightRatio = saturate(input.heightRatio);                 // 0=root, 1=tip
                half  thickness   = lerp(1.0h, 0.2h, heightRatio);               // root thick, tip thin
                half3 terrainCol  = saturate(input.terrainColor.rgb);

                // ── Shading normal: blend surface normal toward radial vector ──
                // _GrassPlanetCenter is published per draw; falls back to _AtmoPlanetCenter if zero.
                float3 planetCenter = any(_GrassPlanetCenter.xyz != 0) ? _GrassPlanetCenter.xyz : _AtmoPlanetCenter.xyz;
                float3 surfN   = NormalizeOrFallback(input.surfaceNormalWS, float3(0, 1, 0));
                float3 radialN = NormalizeOrFallback(input.positionWS - planetCenter, surfN);
                half3  shadingN = (half3)NormalizeOrFallback(lerp(surfN, radialN, _GrassRadialNormalBlend), surfN);

                // ── Albedo: root↔tip gradient, per-blade jitter, macro variation ──
                half  rootMix = pow(1.0h - heightRatio, _GrassRootBlendPow);
                half3 rootCol = terrainCol * _GrassRootTint.rgb;
                half3 albedo  = lerp(_GrassTipColor.rgb, rootCol, rootMix);

                half  blade01 = frac(input.bladeHash * 13.37h);
                half3 jitter  = lerp(_GrassVariationDarkTint.rgb, _GrassVariationBrightTint.rgb, blade01);
                albedo *= jitter;

                half3 mp = input.positionWS * 0.0025h;                           // ~1/400m wavelength
                half  macroNoise = sin(mp.x) * sin(mp.y) * sin(mp.z);
                albedo *= (1.0h + macroNoise * 0.15h * _GrassMacroVariation);

                // ── Direct lighting: wrap-Lambert + Penner transmission ──────
                half3 V = (half3)normalize(GetWorldSpaceViewDir(input.positionWS));
                half3 sunL = GetPlanetSunDirection();
                half3 sunColor = GetPlanetSunColor();
                half3 litColor = PlanetWrapDiffuse(shadingN, sunL, sunColor, _GrassWrap);
                litColor += ApplyTransmission(shadingN, sunL, V, sunColor, thickness);

                // ── Hemispheric ambient (sky/ground) blended with SH + atmosphere ──
                half  hemi = saturate(0.5h + 0.5h * dot(radialN, sunL));
                half3 ambHemi = lerp(_GrassAmbientGround.rgb, _GrassAmbientSky.rgb, hemi);
                half3 ambSH   = (half3)SampleSH(shadingN);
                half3 ambient = ambHemi * _GrassAmbientStrength
                              + ambSH   * _GrassSHWeight
                              + (half3)_AtmoNightLuminance.rgb;

                half3 color = albedo * (litColor + ambient);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex GrassDepthVert
            #pragma fragment DepthFrag

            half4 DepthFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

    }
}
