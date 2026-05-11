Shader "ForMankind/Tree Billboard Cross"
{
    Properties
    {
        _Cutoff("Alpha Cutoff", Range(0, 1)) = 0.04
        _TrunkBlend("Trunk Blend", Range(0, 1)) = 0.32
        _CrownEdgeFalloff("Crown Edge Falloff", Range(0.05, 1)) = 0.45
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

        CBUFFER_START(UnityPerMaterial)
            half _Cutoff;
            half _TrunkBlend;
            half _CrownEdgeFalloff;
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

        Varyings BillboardVert(Attributes input)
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

            float3 localPos = input.positionOS.xyz;
            float3 worldOffset = (rotatedTangent * localPos.x + surfaceNormal * localPos.y + rotatedBitangent * localPos.z) * scale;
            float3 positionWS = basePositionWS + worldOffset;

            Varyings output;
            output.positionCS = TransformWorldToHClip(positionWS);
            output.uv = input.uv;
            output.leafColor = (half4)tree.LeafColor;
            output.trunkColor = (half4)tree.TrunkColor;
            return output;
        }

        half4 BillboardFrag(Varyings input) : SV_Target
        {
            half u = input.uv.x;
            half v = input.uv.y;

            half centerDistance = abs(u - 0.5h) * 2.0h;
            half crownMask = saturate(1.0h - pow(centerDistance, 1.0h / max(_CrownEdgeFalloff, 0.05h)));
            crownMask *= smoothstep(_TrunkBlend - 0.04h, _TrunkBlend + 0.18h, v);

            half trunkSilhouette = smoothstep(0.62h, 0.42h, centerDistance);
            half trunkBand = smoothstep(_TrunkBlend + 0.04h, _TrunkBlend - 0.18h, v);
            half trunkMask = trunkSilhouette * trunkBand;

            half alpha = saturate(max(crownMask, trunkMask));
            clip(alpha - _Cutoff);

            half weight = max(0.001h, crownMask + trunkMask);
            half3 color = (input.leafColor.rgb * crownMask + input.trunkColor.rgb * trunkMask) / weight;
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
