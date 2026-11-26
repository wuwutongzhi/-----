Shader "WWShader/Character_Poiyomi/Eye"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.88

        // Poiyomi Core Lighting (gentle bright anime eye lighting)
        _MinLightBrightness ("Min Light Brightness", Range(0, 0.5)) = 0.12
        _LightBrightnessCap ("Light Brightness Cap", Range(0, 2)) = 1.05
        _IgnoreAmbientInShadow ("Ignore Ambient In Shadow", Range(0, 1)) = 0.80
        _ReceiveShadowStrength ("Receive Cast Shadows", Range(0, 1)) = 0.12

        // Multilayer Shadows (subtle to keep iris luminous)
        _Shadow1Color ("1st Shadow Color", Color) = (0.91, 0.88, 0.94, 1)
        _Shadow1Border ("1st Shadow Border", Range(0, 1)) = 0.22
        _Shadow1Blur ("1st Shadow Blur", Range(0.005, 1)) = 0.30
        _Shadow2Color ("2nd Shadow Color", Color) = (0.84, 0.80, 0.88, 1)
        _Shadow2Border ("2nd Shadow Border", Range(0, 1)) = 0.06
        _Shadow2Blur ("2nd Shadow Blur", Range(0.005, 1)) = 0.25

        // Cornea Highlight
        [NoScaleOffset] _CorneaMask ("Cornea Mask", 2D) = "white" {}
        _CorneaHighlightColor ("Highlight Color", Color) = (0.98, 0.99, 1.0, 1)
        _CorneaHighlightStrength ("Highlight Strength", Range(0, 2)) = 0.45
        _CorneaHighlightSize ("Highlight Size", Range(0.02, 0.35)) = 0.12
        _CorneaCurvature ("Cornea Curvature", Range(0, 4)) = 0.0
        _CorneaCenterUV ("Cornea Center (UV)", Vector) = (0.5, 0.5, 0, 0)

        // Glossy Cornea PBR Reflections
        _SpecularStrength ("Specular Strength", Range(0, 3)) = 1.25
        _ReflectionStrength ("Environment Reflection", Range(0, 1)) = 0.30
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
        TEXTURE2D(_CorneaMask);
        SAMPLER(sampler_CorneaMask);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _CorneaCenterUV;
            half4 _BaseColor;
            half4 _Shadow1Color;
            half4 _Shadow2Color;
            half4 _CorneaHighlightColor;
            half _Smoothness;
            half _MinLightBrightness;
            half _LightBrightnessCap;
            half _IgnoreAmbientInShadow;
            half _ReceiveShadowStrength;
            half _Shadow1Border;
            half _Shadow1Blur;
            half _Shadow2Border;
            half _Shadow2Blur;
            half _CorneaHighlightStrength;
            half _CorneaHighlightSize;
            half _CorneaCurvature;
            half _SpecularStrength;
            half _ReflectionStrength;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "EyeForward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex PoiEyeVertex
            #pragma fragment PoiEyeFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "WWPoiyomiEyeForward.hlsl"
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
