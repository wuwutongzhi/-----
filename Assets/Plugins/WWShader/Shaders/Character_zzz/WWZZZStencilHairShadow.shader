Shader "WWShader/Character_zzz/StencilHairShadow"
{
    Properties
    {
        // NapStencilShadowCaster (native_stencil.py) GPU projection controls
        [MainTexture] _BaseMap ("Optional Alpha Mask", 2D) = "white" {}
        _AlphaCutoff ("Alpha Cutoff", Range(0, 1)) = 0.05
        _ShadowStrength ("Projected Shadow Strength", Range(0, 1)) = 1.0
        _Length ("Light Projection Offset Length", Range(0, 0.15)) = 0.022
        _ZOffset ("View-Ray Depth Pull", Range(-0.05, 0.05)) = 0.004
        _XOffset ("Clip X Offset", Range(-0.05, 0.05)) = 0.0
        _YOffset ("Clip Y Offset", Range(-0.05, 0.05)) = -0.006
        _MaxReceiverDepthDiff ("Max Face Depth Distance (m)", Range(0.01, 0.35)) = 0.095
        _UseVertexRedWeight ("Use ZZZ Vertex R Weight", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry-10" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half _AlphaCutoff;
            half _ShadowStrength;
            half _Length;
            half _ZOffset;
            half _XOffset;
            half _YOffset;
            half _MaxReceiverDepthDiff;
            half _UseVertexRedWeight;
        CBUFFER_END
        ENDHLSL

        // Rendered by ZZZStencilHairShadowPass into _ZZZHairShadowMaskTex (R8)
        // Uses URP depth prepass to ensure hair shadow only lands on nearby face surfaces.
        Pass
        {
            Name "ZZZHairShadowCaster"
            Tags { "LightMode" = "ZZZHairShadowCaster" }
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One One
            BlendOp Max

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex CasterVertex
            #pragma fragment CasterFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv0 : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float casterEyeDepth : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings CasterVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float weight = lerp(1.0, (float)input.color.r, (float)_UseVertexRedWeight);
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 viewDir = SafeNormalize(GetCameraPositionWS() - posWS);

                // Pull caster slightly toward camera (native_stencil.py _ZOffset)
                posWS += viewDir * (weight * (float)_ZOffset);

                Light mainLight = GetMainLight();
                float3 lightDir = SafeNormalize(mainLight.direction);

                float4 clipOrig = TransformWorldToHClip(posWS);
                // Shift opposite to main light direction (shadows fall away from light)
                float3 movedWS = posWS - lightDir * (weight * (float)_Length);
                float4 clipMoved = TransformWorldToHClip(movedWS);

                float2 ndcDelta = (clipMoved.xy / max(abs(clipMoved.w), 1e-5)) - (clipOrig.xy / max(abs(clipOrig.w), 1e-5));
                // Exponential damping matching native_stencil.py
                float2 shift = sign(ndcDelta) * (1.0 - exp2(-abs(ndcDelta) * 8.0)) * min(abs(ndcDelta), 0.08);

                float4 finalClip = clipOrig;
                finalClip.xy += (shift + weight * float2((float)_XOffset, (float)_YOffset)) * finalClip.w;

                output.positionCS = finalClip;
                output.uv = TRANSFORM_TEX(input.uv0, _BaseMap);
                output.casterEyeDepth = -TransformWorldToView(posWS).z;
                return output;
            }

            half4 CasterFragment(Varyings varying) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varying);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, varying.uv);
                half alpha = tex.a;
                clip(alpha - _AlphaCutoff);

                float2 screenUV = GetNormalizedScreenSpaceUV(varying.positionCS);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);

                // Hair caster must be in front of (or nearly on) the face, and within MaxReceiverDepthDiff
                float depthDiff = sceneEyeDepth - varying.casterEyeDepth;
                float validFront = smoothstep(-0.025, 0.002, depthDiff);
                float validRange = 1.0 - smoothstep((float)_MaxReceiverDepthDiff * 0.65, (float)_MaxReceiverDepthDiff, depthDiff);
                half softAlpha = smoothstep(_AlphaCutoff, min(_AlphaCutoff + 0.55h, 1.0h), alpha);
                half mask = (half)(validFront * validRange) * softAlpha * _ShadowStrength;
                return half4(mask, 0.0h, 0.0h, 1.0h);
            }
            ENDHLSL
        }
    }

    CustomEditor "WWShader.Editor.WWZZZShaderGUI"
}
