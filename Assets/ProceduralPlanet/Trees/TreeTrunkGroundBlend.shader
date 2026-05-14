Shader "ForMankind/Tree Trunk Ground Blend"
{
    Properties
    {
        [Header(Surface)]
        _BaseMap("Base Map", 2D) = "white" {}
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _TrunkColor("Trunk Color", Color) = (0.46, 0.3, 0.18, 1)
        _GroundColor("Ground Color", Color) = (0.16, 0.42, 0.16, 1)

        [Header(Ground Blend)]
        _GroundBlendStrength("Ground Blend Strength", Range(0, 1)) = 0.88
        _GroundBlendSoftness("Ground Blend Softness", Range(0.001, 0.5)) = 0.12
        _GreenBlendThreshold("Green Vertex Threshold", Range(0, 1)) = 0.45
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        LOD 150
        Cull Back
        ZWrite On

        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_instancing
        #pragma multi_compile_local _ _TREE_INDIRECT

        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/ProceduralPlanet/Shaders/PlanetSunLighting.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _GroundBlendStrength;
            half _GroundBlendSoftness;
            half _GreenBlendThreshold;
        CBUFFER_END

        UNITY_INSTANCING_BUFFER_START(TreeProps)
            UNITY_DEFINE_INSTANCED_PROP(float4, _GroundColor)
            UNITY_DEFINE_INSTANCED_PROP(float4, _LeafColor)
            UNITY_DEFINE_INSTANCED_PROP(float4, _TrunkColor)
        UNITY_INSTANCING_BUFFER_END(TreeProps)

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
            float2 uv : TEXCOORD0;
            half4 color : COLOR;
        #if defined(_TREE_INDIRECT)
            uint instanceID : SV_InstanceID;
        #else
            UNITY_VERTEX_INPUT_INSTANCE_ID
        #endif
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            half groundBlend : TEXCOORD2;
            half4 groundColor : TEXCOORD3;
            half4 trunkColor : TEXCOORD4;
            float3 positionWS : TEXCOORD5;
        };

        half ComputeGroundBlend(half4 color)
        {
            half greenDominance = saturate(color.g - max(color.r, color.b));
            return smoothstep(_GreenBlendThreshold, saturate(_GreenBlendThreshold + _GroundBlendSoftness), greenDominance) * _GroundBlendStrength;
        }

        float3 NormalizeOrFallback(float3 value, float3 fallback)
        {
            float lenSq = dot(value, value);
            return lenSq > 1e-6 ? value * rsqrt(lenSq) : normalize(fallback);
        }

        #if defined(_TREE_INDIRECT)
        void TransformTreeVertex(Attributes input, out float3 positionWS, out half3 normalWS,
                                 out half4 groundColor, out half4 trunkColor)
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

            normalWS = (half3)NormalizeOrFallback(rotatedTangent * input.normalOS.x
                + surfaceNormal * input.normalOS.y
                + rotatedBitangent * input.normalOS.z, surfaceNormal);
            groundColor = (half4)tree.GroundColor;
            trunkColor = (half4)tree.TrunkColor;
        }
        #endif

        Varyings TrunkVert(Attributes input)
        {
        #if !defined(_TREE_INDIRECT)
            UNITY_SETUP_INSTANCE_ID(input);
        #endif

            Varyings output;
        #if defined(_TREE_INDIRECT)
            float3 positionWS;
            half3 normalWS;
            half4 groundColor;
            half4 trunkColor;
            TransformTreeVertex(input, positionWS, normalWS, groundColor, trunkColor);
            output.positionCS = TransformWorldToHClip(positionWS);
            output.positionWS = positionWS;
            output.normalWS = normalWS;
            output.groundColor = groundColor;
            output.trunkColor = trunkColor;
        #else
            VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
            VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);
            output.positionCS = positionInputs.positionCS;
            output.positionWS = positionInputs.positionWS;
            output.normalWS = normalInputs.normalWS;
            output.groundColor = (half4)UNITY_ACCESS_INSTANCED_PROP(TreeProps, _GroundColor);
            output.trunkColor = (half4)UNITY_ACCESS_INSTANCED_PROP(TreeProps, _TrunkColor);
        #endif
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            output.groundBlend = ComputeGroundBlend(input.color);
            return output;
        }

        half3 SampleTrunkAlbedo(Varyings input)
        {
            half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
            half3 trunk = albedo.rgb * _BaseColor.rgb * input.trunkColor.rgb;
            return lerp(trunk, input.groundColor.rgb, saturate(input.groundBlend));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex TrunkVert
            #pragma fragment TrunkFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half4 TrunkFrag(Varyings input) : SV_Target
            {
                half3 normalWS = normalize(input.normalWS);
                half3 litColor = ComputePlanetDirectLight(normalWS);
                half3 ambient = ComputePlanetAmbient(normalWS);
                half3 color = SampleTrunkAlbedo(input) * (litColor + ambient);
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
            #pragma vertex TrunkVert
            #pragma fragment DepthFrag

            half4 DepthFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

    }
}
