Shader "WWShader/Fabric/StockingWet"
{
    Properties
    {
        [MainTexture] _BaseMap ("袜面颜色与覆盖", 2D) = "white" {}
        [MainColor] _BaseColor ("袜面染色", Color) = (1, 1, 1, 1)
        [Normal] _WeaveMap ("针织法线", 2D) = "bump" {}
        _WeaveStrength ("针织纹理强度", Range(0, 1)) = 0.46
        _Opacity ("干燥时不透明度", Range(0, 1)) = 0.75
        _GrazingOpacity ("边缘不透明度", Range(0, 1)) = 0.42
        _SheenColor ("纤维高光色", Color) = (0.65, 0.68, 0.76, 1)
        _SheenStrength ("纤维高光强度", Range(0, 1)) = 0.34
        _Wetness ("整体湿润度", Range(0, 1)) = 0
        _WetDarkening ("湿润加深", Range(0, 1)) = 0.46
        _WetTransparency ("湿润透肤", Range(0, 0.65)) = 0.09
        _WetCoverage ("湿区覆盖提升", Range(0, 0.55)) = 0
        _WetShine ("水膜高光", Range(0, 1.5)) = 0.75
        _WetRoughness ("水膜粗糙度", Range(0.08, 0.55)) = 0.23
        _DropletStrength ("水珠与水痕", Range(0, 1)) = 0.45
        [HideInInspector] _WetnessBySide ("Wetness By UV Island", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Splash0 ("Splash 1", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Splash1 ("Splash 2", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Splash2 ("Splash 3", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Splash3 ("Splash 4", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "StockingForward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex StockingVertex
            #pragma fragment StockingFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #define _SURFACE_TYPE_TRANSPARENT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_WeaveMap);
            SAMPLER(sampler_WeaveMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _WeaveMap_ST;
                half4 _BaseColor;
                half4 _SheenColor;
                half _WeaveStrength;
                half _Opacity;
                half _GrazingOpacity;
                half _SheenStrength;
                half _Wetness;
                half _WetDarkening;
                half _WetTransparency;
                half _WetCoverage;
                half _WetShine;
                half _WetRoughness;
                half _DropletStrength;
                float4 _WetnessBySide;
                float4 _Splash0;
                float4 _Splash1;
                float4 _Splash2;
                float4 _Splash3;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                half fogFactor : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings StockingVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs basis = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = basis.normalWS;
                output.tangentWS = half4(basis.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            half SplashWetness(float2 uv, float4 splash, float side)
            {
                if (splash.z <= 0.0 || splash.w <= 0.0 || step(0.5, splash.x) != side)
                    return 0.0h;

                float2 delta = (uv - splash.xy) * float2(1.08, 0.82) / splash.z;
                float edge = 1.0 + 0.10 * sin(dot(uv, float2(87.0, 56.0)))
                    + 0.07 * sin(dot(uv, float2(-137.0, 104.0)));
                half soaked = 1.0h - smoothstep(0.48, edge, length(delta));
                half runoff = (1.0h - smoothstep(0.04, 0.16, abs(delta.x + sin(delta.y * 3.2) * 0.06)))
                    * smoothstep(-1.74, -0.87, delta.y) * (1.0h - smoothstep(-0.56, -0.33, delta.y));
                return saturate(splash.w) * max(soaked, runoff * 0.74h);
            }

            half GetWetness(float2 uv)
            {
                float side = step(0.5, uv.x);
                half soak = max(_Wetness, lerp(_WetnessBySide.y, _WetnessBySide.x, side));
                half spot = max(max(SplashWetness(uv, _Splash0, side), SplashWetness(uv, _Splash1, side)),
                    max(SplashWetness(uv, _Splash2, side), SplashWetness(uv, _Splash3, side)));
                return saturate(max(soak, spot));
            }

            float2 WaterGrain(float2 cell)
            {
                float2 key = frac(cell * float2(0.1031, 0.11369));
                key += dot(key, key.yx + 19.19);
                return frac((key.xx + key.yx) * key.yx);
            }

            float3 WaterDetail(float2 uv)
            {
                float2 grid = uv * float2(106.0, 88.0);
                float2 grain = WaterGrain(floor(grid));
                float2 delta = frac(grid) - lerp(0.29, 0.71, grain);
                float radius = lerp(0.11, 0.24, grain.y);
                float aspect = lerp(0.48, 1.0, grain.x);
                float2 bead = delta * float2(1.0, aspect) / radius;
                float footprint = max(fwidth(grid.x), fwidth(grid.y));
                float resolved = 1.0 - smoothstep(0.1, 0.48, footprint);
                float beadMask = (1.0 - smoothstep(0.52, 1.0, dot(bead, bead))) * step(0.71, grain.x);

                float2 runGrid = uv * float2(88.0, 41.0);
                float2 runGrain = WaterGrain(floor(runGrid) + 73.0);
                float2 streak = frac(runGrid) - lerp(0.25, 0.75, runGrain);
                streak.x += streak.y * (runGrain.x - 0.5) * 0.09;
                float runMask = (1.0 - smoothstep(0.017, 0.049, abs(streak.x)))
                    * (1.0 - smoothstep(0.06, 0.24, abs(streak.y))) * step(0.87, runGrain.y);
                float2 slope = bead * beadMask * 0.66 + float2(streak.x * 4.6, streak.y * 0.13) * runMask;
                return float3(slope, saturate(beadMask + runMask * 0.55)) * resolved;
            }

            half3 StockingDirectLight(Light light, half3 normalWS, half3 tangentWS, half3 bitangentWS,
                                      half3 viewWS, half3 fabric, half3 sheen, half3 waterNormalWS, half film)
            {
                half3 halfVector = SafeNormalize(light.direction + viewWS);
                half2 fiberAngles = half2(dot(tangentWS, halfVector), dot(bitangentWS, halfVector));
                half fiberLobe = exp2(-dot(fiberAngles * fiberAngles, half2(4.0, 25.0)));
                half ndotl = dot(normalWS, light.direction);
                half diffuse = saturate(ndotl * 0.78h + 0.22h);
                half specular = fiberLobe * smoothstep(0.0h, 0.65h, dot(normalWS, halfVector))
                    * smoothstep(-0.10h, 0.65h, ndotl);

                half waterLight = saturate(dot(waterNormalWS, light.direction));
                half waterHalf = saturate(dot(waterNormalWS, halfVector));
                half highlightPower = lerp(158.0h, 24.0h, _WetRoughness);
                half highlight = pow(waterHalf, highlightPower) + 0.30h * pow(waterHalf, highlightPower * 0.19h);
                half fresnel = 0.35h + 0.65h * Pow4(1.0h - saturate(dot(halfVector, viewWS)));
                half water = film * highlight * fresnel * smoothstep(0.02h, 0.38h, waterLight);
                return (fabric * diffuse + sheen * specular + water) * light.color
                    * light.distanceAttenuation * light.shadowAttenuation;
            }

            half4 StockingFragment(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half wet = GetWetness(input.uv);
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, TRANSFORM_TEX(input.uv, _BaseMap)) * _BaseColor;
                half frontSign = IS_FRONT_VFACE(face, 1.0h, -1.0h);
                half3 surfaceNormal = NormalizeNormalPerPixel(input.normalWS);
                half3 tangent = SafeNormalize(input.tangentWS.xyz - surfaceNormal * dot(surfaceNormal, input.tangentWS.xyz));
                half3 bitangent = cross(surfaceNormal, tangent) * input.tangentWS.w;
                half3x3 tangentToWorld = half3x3(tangent, bitangent, surfaceNormal);
                half3 weaveNormal = UnpackNormalScale(
                    SAMPLE_TEXTURE2D(_WeaveMap, sampler_WeaveMap, TRANSFORM_TEX(input.uv, _WeaveMap)), _WeaveStrength);
                half yarn = saturate(dot(abs(weaveNormal.xy), half2(2.8h, 1.1h)));
                half3 normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(weaveNormal, tangentToWorld)) * frontSign;
                half3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half grazing = 1.0h - saturate(dot(surfaceNormal * frontSign, viewWS));
                half rim = grazing * grazing;

                float3 waterDetail = WaterDetail(input.uv) * _DropletStrength * smoothstep(0.20h, 0.8h, wet);
                half3 waterTS = normalize(half3(weaveNormal.xy * 0.14h + waterDetail.xy, 1.0h));
                half3 waterNormalWS = NormalizeNormalPerPixel(TransformTangentToWorld(waterTS, tangentToWorld)) * frontSign;
                half film = wet * _WetShine * (0.78h + waterDetail.z * 1.1h) * IS_FRONT_VFACE(face, 1.0h, 0.6h);

                half density = saturate(_Opacity + (1.0h - _Opacity) * rim * _GrazingOpacity);
                half knitCoverage = lerp(0.97h, 1.045h, yarn);
                half denseKnit = smoothstep(0.58h, 0.93h, baseSample.a);
                density = lerp(density, 1.0h, wet * denseKnit * 0.36h);
                half transparency = wet * _WetTransparency * lerp(1.0h, 0.20h, denseKnit) * lerp(1.0h, 0.48h, rim);
                half alpha = saturate(baseSample.a * density * knitCoverage);
                alpha = lerp(alpha, 1.0h, wet * baseSample.a * _WetCoverage) * (1.0h - transparency);
                alpha *= IS_FRONT_VFACE(face, 1.0h, 0.64h);
                half3 fabric = baseSample.rgb * (1.0h - wet * _WetDarkening);
                half3 sheen = _SheenColor.rgb * _SheenStrength * (0.65h + 0.35h * rim)
                    * lerp(0.86h, 1.10h, yarn) * (1.0h - wet * 0.50h);

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 ambient = max(SampleSH(normalWS), 0.22h);
                half3 color = fabric * ambient;
                color += StockingDirectLight(mainLight, normalWS, tangent, bitangent, viewWS, fabric, sheen,
                    waterNormalWS, film);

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
                            color += StockingDirectLight(light, normalWS, tangent, bitangent, viewWS, fabric, sheen,
                                waterNormalWS, film);
                        }
                    #endif
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light light = GetAdditionalLight(lightIndex, input.positionWS, shadowMask);
                        color += StockingDirectLight(light, normalWS, tangent, bitangent, viewWS, fabric, sheen,
                            waterNormalWS, film);
                    LIGHT_LOOP_END
                #endif

                color += sheen * (0.30h * rim) + film * ambient * (0.028h + 0.22h * Pow4(grazing));
                return half4(MixFog(color, input.fogFactor), alpha);
            }
            ENDHLSL
        }
    }
}
