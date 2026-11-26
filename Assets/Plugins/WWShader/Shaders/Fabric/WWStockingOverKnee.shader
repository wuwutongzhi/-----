Shader "WWShader/Fabric/StockingOverKnee"
{
    Properties
    {
        [MainTexture] _BaseMap ("Sock Color and Coverage", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        [Normal] _WeaveMap ("Knit Normal", 2D) = "bump" {}
        _WeaveStrength ("Knit Normal Strength", Range(0, 1)) = 0.46
        _Opacity ("Resting Opacity", Range(0, 1)) = 0.75
        _GrazingOpacity ("Grazing Opacity", Range(0, 1)) = 0.42
        _CompressionOpacity ("Compression Opacity", Range(0, 1)) = 0.26
        _SheenColor ("Fiber Sheen Color", Color) = (0.65, 0.68, 0.76, 1)
        _SheenStrength ("Fiber Sheen Strength", Range(0, 1)) = 0.34
        _CuffMaxUp ("Maximum Upward Travel (m)", Range(0, 0.06)) = 0.03
        _CuffMaxDown ("Maximum Downward Travel (m)", Range(0, 0.095)) = 0.085
        _CuffHoldThreshold ("Cuff Position Hold Threshold (m)", Range(0, 0.095)) = 0.025
        _CuffReboundDamping ("Rebound Damping Ratio", Range(0.2, 1)) = 0.58
        _CuffReboundFrequency ("Rebound Frequency (Hz)", Range(1, 10)) = 4
        _CuffContactStrength ("Skin Compression Depth (m)", Range(0, 0.005)) = 0.0025
        _CuffContactWidth ("Skin Compression Width (m)", Range(0.005, 0.025)) = 0.012
        [HideInInspector] _LeftCuffCenterWS ("Left Cuff Center and Radius", Vector) = (0, 0, 0, 0)
        [HideInInspector] _LeftCuffAxisWS ("Left Cuff Axis and Falloff", Vector) = (0, 1, 0, 0)
        [HideInInspector] _RightCuffCenterWS ("Right Cuff Center and Radius", Vector) = (0, 0, 0, 0)
        [HideInInspector] _RightCuffAxisWS ("Right Cuff Axis and Falloff", Vector) = (0, 1, 0, 0)
        [HideInInspector] _CuffSurfacePosition ("Posed Leg Surface Positions", 2D) = "black" {}
        [HideInInspector] _CuffSurfaceNormal ("Posed Leg Surface Normals", 2D) = "black" {}
        [HideInInspector] _CuffProfileRange ("Profile Height Min, Max and Texel Size", Vector) = (0, 0, 0, 0)
        [HideInInspector] _CuffKneeFlex ("Knee Flex Left and Right", Vector) = (0, 0, 0, 0)
        [HideInInspector] _CuffOffsets ("Current and Seated Offsets, Left and Right", Vector) = (0, 0, 0, 0)
        [HideInInspector] _CuffSlide ("Active Cuff Mode and Grab U", Vector) = (0, 0, 0, 0)
        [HideInInspector] _GrabAnchorWS ("Grab Anchor and Radius", Vector) = (0, 0, 0, 0)
        [HideInInspector] _GrabNormalWS ("Grab Normal", Vector) = (0, 1, 0, 0)
        [HideInInspector] _GrabOffsetWS ("Grab Offset", Vector) = (0, 0, 0, 0)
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
            #pragma target 3.5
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
            TEXTURE2D(_CuffSurfacePosition);
            SAMPLER(sampler_CuffSurfacePosition);
            TEXTURE2D(_CuffSurfaceNormal);
            SAMPLER(sampler_CuffSurfaceNormal);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _WeaveMap_ST;
                half4 _BaseColor;
                half4 _SheenColor;
                half _WeaveStrength;
                half _Opacity;
                half _GrazingOpacity;
                half _CompressionOpacity;
                half _SheenStrength;
                float4 _LeftCuffCenterWS;
                float4 _LeftCuffAxisWS;
                float4 _RightCuffCenterWS;
                float4 _RightCuffAxisWS;
                float4 _CuffProfileRange;
                float4 _CuffKneeFlex;
                float4 _CuffOffsets;
                float4 _CuffSlide;
                float4 _GrabAnchorWS;
                float4 _GrabNormalWS;
                float4 _GrabOffsetWS;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                float3 cuffProfile : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                half compression : TEXCOORD4;
                half fogFactor : TEXCOORD5;
                half profileWeight : TEXCOORD6;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float2 CuffSurfaceUV(float height, float angle, float isLeft)
            {
                float height01 = saturate((height - _CuffProfileRange.x) / (_CuffProfileRange.y - _CuffProfileRange.x));
                float2 halfTexel = _CuffProfileRange.zw * 0.5;
                float sideStart = (1.0 - isLeft) * 0.5;
                return float2(sideStart + lerp(halfTexel.x, 0.5 - halfTexel.x, height01), frac(angle) + halfTexel.y);
            }

            float3 FitCuffToSkin(float3 restWS, float3 profile, float bandDepth,
                                 float falloff, float slide, out float weight)
            {
                weight = 0.0;
                float restHeight = profile.x;
                float follow = smoothstep(0.0, 1.0, (restHeight + falloff) / max(falloff - bandDepth, 0.01));
                float axialOffset = slide * follow;
                float targetHeight = restHeight + axialOffset;
                float boundsDistance = min(min(restHeight, targetHeight) - _CuffProfileRange.x,
                    _CuffProfileRange.y - max(restHeight, targetHeight));
                if (boundsDistance <= 0.0 || _CuffProfileRange.z <= 0.0 || abs(axialOffset) < 0.00001)
                    return restWS;

                float2 sourceUV = CuffSurfaceUV(restHeight, profile.y, profile.z);
                float2 targetUV = CuffSurfaceUV(targetHeight, profile.y, profile.z);
                float4 source = SAMPLE_TEXTURE2D_LOD(_CuffSurfacePosition, sampler_CuffSurfacePosition, sourceUV, 0);
                float4 target = SAMPLE_TEXTURE2D_LOD(_CuffSurfacePosition, sampler_CuffSurfacePosition, targetUV, 0);
                if (min(source.a, target.a) < 0.999)
                    return restWS;

                float3 sourceNormal = SAMPLE_TEXTURE2D_LOD(_CuffSurfaceNormal, sampler_CuffSurfaceNormal, sourceUV, 0).xyz;
                float3 targetNormal = SAMPLE_TEXTURE2D_LOD(_CuffSurfaceNormal, sampler_CuffSurfaceNormal, targetUV, 0).xyz;
                if (dot(sourceNormal, sourceNormal) < 0.0001 || dot(targetNormal, targetNormal) < 0.0001)
                    return restWS;

                float clearance = clamp(dot(restWS - source.xyz, normalize(sourceNormal)), 0.0025, 0.0035);
                float flex = lerp(_CuffKneeFlex.y, _CuffKneeFlex.x, profile.z);
                float crease = 1.0 - smoothstep(0.003, 0.082, abs(targetHeight + 0.155));
                clearance += 0.0035 * flex * crease;
                float3 transported = restWS + (target.xyz - source.xyz);
                float3 measured = target.xyz + normalize(targetNormal) * clearance;
                float contact = smoothstep(0.0, 0.018, abs(axialOffset));
                float insideProfile = smoothstep(0.0, 0.02, boundsDistance);
                weight = contact * insideProfile;
                return lerp(restWS, lerp(transported, measured, contact), insideProfile);
            }

            float CuffCompression(float bindHeight, float bandDepth, float falloff, float slide)
            {
                float blendDepth = max(falloff - bandDepth, 0.01);
                float t = saturate((bindHeight + falloff) / blendDepth);
                return saturate(-slide * (6.0 * t * (1.0 - t) / blendDepth));
            }

            Varyings StockingVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 restWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 positionWS = restWS;
                VertexNormalInputs basis = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                float3 normalWS = basis.normalWS;
                float3 tangentWS = basis.tangentWS;
                float3 bitangentWS = basis.bitangentWS;
                float handedness = input.tangentOS.w * GetOddNegativeScale();

                float isLeft = step(0.5, input.uv.x);
                float sameLeg = 1.0 - abs(isLeft - step(0.5, _CuffSlide.w));
                float4 centerRadius = lerp(_RightCuffCenterWS, _LeftCuffCenterWS, isLeft);
                float4 axisFalloff = lerp(_RightCuffAxisWS, _LeftCuffAxisWS, isLeft);
                float slide = lerp(_CuffOffsets.y, _CuffOffsets.x, isLeft);
                float fitted;
                float bandDepth = centerRadius.w * 0.45;
                positionWS = FitCuffToSkin(restWS, input.cuffProfile, bandDepth, axisFalloff.w, slide, fitted);
                float cuffCompression = CuffCompression(input.cuffProfile.x, bandDepth, axisFalloff.w, slide);
                output.profileWeight = fitted;

                float3 grabNormal = _GrabNormalWS.xyz;
                float3 offset = _GrabOffsetWS.xyz;
                float radius = max(_GrabAnchorWS.w, 0.001);
                float3 fromGrab = (restWS - _GrabAnchorWS.xyz) / radius;
                float reach = saturate(1.0 - dot(fromGrab, fromGrab));
                float facing = smoothstep(-0.10, 0.45, dot(normalWS, grabNormal));
                float laceHold = lerp(1.0 - 0.87 * smoothstep(0.81, 0.90, input.uv.y), 1.0, _CuffSlide.z);
                float coverage = facing * sameLeg * laceHold;
                float weight = reach * reach * coverage;
                float3 gradient = -4.0 * reach * coverage * fromGrab / radius;

                offset -= grabNormal * min(0.0, dot(offset, grabNormal));
                float clearance = length(offset) * 0.045;
                float surfaceTravel = dot(offset, normalWS);
                float correctedTravel = 0.5 * (surfaceTravel + sqrt(surfaceTravel * surfaceTravel
                    + clearance * clearance)) + clearance;
                offset += normalWS * (correctedTravel - surfaceTravel);
                positionWS += weight * offset;
                tangentWS += offset * dot(gradient, tangentWS);
                bitangentWS += offset * dot(gradient, bitangentWS);

                float3 areaVector = cross(tangentWS, bitangentWS) * handedness;
                float area = length(areaVector);
                if (area > 0.001)
                    normalWS = areaVector / area;
                output.compression = max(cuffCompression, saturate((1.0 - area) * 1.2));

                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = normalWS;
                output.tangentWS = half4(tangentWS, handedness);
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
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

                half compression = input.compression;
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, TRANSFORM_TEX(input.uv, _BaseMap)) * _BaseColor;

                half frontSign = IS_FRONT_VFACE(face, 1.0h, -1.0h);
                half3 surfaceNormal = NormalizeNormalPerPixel(input.normalWS);
                float3 geometricNormal = SafeNormalize(cross(ddy(input.positionWS), ddx(input.positionWS)));
                geometricNormal *= dot(geometricNormal, surfaceNormal) < 0.0 ? -1.0 : 1.0;
                surfaceNormal = NormalizeNormalPerPixel(lerp(surfaceNormal, geometricNormal, input.profileWeight * 0.42h));
                half3 tangent = SafeNormalize(input.tangentWS.xyz - surfaceNormal * dot(surfaceNormal, input.tangentWS.xyz));
                half3 bitangent = cross(surfaceNormal, tangent) * input.tangentWS.w;
                half normalStrength = _WeaveStrength * (1.0h + 0.35h * compression);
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
                half alpha = saturate(baseSample.a * density * knitCoverage);
                alpha *= IS_FRONT_VFACE(face, 1.0h, 0.64h);
                half3 sheen = _SheenColor.rgb * _SheenStrength * (0.65h + 0.35h * rim)
                    * lerp(0.86h, 1.10h, yarn);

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

                color += sheen * (0.30h * rim);
                return half4(MixFog(color, input.fogFactor), alpha);
            }
            ENDHLSL
        }
    }
    CustomEditor "WWShader.Editor.WWStockingOverKneeShaderGUI"
}
