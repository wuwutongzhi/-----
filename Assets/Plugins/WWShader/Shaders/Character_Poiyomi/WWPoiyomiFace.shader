Shader "WWShader/Character_Poiyomi/Face"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.22

        // Poiyomi Core Lighting
        _MinLightBrightness ("Min Light Brightness", Range(0, 0.5)) = 0.08
        _LightBrightnessCap ("Light Brightness Cap", Range(0, 2)) = 1.02
        _IgnoreAmbientInShadow ("Ignore Ambient In Shadow", Range(0, 1)) = 0.78
        _ReceiveShadowStrength ("Receive Cast Shadows", Range(0, 1)) = 0.18

        // Multilayer Shadows
        _Shadow1Color ("1st Shadow Color", Color) = (0.90, 0.75, 0.74, 1)
        _Shadow1Border ("1st Shadow Border", Range(0, 1)) = 0.38
        _Shadow1Blur ("1st Shadow Blur", Range(0.005, 1)) = 0.26
        _Shadow2Color ("2nd Shadow Color", Color) = (0.82, 0.63, 0.65, 1)
        _Shadow2Border ("2nd Shadow Border", Range(0, 1)) = 0.12
        _Shadow2Blur ("2nd Shadow Blur", Range(0.005, 1)) = 0.22
        _ShadowBorderColor ("Terminator Border Color", Color) = (1.0, 0.58, 0.46, 1)
        _ShadowBorderRange ("Terminator Border Range", Range(0, 0.35)) = 0.05

        // Optional Face SDF (compatible with WWFaceOrientation and Clamp textures)
        [NoScaleOffset] _FaceSDF ("Face Shadow Map", 2D) = "gray" {}
        _FaceSDFStrength ("SDF Strength", Range(0, 1)) = 0.0
        _FaceSDFSoftness ("Shadow Edge Softness", Range(0.005, 0.25)) = 0.10
        [ToggleUI] _FaceFlipSDF ("Reverse SDF Sides", Float) = 0

        // Rim Lighting
        _RimColor ("Rim Color & Strength", Color) = (1.0, 0.92, 0.88, 0.38)
        _RimBorder ("Rim Border", Range(0, 1)) = 0.56
        _RimBlur ("Rim Blur", Range(0.01, 1)) = 0.35
        _RimFresnelPower ("Rim Fresnel Power", Range(0.5, 12)) = 4.5
        _RimDirStrength ("Rim Light Direction Mask", Range(0, 1)) = 0.70
        _RimShadowMask ("Rim Hide In Shadow", Range(0, 1)) = 0.65
        _RimMainStrength ("Rim Base Color Mix", Range(0, 1)) = 0.20

        // Outline
        _OutlineWidth ("Outline Size", Range(0, 1)) = 0.07
        _OutlineColor ("Outline Color", Color) = (0.45, 0.28, 0.26, 1)
        _OutlineTintMix ("Outline Base Color Mix", Range(0, 1)) = 0.55
        _OutlineLit ("Outline Receive Lighting", Range(0, 1)) = 0.85
        _OutlineDistanceScale ("Outline Distance Scale", Range(0, 1)) = 0.45
        _OutlineMaxDistance ("Outline Max Distance", Range(0.5, 10)) = 4.0

        [HideInInspector] _FaceForwardWS ("Head Forward", Vector) = (0, 0, 0, 0)
        [HideInInspector] _FaceUpWS ("Head Up", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_FaceSDF);
        SAMPLER(sampler_FaceSDF);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _Shadow1Color;
            half4 _Shadow2Color;
            half4 _ShadowBorderColor;
            half4 _RimColor;
            half4 _OutlineColor;
            float4 _FaceForwardWS;
            float4 _FaceUpWS;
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
            half _FaceSDFStrength;
            half _FaceSDFSoftness;
            half _FaceFlipSDF;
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
            Name "FaceForward"
            Tags { "LightMode" = "UniversalForwardOnly" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex PoiFaceVertex
            #pragma fragment PoiFaceFragment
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
            #include "WWPoiyomiFaceForward.hlsl"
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
            ZWrite On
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
            Tags { "LightMode" = "DepthNormalsOnly" }
            ZWrite On
            Cull Back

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
