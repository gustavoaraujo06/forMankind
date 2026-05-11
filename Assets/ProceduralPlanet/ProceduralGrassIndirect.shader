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
            half windDarkening : TEXCOORD1;
            half4 terrainColor : TEXCOORD2;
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

        void TransformGrassVertex(Attributes input, out float3 positionWS, out half3 normalWS, out half4 terrainColor)
        {
            VisibleGrassBladeGpu blade = _VisibleGrassBlades[input.instanceID];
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
            normalWS = NormalizeOrFallback(normalWS + windTilt, normalWS);

            terrainColor = half4(saturate(blade.ColorFade.rgb), 1.0h);
        }

        Varyings GrassVert(Attributes input)
        {
            Varyings output;
            float3 positionWS;
            half3 normalWS;
            half4 terrainColor;
            TransformGrassVertex(input, positionWS, normalWS, terrainColor);
            output.positionCS = TransformWorldToHClip(positionWS);
            output.normalWS = normalWS;
            output.windDarkening = saturate(input.color.r);
            output.terrainColor = terrainColor;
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

            half4 GrassFrag(Varyings input) : SV_Target
            {
                half3 groundColor = saturate(input.terrainColor.rgb);
                half windDarkening = saturate(input.windDarkening) * _ColorWindStrength * 0.5h;
                half3 albedo = groundColor * saturate(1.0h - windDarkening);

                half3 normalWS = normalize(input.normalWS);
                Light mainLight = GetMainLight();
                half directLight = saturate(dot(normalWS, mainLight.direction)) * 0.6h + 0.4h;
                half3 color = albedo * (SampleSH(normalWS) + mainLight.color * directLight);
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
