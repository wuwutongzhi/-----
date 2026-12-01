Shader "WWShader/Character_zzz/Transparent"
{
    Properties
    {
        // Base Surface (transparent_layers.py / PS d72591ee44f3a191)
        [MainTexture] _BaseMap ("Base Map (D / _MainTex)", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode ("Cull Mode", Float) = 0

        // Opacity Source (ZZZ A.R or BaseMap Alpha)
        [Toggle(_ZZZ_NATIVE_MAPS)] _UseNativeMaps ("Use ZZZ Aux Red Opacity (A.R)", Float) = 0
        [NoScaleOffset] _LightTex ("ZZZ Light/Normal Map (N)", 2D) = "bump" {}
        [NoScaleOffset] _OtherDataTex ("ZZZ Material Map (M)", 2D) = "white" {}
        [NoScaleOffset] _OtherDataTex2 ("ZZZ Aux Opacity Map (A.R)", 2D) = "white" {}
        _AlphaScale ("Opacity Scale", Range(0, 1)) = 0.65
        _BumpScale ("Normal Strength", Range(0, 2)) = 1.0

        // ZZZ 7-Band Shading
        _AlbedoSmoothness ("Shadow Smoothness", Range(0.01, 0.6)) = 0.16
        _ShadowOffset ("Shadow Threshold Offset", Range(-1, 1)) = 0.04
        _ReceiveShadowStrength ("Receive Realtime Shadow", Range(0, 1)) = 0.25
        _ShallowColor ("Shallow Shadow Color", Color) = (0.86, 0.82, 0.88, 1)
        _ShadowColor ("Deep Shadow Color", Color) = (0.68, 0.64, 0.74, 1)
        _PostFrontTint ("Front Band Tint", Color) = (1.0, 0.99, 0.98, 1)
        _PostSssTint ("Terminator / SSS Tint", Color) = (1.0, 0.90, 0.92, 1)
        _PostShallowTint ("Shallow Band Tint", Color) = (0.96, 0.95, 1.0, 1)
        _PostShadowTint ("Shadow Band Tint", Color) = (0.90, 0.88, 0.96, 1)
        _AmbientTint ("Custom Ambient Color", Color) = (0.30, 0.30, 0.36, 1)
        _AmbientWeight ("Custom Ambient Override", Range(0, 1)) = 0.0
        _AmbientInShadow ("Ambient Contribution", Range(0, 1)) = 0.32

        // Specular & Inline Character LUT
        _Smoothness ("Smoothness", Range(0.05, 1)) = 0.45
        _SpecularColor ("Specular Color", Color) = (1, 1, 1, 1)
        _SpecularIntensity ("Specular Intensity", Range(0, 2)) = 0.35
        _ApplyCharacterLut ("Apply 32^3 Character LUT In-Shader", Range(0, 1)) = 1.0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);       SAMPLER(sampler_BaseMap);
        TEXTURE2D(_LightTex);      SAMPLER(sampler_LightTex);
        TEXTURE2D(_OtherDataTex);  SAMPLER(sampler_OtherDataTex);
        TEXTURE2D(_OtherDataTex2); SAMPLER(sampler_OtherDataTex2);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _CullMode;
            half _AlphaScale;
            half _BumpScale;

            half _AlbedoSmoothness;
            half _ShadowOffset;
            half _ReceiveShadowStrength;
            half4 _ShallowColor;
            half4 _ShadowColor;
            half4 _PostFrontTint;
            half4 _PostSssTint;
            half4 _PostShallowTint;
            half4 _PostShadowTint;
            half4 _AmbientTint;
            half _AmbientWeight;
            half _AmbientInShadow;

            half _Smoothness;
            half4 _SpecularColor;
            half _SpecularIntensity;
            half _ApplyCharacterLut;
        CBUFFER_END
        ENDHLSL

        // Rendered by ZZZTransparentPass AFTER Character LUT + Depth Rim, BEFORE NAP Bloom
        // Premultiplied output: RGB * coverage, Alpha = coverage (Blend One OneMinusSrcAlpha)
        Pass
        {
            Name "ZZZTransparent"
            Tags { "LightMode" = "ZZZTransparent" }
            Cull [_CullMode]
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex TransVertex
            #pragma fragment TransFragment
            #pragma shader_feature_local _ZZZ_NATIVE_MAPS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "WWZZZCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv0 : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                half3 vertexSH : TEXCOORD4;
                half4 color : TEXCOORD5;
                half fogFactor : TEXCOORD6;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings TransVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs nrm = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.normalWS = nrm.normalWS;
                output.tangentWS = float4(nrm.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.uv = TRANSFORM_TEX(input.uv0, _BaseMap);
                output.vertexSH = SampleSHVertex(nrm.normalWS);
                output.color = input.color;

            #if !defined(_FOG_FRAGMENT)
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
            #endif
                return output;
            }

            half4 TransFragment(Varyings varying, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varying);

                float2 uv = varying.uv;
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                half3 albedo = baseSample.rgb * _BaseColor.rgb;
                half coverage = baseSample.a * _BaseColor.a * _AlphaScale;

                float3 geomN = normalize(varying.normalWS);
                float3 geomT = SafeNormalize(varying.tangentWS.xyz - geomN * dot(geomN, varying.tangentWS.xyz));
                float3 geomB = cross(geomN, geomT) * varying.tangentWS.w;
                float3 normalWS = isFrontFace ? geomN : -geomN;
                float shadowBias = 0.0;
                half specMask = 1.0h;

            #if defined(_ZZZ_NATIVE_MAPS)
                half3 nTex = SAMPLE_TEXTURE2D(_LightTex, sampler_LightTex, uv).rgb;
                float3 normalTS = WWZZZDecodeNormalAndBias(nTex, _BumpScale, !isFrontFace, shadowBias);
                normalWS = SafeNormalize(geomT * normalTS.x + geomB * normalTS.y + geomN * normalTS.z);
                specMask = SAMPLE_TEXTURE2D(_OtherDataTex, sampler_OtherDataTex, uv).b;
                // Exact PS d72591ee44f3a191: coverage = A.R
                coverage = SAMPLE_TEXTURE2D(_OtherDataTex2, sampler_OtherDataTex2, uv).r * _AlphaScale;
            #endif

                float3 viewWS = GetWorldSpaceNormalizeViewDir(varying.positionWS);
                Light mainLight = GetMainLight();
                half3 bakedGI = SampleSHPixel(varying.vertexSH, normalWS);

                float shadowSignal = dot(normalWS, mainLight.direction) + shadowBias + (float)_ShadowOffset;

                WWZZZShadowTintSet tints;
                tints.shallowColor = _ShallowColor.rgb;
                tints.shadowColor = _ShadowColor.rgb;
                tints.shallowTint = _PostShallowTint.rgb;
                tints.shallowFadeTint = _PostShallowTint.rgb;
                tints.shadowTint = _PostShadowTint.rgb;
                tints.shadowFadeTint = _PostShadowTint.rgb;
                tints.sssTint = _PostSssTint.rgb;
                tints.frontTint = _PostFrontTint.rgb;

                WWZZZShadowResult shadowRes = WWZZZEvaluateSevenBandShadow(
                    shadowSignal, (float)_AlbedoSmoothness, 1.0, (float)varying.color.a,
                    tints, mainLight.color, 1.0, false);

                half3 color = albedo * shadowRes.rampLight;
                color += WWZZZEvaluateAmbient(albedo, bakedGI, _AmbientTint.rgb, _AmbientWeight, _AmbientInShadow);
                color += WWZZZEvaluateToonSpecular(
                    normalWS, viewWS, mainLight.direction, mainLight.color, albedo,
                    0.0h, _Smoothness, specMask, _SpecularIntensity, _SpecularColor.rgb, shadowRes.litFactor);

                // In-shader Character 3D LUT matching native_color.py shader()
                if (_ZZZCharacterLutEnabled > 0.5 && _ApplyCharacterLut > 0.001h)
                {
                    half3 graded = (half3)WWZZZApplyCharacterLUT3D(color, _ZZZCharacterLutExposure, _ZZZCharacterLutSize);
                    color = lerp(color, graded, saturate(_ZZZCharacterLutIntensity * _ApplyCharacterLut));
                }

                color = MixFog(color, varying.fogFactor);
                coverage = saturate(coverage);
                return half4(color * coverage, coverage);
            }
            ENDHLSL
        }
    }

    CustomEditor "WWShader.Editor.WWZZZShaderGUI"
}
