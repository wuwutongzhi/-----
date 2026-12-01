Shader "WWShader/Character_zzz/Face"
{
    Properties
    {
        // Base Surface
        [MainTexture] _BaseMap ("Base Map (D / _MainTex)", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)

        // Face SDF / ZZZ Face Lightmap (VS22 / PS261 + Kobeni Face_SDF)
        [NoScaleOffset] _FaceSDF ("Face Lightmap / SDF", 2D) = "gray" {}
        [Toggle(_ZZZ_NATIVE_FACE_LIGHTMAP)] _UseNativeFaceLightmap ("Use ZZZ Native Face Lightmap (PS261)", Float) = 0
        _FaceSDFStrength ("Face SDF Strength", Range(0, 1)) = 0.92
        _FaceSDFSoftness ("Shadow Edge Smoothness", Range(0.01, 0.35)) = 0.08
        [ToggleUI] _FaceFlipSDF ("Reverse SDF Sides", Float) = 0
        _ReceiveShadowStrength ("Receive Realtime Shadow", Range(0, 1)) = 0.12
        _HairShadowStrength ("Receive Stencil Hair Shadow", Range(0, 1)) = 0.85
        _HairShadowTint ("Hair Shadow Tint", Color) = (1.0, 0.90, 0.90, 1)

        // ZZZ Face Shadow Colors & Tints
        _ShallowColor ("Shallow Shadow Color", Color) = (0.93, 0.78, 0.77, 1)
        _ShadowColor ("Deep Shadow Color", Color) = (0.83, 0.65, 0.68, 1)
        _PostFrontTint ("Front Band Tint", Color) = (1.0, 0.99, 0.98, 1)
        _PostSssTint ("Terminator / SSS Tint", Color) = (1.0, 0.86, 0.82, 1)
        _PostShallowTint ("Shallow Band Tint", Color) = (0.99, 0.96, 0.97, 1)
        _PostShadowTint ("Shadow Band Tint", Color) = (0.95, 0.90, 0.94, 1)
        _AmbientTint ("Custom Ambient Color", Color) = (0.32, 0.30, 0.34, 1)
        _AmbientWeight ("Custom Ambient Override", Range(0, 1)) = 0.0
        _AmbientInShadow ("Ambient Contribution", Range(0, 1)) = 0.28

        // Native View-Driven Nose Line (native_face.py nose_hsv)
        _NoseLineStrength ("Nose Line Strength", Range(0, 1)) = 0.0
        _NoseLineColor ("Nose Line Tint", Color) = (0.72, 0.52, 0.50, 1)
        _NoseLineHoriDisp ("Nose Line Horizontal Threshold", Range(-1, 1)) = 0.45
        _NoseLineLkDnDisp ("Nose Line Look-Down Threshold", Range(-1, 1)) = 0.25

        // Rim & LUT Pipeline
        [ToggleUI] _RimSurfaceEnable ("Enable Screen-Space Depth Rim", Float) = 1
        [HDR] _RimColor ("Rim Color", Color) = (1.0, 0.93, 0.90, 1)
        _RimGain ("Rim Intensity", Range(0, 3)) = 0.48
        _RimWidthScale ("Rim Width Scale", Range(0.1, 3)) = 0.85
        _FallbackFresnelRim ("Fallback Fresnel Rim", Range(0, 1)) = 0.08
        _CharacterLutWeight ("Character LUT Weight", Range(0, 1)) = 1.0

        // Outline (VS4 / PS12)
        _OutlineWidth ("Outline Width", Range(0, 3)) = 0.20
        _OutlineColor ("Outline Color", Color) = (0.52, 0.36, 0.35, 0.85)
        _OutlineLit ("Outline Receive Lighting", Range(0, 1)) = 0.85
        _OutlineDistanceScale ("Outline Distance Scale", Range(0, 1)) = 0.50
        _OutlineMaxDistance ("Outline Max Distance", Range(0.5, 10)) = 4.0
        _OutlineZOffset ("Outline Z Offset", Range(-2, 2)) = 0.15
        [ToggleUI] _OutlineUseBakedNormal ("Use Baked Smooth Normal (UV3)", Float) = 1
        _OutlineVertexColorWeight ("Vertex Color R/G Weight", Range(0, 1)) = 0.0

        // Driven by WWZZZCharacterRig (compatible with WWFaceOrientation)
        [HideInInspector] _FaceForwardWS ("Head Forward WS", Vector) = (0, 0, 1, 0)
        [HideInInspector] _FaceUpWS ("Head Up WS", Vector) = (0, 1, 0, 0)
        [HideInInspector] _FaceRightWS ("Head Right WS", Vector) = (1, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #define WW_ZZZ_KIND_FACE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_FaceSDF); SAMPLER(sampler_FaceSDF);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;

            half _FaceSDFStrength;
            half _FaceSDFSoftness;
            half _FaceFlipSDF;
            half _ReceiveShadowStrength;
            half _HairShadowStrength;
            half4 _HairShadowTint;

            half4 _ShallowColor;
            half4 _ShadowColor;
            half4 _PostFrontTint;
            half4 _PostSssTint;
            half4 _PostShallowTint;
            half4 _PostShadowTint;
            half4 _AmbientTint;
            half _AmbientWeight;
            half _AmbientInShadow;

            half _NoseLineStrength;
            half4 _NoseLineColor;
            half _NoseLineHoriDisp;
            half _NoseLineLkDnDisp;

            half _RimSurfaceEnable;
            half4 _RimColor;
            half _RimGain;
            half _RimWidthScale;
            half _FallbackFresnelRim;
            half _CharacterLutWeight;

            half _OutlineWidth;
            half4 _OutlineColor;
            half _OutlineLit;
            half _OutlineDistanceScale;
            half _OutlineMaxDistance;
            half _OutlineZOffset;
            half _OutlineUseBakedNormal;
            half _OutlineVertexColorWeight;

            float4 _FaceForwardWS;
            float4 _FaceUpWS;
            float4 _FaceRightWS;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ZZZFaceForward"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FaceVertex
            #pragma fragment FaceFragment
            #pragma shader_feature_local _ZZZ_NATIVE_FACE_LIGHTMAP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "WWZZZCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv0 : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half3 vertexSH : TEXCOORD3;
                half4 color : TEXCOORD4;
                half fogFactor : TEXCOORD5;
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord : TEXCOORD6;
            #endif
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings FaceVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv0, _BaseMap);
                output.vertexSH = SampleSHVertex(output.normalWS);
                output.color = input.color;

            #if !defined(_FOG_FRAGMENT)
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
            #endif
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                output.shadowCoord = GetShadowCoord(pos);
            #endif
                return output;
            }

            void WWZZZResolveHeadBasis(out float3 forward, out float3 up, out float3 right)
            {
                forward = _FaceForwardWS.xyz;
                up = _FaceUpWS.xyz;
                right = cross(up, forward);
                if (dot(right, right) < 0.0001)
                {
                    forward = TransformObjectToWorldDir(float3(0.0, 0.0, 1.0));
                    up = TransformObjectToWorldDir(float3(0.0, 1.0, 0.0));
                    right = cross(up, forward);
                }
                up = normalize(up);
                right = normalize(right);
                forward = cross(right, up);
            }

            // Exact VS22 atan2 polynomial from native_face.py
            float WWZZZNativeAtan2(float ly, float lz)
            {
                float ay = abs(ly);
                float az = abs(lz);
                float t = min(ay, az) / max(max(ay, az), 1e-6);
                float t2 = t * t;
                float poly = t2 * 0.0208350997 - 0.0851330012;
                poly = poly * t2 + 0.180141002;
                poly = poly * t2 - 0.330299497;
                poly = poly * t2 + 0.999866009;
                float angle = t * poly;
                angle = (ay < az) ? (1.57079637 - angle) : angle;
                if (ly < 0.0) angle -= 3.14159298;
                float flip = (min(-lz, ly) < 0.0 && max(-lz, ly) >= 0.0) ? 1.0 : 0.0;
                return angle * (1.0 - 2.0 * flip);
            }

            void FaceFragment(
                Varyings varying,
                out half4 outColor : SV_Target0
            #if defined(_WRITE_RENDERING_LAYERS)
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varying);

                float2 uv = varying.uv;
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                half3 albedo = baseSample.rgb * _BaseColor.rgb;
                half baseAlpha = baseSample.a;

                float3 normalWS = normalize(varying.normalWS);
                float3 viewWS = GetWorldSpaceNormalizeViewDir(varying.positionWS);
                float2 screenUV = GetNormalizedScreenSpaceUV(varying.positionCS);

                float3 headForward, headUp, headRight;
                WWZZZResolveHeadBasis(headForward, headUp, headRight);

                // Optional native nose line (native_face.py nose_hsv)
                if (_NoseLineStrength > 0.001h)
                {
                    half3 noseHsv = WWZZZNativeDarkenHSV(albedo, 1.0h);
                    half3 noseTint = lerp(noseHsv * _NoseLineColor.rgb, half3(1.0h, 1.0h, 1.0h), baseAlpha);
                    float pitchGate = saturate((dot(headUp, viewWS) + 0.85) * 1.33333337);
                    float threshold = lerp((float)_NoseLineLkDnDisp, (float)_NoseLineHoriDisp, pitchGate);
                    float gate = saturate((dot(headForward, viewWS) - threshold) * 50.0);
                    half noseMask = (gate >= (float)baseAlpha ? 1.0h : 0.0h) * _NoseLineStrength;
                    albedo *= lerp(half3(1.0h, 1.0h, 1.0h), noseTint, noseMask);
                }

                InputData input = (InputData)0;
                input.positionWS = varying.positionWS;
                input.normalWS = normalWS;
                input.viewDirectionWS = viewWS;
                input.normalizedScreenSpaceUV = screenUV;
                input.bakedGI = SampleSHPixel(varying.vertexSH, normalWS);
                input.fogCoord = InitializeInputDataFog(float4(varying.positionWS, 1.0), varying.fogFactor);
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                input.shadowCoord = varying.shadowCoord;
            #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                input.shadowCoord = TransformWorldToShadowCoord(varying.positionWS);
            #endif

                half4 shadowMask = CalculateShadowMask(input);
                Light mainLight = GetMainLight(input.shadowCoord, input.positionWS, shadowMask);
                MixRealtimeAndBakedGI(mainLight, normalWS, input.bakedGI);

                // Screen-space stencil hair shadow mask from ZZZStencilHairShadowPass
                half hairShadowMask = 0.0h;
                if (_ZZZHairShadowEnabled > 0.5 && _HairShadowStrength > 0.001h)
                {
                    hairShadowMask = SAMPLE_TEXTURE2D(_ZZZHairShadowMaskTex, sampler_ZZZHairShadowMaskTex, screenUV).r * _HairShadowStrength;
                }

                // Evaluate head-space planar light angle
                float3 planarLight = mainLight.direction - headUp * dot(headUp, mainLight.direction);
                float planarLen = length(planarLight);
                float3 dir = planarLight / max(planarLen, 1e-4);

                float ly = dot(headForward, dir);
                float lz = dot(headRight, dir);
            #if defined(_ZZZ_NATIVE_FACE_LIGHTMAP)
                float angle = WWZZZNativeAtan2(ly, lz);
                float frontToBack = abs(angle) * INV_PI;
            #else
                float angle = acos(clamp(ly, -1.0, 1.0));
                float frontToBack = angle * INV_PI;
            #endif
                bool mirror = (lz < 0.0) != (_FaceFlipSDF > 0.5h);

                float2 mirroredUV = float2(1.0 - uv.x, uv.y);
                half4 sdfOrig = SAMPLE_TEXTURE2D(_FaceSDF, sampler_FaceSDF, uv);
                half4 sdfMirr = SAMPLE_TEXTURE2D(_FaceSDF, sampler_FaceSDF, mirroredUV);
                half sdfVal = mirror ? sdfMirr.r : sdfOrig.r;
                half sdfCoverage = smoothstep(0.005h, 0.04h, max(sdfOrig.r, sdfMirr.r)) * (half)smoothstep(0.05, 0.35, planarLen);

                float smoothness = max((float)_FaceSDFSoftness, 0.005);
                float shadowSignal = dot(normalWS, mainLight.direction);

                if (_FaceSDFStrength > 0.001h && sdfCoverage > 0.001h)
                {
                #if defined(_ZZZ_NATIVE_FACE_LIGHTMAP)
                    // PS261 native face edge formula
                    float s = (float)sdfVal;
                    float w = frontToBack;
                    float edge = 0.600000024 + (s * 1.20000005 - 0.600000024) / (smoothness * 4.0 + 1.0);
                    float sdfSignal = (edge - w) * 2.0;
                #else
                    // Standard Face_SDF threshold (Kobeni compatible, matching WWFace/WWPoiyomi)
                    float width = smoothness * 0.5;
                    float threshold = lerp(1.0 + width, -width, frontToBack);
                    float sdfLit = smoothstep((float)sdfVal - width, (float)sdfVal + width, threshold);
                    float sdfSignal = lerp(-0.55, 0.90, sdfLit);
                #endif
                    shadowSignal = lerp(shadowSignal, sdfSignal, (float)(_FaceSDFStrength * sdfCoverage));
                }

                // Hair shadow pulls the lit signal cleanly into shadow bands (matches PS261 receiver)
                shadowSignal = lerp(shadowSignal, -0.42, (float)hairShadowMask);

                float visibility = lerp(1.0, (float)(mainLight.distanceAttenuation * mainLight.shadowAttenuation), (float)_ReceiveShadowStrength);

                WWZZZShadowTintSet tints;
                tints.shallowColor = lerp(_ShallowColor.rgb, _ShallowColor.rgb * _HairShadowTint.rgb, hairShadowMask);
                tints.shadowColor = lerp(_ShadowColor.rgb, _ShadowColor.rgb * _HairShadowTint.rgb, hairShadowMask);
                tints.shallowTint = _PostShallowTint.rgb;
                tints.shallowFadeTint = _PostShallowTint.rgb;
                tints.shadowTint = _PostShadowTint.rgb;
                tints.shadowFadeTint = _PostShadowTint.rgb;
                tints.sssTint = _PostSssTint.rgb;
                tints.frontTint = _PostFrontTint.rgb;

                WWZZZShadowResult shadowRes = WWZZZEvaluateSevenBandShadow(
                    shadowSignal,
                    max((float)_FaceSDFSoftness * 1.4, 0.04),
                    visibility,
                    (float)varying.color.a,
                    tints,
                    mainLight.color,
                    mainLight.distanceAttenuation,
                    false);

                half3 color = albedo * shadowRes.rampLight;
                color += WWZZZEvaluateAmbient(albedo, input.bakedGI, _AmbientTint.rgb, _AmbientWeight, _AmbientInShadow);

                color += WWZZZEvaluateAdditionalLights(
                    albedo, input.positionWS, normalWS, viewWS,
                    0.22h, 0.0h, shadowMask, 0.05h);

                if (_FallbackFresnelRim > 0.001h)
                {
                    half fresnel = pow(1.0h - saturate(dot(normalWS, viewWS)), 4.5h);
                    color += _RimColor.rgb * mainLight.color * (fresnel * shadowRes.litFactor * _FallbackFresnelRim * _RimGain);
                }

                outColor = half4(MixFog(color, input.fogCoord), 1.0h);
            #if defined(_WRITE_RENDERING_LAYERS)
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WWZZZOutlineVertex
            #pragma fragment WWZZZOutlineFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "WWZZZOutlinePass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ZZZAuxData"
            Tags { "LightMode" = "ZZZAuxData" }
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WWZZZAuxVertex
            #pragma fragment WWZZZAuxFragment
            #include "WWZZZAuxPass.hlsl"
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
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            ENDHLSL
        }
    }

    CustomEditor "WWShader.Editor.WWZZZShaderGUI"
}
