Shader "Hidden/WWShader/Character_zzz/NapBloom"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        float4 _ZZZBloomParams;   // x = threshold, y = prefilterGain, z = intensity, w = unused
        float4 _ZZZBloomTexel;    // xy = sample step delta, zw = axis direction
        float4 _ZZZBloomWeights;  // 4-level compose weights

        TEXTURE2D_X(_ZZZBloomBaseTex);
        TEXTURE2D_X(_ZZZBloomL1Tex);
        TEXTURE2D_X(_ZZZBloomL2Tex);
        TEXTURE2D_X(_ZZZBloomL3Tex);
        TEXTURE2D_X(_ZZZBloomGlowTex);
        ENDHLSL

        // Pass 0: 4-tap downsample + threshold prefilter (native_bloom.py / preview_bloom.py)
        Pass
        {
            Name "NapBloomPrefilter"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragPrefilter

            half4 FragPrefilter(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 d = _ZZZBloomTexel.xy;

                float3 q = (
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + d).rgb +
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - d).rgb +
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(d.x, -d.y)).rgb +
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(-d.x, d.y)).rgb
                ) * 0.25;

                float3 bright = max(q - _ZZZBloomParams.xxx, 0.0) * _ZZZBloomParams.y;
                return half4((half3)bright, 1.0h);
            }
            ENDHLSL
        }

        // Pass 1: 4-tap downsample without threshold (for mip chain)
        Pass
        {
            Name "NapBloomDownsample"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragDown

            half4 FragDown(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 d = _ZZZBloomTexel.xy;

                float3 q = (
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + d).rgb +
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - d).rgb +
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(d.x, -d.y)).rgb +
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(-d.x, d.y)).rgb
                ) * 0.25;

                return half4((half3)max(q, 0.0), 1.0h);
            }
            ENDHLSL
        }

        // Pass 2: Native 6-tap Gaussian kernel (native_bloom.py KERNELS['6'])
        Pass
        {
            Name "NapBloomBlur6"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragBlur6

            half4 FragBlur6(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 axis = _ZZZBloomTexel.zw;
                float3 acc = 0.0;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis * -4.09528494)).rgb * 0.00570466183;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis * -2.22262812)).rgb * 0.133484393;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis * -0.43780300)).rgb * 0.501891971;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis *  1.32076705)).rgb * 0.323496908;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis *  3.14797401)).rgb * 0.03487847;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis *  5.00000000)).rgb * 0.000543567527;
                return half4((half3)acc, 1.0h);
            }
            ENDHLSL
        }

        // Pass 3: Native 9-tap Gaussian kernel (native_bloom.py KERNELS['9'])
        Pass
        {
            Name "NapBloomBlur9"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragBlur9

            half4 FragBlur9(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 axis = _ZZZBloomTexel.zw;
                float3 acc = 0.0;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis * -7.15882015)).rgb * 0.000964867824;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis * -5.22749805)).rgb * 0.0151298102;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis * -3.31476212)).rgb * 0.100958303;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis * -1.41741204)).rgb * 0.288899988;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis *  0.47224459)).rgb * 0.356403589;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis *  2.36454797)).rgb * 0.189770803;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis *  4.26889801)).rgb * 0.0434656292;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis *  6.19080782)).rgb * 0.00425362587;
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis *  8.00000000)).rgb * 0.000153239904;
                return half4((half3)acc, 1.0h);
            }
            ENDHLSL
        }

        // Pass 4: Native 16-tap Gaussian kernel (native_bloom.py KERNELS['16'])
        Pass
        {
            Name "NapBloomBlur16"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragBlur16

            half4 FragBlur16(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 axis = _ZZZBloomTexel.zw;
                static const float offsets[16] = {
                    -14.26509, -12.2933798, -10.3233604, -8.35486317, -6.38767719, -4.42154217, -2.45616198, -0.491210788,
                     1.47365403, 3.43877792, 5.40449619, 7.37112093, 9.33893299, 11.3081703, 13.2790203, 15.0
                };
                static const float weights[16] = {
                    0.000146320002, 0.000947096676, 0.00464627193, 0.0172795802, 0.0487266295, 0.104202203, 0.169012904, 0.207937002,
                    0.194056496, 0.137373805, 0.0737620592, 0.0300378799, 0.00927573629, 0.00217165402, 0.000385392312, 3.87885193e-05
                };
                float3 acc = 0.0;
                [unroll]
                for (int i = 0; i < 16; i++)
                    acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis * offsets[i])).rgb * weights[i];
                return half4((half3)acc, 1.0h);
            }
            ENDHLSL
        }

        // Pass 5: Compose 4 Bloom levels
        Pass
        {
            Name "NapBloomCompose"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragCompose

            half4 FragCompose(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float3 b =
                    SAMPLE_TEXTURE2D_X(_ZZZBloomBaseTex, sampler_LinearClamp, uv).rgb * _ZZZBloomWeights.x +
                    SAMPLE_TEXTURE2D_X(_ZZZBloomL1Tex, sampler_LinearClamp, uv).rgb   * _ZZZBloomWeights.y +
                    SAMPLE_TEXTURE2D_X(_ZZZBloomL2Tex, sampler_LinearClamp, uv).rgb   * _ZZZBloomWeights.z +
                    SAMPLE_TEXTURE2D_X(_ZZZBloomL3Tex, sampler_LinearClamp, uv).rgb   * _ZZZBloomWeights.w;
                return half4((half3)max(b, 0.0), 1.0h);
            }
            ENDHLSL
        }

        // Pass 6: Final nonlinear NAP Bloom add (native_bloom.py line 198 / preview_bloom.py line 75)
        Pass
        {
            Name "NapBloomFinal"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragFinal

            half4 FragFinal(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 s = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                float3 b = max(SAMPLE_TEXTURE2D_X(_ZZZBloomGlowTex, sampler_LinearClamp, uv).rgb, 0.0);

                float3 curved = 1.49380159 * pow(abs(b), 0.333333343) - 0.699999988;
                float3 mapped = float3(
                    b.r < 0.300000012 ? b.r : curved.r,
                    b.g < 0.300000012 ? b.g : curved.g,
                    b.b < 0.300000012 ? b.b : curved.b
                );
                float3 add = max(mapped, 0.0) * _ZZZBloomParams.z;
                return half4((half3)((float3)s.rgb + add), s.a);
            }
            ENDHLSL
        }

        // Pass 7: Native 20-tap Gaussian kernel (native_bloom.py KERNELS['20'])
        Pass
        {
            Name "NapBloomBlur20"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragBlur20

            half4 FragBlur20(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 axis = _ZZZBloomTexel.zw;
                static const float offsets[20] = {
                    -18.3031006, -16.3224392, -14.3424101, -12.3629599, -10.3840103,
                     -8.40551472, -6.42738485, -4.44954205, -2.47190189, -0.494374692,
                      1.48312998,  3.46070194,  5.43843317,  7.41640902,  9.3947134,
                     11.3734198,  13.3526201,  15.3323498,  17.3126907,  19.0
                };
                static const float weights[20] = {
                    8.28053671e-05, 0.00039338661, 0.00156375498, 0.00520150177, 0.0144784302,
                    0.0337260291,   0.0657470524,  0.107267298,   0.146469697,   0.167387903,
                    0.160102695,    0.128165394,   0.0858689398,  0.0481489189,  0.0225949194,
                    0.0088734962,   0.00291622407, 0.000801990274, 0.000184551303, 2.50982393e-05
                };
                float3 acc = 0.0;
                [unroll]
                for (int i = 0; i < 20; i++)
                    acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + axis * offsets[i])).rgb * weights[i];
                return half4((half3)acc, 1.0h);
            }
            ENDHLSL
        }
    }
}
