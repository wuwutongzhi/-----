Shader "WWShader/Character_Poiyomi/Body"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.26

        // Poiyomi Core Lighting
        _MinLightBrightness ("Min Light Brightness", Range(0, 0.5)) = 0.08
        _LightBrightnessCap ("Light Brightness Cap", Range(0, 2)) = 1.05
        _IgnoreAmbientInShadow ("Ignore Ambient In Shadow", Range(0, 1)) = 0.75
        _ReceiveShadowStrength ("Receive Cast Shadows", Range(0, 1)) = 0.42

        // Multilayer Shadows
        _Shadow1Color ("1st Shadow Color", Color) = (0.87, 0.70, 0.69, 1)
        _Shadow1Border ("1st Shadow Border", Range(0, 1)) = 0.44
        _Shadow1Blur ("1st Shadow Blur", Range(0.005, 1)) = 0.18
        _Shadow2Color ("2nd Shadow Color", Color) = (0.75, 0.55, 0.58, 1)
        _Shadow2Border ("2nd Shadow Border", Range(0, 1)) = 0.16
        _Shadow2Blur ("2nd Shadow Blur", Range(0.005, 1)) = 0.18
        _ShadowBorderColor ("Terminator Border Color", Color) = (1.0, 0.52, 0.40, 1)
        _ShadowBorderRange ("Terminator Border Range", Range(0, 0.35)) = 0.06

        // Specular
        _SpecularStrength ("Specular Strength", Range(0, 2)) = 0.18

        // Rim Lighting
        _RimColor ("Rim Color & Strength", Color) = (1.0, 0.91, 0.86, 0.42)
        _RimBorder ("Rim Border", Range(0, 1)) = 0.54
        _RimBlur ("Rim Blur", Range(0.01, 1)) = 0.35
        _RimFresnelPower ("Rim Fresnel Power", Range(0.5, 12)) = 4.0
        _RimDirStrength ("Rim Light Direction Mask", Range(0, 1)) = 0.65
        _RimShadowMask ("Rim Hide In Shadow", Range(0, 1)) = 0.65
        _RimMainStrength ("Rim Base Color Mix", Range(0, 1)) = 0.25

        // Outline
        _OutlineWidth ("Outline Size", Range(0, 1)) = 0.09
        _OutlineColor ("Outline Color", Color) = (0.45, 0.28, 0.26, 1)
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

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _Shadow1Color;
            half4 _Shadow2Color;
            half4 _ShadowBorderColor;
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
            half _SpecularStrength;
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
            Name "BodyForward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex PoiBodyVertex
            #pragma fragment PoiBodyFragment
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
            #include "WWPoiyomiBodyForward.hlsl"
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
