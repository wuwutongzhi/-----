Shader "WWShader/Fabric/Chiffon"
{
    Properties
    {
        [MainColor] _BaseColor ("纱面颜色", Color) = (0.88, 0.91, 0.89, 1)
        _Opacity ("正视覆盖", Range(0, 1)) = 0.34
        _GrazingOpacity ("掠射时增厚", Range(0, 1)) = 0.33
        _BackfaceCoverage ("反面覆盖倍率", Range(0, 1)) = 0.62
        _SheenColor ("纤维亮色", Color) = (0.98, 0.97, 0.91, 1)
        _Sheen ("纤维亮度", Range(0, 1)) = 0.35
        _Transmission ("逆光透散射", Range(0, 1)) = 0.37
        _WeaveFrequency ("经纬线频率", Range(24, 320)) = 150
        _WeaveStrength ("织纹强度", Range(0, 0.3)) = 0.08
        _GlintFrequency ("闪点网格频率", Range(6, 36)) = 19
        _GlintStrength ("闪点亮度", Range(0, 1)) = 0.48
        [Toggle] _ZWrite ("写入深度", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "ChiffonForward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            Cull Off
            ZWrite [_ZWrite]
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ChiffonVertex
            #pragma fragment ChiffonFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #define _SURFACE_TYPE_TRANSPARENT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _SheenColor;
                half _Opacity;
                half _GrazingOpacity;
                half _BackfaceCoverage;
                half _Sheen;
                half _Transmission;
                float _WeaveFrequency;
                half _WeaveStrength;
                float _GlintFrequency;
                half _GlintStrength;
                float _ZWrite;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings ChiffonVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            half WeaveCoverage(float2 uv)
            {
                float2 fibers = uv * _WeaveFrequency * float2(1.0, 0.81);
                float2 filter = 1.0 - smoothstep(0.22, 0.68, fwidth(fibers));
                float2 waves = cos(fibers * TWO_PI) * filter;
                return 1.0h + _WeaveStrength * (0.55h * waves.x + 0.45h * waves.y);
            }

            float Hash(float2 cell)
            {
                float3 pattern = frac(cell.xyx * 0.1031);
                pattern += dot(pattern, pattern.yzx + 33.33);
                return frac((pattern.x + pattern.y) * pattern.z);
            }

            half2 FabricGlint(float2 uv)
            {
                float2 tiled = uv * _GlintFrequency * float2(1.0, 1.32);
                float2 cell = floor(tiled);
                float placement = Hash(cell);
                float2 offset = float2(Hash(cell + 19.7), Hash(cell - 29.4)) - 0.5;
                float2 center = (frac(tiled) - 0.5 - 0.48 * offset) * float2(1.0, 1.30);
                float distance = length(center);
                float filter = max(max(fwidth(tiled.x), fwidth(tiled.y)), 0.005);
                float radius = lerp(0.055, 0.145, Hash(cell + 39.1));
                half area = 1.0h - smoothstep(radius - filter, radius + filter, distance);
                half visible = step(0.85, placement) * (1.0 - smoothstep(0.12, 0.43, filter));
                return half2(area * visible * _GlintStrength, Hash(cell + 10.16));
            }

            half3 ChiffonLight(Light light, half3 normalWS, half3 viewWS, half3 fabric,
                half3 sheenColor, half grazing, half2 flake)
            {
                half facing = dot(normalWS, light.direction);
                half faceLight = saturate(facing * 0.75h + 0.25h);
                half backLight = saturate(-facing);
                half3 halfVector = SafeNormalize(light.direction + viewWS);
                half halfAngle = saturate(dot(normalWS, halfVector));
                half broad = pow(halfAngle, 12.0h);
                half silk = pow(halfAngle, 54.0h);
                half diffuse = 0.52h * faceLight + _Transmission * (0.08h + 0.58h * backLight * backLight);
                half shiny = _Sheen * (0.24h * broad + 0.48h * silk) * smoothstep(-0.08h, 0.72h, facing);
                half pearl = flake.x * (0.08h * diffuse + 0.75h * pow(halfAngle, lerp(36.0h, 118.0h, flake.y))
                    + 0.18h * grazing * grazing * backLight);
                return (diffuse * fabric + (shiny + pearl) * sheenColor) * light.color
                    * light.distanceAttenuation * light.shadowAttenuation;
            }

            half4 ChiffonFragment(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half frontSign = IS_FRONT_VFACE(face, 1.0h, -1.0h);
                half3 normalWS = NormalizeNormalPerPixel(input.normalWS) * frontSign;
                half3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half grazing = 1.0h - saturate(dot(normalWS, viewWS));
                half rim = grazing * grazing;
                half weave = WeaveCoverage(input.uv);
                half2 flake = FabricGlint(input.uv);
                half alpha = saturate((_Opacity * weave + (1.0h - _Opacity) * rim * _GrazingOpacity)
                    * _BaseColor.a + 0.23h * flake.x) * IS_FRONT_VFACE(face, 1.0h, _BackfaceCoverage);

                half3 fabric = _BaseColor.rgb * lerp(0.94h, 1.06h, saturate((weave - 0.90h) * 5.0h));
                half3 sheenColor = _SheenColor.rgb;
                half3 color = max(SampleSH(normalWS), 0.24h) * fabric;
                color += (0.30h * _Sheen * rim + 0.50h * flake.x) * sheenColor;
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                color += ChiffonLight(mainLight, normalWS, viewWS, fabric, sheenColor, grazing, flake);

                #if defined(_ADDITIONAL_LIGHTS)
                    const half4 shadowMask = half4(1, 1, 1, 1);
                    uint lightCount = GetAdditionalLightsCount();
                    #if USE_CLUSTER_LIGHT_LOOP
                        InputData inputData = (InputData)0;
                        inputData.positionWS = input.positionWS;
                        inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                        [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
                        {
                            Light light = GetAdditionalLight(lightIndex, input.positionWS, shadowMask);
                            color += ChiffonLight(light, normalWS, viewWS, fabric, sheenColor, grazing, flake);
                        }
                    #endif
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light light = GetAdditionalLight(lightIndex, input.positionWS, shadowMask);
                        color += ChiffonLight(light, normalWS, viewWS, fabric, sheenColor, grazing, flake);
                    LIGHT_LOOP_END
                #endif

                return half4(MixFog(color, input.fogFactor) * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
