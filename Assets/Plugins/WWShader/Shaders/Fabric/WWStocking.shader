Shader "WWShader/Fabric/Stocking"
{
    Properties
    {
        [MainTexture] _BaseMap ("Sock Color and Coverage", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        [Normal] _WeaveMap ("Knit Normal", 2D) = "bump" {}
        _WeaveStrength ("Knit Normal Strength", Range(0, 1)) = 0.46
        _Opacity ("Resting Opacity", Range(0, 1)) = 0.75
        _GrazingOpacity ("Grazing Opacity", Range(0, 1)) = 0.42
        _StretchTransparency ("Stretch Transparency", Range(0, 1)) = 0.7
        _CompressionOpacity ("Compression Opacity", Range(0, 1)) = 0.26
        _SheenColor ("Fiber Sheen Color", Color) = (0.65, 0.68, 0.76, 1)
        _SheenStrength ("Fiber Sheen Strength", Range(0, 1)) = 0.34
        _RunFrequency ("Runs Across UV", Range(8, 160)) = 64
        [HideInInspector] _GrabAnchorWS ("Grab Anchor and Radius", Vector) = (0, 0, 0, 0)
        [HideInInspector] _GrabNormalWS ("Grab Normal", Vector) = (0, 1, 0, 0)
        [HideInInspector] _GrabOffsetWS ("Grab Offset", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Tear0 ("Tear 1", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Tear1 ("Tear 2", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Tear2 ("Tear 3", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Tear3 ("Tear 4", Vector) = (0, 0, 0, 0)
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
                half _StretchTransparency;
                half _CompressionOpacity;
                half _SheenStrength;
                float _RunFrequency;
                float4 _GrabAnchorWS;
                float4 _GrabNormalWS;
                float4 _GrabOffsetWS;
                float4 _Tear0;
                float4 _Tear1;
                float4 _Tear2;
                float4 _Tear3;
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
                half2 strain : TEXCOORD4;
                half fogFactor : TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings StockingVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                VertexNormalInputs basis = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                float3 normalWS = basis.normalWS;
                float3 tangentWS = basis.tangentWS;
                float3 bitangentWS = basis.bitangentWS;
                float handedness = input.tangentOS.w * GetOddNegativeScale();

                float3 grabNormal = _GrabNormalWS.xyz;
                float3 offset = _GrabOffsetWS.xyz;
                float radius = max(_GrabAnchorWS.w, 0.001);
                float3 fromGrab = positionWS - _GrabAnchorWS.xyz;
                float3 normalizedDistance = fromGrab / radius;
                float reach = saturate(1.0 - dot(normalizedDistance, normalizedDistance));
                float facing = smoothstep(-0.10, 0.45, dot(normalWS, grabNormal));
                float weight = reach * reach * facing;
                float3 gradient = -4.0 * reach * facing * normalizedDistance / radius;
                offset -= grabNormal * min(0.0, dot(offset, grabNormal));

                float clearance = length(offset) * 0.045;
                float surfaceTravel = dot(offset, normalWS);
                float correctedTravel = 0.5 * (surfaceTravel + sqrt(surfaceTravel * surfaceTravel
                    + clearance * clearance)) + clearance;
                offset += normalWS * (correctedTravel - surfaceTravel);
                positionWS += weight * offset;

                float3 pulledTangent = tangentWS + offset * dot(gradient, tangentWS);
                float3 pulledBitangent = bitangentWS + offset * dot(gradient, bitangentWS);
                float3 areaVector = cross(pulledTangent, pulledBitangent) * handedness;
                float area = length(areaVector);
                if (area > 0.001)
                {
                    normalWS = areaVector / area;
                    tangentWS = SafeNormalize(pulledTangent);
                }
                float lift = weight * correctedTravel / radius;
                float stretch = max(saturate((area - 1.0) * 0.84), 0.80 * smoothstep(0.04, 0.60, lift));
                output.strain = half2(stretch, saturate((1.0 - area) * 1.4));

                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = normalWS;
                output.tangentWS = half4(tangentWS, handedness);
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            float TearDistance(float2 uv, float4 tear)
            {
                float2 tearLocal = (uv - tear.xy) / max(tear.zw, 0.0001);
                float phase = dot(tear.xy, float2(117.3, 87.1));
                tearLocal.x += 0.16 * sin(tearLocal.y * 4.1 + phase) + 0.07 * sin(tearLocal.y * 13.0 + phase);
                float edge = length(tearLocal) + 0.065 * sin(tearLocal.x * 20.0 + tearLocal.y * 11.0 + phase);
                return (tear.z > 0.0 && tear.w > 0.0) ? edge : 10.0;
            }

            half3 SampleTears(float2 uv)
            {
                float distanceToTear = min(min(TearDistance(uv, _Tear0), TearDistance(uv, _Tear1)),
                    min(TearDistance(uv, _Tear2), TearDistance(uv, _Tear3)));
                float softEdge = clamp(fwidth(distanceToTear), 0.01, 0.1);
                float hole = 1.0 - smoothstep(1.0 - softEdge, 1.0 + softEdge, distanceToTear);
                float rim = (1.0 - hole) * (1.0 - smoothstep(1.04, 1.25, distanceToTear));

                float yarn = uv.x * _RunFrequency + 0.13 * sin(uv.y * 125.0);
                float yarnWidth = clamp(fwidth(yarn), 0.005, 0.16);
                float yarnDistance = abs(frac(yarn) - 0.5);
                float fiber = 1.0 - smoothstep(0.055 - yarnWidth, 0.055 + yarnWidth, yarnDistance);
                float thread = fiber * step(0.45, frac(floor(yarn) * 0.618));
                float run = fiber * (1.0 - smoothstep(1.0, 1.75, distanceToTear)) * (1.0 - hole);
                return half3(hole, saturate(rim + run * 0.28), thread * hole);
            }

            half3 StockingDirectLight(Light light, half3 normalWS, half3 tangentWS, half3 bitangentWS,
                                      half3 viewWS, half3 fabric, half3 sheen)
            {
                half3 halfVector = SafeNormalize(light.direction + viewWS);
                half2 fiberAngles = half2(dot(tangentWS, halfVector), dot(bitangentWS, halfVector));
                half fiberLobe = exp2(-dot(fiberAngles * fiberAngles, half2(4.0, 25.0)));
                half ndotl = dot(normalWS, light.direction);
                half diffuse = saturate(ndotl * 0.78h + 0.22h);
                half specular = fiberLobe * smoothstep(0.0h, 0.65h, dot(normalWS, halfVector))
                    * smoothstep(-0.10h, 0.65h, ndotl);
                return (fabric * diffuse + sheen * specular) * light.color * light.distanceAttenuation * light.shadowAttenuation;
            }

            half4 StockingFragment(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half stretch = input.strain.r;
                half compression = input.strain.g;
                half3 tear = SampleTears(input.uv);
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, TRANSFORM_TEX(input.uv, _BaseMap)) * _BaseColor;

                half frontSign = IS_FRONT_VFACE(face, 1.0h, -1.0h);
                half3 surfaceNormal = NormalizeNormalPerPixel(input.normalWS);
                half3 tangent = SafeNormalize(input.tangentWS.xyz - surfaceNormal * dot(surfaceNormal, input.tangentWS.xyz));
                half3 bitangent = cross(surfaceNormal, tangent) * input.tangentWS.w;
                half normalStrength = _WeaveStrength * (1.0h + 0.55h * compression - 0.28h * stretch);
                half3 weaveNormal = UnpackNormalScale(
                    SAMPLE_TEXTURE2D(_WeaveMap, sampler_WeaveMap, TRANSFORM_TEX(input.uv, _WeaveMap)), normalStrength);
                half yarn = saturate(dot(abs(weaveNormal.xy), half2(2.8h, 1.1h)));
                half3 normalWS = NormalizeNormalPerPixel(
                    TransformTangentToWorld(weaveNormal, half3x3(tangent, bitangent, surfaceNormal))) * frontSign;
                half3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half grazing = 1.0h - saturate(dot(surfaceNormal * frontSign, viewWS));
                half rim = grazing * grazing;

                half density = saturate(_Opacity + (1.0h - _Opacity) * rim * _GrazingOpacity + compression * _CompressionOpacity);
                half knitCoverage = lerp(0.97h, 1.045h, yarn);
                half alpha = saturate(baseSample.a * density * knitCoverage)
                    * (1.0h - stretch * _StretchTransparency);
                alpha = lerp(alpha, max(alpha, 0.86h * baseSample.a), tear.y * 0.6h);
                alpha = alpha * (1.0h - tear.x) + tear.z * baseSample.a * 0.27h;
                alpha *= IS_FRONT_VFACE(face, 1.0h, 0.64h);
                half3 sheen = _SheenColor.rgb * _SheenStrength * (0.65h + 0.35h * rim)
                    * lerp(0.86h, 1.10h, yarn) * (1.0h - 0.32h * stretch);

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 color = baseSample.rgb * max(SampleSH(normalWS), 0.22h);
                color += StockingDirectLight(mainLight, normalWS, tangent, bitangent, viewWS, baseSample.rgb, sheen);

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
                            color += StockingDirectLight(light, normalWS, tangent, bitangent, viewWS, baseSample.rgb, sheen);
                        }
                    #endif
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light light = GetAdditionalLight(lightIndex, input.positionWS, shadowMask);
                        color += StockingDirectLight(light, normalWS, tangent, bitangent, viewWS, baseSample.rgb, sheen);
                    LIGHT_LOOP_END
                #endif

                color = lerp(color, baseSample.rgb * 0.62h, tear.y * 0.75h);
                color += sheen * (0.30h * rim + 0.12h * tear.y * rim + 0.13h * tear.z);
                return half4(MixFog(color, input.fogFactor), alpha);
            }
            ENDHLSL
        }
    }
}
