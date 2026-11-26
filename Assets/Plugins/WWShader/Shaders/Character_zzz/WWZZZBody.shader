Shader "WWShader/Character_zzz/Body"
{
    Properties
    {
        // Base Surface
        [MainTexture] _BaseMap ("Base Map (D / _MainTex)", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode ("Cull Mode", Float) = 2
        [ToggleUI] _UseBackfaceUV ("Use UV2 On Backface (Double-Sided)", Float) = 0

        // Input Mode & Maps
        [Toggle(_ZZZ_STANDARD_MAPS)] _UseStandardMaps ("Use Standard PBR Maps (Kobeni)", Float) = 0
        [NoScaleOffset] _BumpMap ("Normal Map (Standard)", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 1.0
        [NoScaleOffset] _MetallicGlossMap ("Metallic (R) Smoothness (A)", 2D) = "black" {}

        [Toggle(_ZZZ_NATIVE_MAPS)] _UseNativeMaps ("Use ZZZ Native Maps (N / M / A)", Float) = 0
        [NoScaleOffset] _LightTex ("ZZZ Light/Normal Map (N)", 2D) = "bump" {}
        [NoScaleOffset] _OtherDataTex ("ZZZ Material ID / Metal / Spec (M)", 2D) = "white" {}
        [NoScaleOffset] _OtherDataTex2 ("ZZZ Aux Rim / MatCap / Emit (A)", 2D) = "black" {}
        _SkinMatId ("ZZZ Skin Material ID (0-4, 5=None)", Range(0, 5)) = 0
        [ToggleUI] _IsSkinMaterial ("Is Skin Surface (Standard Mode)", Float) = 0
        _ShadowBiasScale ("N.B Shadow Bias Scale", Range(0, 2)) = 0.65
        _MipBias ("Texture Mip Bias", Range(-2, 2)) = 0.0

        // ZZZ 7-Band Toon Shading (NapAvatarUI PS1119)
        _AlbedoSmoothness ("Shadow Smoothness", Range(0.01, 0.6)) = 0.14
        _ShadowOffset ("Shadow Threshold Offset", Range(-1, 1)) = 0.05
        _ReceiveShadowStrength ("Receive Realtime Shadow", Range(0, 1)) = 0.35
        [ToggleUI] _UseEntityInfoY ("Use Entity Info Y Redistribution", Float) = 0

        _ShallowColor ("Shallow Shadow Color (ID 1)", Color) = (0.88, 0.78, 0.80, 1)
        _ShadowColor ("Deep Shadow Color (ID 1)", Color) = (0.70, 0.60, 0.68, 1)
        _ShallowColor2 ("Shallow Color (ID 2)", Color) = (0.85, 0.82, 0.88, 1)
        _ShadowColor2 ("Deep Color (ID 2)", Color) = (0.64, 0.62, 0.72, 1)
        _ShallowColor3 ("Shallow Color (ID 3)", Color) = (0.85, 0.82, 0.88, 1)
        _ShadowColor3 ("Deep Color (ID 3)", Color) = (0.64, 0.62, 0.72, 1)
        _ShallowColor4 ("Shallow Color (ID 4)", Color) = (0.85, 0.82, 0.88, 1)
        _ShadowColor4 ("Deep Color (ID 4)", Color) = (0.64, 0.62, 0.72, 1)
        _ShallowColor5 ("Shallow Color (ID 5)", Color) = (0.85, 0.82, 0.88, 1)
        _ShadowColor5 ("Deep Color (ID 5)", Color) = (0.64, 0.62, 0.72, 1)

        // Post / Skin Tints
        _PostFrontTint ("Front Band Tint", Color) = (1.0, 1.0, 1.0, 1)
        _PostSssTint ("Skin Terminator / SSS Tint", Color) = (1.0, 0.90, 0.88, 1)
        _PostShallowTint ("Shallow Band Tint", Color) = (0.99, 0.99, 1.0, 1)
        _PostShadowTint ("Shadow Band Tint", Color) = (0.97, 0.97, 1.0, 1)
        _AmbientTint ("Custom Ambient Color", Color) = (0.28, 0.28, 0.34, 1)
        _AmbientWeight ("Custom Ambient Override", Range(0, 1)) = 0.0
        _AmbientInShadow ("Ambient Contribution", Range(0, 1)) = 0.32

        // Specular & Metallic
        _Metallic ("Metallic", Range(0, 1)) = 0.0
        _Smoothness ("Smoothness", Range(0.02, 1)) = 0.35
        _SpecularColor ("Specular Color", Color) = (1, 1, 1, 1)
        _SpecularIntensity ("Specular Intensity", Range(0, 3)) = 0.45

        // Multi-Slot MatCap (5 ZZZ Material IDs) & Emission
        [ToggleUI] _UseMatCap ("Enable MatCap", Float) = 0
        [ToggleUI] _UseMatCapMask ("Use Aux.B MatCap Mask", Float) = 1
        [NoScaleOffset] _MatCapTex ("MatCap (ID 1)", 2D) = "black" {}
        [NoScaleOffset] _MatCapTex2 ("MatCap (ID 2)", 2D) = "black" {}
        [NoScaleOffset] _MatCapTex3 ("MatCap (ID 3)", 2D) = "black" {}
        [NoScaleOffset] _MatCapTex4 ("MatCap (ID 4)", 2D) = "black" {}
        [NoScaleOffset] _MatCapTex5 ("MatCap (ID 5)", 2D) = "black" {}
        _MatCapColor ("MatCap Global Tint", Color) = (1, 1, 1, 1)
        _MatCapColor1 ("MatCap Tint (ID 1)", Color) = (1, 1, 1, 1)
        _MatCapColor2 ("MatCap Tint (ID 2)", Color) = (1, 1, 1, 1)
        _MatCapColor3 ("MatCap Tint (ID 3)", Color) = (1, 1, 1, 1)
        _MatCapColor4 ("MatCap Tint (ID 4)", Color) = (1, 1, 1, 1)
        _MatCapColor5 ("MatCap Tint (ID 5)", Color) = (1, 1, 1, 1)
        _MatCapIntensity ("MatCap Global Intensity", Range(0, 3)) = 1.0
        _MatCapBlend ("MatCap Legacy Blend (Standard Mode)", Range(0, 1)) = 0.0
        // Per-ID MatCap params: x=colorBurst, y=alphaBurst, z=blendMode(0=Mix,1=Add,2=Overlay), w=slotEnabled
        _MatCapParams1 ("MatCap Params ID 1", Vector) = (1, 1, 0, 0)
        _MatCapParams2 ("MatCap Params ID 2", Vector) = (1, 1, 0, 0)
        _MatCapParams3 ("MatCap Params ID 3", Vector) = (1, 1, 0, 0)
        _MatCapParams4 ("MatCap Params ID 4", Vector) = (1, 1, 0, 0)
        _MatCapParams5 ("MatCap Params ID 5", Vector) = (1, 1, 0, 0)
        // Per-ID Refracted MatCap transform: xy=scale, zw=offset (active when corresponding depth > 0)
        _MatCapRefract1 ("MatCap Refract Transform ID 1", Vector) = (0, 0, 0, 0)
        _MatCapRefract2 ("MatCap Refract Transform ID 2", Vector) = (0, 0, 0, 0)
        _MatCapRefract3 ("MatCap Refract Transform ID 3", Vector) = (0, 0, 0, 0)
        _MatCapRefract4 ("MatCap Refract Transform ID 4", Vector) = (0, 0, 0, 0)
        _MatCapRefract5 ("MatCap Refract Transform ID 5", Vector) = (0, 0, 0, 0)
        _MatCapRefractDepth14 ("MatCap Refract Depth ID 1..4 (0=Off)", Vector) = (0, 0, 0, 0)
        _MatCapRefractDepth5 ("MatCap Refract Depth ID 5 (0=Off)", Float) = 0.0

        [ToggleUI] _UseEmission ("Enable PS1119 Emission", Float) = 0
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)

        // Rim & LUT Pipeline
        [ToggleUI] _RimSurfaceEnable ("Enable Screen-Space Depth Rim", Float) = 1
        [HDR] _RimColor ("Rim Color", Color) = (1.0, 0.96, 0.94, 1)
        _RimGain ("Rim Intensity", Range(0, 3)) = 0.65
        _RimWidthScale ("Rim Width Scale", Range(0.1, 3)) = 1.0
        _FallbackFresnelRim ("Fallback Fresnel Rim (No Feature)", Range(0, 1)) = 0.12
        _CharacterLutWeight ("Character LUT Weight", Range(0, 1)) = 1.0

        // Outline (VS4 / PS12)
        _OutlineWidth ("Outline Width", Range(0, 3)) = 0.32
        _OutlineColor ("Outline Color (ID 1)", Color) = (0.48, 0.38, 0.40, 0.85)
        _OutlineColor2 ("Outline Color (ID 2)", Color) = (0.45, 0.42, 0.48, 0.85)
        _OutlineColor3 ("Outline Color (ID 3)", Color) = (0.45, 0.42, 0.48, 0.85)
        _OutlineColor4 ("Outline Color (ID 4)", Color) = (0.45, 0.42, 0.48, 0.85)
        _OutlineColor5 ("Outline Color (ID 5)", Color) = (0.45, 0.42, 0.48, 0.85)
        _OutlineLit ("Outline Receive Lighting", Range(0, 1)) = 0.85
        _OutlineDistanceScale ("Outline Distance Scale", Range(0, 1)) = 0.55
        _OutlineMaxDistance ("Outline Max Distance", Range(0.5, 10)) = 4.0
        _OutlineZOffset ("Outline Z Offset", Range(-2, 2)) = 0.0
        [ToggleUI] _OutlineUseBakedNormal ("Use Baked Smooth Normal (UV3)", Float) = 1
        _OutlineVertexColorWeight ("Vertex Color R/G Weight", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #define WW_ZZZ_KIND_BODY
        #define WW_ZZZ_HAS_MATERIAL_ID
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);          SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);          SAMPLER(sampler_BumpMap);
        TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
        TEXTURE2D(_LightTex);         SAMPLER(sampler_LightTex);
        TEXTURE2D(_OtherDataTex);     SAMPLER(sampler_OtherDataTex);
        TEXTURE2D(_OtherDataTex2);    SAMPLER(sampler_OtherDataTex2);
        TEXTURE2D(_MatCapTex);        SAMPLER(sampler_MatCapTex);
        TEXTURE2D(_MatCapTex2);
        TEXTURE2D(_MatCapTex3);
        TEXTURE2D(_MatCapTex4);
        TEXTURE2D(_MatCapTex5);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _CullMode;
            half _UseBackfaceUV;
            half _BumpScale;
            half _SkinMatId;
            half _IsSkinMaterial;
            half _ShadowBiasScale;
            half _MipBias;

            half _AlbedoSmoothness;
            half _ShadowOffset;
            half _ReceiveShadowStrength;
            half _UseEntityInfoY;

            half4 _ShallowColor;
            half4 _ShadowColor;
            half4 _ShallowColor2;
            half4 _ShadowColor2;
            half4 _ShallowColor3;
            half4 _ShadowColor3;
            half4 _ShallowColor4;
            half4 _ShadowColor4;
            half4 _ShallowColor5;
            half4 _ShadowColor5;

            half4 _PostFrontTint;
            half4 _PostSssTint;
            half4 _PostShallowTint;
            half4 _PostShadowTint;
            half4 _AmbientTint;
            half _AmbientWeight;
            half _AmbientInShadow;

            half _Metallic;
            half _Smoothness;
            half4 _SpecularColor;
            half _SpecularIntensity;

            half _UseMatCap;
            half _UseMatCapMask;
            half4 _MatCapColor;
            half4 _MatCapColor1;
            half4 _MatCapColor2;
            half4 _MatCapColor3;
            half4 _MatCapColor4;
            half4 _MatCapColor5;
            half _MatCapIntensity;
            half _MatCapBlend;
            float4 _MatCapParams1;
            float4 _MatCapParams2;
            float4 _MatCapParams3;
            float4 _MatCapParams4;
            float4 _MatCapParams5;
            float4 _MatCapRefract1;
            float4 _MatCapRefract2;
            float4 _MatCapRefract3;
            float4 _MatCapRefract4;
            float4 _MatCapRefract5;
            float4 _MatCapRefractDepth14;
            float _MatCapRefractDepth5;

            half _UseEmission;
            half4 _EmissionColor;

            half _RimSurfaceEnable;
            half4 _RimColor;
            half _RimGain;
            half _RimWidthScale;
            half _FallbackFresnelRim;
            half _CharacterLutWeight;

            half _OutlineWidth;
            half4 _OutlineColor;
            half4 _OutlineColor2;
            half4 _OutlineColor3;
            half4 _OutlineColor4;
            half4 _OutlineColor5;
            half _OutlineLit;
            half _OutlineDistanceScale;
            half _OutlineMaxDistance;
            half _OutlineZOffset;
            half _OutlineUseBakedNormal;
            half _OutlineVertexColorWeight;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ZZZBodyForward"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull [_CullMode]
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex BodyVertex
            #pragma fragment BodyFragment
            #pragma shader_feature_local _ZZZ_STANDARD_MAPS
            #pragma shader_feature_local _ZZZ_NATIVE_MAPS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "WWZZZCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv0 : TEXCOORD0;
                float2 uv2 : TEXCOORD2; // Optional ZZZ backface UV (UV2/TexCoord2)
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;
                float4 uv02 : TEXCOORD3; // xy = uv0, zw = uv2
                half3 vertexSH : TEXCOORD4;
                half4 color : TEXCOORD5;
                half fogFactor : TEXCOORD6;
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord : TEXCOORD7;
            #endif
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings BodyVertex(Attributes input)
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
                output.uv02 = float4(TRANSFORM_TEX(input.uv0, _BaseMap), TRANSFORM_TEX(input.uv2, _BaseMap));
                output.vertexSH = SampleSHVertex(nrm.normalWS);
                output.color = input.color;

            #if !defined(_FOG_FRAGMENT)
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
            #endif
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                output.shadowCoord = GetShadowCoord(pos);
            #endif
                return output;
            }

            void BodyFragment(
                Varyings varying,
                bool isFrontFace : SV_IsFrontFace,
                out half4 outColor : SV_Target0
            #if defined(_WRITE_RENDERING_LAYERS)
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varying);

                float2 uv = (!isFrontFace && _UseBackfaceUV > 0.5h && dot(varying.uv02.zw, varying.uv02.zw) > 1e-6)
                    ? varying.uv02.zw
                    : varying.uv02.xy;

                half4 baseSample = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, uv, _MipBias);
                half3 albedo = baseSample.rgb * _BaseColor.rgb;

                float3 geomN = normalize(varying.normalWS);
                float3 geomT = SafeNormalize(varying.tangentWS.xyz - geomN * dot(geomN, varying.tangentWS.xyz));
                float3 geomB = cross(geomN, geomT) * varying.tangentWS.w;

                float3 normalWS = isFrontFace ? geomN : -geomN;
                float shadowBias = 0.0;
                half metallic = _Metallic;
                half smoothness = _Smoothness;
                half specMask = 1.0h;
                half auxRed = 1.0h;
                half auxBlue = 1.0h;
                half3 shallowCol = _ShallowColor.rgb;
                half3 shadowCol = _ShadowColor.rgb;
                half skinFlag = _IsSkinMaterial;
                int matId = 0;

            #if defined(_ZZZ_NATIVE_MAPS)
                half3 nTex = SAMPLE_TEXTURE2D_BIAS(_LightTex, sampler_LightTex, uv, _MipBias).rgb;
                float3 normalTS = WWZZZDecodeNormalAndBias(nTex, _BumpScale, !isFrontFace, shadowBias);
                normalWS = SafeNormalize(geomT * normalTS.x + geomB * normalTS.y + geomN * normalTS.z);
                shadowBias *= _ShadowBiasScale;

                half4 mTex = SAMPLE_TEXTURE2D_BIAS(_OtherDataTex, sampler_OtherDataTex, uv, _MipBias);
                half4 aTex = SAMPLE_TEXTURE2D_BIAS(_OtherDataTex2, sampler_OtherDataTex2, uv, _MipBias);
                matId = WWZZZDecodeMaterialId(mTex.r);
                skinFlag = (_SkinMatId < 4.5h && abs((half)matId - _SkinMatId) < 0.25h) ? 1.0h : 0.0h;

                if (matId == 1)      { shallowCol = _ShallowColor2.rgb; shadowCol = _ShadowColor2.rgb; }
                else if (matId == 2) { shallowCol = _ShallowColor3.rgb; shadowCol = _ShadowColor3.rgb; }
                else if (matId == 3) { shallowCol = _ShallowColor4.rgb; shadowCol = _ShadowColor4.rgb; }
                else if (matId == 4) { shallowCol = _ShallowColor5.rgb; shadowCol = _ShadowColor5.rgb; }

                metallic = mTex.g * max(_Metallic, 0.85h);
                specMask = mTex.b;
                auxRed = aTex.r;
                auxBlue = aTex.b;
            #elif defined(_ZZZ_STANDARD_MAPS)
                float3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D_BIAS(_BumpMap, sampler_BumpMap, uv, _MipBias), _BumpScale);
                if (!isFrontFace)
                    normalTS.z = -normalTS.z;
                normalWS = SafeNormalize(geomT * normalTS.x + geomB * normalTS.y + geomN * normalTS.z);

                half4 mgTex = SAMPLE_TEXTURE2D_BIAS(_MetallicGlossMap, sampler_MetallicGlossMap, uv, _MipBias);
                metallic = saturate(mgTex.r * _Metallic);
                smoothness = saturate(_Smoothness * lerp(0.55h, 1.25h, mgTex.a));
                specMask = saturate(0.40h + mgTex.a * 0.60h);
            #endif

                // Multi-slot MatCap (Native NapAvatarUI PS1119: refracted UV + Mix/Add/Overlay on unlit albedo)
                if (_UseMatCap > 0.5h)
                {
                    float2 viewUV = WWZZZGetMatCapUV(normalWS);
                    float4 mcParams = _MatCapParams1;
                    half3 mcTint = _MatCapColor1.rgb;
                    float4 mcRefractParam = _MatCapRefract1;
                    float mcRefractDepth = _MatCapRefractDepth14.x;

                #if defined(_ZZZ_NATIVE_MAPS)
                    if (matId == 1)      { mcParams = _MatCapParams2; mcTint = _MatCapColor2.rgb; mcRefractParam = _MatCapRefract2; mcRefractDepth = _MatCapRefractDepth14.y; }
                    else if (matId == 2) { mcParams = _MatCapParams3; mcTint = _MatCapColor3.rgb; mcRefractParam = _MatCapRefract3; mcRefractDepth = _MatCapRefractDepth14.z; }
                    else if (matId == 3) { mcParams = _MatCapParams4; mcTint = _MatCapColor4.rgb; mcRefractParam = _MatCapRefract4; mcRefractDepth = _MatCapRefractDepth14.w; }
                    else if (matId == 4) { mcParams = _MatCapParams5; mcTint = _MatCapColor5.rgb; mcRefractParam = _MatCapRefract5; mcRefractDepth = _MatCapRefractDepth5; }
                    bool mcActive = mcParams.w > 0.5;
                #else
                    bool mcActive = true;
                #endif

                    if (mcActive)
                    {
                        // PS1119 refracted MatCap UV uses primary TEXCOORD0 even on backfaces
                        float2 mcUV = (mcRefractDepth > 0.0001)
                            ? (varying.uv02.xy * mcRefractParam.xy + mcRefractParam.zw + viewUV * saturate((float)auxRed) * mcRefractDepth)
                            : viewUV;

                        half4 mcSample = SAMPLE_TEXTURE2D(_MatCapTex, sampler_MatCapTex, mcUV);
                    #if defined(_ZZZ_NATIVE_MAPS)
                        if (matId == 1)      mcSample = SAMPLE_TEXTURE2D(_MatCapTex2, sampler_MatCapTex, mcUV);
                        else if (matId == 2) mcSample = SAMPLE_TEXTURE2D(_MatCapTex3, sampler_MatCapTex, mcUV);
                        else if (matId == 3) mcSample = SAMPLE_TEXTURE2D(_MatCapTex4, sampler_MatCapTex, mcUV);
                        else if (matId == 4) mcSample = SAMPLE_TEXTURE2D(_MatCapTex5, sampler_MatCapTex, mcUV);
                    #endif

                        half mcMask = 1.0h;
                        if (_UseMatCapMask > 0.5h)
                        {
                            mcMask = _UseEmission > 0.5h
                                ? saturate(auxBlue * 5.1h) * (auxBlue > 0.2h ? 0.0h : 1.0h)
                                : auxBlue;
                        }

                        half alphaW = saturate(mcSample.a * mcMask * (half)mcParams.y * _MatCapIntensity);
                        half cb = (half)mcParams.x;
                        half3 fullTint = mcTint * _MatCapColor.rgb;

                        if (mcParams.z > 1.5)
                        {
                            // Mode 2: Native PS1119 Overlay = sat(T * tint * (1 + cb) - 0.5 * cb)
                            half3 bl = saturate(mcSample.rgb * fullTint * (1.0h + cb) - 0.5h * cb);
                            bl = lerp(half3(0.5h, 0.5h, 0.5h), bl, alphaW);
                            half3 ovLow = 2.0h * albedo * bl;
                            half3 ovHigh = 1.0h - 2.0h * (1.0h - albedo) * (1.0h - bl);
                            albedo = lerp(ovLow, ovHigh, step(half3(0.5h, 0.5h, 0.5h), albedo));
                        }
                        else if (mcParams.z > 0.5)
                        {
                            // Mode 1: Additive highlight
                            if (cb > 0.0h)
                            {
                                half3 mcol = mcSample.rgb * fullTint * cb;
                                albedo = albedo + mcol * alphaW;
                            }
                        }
                        else
                        {
                            // Mode 0: Mix / Lerp (sheer silk stockings, gems, reflective coats)
                            half3 mcol = mcSample.rgb * fullTint * cb;
                            albedo = lerp(albedo, mcol, alphaW);
                        }
                    }
                }

                InputData input = (InputData)0;
                input.positionWS = varying.positionWS;
                input.normalWS = normalWS;
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(varying.positionWS);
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

                // Signed dot(N, L) + N.B shadow bias + threshold offset
                float ndl = dot(normalWS, mainLight.direction);
                float shadowSignal = ndl + shadowBias + (float)_ShadowOffset;
                float visibility = lerp(1.0, (float)(mainLight.distanceAttenuation * mainLight.shadowAttenuation), (float)_ReceiveShadowStrength);

                WWZZZShadowTintSet tints;
                tints.shallowColor = shallowCol;
                tints.shadowColor = shadowCol;
                tints.shallowTint = _PostShallowTint.rgb;
                tints.shallowFadeTint = _PostShallowTint.rgb;
                tints.shadowTint = _PostShadowTint.rgb;
                tints.shadowFadeTint = _PostShadowTint.rgb;
                // Only skin gets warm peachy SSS terminator; cloth/white fabric stays clean neutral
                tints.sssTint = lerp(half3(0.99h, 0.99h, 1.0h), _PostSssTint.rgb, skinFlag);
                tints.frontTint = _PostFrontTint.rgb;

                WWZZZShadowResult shadowRes = WWZZZEvaluateSevenBandShadow(
                    shadowSignal,
                    (float)_AlbedoSmoothness,
                    visibility,
                    (float)varying.color.a,
                    tints,
                    mainLight.color,
                    mainLight.distanceAttenuation,
                    _UseEntityInfoY > 0.5h);

                half3 diffuseBase = albedo * (1.0h - metallic * 0.55h);
                half3 color = diffuseBase * shadowRes.rampLight;
                color += WWZZZEvaluateAmbient(diffuseBase, input.bakedGI, _AmbientTint.rgb, _AmbientWeight, _AmbientInShadow);

                color += WWZZZEvaluateToonSpecular(
                    normalWS,
                    input.viewDirectionWS,
                    mainLight.direction,
                    mainLight.color,
                    albedo,
                    metallic,
                    smoothness,
                    specMask,
                    _SpecularIntensity,
                    _SpecularColor.rgb,
                    shadowRes.litFactor);

                color += WWZZZEvaluateAdditionalLights(
                    diffuseBase, input.positionWS, normalWS, input.viewDirectionWS,
                    smoothness, metallic, shadowMask, _SpecularIntensity);

                if (_FallbackFresnelRim > 0.001h)
                {
                    half fresnel = pow(1.0h - saturate(dot(normalWS, input.viewDirectionWS)), 4.0h);
                    half litRim = saturate(dot(normalWS, mainLight.direction) * 0.5h + 0.5h);
                    color += _RimColor.rgb * mainLight.color * (fresnel * litRim * _FallbackFresnelRim * _RimGain);
                }

                if (_UseEmission > 0.5h)
                {
                    half3 emitRGB;
                    half dummyLutW;
                    WWZZZEvaluateEmission(albedo, _EmissionColor.rgb, auxBlue, _UseMatCap > 0.5h, emitRGB, dummyLutW);
                    color += emitRGB;
                }

                outColor = half4(MixFog(color, input.fogCoord), 1.0h);
            #if defined(_WRITE_RENDERING_LAYERS)
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WWZZZOutlineVertex
            #pragma fragment WWZZZOutlineFragment
            #pragma shader_feature_local _ZZZ_NATIVE_MAPS
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "WWZZZOutlinePass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ZZZAuxData"
            Tags { "LightMode" = "ZZZAuxData" }
            Cull [_CullMode]
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WWZZZAuxVertex
            #pragma fragment WWZZZAuxFragment
            #pragma shader_feature_local _ZZZ_STANDARD_MAPS
            #pragma shader_feature_local _ZZZ_NATIVE_MAPS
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
            Cull [_CullMode]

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
            ZWrite On
            ColorMask R
            Cull [_CullMode]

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
            ZWrite On
            Cull [_CullMode]

            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            ENDHLSL
        }
    }

    CustomEditor "WWShader.Editor.WWZZZShaderGUI"
}
