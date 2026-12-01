Shader "Hidden/WWShader/Character_zzz/ScreenSpaceRim"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "ZZZScreenSpaceRim"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D_X(_ZZZAuxRimLutTex);
            TEXTURE2D_X(_ZZZAuxRimGeoTex);
            TEXTURE2D_X(_ZZZAuxMasksTex);

            float _ZZZRimWidth;
            float _ZZZRimIntensity;
            float _ZZZProjectionM11;

            float Smooth01(float x)
            {
                float t = saturate(x);
                return t * t * (3.0 - 2.0 * t);
            }

            float SampleEyeDepth(float2 uv)
            {
                float raw = SampleSceneDepth(saturate(uv));
                float eyeZ = LinearEyeDepth(raw, _ZBufferParams);
                // Far/sky fallback matching native_resolve.py (raw_z < 1e-6 -> 1e6)
                return (eyeZ < 1e-5 || eyeZ > 5000.0) ? 1e6 : eyeZ;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;

                half4 src = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                half4 masks = SAMPLE_TEXTURE2D_X(_ZZZAuxMasksTex, sampler_LinearClamp, uv);

                float rimSurface = masks.g * masks.a;
                if (rimSurface <= 0.01 || _ZZZRimIntensity <= 1e-4)
                    return src;

                half4 rimLut = SAMPLE_TEXTURE2D_X(_ZZZAuxRimLutTex, sampler_LinearClamp, uv);
                half4 rimGeo = SAMPLE_TEXTURE2D_X(_ZZZAuxRimGeoTex, sampler_LinearClamp, uv);

                float2 screenSize = _ScreenParams.xy;
                float2 texelSize = 1.0 / max(screenSize, float2(1.0, 1.0));
                float w = screenSize.x;
                float h = screenSize.y;

                float z = SampleEyeDepth(uv);
                float rimWidth = max(_ZZZRimWidth * rimGeo.w, 0.1);
                float skinFlag = masks.r;
                float ndv = saturate((float)rimGeo.z);

                // Skin 32-tap diagonal depth resolve (native_resolve.py lines 63-70)
                float depthBias = 0.02 + 0.0125 * z;
                float skinMask = 0.0;
                if (skinFlag > 0.01)
                {
                    float skinSum = 0.0;
                    [unroll]
                    for (int i = 1; i <= 8; i++)
                    {
                        float stepPx = (float)i * rimWidth;
                        float weight = (float)(9 - i);
                        float d0 = SampleEyeDepth(uv + float2( stepPx,  stepPx) * texelSize);
                        float d1 = SampleEyeDepth(uv + float2(-stepPx, -stepPx) * texelSize);
                        float d2 = SampleEyeDepth(uv + float2( stepPx, -stepPx) * texelSize);
                        float d3 = SampleEyeDepth(uv + float2(-stepPx,  stepPx) * texelSize);

                        skinSum += weight * (
                            Smooth01(100.0 * ((d0 - z) - depthBias)) +
                            Smooth01(100.0 * ((d1 - z) - depthBias)) +
                            Smooth01(100.0 * ((d2 - z) - depthBias)) +
                            Smooth01(100.0 * ((d3 - z) - depthBias)));
                    }
                    skinMask = min(1.0, skinSum * (1.0 / 36.0));
                }

                // Screen border attenuation (native_resolve.py lines 71-73)
                float borderX = Smooth01((1.0 - abs(2.0 * uv.x - 1.0)) / max(0.03 * (h / w), 1e-4));
                float borderY = Smooth01((1.0 - abs(2.0 * uv.y - 1.0)) / 0.03);
                float border = min(borderX, borderY);

                // Body 8-tap tangent-oriented depth resolve (native_resolve.py lines 74-88)
                float projection = 0.36397022 * max(_ZZZProjectionM11, 0.25);
                float radius = ((0.0015 * w) * (4.0 - 1.2 * saturate(z - 2.5)) * projection) / (z + 3.0);
                radius = rimWidth * max(1.0, radius);

                float2 crossXY = (float2)rimGeo.xy;
                float sx = (crossXY.y < 0.0) ? -1.0 : 0.999989986;
                float sy = (crossXY.x > 0.0) ? 1.0 : -0.999989986;
                float dx = sx * radius;
                float dy = sy * radius;

                float furthest = SampleEyeDepth(uv + float2(dx, -dy) * texelSize);
                furthest = max(furthest, SampleEyeDepth(uv + float2(-dx,  dy) * texelSize));
                furthest = max(furthest, SampleEyeDepth(uv + float2( dx,  dy) * texelSize));
                furthest = max(furthest, SampleEyeDepth(uv + float2(-dx, -dy) * texelSize));
                furthest = max(furthest, SampleEyeDepth(uv + float2(2.0 * dx,  dy) * texelSize));
                furthest = max(furthest, SampleEyeDepth(uv + float2(-2.0 * dx, -dy) * texelSize));
                furthest = max(furthest, SampleEyeDepth(uv + float2(0.0,  dy) * texelSize));
                furthest = max(furthest, SampleEyeDepth(uv + float2(0.0, -dy) * texelSize));

                float slope = 15.0 - 14.0 * saturate(5.0 * ndv);
                float lo = slope * (0.03 + 0.0125 * z);
                float hi = slope * (0.06 + 0.0125 * z);
                float bodyMask = Smooth01(((furthest - z) - lo) / max(hi - lo, 1e-5));

                float finalMask = border * lerp(bodyMask, skinMask, skinFlag) * rimSurface;

                // Decode PS26 HDR rim: 25 * encoded^2
                float3 rimRGB = (float3)(rimLut.rgb * rimLut.rgb) * 25.0;
                float3 result = (float3)src.rgb + rimRGB * (finalMask * _ZZZRimIntensity);
                return half4((half3)result, src.a);
            }
            ENDHLSL
        }
    }
}
