Shader "WWShader/Character_Poiyomi/Hair"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.35

        // Poiyomi Core Lighting
        _MinLightBrightness ("Min Light Brightness", Range(0, 0.5)) = 0.08
        _LightBrightnessCap ("Light Brightness Cap", Range(0, 2)) = 1.12
        _IgnoreAmbientInShadow ("Ignore Ambient In Shadow", Range(0, 1)) = 0.75
        _ReceiveShadowStrength ("Receive Cast Shadows", Range(0, 1)) = 0.45

        // Multilayer Shadows
        _Shadow1Color ("1st Shadow Color", Color) = (0.70, 0.57, 0.65, 1)
        _Shadow1Border ("1st Shadow Border", Range(0, 1)) = 0.44
        _Shadow1Blur ("1st Shadow Blur", Range(0.005, 1)) = 0.12
        _Shadow2Color ("2nd Shadow Color", Color) = (0.48, 0.37, 0.48, 1)
        _Shadow2Border ("2nd Shadow Border", Range(0, 1)) = 0.16
        _Shadow2Blur ("2nd Shadow Blur", Range(0.005, 1)) = 0.14
        _ShadowBorderColor ("Terminator Border Color", Color) = (0.78, 0.38, 0.40, 1)
        _ShadowBorderRange ("Terminator Border Range", Range(0, 0.35)) = 0.06

        // Anisotropic Hair Highlight (Angel Ring)
        [ToggleUI] _StrandsAlongV ("Strands Along V (Off = U)", Float) = 1
        [NoScaleOffset] _StrandDirectionMap ("Strand Direction Map", 2D) = "black" {}
        _AnisoNoiseMap ("Highlight Jitter Map", 2D) = "gray" {}
        _AnisoNoiseStrength ("Jitter Offset Strength", Range(0, 0.6)) = 0.22
        _HighlightColor ("Primary Highlight Color", Color) = (1.0, 0.80, 0.74, 1)
        _HighlightStrength ("Primary Strength", Range(0, 2)) = 0.26
        _HighlightWidth ("Primary Width", Range(0.02, 0.65)) = 0.11
        _HighlightShift ("Primary Shift", Range(-0.6, 0.6)) = 0.06
        _HighlightEdge ("Stylized Edge", Range(0.05, 0.95)) = 0.58
        _HighlightBlur ("Stylized Blur", Range(0.02, 1)) = 0.30
        _Highlight2Color ("Secondary Highlight Color", Color) = (0.90, 0.68, 0.72, 1)
        _Highlight2Strength ("Secondary Strength", Range(0, 2)) = 0.10
        _Highlight2Width ("Secondary Width", Range(0.02, 0.65)) = 0.15
        _Highlight2Shift ("Secondary Shift", Range(-0.6, 0.6)) = -0.22
        _AnisoHideInShadow ("Hide Highlight In Shadow", Range(0, 1)) = 0.75

        // Rim Lighting
        _RimColor ("Rim Color & Strength", Color) = (1.0, 0.82, 0.78, 0.32)
        _RimBorder ("Rim Border", Range(0, 1)) = 0.48
        _RimBlur ("Rim Blur", Range(0.01, 1)) = 0.30
        _RimFresnelPower ("Rim Fresnel Power", Range(0.5, 12)) = 3.4
        _RimDirStrength ("Rim Light Direction Mask", Range(0, 1)) = 0.70
        _RimShadowMask ("Rim Hide In Shadow", Range(0, 1)) = 0.60
        _RimMainStrength ("Rim Base Color Mix", Range(0, 1)) = 0.25

        // Outline
        _OutlineWidth ("Outline Size", Range(0, 1)) = 0.11
        _OutlineColor ("Outline Color", Color) = (0.20, 0.13, 0.15, 1)
        _OutlineTintMix ("Outline Base Color Mix", Range(0, 1)) = 0.55
        _OutlineLit ("Outline Receive Lighting", Range(0, 1)) = 0.85
        _OutlineDistanceScale ("Outline Distance Scale", Range(0, 1)) = 0.45
        _OutlineMaxDistance ("Outline Max Distance", Range(0.5, 10)) = 4.0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Back
        ZWrite On

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_StrandDirectionMap);
        SAMPLER(sampler_StrandDirectionMap);
        TEXTURE2D(_AnisoNoiseMap);
        SAMPLER(sampler_AnisoNoiseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _AnisoNoiseMap_ST;
            half4 _BaseColor;
            half4 _Shadow1Color;
            half4 _Shadow2Color;
            half4 _ShadowBorderColor;
            half4 _HighlightColor;
            half4 _Highlight2Color;
            half4 _RimColor;
            half4 _OutlineColor;
            half _Smoothness;
            half _MinLightBrightness;
            half _LightBrightnessCap;
            half _IgnoreAmbientInShadow;
            half _ReceiveShadowStrength;
            half _Shadow1Border;
            half _Shadow1Blur;
            half _Shadow2Border;
            half _Shadow2Blur;
            half _ShadowBorderRange;
            half _StrandsAlongV;
            half _AnisoNoiseStrength;
            half _HighlightStrength;
            half _HighlightWidth;
            half _HighlightShift;
            half _HighlightEdge;
            half _HighlightBlur;
            half _Highlight2Strength;
            half _Highlight2Width;
            half _Highlight2Shift;
            half _AnisoHideInShadow;
            half _RimBorder;
            half _RimBlur;
            half _RimFresnelPower;
            half _RimDirStrength;
            half _RimShadowMask;
            half _RimMainStrength;
            half _OutlineWidth;
            half _OutlineTintMix;
            half _OutlineLit;
            half _OutlineDistanceScale;
            half _OutlineMaxDistance;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "HairForward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex PoiHairVertex
            #pragma fragment PoiHairFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "WWPoiyomiHairForward.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite On
            Cull Front

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex WWPoiOutlineVertex
            #pragma fragment WWPoiOutlineFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "WWPoiyomiOutlinePass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZTest LEqual
            ColorMask 0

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
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormalsOnly" }

            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            ENDHLSL
        }
    }

    CustomEditor "WWShader.Editor.WWCharacterShaderGUI"
}
