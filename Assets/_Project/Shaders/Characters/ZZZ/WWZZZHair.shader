Shader "WWShader/Character_zzz/Hair"
{
    Properties
    {
        // Base Surface
        [MainTexture] _BaseMap ("Base Map (D / _MainTex)", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode ("Cull Mode", Float) = 2

        // Native / Strand Maps
        [Toggle(_ZZZ_NATIVE_MAPS)] _UseNativeMaps ("Use ZZZ Native Maps (N / M / A)", Float) = 0
        [NoScaleOffset] _LightTex ("ZZZ Light/Normal Map (N)", 2D) = "bump" {}
        [NoScaleOffset] _OtherDataTex ("ZZZ Material / Spec Map (M)", 2D) = "white" {}
        [NoScaleOffset] _OtherDataTex2 ("ZZZ Aux Transmittance (A)", 2D) = "white" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 1.0
        _ShadowBiasScale ("N.B Shadow Bias Scale", Range(0, 2)) = 1.0
        _MipBias ("Texture Mip Bias", Range(-2, 2)) = 0.0

        // ZZZ Hair 7-Band Shadow
        _AlbedoSmoothness ("Shadow Smoothness", Range(0.01, 0.6)) = 0.16
        _ShadowOffset ("Shadow Threshold Offset", Range(-1, 1)) = 0.04
        _ReceiveShadowStrength ("Receive Realtime Shadow", Range(0, 1)) = 0.35
        [ToggleUI] _UseEntityInfoY ("Use Entity Info Y Redistribution", Float) = 0
        _ShallowColor ("Shallow Shadow Color", Color) = (0.80, 0.76, 0.86, 1)
        _ShadowColor ("Deep Shadow Color", Color) = (0.58, 0.56, 0.70, 1)
        _PostFrontTint ("Front Band Tint", Color) = (1.0, 1.0, 1.0, 1)
        _PostSssTint ("Terminator / SSS Tint", Color) = (0.99, 0.98, 1.0, 1)
        _PostShallowTint ("Shallow Band Tint", Color) = (0.99, 0.99, 1.0, 1)
        _PostShadowTint ("Shadow Band Tint", Color) = (0.97, 0.97, 1.0, 1)
        _AmbientTint ("Custom Ambient Color", Color) = (0.26, 0.27, 0.34, 1)
        _AmbientWeight ("Custom Ambient Override", Range(0, 1)) = 0.0
        _AmbientInShadow ("Ambient Contribution", Range(0, 1)) = 0.32

        // Head-Sphere Angel Ring & Strand Anisotropy (native_head_sphere.py + Kobeni Strand)
        [ToggleUI] _StrandsAlongV ("Strands Along V (Off = U)", Float) = 1
        [NoScaleOffset] _StrandDirectionMap ("Strand Direction Override", 2D) = "black" {}
        [HDR] _HighlightColor ("Highlight Color", Color) = (0.92, 0.94, 1.0, 1)
        _HighlightStrength ("Angel Ring Strength", Range(0, 3)) = 0.52
        _HighlightWidth ("Angel Ring Width", Range(0.04, 0.6)) = 0.18
        _HighlightShift ("Angel Ring Shift", Range(-1, 1)) = 0.10
        _HighlightEdge ("Angel Ring Step Edge", Range(0.1, 0.95)) = 0.48
        _HighlightBlur ("Angel Ring Step Blur", Range(0.02, 0.5)) = 0.16
        _HeadSphereBlend ("Head-Sphere Normal Blend", Range(0, 1)) = 0.65
        _Smoothness ("Specular Smoothness", Range(0.05, 1)) = 0.45
        _SpecularIntensity ("Regular Specular", Range(0, 2)) = 0.22

        // Eye-Through-Hair Transmittance (native_face_layers.py)
        _HairEyeThroughStrength ("Eye-Through-Hair Strength", Range(0, 1)) = 0.55
        _HairEyeOcclusion ("Base Hair Opacity (Standard)", Range(0, 1)) = 0.35

        // Rim & LUT Pipeline
        [ToggleUI] _RimSurfaceEnable ("Enable Screen-Space Depth Rim", Float) = 1
        [HDR] _RimColor ("Rim Color", Color) = (0.95, 0.96, 1.0, 1)
        _RimGain ("Rim Intensity", Range(0, 3)) = 0.55
        _RimWidthScale ("Rim Width Scale", Range(0.1, 3)) = 1.0
        _FallbackFresnelRim ("Fallback Fresnel Rim", Range(0, 1)) = 0.12
        _CharacterLutWeight ("Character LUT Weight", Range(0, 1)) = 1.0

        // Outline (VS4 / PS12)
        _OutlineWidth ("Outline Width", Range(0, 3)) = 0.30
        _OutlineColor ("Outline Color", Color) = (0.36, 0.34, 0.44, 0.85)
        _OutlineLit ("Outline Receive Lighting", Range(0, 1)) = 0.85
        _OutlineDistanceScale ("Outline Distance Scale", Range(0, 1)) = 0.55
        _OutlineMaxDistance ("Outline Max Distance", Range(0.5, 10)) = 4.0
        _OutlineZOffset ("Outline Z Offset", Range(-2, 2)) = 0.35
        [ToggleUI] _OutlineUseBakedNormal ("Use Baked Smooth Normal (UV3)", Float) = 1
        _OutlineVertexColorWeight ("Vertex Color R/G Weight", Range(0, 1)) = 0.0

        // Driven by WWZZZCharacterRig
        [HideInInspector] _FaceForwardWS ("Head Forward WS", Vector) = (0, 0, 1, 0)
        [HideInInspector] _HeadSphereCenterWS ("Head Sphere Center WS", Vector) = (0, 1.45, 0, 0)
        [HideInInspector] _HeadSphereRadius ("Head Sphere Radius", Float) = 0.25
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #define WW_ZZZ_KIND_HAIR
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);            SAMPLER(sampler_BaseMap);
        TEXTURE2D(_LightTex);           SAMPLER(sampler_LightTex);
        TEXTURE2D(_OtherDataTex);       SAMPLER(sampler_OtherDataTex);
        TEXTURE2D(_OtherDataTex2);      SAMPLER(sampler_OtherDataTex2);
        TEXTURE2D(_StrandDirectionMap); SAMPLER(sampler_StrandDirectionMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _CullMode;
            half _BumpScale;
            half _ShadowBiasScale;
            half _MipBias;

            half _AlbedoSmoothness;
            half _ShadowOffset;
            half _ReceiveShadowStrength;
            half _UseEntityInfoY;
            half4 _ShallowColor;
            half4 _ShadowColor;
            half4 _PostFrontTint;
            half4 _PostSssTint;
            half4 _PostShallowTint;
            half4 _PostShadowTint;
            half4 _AmbientTint;
            half _AmbientWeight;
            half _AmbientInShadow;

            half _StrandsAlongV;
            half4 _HighlightColor;
            half _HighlightStrength;
            half _HighlightWidth;
            half _HighlightShift;
            half _HighlightEdge;
            half _HighlightBlur;
            half _HeadSphereBlend;
            half _Smoothness;
            half _SpecularIntensity;

            half _HairEyeThroughStrength;
            half _HairEyeOcclusion;

            half _RimSurfaceEnable;
            half4 _RimColor;
            half _RimGain;
            half _RimWidthScale;
            half _FallbackFresnelRim;
            half _CharacterLutWeight;

            half _OutlineWidth;
            half4 _OutlineColor;
            half _OutlineLit;
            half _OutlineDistanceScale;
            half _OutlineMaxDistance;
            half _OutlineZOffset;
            half _OutlineUseBakedNormal;
            half _OutlineVertexColorWeight;

            float4 _FaceForwardWS;
            float4 _HeadSphereCenterWS;
            float _HeadSphereRadius;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ZZZHairForward"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull [_CullMode]
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex HairVertex
            #pragma fragment HairFragment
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
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord : TEXCOORD7;
            #endif
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings HairVertex(Attributes input)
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
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                output.shadowCoord = GetShadowCoord(pos);
            #endif
                return output;
            }

            void HairFragment(
                Varyings varying,
                bool isFrontFace : SV_IsFrontFace,
                out half4 outColor : SV_Target0
            #if defined(_WRITE_RENDERING_LAYERS)
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varying);

                float2 uv = varying.uv;
                half3 albedo = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, uv, _MipBias).rgb * _BaseColor.rgb;

                float3 geomN = normalize(varying.normalWS);
                float3 geomT = SafeNormalize(varying.tangentWS.xyz - geomN * dot(geomN, varying.tangentWS.xyz));
                float3 geomB = cross(geomN, geomT) * varying.tangentWS.w;

                float3 normalWS = isFrontFace ? geomN : -geomN;
                float shadowBias = 0.0;
                half specMask = 1.0h;

            #if defined(_ZZZ_NATIVE_MAPS)
                half3 nTex = SAMPLE_TEXTURE2D_BIAS(_LightTex, sampler_LightTex, uv, _MipBias).rgb;
                float3 normalTS = WWZZZDecodeNormalAndBias(nTex, _BumpScale, !isFrontFace, shadowBias);
                normalWS = SafeNormalize(geomT * normalTS.x + geomB * normalTS.y + geomN * normalTS.z);
                shadowBias *= _ShadowBiasScale;

                half4 mTex = SAMPLE_TEXTURE2D_BIAS(_OtherDataTex, sampler_OtherDataTex, uv, _MipBias);
                specMask = mTex.b;
            #endif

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

                // ZZZ 7-band hair shadow
                float ndl = dot(normalWS, mainLight.direction);
                float shadowSignal = ndl + shadowBias + (float)_ShadowOffset;
                float visibility = lerp(1.0, (float)(mainLight.distanceAttenuation * mainLight.shadowAttenuation), (float)_ReceiveShadowStrength);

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
                    shadowSignal,
                    (float)_AlbedoSmoothness,
                    visibility,
                    (float)varying.color.a,
                    tints,
                    mainLight.color,
                    mainLight.distanceAttenuation,
                    _UseEntityInfoY > 0.5h);

                half3 color = albedo * shadowRes.rampLight;
                color += WWZZZEvaluateAmbient(albedo, input.bakedGI, _AmbientTint.rgb, _AmbientWeight, _AmbientInShadow);

                // Head-sphere shape highlight normal (native_head_sphere.py) + Kajiya-Kay strand ring
                float3 shapeN;
                float shapeMask;
                WWZZZEvaluateHeadSphere(
                    varying.positionWS,
                    normalWS,
                    mainLight.direction,
                    _HeadSphereCenterWS.xyz,
                    _HeadSphereRadius,
                    shapeN,
                    shapeMask);
                float3 ringNormal = SafeNormalize(lerp(normalWS, SafeNormalize(shapeN), (float)_HeadSphereBlend));

                float3 strand = lerp(geomT, geomB, _StrandsAlongV);
                half paintedAxis = SAMPLE_TEXTURE2D(_StrandDirectionMap, sampler_StrandDirectionMap, uv).r;
                if (paintedAxis > 0.25h)
                    strand = paintedAxis > 0.75h ? -geomT : geomT;
                float3 strandDir = SafeNormalize(strand);

                float3 halfDir = SafeNormalize(mainLight.direction + input.viewDirectionWS);
                float3 shiftedStrand = SafeNormalize(strandDir + ringNormal * (float)_HighlightShift);
                float align = dot(shiftedStrand, halfDir);
                float scaled = align / max((float)_HighlightWidth, 0.02);
                half rawBand = (half)exp2(-scaled * scaled);
                half halfBlur = max(_HighlightBlur * 0.5h, 0.01h);
                half angelBand = smoothstep(_HighlightEdge - halfBlur, _HighlightEdge + halfBlur, rawBand);

                half3 hairSpecTint = lerp(_HighlightColor.rgb, _HighlightColor.rgb * max(albedo * 1.8h, half3(0.35h, 0.35h, 0.35h)), 0.35h);
                color += hairSpecTint * mainLight.color * (angelBand * (half)shapeMask * _HighlightStrength * specMask * lerp(0.25h, 1.0h, shadowRes.litFactor));

                // Regular hair specular
                color += WWZZZEvaluateToonSpecular(
                    ringNormal,
                    input.viewDirectionWS,
                    mainLight.direction,
                    mainLight.color,
                    albedo,
                    0.0h,
                    _Smoothness,
                    specMask,
                    _SpecularIntensity,
                    _HighlightColor.rgb,
                    shadowRes.litFactor);

                color += WWZZZEvaluateAdditionalLights(
                    albedo, input.positionWS, normalWS, input.viewDirectionWS,
                    _Smoothness, 0.0h, shadowMask, _SpecularIntensity);

                if (_FallbackFresnelRim > 0.001h)
                {
                    half fresnel = pow(1.0h - saturate(dot(normalWS, input.viewDirectionWS)), 4.0h);
                    color += _RimColor.rgb * mainLight.color * (fresnel * (half)shapeMask * _FallbackFresnelRim * _RimGain);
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
