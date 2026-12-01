Shader "Hidden/WWShader/Character_zzz/FeatureComposite"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "ZZZFeatureComposite"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X(_ZZZFeatureColorTex);
            TEXTURE2D_X(_ZZZAuxMasksTex);
            float _ZZZFeatureIntensity;

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;

                half4 sceneCol = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                half4 featureCol = SAMPLE_TEXTURE2D_X(_ZZZFeatureColorTex, sampler_LinearClamp, uv);
                half4 masks = SAMPLE_TEXTURE2D_X(_ZZZAuxMasksTex, sampler_LinearClamp, uv);

                // feature_layers.py resolve: H * (1 - T * A) + T * F
                half t = saturate(masks.b * (half)_ZZZFeatureIntensity);
                half a = saturate(featureCol.a);
                half3 rgb = sceneCol.rgb * (1.0h - t * a) + featureCol.rgb * t;
                return half4(rgb, sceneCol.a);
            }
            ENDHLSL
        }

        // Pass 1: Debug visualization for LookDev / inspection
        Pass
        {
            Name "ZZZDebugView"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragDebug
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X(_ZZZAuxRimLutTex);
            TEXTURE2D_X(_ZZZAuxRimGeoTex);
            TEXTURE2D_X(_ZZZAuxMasksTex);
            TEXTURE2D_X(_ZZZHairShadowMaskTex);
            int _ZZZDebugMode; // 1=EncodedRim, 2=LutWeight, 3=HairTransmittance, 4=HairShadowMask, 5=CharMask&Skin

            half4 FragDebug(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;

                half4 rimLut = SAMPLE_TEXTURE2D_X(_ZZZAuxRimLutTex, sampler_LinearClamp, uv);
                half4 masks = SAMPLE_TEXTURE2D_X(_ZZZAuxMasksTex, sampler_LinearClamp, uv);
                half hairShadow = SAMPLE_TEXTURE2D_X(_ZZZHairShadowMaskTex, sampler_LinearClamp, uv).r;

                if (_ZZZDebugMode == 1) return half4(rimLut.rgb * rimLut.rgb * 8.0h, 1.0h);
                if (_ZZZDebugMode == 2) return half4(rimLut.aaa * masks.a, 1.0h);
                if (_ZZZDebugMode == 3) return half4(masks.bbb, 1.0h);
                if (_ZZZDebugMode == 4) return half4(hairShadow.xxx, 1.0h);
                if (_ZZZDebugMode == 5) return half4(masks.r, masks.g, masks.a, 1.0h);
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
            }
            ENDHLSL
        }
    }
}
