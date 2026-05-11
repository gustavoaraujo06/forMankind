Shader "ForMankind/Tree Billboard Impostor"
{
    Properties
    {
        _BillboardAtlas("Billboard Atlas", 2D) = "black" {}
        _Cutoff("Alpha Cutoff", Range(0, 1)) = 0.04
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }
        LOD 80
        Cull Off
        ZWrite On

        HLSLINCLUDE
        #pragma target 4.5

        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BillboardAtlas);
        SAMPLER(sampler_BillboardAtlas);

        CBUFFER_START(UnityPerMaterial)
            float4 _BillboardAtlas_ST;
            half _Cutoff;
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
        float3 _CameraWorld;
        float4 _BillboardAtlasRect;

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0;
            float4 data : TEXCOORD1;
            uint instanceID : SV_InstanceID;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            half4 leafColor : TEXCOORD1;
            half4 trunkColor : TEXCOORD2;
        };

        float3 NormalizeOrFallback(float3 value, float3 fallback)
        {
            float lenSq = dot(value, value);
            return lenSq > 1e-6 ? value * rsqrt(lenSq) : normalize(fallback);
        }

        void BuildTreeBasis(VisibleTreeInstanceGpu tree, out float3 basePositionWS, out float3 surfaceNormal,
                            out float3 rotatedTangent, out float3 rotatedBitangent, out float scale)
        {
            basePositionWS = mul(_PlanetLocalToWorld, float4(tree.LocalPositionScale.xyz, 1.0)).xyz;
            surfaceNormal = NormalizeOrFallback(mul((float3x3)_PlanetLocalToWorld, tree.LocalUpYaw.xyz), float3(0, 1, 0));
            scale = tree.LocalPositionScale.w;
            float yaw = tree.LocalUpYaw.w;

            float3 reference = abs(surfaceNormal.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0);
            float3 tangent = NormalizeOrFallback(cross(reference, surfaceNormal), float3(1, 0, 0));
            float3 bitangent = NormalizeOrFallback(cross(surfaceNormal, tangent), float3(0, 0, 1));

            float yawSin;
            float yawCos;
            sincos(yaw, yawSin, yawCos);
            rotatedTangent = tangent * yawCos + bitangent * yawSin;
            rotatedBitangent = -tangent * yawSin + bitangent * yawCos;
        }

        float3 TransformLocalPoint(float3 localPoint, float3 basePositionWS, float3 surfaceNormal,
                                   float3 rotatedTangent, float3 rotatedBitangent, float scale)
        {
            return basePositionWS
                + (rotatedTangent * localPoint.x
                + surfaceNormal * localPoint.y
                + rotatedBitangent * localPoint.z) * scale;
        }

        float3 TransformLocalDirection(float3 localDirection, float3 surfaceNormal, float3 rotatedTangent, float3 rotatedBitangent)
        {
            return NormalizeOrFallback(rotatedTangent * localDirection.x
                + surfaceNormal * localDirection.y
                + rotatedBitangent * localDirection.z, surfaceNormal);
        }

        Varyings BillboardVert(Attributes input)
        {
            VisibleTreeInstanceGpu tree = _VisibleTreeInstances[_VisibleTreeInstanceOffset + input.instanceID];

            float3 basePositionWS;
            float3 surfaceNormal;
            float3 rotatedTangent;
            float3 rotatedBitangent;
            float scale;
            BuildTreeBasis(tree, basePositionWS, surfaceNormal, rotatedTangent, rotatedBitangent, scale);

            float3 localCenter = input.data.xyz;
            float3 localRight = NormalizeOrFallback(input.tangentOS.xyz, float3(1, 0, 0));
            float3 localNormal = NormalizeOrFallback(input.normalOS, float3(0, 0, 1));
            float3 localUp = NormalizeOrFallback(cross(localNormal, localRight), float3(0, 1, 0));
            float3 localOffset = input.positionOS.xyz - localCenter;
            float horizontal = dot(localOffset, localRight) * scale;
            float vertical = dot(localOffset, localUp) * scale;

            float3 centerWS = TransformLocalPoint(localCenter, basePositionWS, surfaceNormal, rotatedTangent, rotatedBitangent, scale);
            float3 verticalWS = TransformLocalDirection(localUp, surfaceNormal, rotatedTangent, rotatedBitangent);
            float3 fallbackRightWS = TransformLocalDirection(localRight, surfaceNormal, rotatedTangent, rotatedBitangent);
            float3 viewDirWS = NormalizeOrFallback(centerWS - _CameraWorld, fallbackRightWS);
            float3 billboardRightWS = NormalizeOrFallback(cross(verticalWS, viewDirWS), fallbackRightWS);
            float3 positionWS = centerWS + billboardRightWS * horizontal + verticalWS * vertical;

            Varyings output;
            output.positionCS = TransformWorldToHClip(positionWS);
            output.uv = _BillboardAtlasRect.xy + input.uv * _BillboardAtlasRect.zw;
            output.leafColor = (half4)tree.LeafColor;
            output.trunkColor = (half4)tree.TrunkColor;
            return output;
        }

        half4 BillboardFrag(Varyings input) : SV_Target
        {
            half4 mask = SAMPLE_TEXTURE2D(_BillboardAtlas, sampler_BillboardAtlas, input.uv);
            half trunkMask = saturate(mask.r);
            half leafMask = saturate(mask.g);
            half alpha = saturate(max(mask.a, max(trunkMask, leafMask)));
            clip(alpha - _Cutoff);

            half weight = max(0.001h, trunkMask + leafMask);
            half3 color = (input.trunkColor.rgb * trunkMask + input.leafColor.rgb * leafMask) / weight;
            return half4(color, alpha);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex BillboardVert
            #pragma fragment BillboardFrag
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex BillboardVert
            #pragma fragment BillboardFrag
            ENDHLSL
        }
    }
}
