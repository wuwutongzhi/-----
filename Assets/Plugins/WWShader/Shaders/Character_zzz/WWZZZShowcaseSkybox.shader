Shader "WWShader/Character_zzz/ShowcaseSkybox"
{
    Properties
    {
        _TopColor ("Top Color", Color) = (0.028, 0.029, 0.036, 1)
        _BottomColor ("Bottom Color", Color) = (0.005, 0.005, 0.008, 1)
        _StripeColorA ("Typography Color", Color) = (0.085, 0.088, 0.102, 1)
        _StripeColorB ("Accent Color", Color) = (0.85, 0.94, 0.22, 1)
        _AccentStrength ("Accent Strength", Range(0, 1)) = 0.0
        _ScrollSpeed ("Scroll Speed", Range(-2, 2)) = 0.18
        _TiltDegrees ("Tilt Degrees", Range(-45, 45)) = 15.0
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _BottomColor;
                half4 _StripeColorA;
                half4 _StripeColorB;
                half _AccentStrength;
                half _ScrollSpeed;
                half _TiltDegrees;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 screenPos : TEXCOORD0;
                float3 viewDirOS : TEXCOORD1;
            };

            // 5x7 block glyph bitmasks for crisp ZZZ-style tilted wardrobe typography
            uint SampleGlyphRow(int ch, int row)
            {
                // 0:Z, 1:E, 2:N, 3:L, 4:S, 5:O, 6:R, 7:B, 8:A, 9:G, 10:space, 11:/
                if (ch == 0) { const uint g[7] = {31, 1, 2, 4, 8, 16, 31}; return g[row]; }          // Z
                if (ch == 1) { const uint g[7] = {31, 16, 16, 30, 16, 16, 31}; return g[row]; }      // E
                if (ch == 2) { const uint g[7] = {17, 25, 21, 19, 17, 17, 17}; return g[row]; }      // N
                if (ch == 3) { const uint g[7] = {16, 16, 16, 16, 16, 16, 31}; return g[row]; }      // L
                if (ch == 4) { const uint g[7] = {15, 16, 16, 14, 1, 1, 30}; return g[row]; }        // S
                if (ch == 5) { const uint g[7] = {14, 17, 17, 17, 17, 17, 14}; return g[row]; }      // O
                if (ch == 6) { const uint g[7] = {30, 17, 17, 30, 20, 18, 17}; return g[row]; }      // R
                if (ch == 7) { const uint g[7] = {30, 17, 17, 30, 17, 17, 30}; return g[row]; }      // B
                if (ch == 8) { const uint g[7] = {14, 17, 17, 31, 17, 17, 17}; return g[row]; }      // A
                if (ch == 9) { const uint g[7] = {14, 16, 16, 23, 17, 17, 14}; return g[row]; }      // G
                if (ch == 11){ const uint g[7] = {1, 2, 2, 4, 8, 8, 16}; return g[row]; }            // /
                return 0u;
            }

            float SampleWordMask(float u, float v, int wordMode)
            {
                if (v < 0.0 || v >= 1.0) return 0.0;
                // Word 0: "ZENLESS ZONE ZERO " (18 chars), Word 1: "/// BANGBOO /// ZZZ " (20 chars)
                int len = (wordMode == 0) ? 18 : 20;
                float fx = frac(u) * (float)(len * 6);
                int col = (int)floor(fx);
                int charIdx = col / 6;
                int gx = col - charIdx * 6;
                if (gx >= 5) return 0.0;

                int gy = clamp((int)floor((1.0 - v) * 7.0), 0, 6);
                int ch = 10;
                if (wordMode == 0)
                {
                    const int w0[18] = {0, 1, 2, 3, 1, 4, 4, 10, 0, 5, 2, 1, 10, 0, 1, 6, 5, 10};
                    ch = w0[clamp(charIdx, 0, 17)];
                }
                else
                {
                    const int w1[20] = {11, 11, 11, 10, 7, 8, 2, 9, 7, 5, 5, 10, 11, 11, 11, 10, 0, 0, 0, 10};
                    ch = w1[clamp(charIdx, 0, 19)];
                }
                uint bits = SampleGlyphRow(ch, gy);
                uint mask = 1u << (4 - gx);
                return ((bits & mask) != 0u) ? 1.0 : 0.0;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.screenPos = ComputeScreenPos(output.positionCS);
                output.viewDirOS = input.positionOS.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.screenPos.xy / max(input.screenPos.w, 1e-5);
                float aspect = _ScreenParams.x / max(_ScreenParams.y, 1.0);
                float2 p = (uv - 0.5) * float2(aspect, 1.0);

                // Exact 15-degree ZZZ wardrobe diagonal scroll frame (wardrobe_page.py / studio_page.py)
                float rad = radians((float)_TiltDegrees);
                float c = cos(rad), s = sin(rad);
                float along = p.x * c + p.y * s;
                float across = p.y * c - p.x * s;

                float t = _Time.y * (float)_ScrollSpeed;

                // Three-row scrolling typography: top big, middle small, bottom big
                float vTop = (across - 0.16) / 0.24;
                float vMid = (across + 0.03) / 0.095;
                float vBot = (across + 0.38) / 0.24;

                float mTop = SampleWordMask(along * 0.26 - t * 0.12, vTop, 0);
                float mMid = SampleWordMask(along * 0.42 + t * 0.18, vMid, 1);
                float mBot = SampleWordMask(along * 0.26 - t * 0.10 + 0.42, vBot, 0);

                // Subtle halftone scanlines inside lettering (studio_page.py line 31)
                float scan = 0.80 + 0.20 * step(0.35, frac((input.positionCS.x + input.positionCS.y) / 6.0));
                float textMask = saturate(mTop + mMid * 0.75 + mBot) * scan;

                // Soft central studio radial shade (studio_page.py line 19-20), strictly below Bloom threshold
                float2 radDelta = float2((uv.x - 0.50) / 0.66, (uv.y - 0.51) / 0.85);
                float radialGlow = pow(saturate(1.0 - dot(radDelta, radDelta)), 1.5);

                half3 bg = lerp(_BottomColor.rgb, _TopColor.rgb, (half)saturate(radialGlow * 0.95 + uv.y * 0.12));
                bg = lerp(bg, _StripeColorA.rgb * (half)(0.45 + 0.55 * radialGlow), (half)(textMask * 0.82));
                bg += _StripeColorB.rgb * (half)(mMid * 0.08 * _AccentStrength);

                // Subtle dark vignette at far corners
                float vig = smoothstep(1.25, 0.35, length(p));
                bg *= lerp(0.55h, 1.0h, (half)vig);

                return half4(bg, 1.0h);
            }
            ENDHLSL
        }
    }

    CustomEditor "WWShader.Editor.WWZZZShaderGUI"
}
