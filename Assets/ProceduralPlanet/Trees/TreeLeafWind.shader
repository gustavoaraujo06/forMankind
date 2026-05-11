Shader "ForMankind/Tree Leaf Wind"
{
    Properties
    {
        [Header(Surface)]
        _BaseMap("Base Map", 2D) = "white" {}
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _LeafColor("Leaf Color", Color) = (0.12, 0.55, 0.08, 1)
        _Cutoff("Alpha Cutoff", Range(0, 1)) = 0.5

        [Header(Wind)]
        _WindDirection("Wind Direction (World XYZ)", Vector) = (1, 0, 0, 0)
        _WindStrength("Wind Strength", Range(0, 2)) = 0.22
        _WindSpeed("Wind Speed", Range(0, 5)) = 0.75
        _WindScale("Wind Scale", Range(0.001, 0.5)) = 0.065
        _WindBendExponent("Wind Bend Exponent", Range(0.25, 6)) = 1.6
        _FixedRedThreshold("Fixed Red Threshold", Range(0, 1)) = 0.45

        [Header(Cluster Foliage)]
        _ClusterEdgeFadeStrength("Cluster Edge Fade Strength", Range(0, 1)) = 0.75
        _ClusterInteriorTint("Cluster Interior Tint", Color) = (0.035, 0.12, 0.09, 1)
        _ClusterInteriorTintStrength("Cluster Interior Tint Strength", Range(0, 1)) = 0.45
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }
        LOD 150
        Cull Off
        ZWrite On
        AlphaToMask On

        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_instancing
        #pragma multi_compile_local _ _TREE_INDIRECT

        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff;
            float4 _WindDirection;
            half _WindStrength;
            half _WindSpeed;
            half _WindScale;
            half _WindBendExponent;
            half _FixedRedThreshold;
            half _ClusterEdgeFadeStrength;
            half4 _ClusterInteriorTint;
            half _ClusterInteriorTintStrength;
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
            float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0;
            float4 clusterData : TEXCOORD1;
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
            half4 leafColor : TEXCOORD2;
            float3 positionWS : TEXCOORD3;
            half3 faceNormalWS : TEXCOORD4;
            half2 clusterInfo : TEXCOORD5;
        };

        float3 NormalizeOrFallback(float3 value, float3 fallback)
        {
            float lenSq = dot(value, value);
            return lenSq > 1e-6 ? value * rsqrt(lenSq) : normalize(fallback);
        }

        #if defined(_TREE_INDIRECT)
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

        float3 TransformTreeDirection(float3 directionOS, float3 surfaceNormal, float3 rotatedTangent, float3 rotatedBitangent)
        {
            return NormalizeOrFallback(rotatedTangent * directionOS.x
                + surfaceNormal * directionOS.y
                + rotatedBitangent * directionOS.z, surfaceNormal);
        }

        void TransformTreeVertex(Attributes input, out float3 positionWS, out half3 normalWS,
                                 out half3 faceNormalWS, out half4 leafColor)
        {
            VisibleTreeInstanceGpu tree = _VisibleTreeInstances[_VisibleTreeInstanceOffset + input.instanceID];
            float3 basePositionWS;
            float3 surfaceNormal;
            float3 rotatedTangent;
            float3 rotatedBitangent;
            float scale;
            BuildTreeBasis(tree, basePositionWS, surfaceNormal, rotatedTangent, rotatedBitangent, scale);

            positionWS = basePositionWS
                + (rotatedTangent * input.positionOS.x
                + surfaceNormal * input.positionOS.y
                + rotatedBitangent * input.positionOS.z) * scale;
            normalWS = (half3)TransformTreeDirection(input.normalOS, surfaceNormal, rotatedTangent, rotatedBitangent);
            faceNormalWS = (half3)TransformTreeDirection(input.tangentOS.xyz, surfaceNormal, rotatedTangent, rotatedBitangent);
            leafColor = (half4)tree.LeafColor;
        }
        #endif

        float Hash31(float3 value)
        {
            return frac(sin(dot(value, float3(127.1, 311.7, 74.7))) * 43758.5453123);
        }

        float ValueNoise(float3 value)
        {
            float3 cell = floor(value);
            float3 local = frac(value);
            float3 blend = local * local * (3.0 - 2.0 * local);

            float c000 = Hash31(cell + float3(0, 0, 0));
            float c100 = Hash31(cell + float3(1, 0, 0));
            float c010 = Hash31(cell + float3(0, 1, 0));
            float c110 = Hash31(cell + float3(1, 1, 0));
            float c001 = Hash31(cell + float3(0, 0, 1));
            float c101 = Hash31(cell + float3(1, 0, 1));
            float c011 = Hash31(cell + float3(0, 1, 1));
            float c111 = Hash31(cell + float3(1, 1, 1));

            float x00 = lerp(c000, c100, blend.x);
            float x10 = lerp(c010, c110, blend.x);
            float x01 = lerp(c001, c101, blend.x);
            float x11 = lerp(c011, c111, blend.x);
            float y0 = lerp(x00, x10, blend.y);
            float y1 = lerp(x01, x11, blend.y);
            return lerp(y0, y1, blend.z);
        }

        half ComputeMoveMask(half4 color)
        {
            half redDominance = saturate(color.r - max(color.g, color.b));
            half fixedMask = smoothstep(_FixedRedThreshold, 1.0h, redDominance);
            return pow(saturate(1.0h - fixedMask), _WindBendExponent);
        }

        float3 ApplyLeafWind(float3 positionWS, half moveMask)
        {
            if (moveMask <= 0.001h || _WindStrength <= 0.001h)
                return positionWS;

            float3 windDirection = NormalizeOrFallback(_WindDirection.xyz, float3(1, 0, 0));
            float time = _Time.y * _WindSpeed;
            float3 windSpace = positionWS * _WindScale + windDirection * -time;
            half broad = (half)ValueNoise(windSpace);
            half detail = (half)ValueNoise(windSpace * 2.17 + 23.71);
            half gust = saturate(broad * 0.72h + detail * 0.28h);
            half wave = (half)(sin(dot(positionWS, windDirection) * _WindScale * 6.28318530718 - time * 3.4 + gust * 2.1) * 0.5 + 0.5);
            half signal = smoothstep(0.18h, 0.95h, wave) * lerp(0.55h, 1.15h, gust);
            return positionWS + windDirection * (signal * _WindStrength * moveMask);
        }

        Varyings LeafVert(Attributes input)
        {
        #if !defined(_TREE_INDIRECT)
            UNITY_SETUP_INSTANCE_ID(input);
        #endif

            Varyings output;
            float3 positionWS;
            half3 normalWS;
            half3 faceNormalWS;
            half4 leafColor;
        #if defined(_TREE_INDIRECT)
            TransformTreeVertex(input, positionWS, normalWS, faceNormalWS, leafColor);
        #else
            positionWS = TransformObjectToWorld(input.positionOS.xyz);
            normalWS = TransformObjectToWorldNormal(input.normalOS);
            leafColor = (half4)UNITY_ACCESS_INSTANCED_PROP(TreeProps, _LeafColor);
            faceNormalWS = (half3)NormalizeOrFallback(TransformObjectToWorldDir(input.tangentOS.xyz), normalWS);
        #endif
            half moveMask = ComputeMoveMask(input.color);
            positionWS = ApplyLeafWind(positionWS, moveMask);

            output.positionCS = TransformWorldToHClip(positionWS);
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            output.normalWS = normalWS;
            output.leafColor = leafColor;
            output.positionWS = positionWS;
            output.faceNormalWS = faceNormalWS;

            half clusterMask = input.clusterData.w > 0.0001 ? 1.0h : 0.0h;
            float clusterDistance = length(input.positionOS.xyz - input.clusterData.xyz);
            half interiorFactor = (half)(1.0 - saturate(clusterDistance / max(input.clusterData.w, 0.0001)));
            output.clusterInfo = half2(interiorFactor * clusterMask, clusterMask);
            return output;
        }

        half ComputeClusterEdgeVisibility(Varyings input)
        {
            half3 viewDirWS = (half3)GetWorldSpaceNormalizeViewDir(input.positionWS);
            half3 faceNormalWS = normalize(input.faceNormalWS);
            half edgeDot = abs(dot(viewDirWS, faceNormalWS));
            return smoothstep(0.05h, 0.45h, edgeDot);
        }

        half4 SampleLeaf(Varyings input, half applyCameraEdgeFade)
        {
            half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
            half alpha = albedo.a * _BaseColor.a * input.leafColor.a;
            half edgeVisibility = ComputeClusterEdgeVisibility(input);
            half edgeFadeAmount = saturate(input.clusterInfo.y * _ClusterEdgeFadeStrength * applyCameraEdgeFade);
            alpha *= lerp(1.0h, edgeVisibility, edgeFadeAmount);
            clip(alpha - _Cutoff);

            half3 color = albedo.rgb * _BaseColor.rgb * input.leafColor.rgb;
            half interiorAmount = saturate(input.clusterInfo.x * _ClusterInteriorTintStrength);
            color = lerp(color, _ClusterInteriorTint.rgb, interiorAmount);
            return half4(color, alpha);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex LeafVert
            #pragma fragment LeafFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half4 LeafFrag(Varyings input) : SV_Target
            {
                half4 surface = SampleLeaf(input, 1.0h);
                half3 normalWS = normalize(input.normalWS);
                Light mainLight = GetMainLight();
                half directLight = saturate(dot(normalWS, mainLight.direction)) * 0.72h + 0.28h;
                half3 ambient = SampleSH(normalWS);
                half3 color = surface.rgb * (ambient + mainLight.color * directLight);
                return half4(color, surface.a);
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
            #pragma vertex LeafVert
            #pragma fragment DepthFrag

            half4 DepthFrag(Varyings input) : SV_Target
            {
                SampleLeaf(input, 1.0h);
                return 0;
            }
            ENDHLSL
        }

    }
}
