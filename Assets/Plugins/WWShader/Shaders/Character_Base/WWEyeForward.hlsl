#ifndef WW_EYE_FORWARD_INCLUDED
#define WW_EYE_FORWARD_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

struct EyeAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct EyeVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    half3 normalWS : TEXCOORD1;
    float2 uv : TEXCOORD2;
    half3 vertexSH : TEXCOORD3;
    half fogFactor : TEXCOORD4;
    half4 tangentWS : TEXCOORD7;
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    float4 shadowCoord : TEXCOORD5;
#endif
#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    half3 vertexLighting : TEXCOORD6;
#endif
    UNITY_VERTEX_OUTPUT_STEREO
};

EyeVaryings EyeVertex(EyeAttributes input)
{
    EyeVaryings output = (EyeVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs basis = GetVertexNormalInputs(input.normalOS, input.tangentOS);
    output.positionCS = position.positionCS;
    output.positionWS = position.positionWS;
    output.normalWS = basis.normalWS;
    output.tangentWS = half4(basis.tangentWS, input.tangentOS.w * GetOddNegativeScale());
    output.uv = input.uv;
    output.vertexSH = SampleSHVertex(output.normalWS);

#if !defined(_FOG_FRAGMENT)
    output.fogFactor = ComputeFogFactor(output.positionCS.z);
#endif
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    output.shadowCoord = GetShadowCoord(position);
#endif
#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    output.vertexLighting = VertexLighting(position.positionWS, output.normalWS);
#endif
    return output;
}

float3 GetCorneaNormal(float2 uv, float3 normal, float4 tangentAndSign)
{
    if (_CorneaCurvature <= 0.0)
        return normal;

    float3 tangent = SafeNormalize(tangentAndSign.xyz - normal * dot(normal, tangentAndSign.xyz));
    float3 bitangent = cross(normal, tangent) * tangentAndSign.w;
    float2 offset = uv - _CorneaCenterUV.xy;
    // Simulate a convex cornea over the iris without changing the base eye shading.
    return SafeNormalize(normal + _CorneaCurvature * (tangent * offset.x + bitangent * offset.y));
}

// A narrow reflection is strongest where the light and view bisector matches the corneal normal.
half3 EvaluateEyeLight(BRDFData brdf, InputData input, Light source, float3 corneaNormal, half corneaCoverage)
{
    half3 pbr = LightingPhysicallyBased(brdf, source, input.normalWS, input.viewDirectionWS);
    float3 halfDirection = SafeNormalize((float3)source.direction + input.viewDirectionWS);
    float alignmentError = 1.0 - saturate(dot(corneaNormal, halfDirection));
    float width = max((float)_CorneaHighlightSize, 0.02);
    half glint = exp2(-4.0 * alignmentError / (width * width));
    half litSide = saturate(dot(input.normalWS, source.direction));
    half visibility = source.distanceAttenuation * source.shadowAttenuation * litSide;
    half strength = _CorneaHighlightStrength * corneaCoverage * glint * visibility;
    return pbr + source.color * _CorneaHighlightColor.rgb * strength;
}

void EyeFragment(
    EyeVaryings varying,
    out half4 outColor : SV_Target0
#if defined(_WRITE_RENDERING_LAYERS)
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varying);

    SurfaceData surface = (SurfaceData)0;
    float2 baseUV = TRANSFORM_TEX(varying.uv, _BaseMap);
    surface.albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, baseUV).rgb * _BaseColor.rgb;
    surface.smoothness = _Smoothness;
    surface.normalTS = half3(0, 0, 1);
    surface.occlusion = 1.0;
    surface.alpha = 1.0;
    half corneaCoverage = SAMPLE_TEXTURE2D(_CorneaMask, sampler_CorneaMask, varying.uv).r;

    InputData input = (InputData)0;
    input.positionWS = varying.positionWS;
    input.normalWS = NormalizeNormalPerPixel(varying.normalWS);
    input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(varying.positionWS);
    input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(varying.positionCS);
    input.bakedGI = SampleSHPixel(varying.vertexSH, input.normalWS);
    input.fogCoord = InitializeInputDataFog(float4(varying.positionWS, 1), varying.fogFactor);
    float3 corneaNormal = GetCorneaNormal(varying.uv, input.normalWS, varying.tangentWS);
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    input.shadowCoord = varying.shadowCoord;
#elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    input.shadowCoord = TransformWorldToShadowCoord(varying.positionWS);
#endif

    BRDFData brdf;
    InitializeBRDFData(surface, brdf);
    AmbientOcclusionFactor ao = CreateAmbientOcclusionFactor(input, surface);
    half4 shadowMask = CalculateShadowMask(input);
    Light mainLight = GetMainLight(input, shadowMask, ao);
    MixRealtimeAndBakedGI(mainLight, input.normalWS, input.bakedGI);

    LightingData lighting = CreateLightingData(input, surface);
    lighting.giColor = GlobalIllumination(brdf, (BRDFData)0, 0, input.bakedGI,
        ao.indirectAmbientOcclusion, input.positionWS, input.normalWS,
        input.viewDirectionWS, input.normalizedScreenSpaceUV);

    uint meshLayers = GetMeshRenderingLayer();
#if defined(_LIGHT_LAYERS)
    if (IsMatchingLightLayer(mainLight.layerMask, meshLayers))
#endif
        lighting.mainLightColor = EvaluateEyeLight(brdf, input, mainLight, corneaNormal, corneaCoverage);

#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light additionalLight = GetAdditionalLight(lightIndex, input, shadowMask, ao);
    #if defined(_LIGHT_LAYERS)
        if (IsMatchingLightLayer(additionalLight.layerMask, meshLayers))
    #endif
            lighting.additionalLightsColor += EvaluateEyeLight(brdf, input, additionalLight, corneaNormal, corneaCoverage);
    LIGHT_LOOP_END
#endif
#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    lighting.vertexLightingColor += varying.vertexLighting * brdf.diffuse;
#endif

    half4 color = CalculateFinalColor(lighting, surface.alpha);
    outColor = half4(MixFog(color.rgb, input.fogCoord), surface.alpha);
#if defined(_WRITE_RENDERING_LAYERS)
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
