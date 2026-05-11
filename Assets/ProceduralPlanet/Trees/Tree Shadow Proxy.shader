Shader "ForMankind/Tree Shadow Proxy"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        LOD 50
        Cull Back
        ZWrite On

        HLSLINCLUDE
        #pragma target 4.5

        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

        float3 _LightDirection;
        float3 _LightPosition;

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

        void TransformTreeVertex(Attributes input, out float3 positionWS, out float3 normalWS)
        {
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

            positionWS = basePositionWS
                + (rotatedTangent * input.positionOS.x
                + surfaceNormal * input.positionOS.y
                + rotatedBitangent * input.positionOS.z) * scale;

            normalWS = NormalizeOrFallback(rotatedTangent * input.normalOS.x
                + surfaceNormal * input.normalOS.y
                + rotatedBitangent * input.normalOS.z, surfaceNormal);
        }

        Varyings ShadowVert(Attributes input)
        {
            Varyings output;
            float3 positionWS;
            float3 normalWS;
            TransformTreeVertex(input, positionWS, normalWS);
        #if _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 lightDirectionWS = normalize(_LightPosition - positionWS);
        #else
            float3 lightDirectionWS = _LightDirection;
        #endif
            output.positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
            output.positionCS = ApplyShadowClamping(output.positionCS);
            return output;
        }
        ENDHLSL

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
