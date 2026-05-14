Shader "ForMankind/Tree Mass Canopy Opaque"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (0.38, 0.62, 0.34, 1)
        _InteriorTint("Interior Tint", Color) = (0.17, 0.28, 0.16, 1)
        _RimColor("Rim Color", Color) = (0.65, 0.82, 0.58, 1)
        _InteriorStrength("Interior Strength", Range(0, 1)) = 0.45
        _RimStrength("Rim Strength", Range(0, 1)) = 0.25
        _VerticalGradientStrength("Vertical Gradient", Range(0, 1)) = 0.25
        _NoiseStrength("Noise Strength", Range(0, 1)) = 0.1
        _NoiseScale("Noise Scale", Range(0.1, 8)) = 1.6
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        LOD 100
        Cull Back
        ZWrite On

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/ProceduralPlanet/Shaders/PlanetSunLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _InteriorTint;
                half4 _RimColor;
                half _InteriorStrength;
                half _RimStrength;
                half _VerticalGradientStrength;
                half _NoiseStrength;
                half _NoiseScale;
            CBUFFER_END

            struct VisibleTreeInstanceGpu
            {
                float4 LocalPositionScale;
                float4 LocalUpYaw;
                float4 GroundColor;
                float4 LeafColor;
                float4 TrunkColor;
            };

            StructuredBuffer<VisibleTreeInstanceGpu> _VisibleTreeInstances;
            int _VisibleTreeInstanceOffset;
            float4x4 _PlanetLocalToWorld;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv1 : TEXCOORD1;
                uint instanceID : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                half3 viewDirWS : TEXCOORD1;
                half4 leafColor : TEXCOORD2;
                half heightFactor : TEXCOORD3;
                float3 positionWS : TEXCOORD4;
            };

            float3 NormalizeOrFallback(float3 value, float3 fallback)
            {
                float lenSq = dot(value, value);
                return lenSq > 1e-6 ? value * rsqrt(lenSq) : normalize(fallback);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VisibleTreeInstanceGpu tree = _VisibleTreeInstances[_VisibleTreeInstanceOffset + input.instanceID];
                float3 basePositionWS = mul(_PlanetLocalToWorld, float4(tree.LocalPositionScale.xyz, 1.0)).xyz;
                float3 surfaceNormal = NormalizeOrFallback(mul((float3x3)_PlanetLocalToWorld, tree.LocalUpYaw.xyz), float3(0, 1, 0));
                float scale = tree.LocalPositionScale.w;
                float yaw = tree.LocalUpYaw.w;

                float3 reference = abs(surfaceNormal.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0);
                float3 tangent = NormalizeOrFallback(cross(reference, surfaceNormal), float3(1, 0, 0));
                float3 bitangent = NormalizeOrFallback(cross(surfaceNormal, tangent), float3(0, 0, 1));

                float yawSin;
                float yawCos;
                sincos(yaw, yawSin, yawCos);
                float3 rotatedTangent = tangent * yawCos + bitangent * yawSin;
                float3 rotatedBitangent = -tangent * yawSin + bitangent * yawCos;

                float3 positionWS = basePositionWS
                    + (rotatedTangent * input.positionOS.x
                    + surfaceNormal * input.positionOS.y
                    + rotatedBitangent * input.positionOS.z) * scale;

                float3 normalWS = NormalizeOrFallback(rotatedTangent * input.normalOS.x
                    + surfaceNormal * input.normalOS.y
                    + rotatedBitangent * input.normalOS.z, surfaceNormal);

                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = (half3)normalWS;
                output.viewDirWS = (half3)SafeNormalize(GetCameraPositionWS() - positionWS);
                output.leafColor = (half4)tree.LeafColor;
                output.heightFactor = saturate(input.positionOS.y * 0.5 + 0.5);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 normalWS = normalize(input.normalWS);
                half3 sunDir = GetPlanetSunDirection();
                half3 litColor = ComputePlanetDirectLight(normalWS);
                half ndl = saturate(dot(normalWS, sunDir));

                half rim = pow(saturate(1.0h - dot(normalWS, normalize(input.viewDirWS))), 2.0h) * _RimStrength;
                float noise = frac(sin(dot(input.positionWS, float3(12.9898, 78.233, 37.719)) * _NoiseScale) * 43758.5453);
                half noiseTerm = ((half)noise - 0.5h) * _NoiseStrength;
                half interior = (1.0h - ndl) * _InteriorStrength;
                half vertical = lerp(1.0h - _VerticalGradientStrength, 1.0h + _VerticalGradientStrength, input.heightFactor);

                half3 ambient = ComputePlanetAmbient(normalWS);
                half3 baseLeaf = _BaseColor.rgb * input.leafColor.rgb;
                half3 lit = baseLeaf * (litColor + ambient);
                lit = lerp(lit, lit * _InteriorTint.rgb, interior);
                lit += _RimColor.rgb * rim;
                lit *= vertical + noiseTerm;
                return half4(max(lit, 0.0h), 1.0h);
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
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct VisibleTreeInstanceGpu
            {
                float4 LocalPositionScale;
                float4 LocalUpYaw;
                float4 GroundColor;
                float4 LeafColor;
                float4 TrunkColor;
            };

            StructuredBuffer<VisibleTreeInstanceGpu> _VisibleTreeInstances;
            int _VisibleTreeInstanceOffset;
            float4x4 _PlanetLocalToWorld;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv1 : TEXCOORD1;
                uint instanceID : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            float3 NormalizeOrFallback(float3 value, float3 fallback)
            {
                float lenSq = dot(value, value);
                return lenSq > 1e-6 ? value * rsqrt(lenSq) : normalize(fallback);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                VisibleTreeInstanceGpu tree = _VisibleTreeInstances[_VisibleTreeInstanceOffset + input.instanceID];
                float3 basePositionWS = mul(_PlanetLocalToWorld, float4(tree.LocalPositionScale.xyz, 1.0)).xyz;
                float3 surfaceNormal = NormalizeOrFallback(mul((float3x3)_PlanetLocalToWorld, tree.LocalUpYaw.xyz), float3(0, 1, 0));
                float scale = tree.LocalPositionScale.w;
                float yaw = tree.LocalUpYaw.w;
                float3 reference = abs(surfaceNormal.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0);
                float3 tangent = NormalizeOrFallback(cross(reference, surfaceNormal), float3(1, 0, 0));
                float3 bitangent = NormalizeOrFallback(cross(surfaceNormal, tangent), float3(0, 0, 1));
                float yawSin;
                float yawCos;
                sincos(yaw, yawSin, yawCos);
                float3 rotatedTangent = tangent * yawCos + bitangent * yawSin;
                float3 rotatedBitangent = -tangent * yawSin + bitangent * yawCos;
                float3 positionWS = basePositionWS + (rotatedTangent * input.positionOS.x + surfaceNormal * input.positionOS.y + rotatedBitangent * input.positionOS.z) * scale;
                output.positionCS = TransformWorldToHClip(positionWS);
                return output;
            }

            half4 DepthFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
