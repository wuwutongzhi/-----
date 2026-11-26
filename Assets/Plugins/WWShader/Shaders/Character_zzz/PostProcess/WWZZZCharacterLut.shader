Shader "Hidden/WWShader/Character_zzz/CharacterLut"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "ZZZCharacterLut"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "../WWZZZCommon.hlsl"

            TEXTURE2D_X(_ZZZAuxRimLutTex);
            TEXTURE2D_X(_ZZZAuxMasksTex);
            float _ZZZLutCharacterOnly;

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;

                half4 src = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                half4 rimLut = SAMPLE_TEXTURE2D_X(_ZZZAuxRimLutTex, sampler_LinearClamp, uv);
                half4 masks = SAMPLE_TEXTURE2D_X(_ZZZAuxMasksTex, sampler_LinearClamp, uv);

                float charMask = lerp(1.0, (float)masks.a, saturate(_ZZZLutCharacterOnly));
                float weight = saturate((float)rimLut.a * charMask * _ZZZCharacterLutIntensity);

                if (weight <= 1e-4)
                    return src;

                float3 graded = WWZZZApplyCharacterLUT3D(max(src.rgb, 0.0), _ZZZCharacterLutExposure, _ZZZCharacterLutSize);
                return half4(lerp(src.rgb, (half3)graded, (half)weight), src.a);
            }
            ENDHLSL
        }
    }
}
