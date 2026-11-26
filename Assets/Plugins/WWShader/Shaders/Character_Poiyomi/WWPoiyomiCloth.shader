Shader "WWShader/Character_Poiyomi/Cloth"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)

        // Surface Maps (matches Character_Base/Cloth)
        [Toggle(_NORMALMAP)] _UseNormalMap ("Use Normal Map", Float) = 0
        [NoScaleOffset] [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Map Strength", Range(0, 3)) = 1.3
        [Toggle(_METALLICSPECGLOSSMAP)] _UsePackedMap ("Use Metallic Smoothness Map", Float) = 0
        [NoScaleOffset] _MetallicGlossMap ("Metallic (R) and Smoothness (A)", 2D) = "black" {}
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.55

        // Poiyomi Core Lighting
        _MinLightBrightness ("Min Light Brightness", Range(0, 0.5)) = 0.08
        _LightBrightnessCap ("Light Brightness Cap", Range(0, 2)) = 1.15
        _IgnoreAmbientInShadow ("Ignore Ambient In Shadow", Range(0, 1)) = 0.72
        _ReceiveShadowStrength ("Receive Cast Shadows", Range(0, 1)) = 0.55

        // Multilayer Shadows
        _Shadow1Color ("1st Shadow Color", Color) = (0.52, 0.54, 0.64, 1)
        _Shadow1Border ("1st Shadow Border", Range(0, 1)) = 0.50
        _Shadow1Blur ("1st Shadow Blur", Range(0.005, 1)) = 0.14
        _Shadow2Color ("2nd Shadow Color", Color) = (0.34, 0.36, 0.46, 1)
        _Shadow2Border ("2nd Shadow Border", Range(0, 1)) = 0.20
        _Shadow2Blur ("2nd Shadow Blur", Range(0.005, 1)) = 0.15
        _ShadowBorderColor ("Terminator Border Color", Color) = (0.36, 0.42, 0.56, 1)
        _ShadowBorderRange ("Terminator Border Range", Range(0, 0.35)) = 0.045

        // Specular & Reflections
        _SpecularStrength ("Specular Strength", Range(0, 3)) = 0.95
        _ReflectionStrength ("Environment Reflection", Range(0, 1)) = 0.28

        // Fabric Sheen
        _SheenStrength ("Sheen Strength", Range(0, 1)) = 0.28
        _SheenColor ("Sheen Color", Color) = (0.72, 0.78, 0.86, 1)
        _SheenRoughness ("Sheen Roughness", Range(0.10, 1)) = 0.68

        // Rim Lighting
        _RimColor ("Rim Color & Strength", Color) = (0.76, 0.84, 0.96, 0.52)
        _RimBorder ("Rim Border", Range(0, 1)) = 0.46
        _RimBlur ("Rim Blur", Range(0.01, 1)) = 0.36
        _RimFresnelPower ("Rim Fresnel Power", Range(0.5, 12)) = 3.2
        _RimDirStrength ("Rim Light Direction Mask", Range(0, 1)) = 0.65
        _RimShadowMask ("Rim Hide In Shadow", Range(0, 1)) = 0.65
        _RimMainStrength ("Rim Base Color Mix", Range(0, 1)) = 0.25

        // Outline
        _OutlineWidth ("Outline Size", Range(0, 1)) = 0.12
        _OutlineColor ("Outline Color", Color) = (0.08, 0.09, 0.12, 1)
        _OutlineTintMix ("Outline Base Color Mix", Range(0, 1)) = 0.45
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
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"

        TEXTURE2D(_MetallicGlossMap);
        SAMPLER(sampler_MetallicGlossMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _Shadow1Color;
            half4 _Shadow2Color;
            half4 _ShadowBorderColor;
            half4 _SheenColor;
            half4 _RimColor;
            half4 _OutlineColor;
            half _BumpScale;
            half _Metallic;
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
            half _ReflectionStrength;
            half _SheenStrength;
            half _SheenRoughness;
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
            Name "ClothForward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LitPassVertex
            #pragma fragment LitPassFragment
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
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
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "WWPoiyomiClothForward.hlsl"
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
            #pragma multi_compile_instancing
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
            #pragma multi_compile_instancing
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
            #pragma multi_compile_instancing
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
            #pragma shader_feature_local _NORMALMAP
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            ENDHLSL
        }
    }

    CustomEditor "WWShader.Editor.WWCharacterShaderGUI"
}
