Shader "WWShader/Character_zzz/Eye"
{
    Properties
    {
        // Base Surface
        [MainTexture] _BaseMap ("Base Map (D / _MainTex)", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 0
        [ToggleUI] _ZWrite ("ZWrite", Float) = 1
        _AlphaClip ("Alpha Clip (0 = Off)", Range(0, 0.9)) = 0.0

        // ZZZ Native 16x16 Eye LUT (UIEye PS14)
        [Toggle(_ZZZ_EYE_LUT)] _UseEyeLut ("Use ZZZ 16x16 Eye Color LUT", Float) = 0
        [NoScaleOffset] _EyeColorMap ("ZZZ Eye Color Map (16x16)", 2D) = "white" {}
        [ToggleUI] _PremultiplyAlpha ("Premultiplied Eye Blend (ZZZ)", Float) = 0

        // Standard / Kobeni Cornea Highlight
        [NoScaleOffset] _CorneaMask ("Cornea Highlight Mask", 2D) = "white" {}
        [HDR] _CorneaHighlightColor ("Cornea Highlight Color", Color) = (1.0, 0.99, 0.98, 1)
        _CorneaHighlightStrength ("Cornea Highlight Strength", Range(0, 3)) = 0.85
        _CorneaHighlightSize ("Cornea Highlight Size", Range(0.02, 0.4)) = 0.10
        _CorneaCurvature ("Cornea Virtual Curvature", Range(0, 6)) = 1.6
        _CorneaCenterUV ("Cornea Center UV", Vector) = (0.5, 0.5, 0, 0)

        // Shading & Lighting
        _Smoothness ("Smoothness", Range(0.05, 1)) = 0.88
        _SpecularIntensity ("Cornea Specular", Range(0, 2)) = 0.45
        _ShallowColor ("Eye Shadow Color", Color) = (0.86, 0.84, 0.90, 1)
        _ShadowColor ("Eye Deep Shadow Color", Color) = (0.72, 0.70, 0.80, 1)
        _ReceiveShadowStrength ("Receive Realtime Shadow", Range(0, 1)) = 0.10
        _IrisMinBrightness ("Iris Min Brightness", Range(0, 1)) = 0.62
        _AmbientTint ("Custom Ambient Color", Color) = (0.35, 0.35, 0.40, 1)
        _AmbientWeight ("Custom Ambient Override", Range(0, 1)) = 0.0
        _AmbientInShadow ("Ambient Contribution", Range(0, 1)) = 0.35

        // Feature Eye-Through-Hair & LUT
        _FeatureThroughAlpha ("Eye-Through-Hair Visibility", Range(0, 1)) = 1.0
        _CharacterLutWeight ("Character LUT Weight", Range(0, 1)) = 1.0

        // Aux compatibility fields kept in CBUFFER for WWZZZAuxPass
        [HideInInspector] _RimSurfaceEnable ("Rim Enable", Float) = 0
        [HideInInspector] _RimColor ("Rim Color", Color) = (1, 1, 1, 1)
        [HideInInspector] _RimGain ("Rim Gain", Float) = 0
        [HideInInspector] _RimWidthScale ("Rim Width", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+5" }

        HLSLINCLUDE
        #define WW_ZZZ_KIND_EYE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);     SAMPLER(sampler_BaseMap);
        TEXTURE2D(_EyeColorMap); SAMPLER(sampler_EyeColorMap);
        TEXTURE2D(_CorneaMask);  SAMPLER(sampler_CorneaMask);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _SrcBlend;
            half _DstBlend;
            half _ZWrite;
            half _AlphaClip;
            half _PremultiplyAlpha;

            half4 _CorneaHighlightColor;
            half _CorneaHighlightStrength;
            half _CorneaHighlightSize;
            half _CorneaCurvature;
            float4 _CorneaCenterUV;

            half _Smoothness;
            half _SpecularIntensity;
            half4 _ShallowColor;
            half4 _ShadowColor;
            half _ReceiveShadowStrength;
            half _IrisMinBrightness;
            half4 _AmbientTint;
            half _AmbientWeight;
            half _AmbientInShadow;

            half _FeatureThroughAlpha;
            half _CharacterLutWeight;

            half _RimSurfaceEnable;
            half4 _RimColor;
            half _RimGain;
            half _RimWidthScale;
        CBUFFER_END

        #include "WWZZZCommon.hlsl"

        struct EyeAttributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 uv0 : TEXCOORD0;
            half4 color : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct EyeVaryings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float4 tangentWS : TEXCOORD2;
            float2 uv : TEXCOORD3;
            half3 vertexSH : TEXCOORD4;
            half4 color : TEXCOORD5;
            half fogFactor : TEXCOORD6;
        #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
            float4 shadowCoord : TEXCOORD7;
        #endif
            UNITY_VERTEX_OUTPUT_STEREO
        };

        EyeVaryings EyeVertex(EyeAttributes input)
        {
            EyeVaryings output = (EyeVaryings)0;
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

        #if defined(_ZZZ_EYE_LUT)
            // Perform 16x16 Eye LUT lookup in the vertex stage BEFORE interpolation:
            // interpolating the raw byte index across triangles spanning different IDs (e.g. 0..255)
            // would hit unused white (255,255,255) LUT cells and blow out albedo to 2.0x!
            float rVal = saturate((float)input.color.r);
            int rByte = clamp((int)round(rVal * 255.0), 0, 255);
            int lx = rByte & 15;
            int ly = 15 - (rByte >> 4);
            float2 lutUV = (float2(lx, ly) + 0.5) / 16.0;
            half4 eyeLut = SAMPLE_TEXTURE2D_LOD(_EyeColorMap, sampler_EyeColorMap, lutUV, 0);
            output.color = half4(eyeLut.rgb * 2.0h, eyeLut.a);
        #else
            output.color = input.color;
        #endif

        #if !defined(_FOG_FRAGMENT)
            output.fogFactor = ComputeFogFactor(output.positionCS.z);
        #endif
        #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
            output.shadowCoord = GetShadowCoord(pos);
        #endif
            return output;
        }

        half4 EvaluateEyeColor(EyeVaryings varying, out half outAlpha)
        {
            float2 uv = varying.uv;
            half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
            half3 albedo = baseSample.rgb * _BaseColor.rgb;
            half alpha = baseSample.a;

        #if defined(_ZZZ_EYE_LUT)
            // Vertex-stage pre-looked-up Eye LUT color (rgb*2) and alpha
            albedo *= varying.color.rgb;
            alpha = saturate(baseSample.a * varying.color.a);
        #endif

            if (_AlphaClip > 0.001h)
                clip(alpha - _AlphaClip);

            float3 normalWS = normalize(varying.normalWS);
            float3 viewWS = GetWorldSpaceNormalizeViewDir(varying.positionWS);

            InputData input = (InputData)0;
            input.positionWS = varying.positionWS;
            input.normalWS = normalWS;
            input.viewDirectionWS = viewWS;
            input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(varying.positionCS);
            input.bakedGI = SampleSHPixel(varying.vertexSH, normalWS);
            input.fogCoord = InitializeInputDataFog(float4(varying.positionWS, 1.0), varying.fogFactor);
        #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
            input.shadowCoord = varying.shadowCoord;
        #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
            input.shadowCoord = TransformWorldToShadowCoord(varying.positionWS);
        #endif

            half4 shadowMask = CalculateShadowMask(input);
            Light mainLight = GetMainLight(input.shadowCoord, input.positionWS, shadowMask);
            MixRealtimeAndBakedGI(mainLight, normalWS, input.bakedGI);

            half halfLambert = saturate(dot(normalWS, mainLight.direction) * 0.5h + 0.5h);
            half shadeMask = smoothstep(0.22h, 0.58h, halfLambert);
            half vis = lerp(1.0h, (half)(mainLight.distanceAttenuation * mainLight.shadowAttenuation), _ReceiveShadowStrength);
            half3 shadeCol = lerp(_ShadowColor.rgb, _ShallowColor.rgb, shadeMask);
            half3 directLit = lerp(shadeCol, half3(1.0h, 1.0h, 1.0h), shadeMask * vis);

            half3 lightMul = max(directLit * mainLight.color, half3(_IrisMinBrightness, _IrisMinBrightness, _IrisMinBrightness));
            half3 color = albedo * lightMul;
            color += WWZZZEvaluateAmbient(albedo, input.bakedGI, _AmbientTint.rgb, _AmbientWeight, _AmbientInShadow * 0.5h);

            // Virtual convex cornea glint (Kobeni / standard eye highlight)
            half corneaMask = SAMPLE_TEXTURE2D(_CorneaMask, sampler_CorneaMask, uv).r;
            if (_CorneaHighlightStrength > 0.001h && corneaMask > 0.001h)
            {
                float3 tangent = SafeNormalize(varying.tangentWS.xyz - normalWS * dot(normalWS, varying.tangentWS.xyz));
                float3 bitangent = cross(normalWS, tangent) * varying.tangentWS.w;
                float2 offset = uv - _CorneaCenterUV.xy;
                float3 corneaN = _CorneaCurvature > 0.001h
                    ? SafeNormalize(normalWS + (float)_CorneaCurvature * (tangent * offset.x + bitangent * offset.y))
                    : normalWS;

                float3 halfDir = SafeNormalize(mainLight.direction + viewWS);
                float alignErr = 1.0 - saturate(dot(corneaN, halfDir));
                float width = max((float)_CorneaHighlightSize, 0.02);
                half glint = (half)exp2(-4.0 * alignErr / (width * width));
                half litSide = saturate(dot(normalWS, mainLight.direction) * 0.5h + 0.5h);
                color += mainLight.color * _CorneaHighlightColor.rgb * (_CorneaHighlightStrength * corneaMask * glint * litSide);

                color += WWZZZEvaluateToonSpecular(
                    corneaN, viewWS, mainLight.direction, mainLight.color, albedo,
                    0.0h, _Smoothness, corneaMask, _SpecularIntensity, _CorneaHighlightColor.rgb, litSide);
            }

            color += WWZZZEvaluateAdditionalLights(
                albedo, input.positionWS, normalWS, viewWS,
                _Smoothness, 0.0h, shadowMask, _SpecularIntensity * corneaMask);

            outAlpha = alpha;
            if (_PremultiplyAlpha > 0.5h)
                color *= alpha;

            return half4(MixFog(color, input.fogCoord), alpha);
        }
        ENDHLSL

        Pass
        {
            Name "ZZZEyeForward"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Back
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex EyeVertex
            #pragma fragment EyeForwardFragment
            #pragma shader_feature_local _ZZZ_EYE_LUT
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            void EyeForwardFragment(
                EyeVaryings varying,
                out half4 outColor : SV_Target0
            #if defined(_WRITE_RENDERING_LAYERS)
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varying);
                half alpha;
                outColor = EvaluateEyeColor(varying, alpha);
            #if defined(_WRITE_RENDERING_LAYERS)
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        // Dedicated pass rendered by ZZZFeatureEyePass for Eye-Through-Hair composite
        Pass
        {
            Name "ZZZFeatureEye"
            Tags { "LightMode" = "ZZZFeatureEye" }
            Cull Back
            ZWrite Off
            ZTest Always
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex EyeVertex
            #pragma fragment EyeFeatureFragment
            #pragma shader_feature_local _ZZZ_EYE_LUT
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            half4 EyeFeatureFragment(EyeVaryings varying) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varying);
                half alpha;
                half4 col = EvaluateEyeColor(varying, alpha);
                half a = saturate(alpha * _FeatureThroughAlpha);
                half3 premulRGB = (_PremultiplyAlpha > 0.5h) ? (col.rgb * _FeatureThroughAlpha) : (col.rgb * a);
                return half4(premulRGB, a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ZZZAuxData"
            Tags { "LightMode" = "ZZZAuxData" }
            Cull Back
            ZWrite [_ZWrite]
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WWZZZAuxVertex
            #pragma fragment WWZZZAuxFragment
            #include "WWZZZAuxPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite [_ZWrite]
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite [_ZWrite]
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            ENDHLSL
        }
    }

    CustomEditor "WWShader.Editor.WWZZZShaderGUI"
}
