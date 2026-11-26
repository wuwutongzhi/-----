#ifndef WW_POIYOMI_EYE_FORWARD_INCLUDED
#define WW_POIYOMI_EYE_FORWARD_INCLUDED

#include "WWPoiyomiCommon.hlsl"

struct PoiEyeAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PoiEyeVaryings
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

PoiEyeVaryings PoiEyeVertex(PoiEyeAttributes input)
{
    PoiEyeVaryings output = (PoiEyeVaryings)0;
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

float3 GetPoiCorneaNormal(float2 uv, float3 normal, float4 tangentAndSign)
{
    if (_CorneaCurvature <= 0.0h)
        return normal;

    float3 tangent = SafeNormalize(tangentAndSign.xyz - normal * dot(normal, tangentAndSign.xyz));
    float3 bitangent = cross(normal, tangent) * tangentAndSign.w;
    float2 offset = uv - _CorneaCenterUV.xy;
    return SafeNormalize(normal + (float)_CorneaCurvature * (tangent * offset.x + bitangent * offset.y));
}

void PoiEyeFragment(
    PoiEyeVaryings varying,
    out half4 outColor : SV_Target0
#if defined(_WRITE_RENDERING_LAYERS)
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varying);

    float2 baseUV = TRANSFORM_TEX(varying.uv, _BaseMap);
    half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, baseUV).rgb * _BaseColor.rgb;
    half corneaCoverage = SAMPLE_TEXTURE2D(_CorneaMask, sampler_CorneaMask, varying.uv).r;

    SurfaceData surface = (SurfaceData)0;
    surface.albedo = albedo;
    surface.smoothness = _Smoothness;
    surface.occlusion = 1.0h;
    surface.alpha = 1.0h;

    InputData input = (InputData)0;
    input.positionWS = varying.positionWS;
    input.normalWS = NormalizeNormalPerPixel(varying.normalWS);
    input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(varying.positionWS);
    input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(varying.positionCS);
    input.bakedGI = SampleSHPixel(varying.vertexSH, input.normalWS);
    input.fogCoord = InitializeInputDataFog(float4(varying.positionWS, 1.0), varying.fogFactor);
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

    WWPoiLightBundle bundle = WWPoiBuildLightBundle(
        mainLight, input.bakedGI, _ReceiveShadowStrength, _MinLightBrightness, _LightBrightnessCap);

    half halfLambert = saturate(dot(input.normalWS, mainLight.direction) * 0.5h + 0.5h);

    WWPoiMultilayerParams ml;
    ml.shadow1Color = _Shadow1Color.rgb;
    ml.shadow1Border = _Shadow1Border;
    ml.shadow1Blur = _Shadow1Blur;
    ml.shadow1Receive = 1.0h;
    ml.shadow2Color = _Shadow2Color.rgb;
    ml.shadow2Border = _Shadow2Border;
    ml.shadow2Blur = _Shadow2Blur;
    ml.shadow2Receive = 0.5h;
    ml.borderColor = half3(0.0h, 0.0h, 0.0h);
    ml.borderRange = 0.0h;
    ml.ignoreAmbientInShadow = _IgnoreAmbientInShadow;
    ml.minLightBrightness = _MinLightBrightness;
    ml.lightBrightnessCap = _LightBrightnessCap;

    half litMask = 1.0h;
    half3 color = WWPoiEvaluateMultilayerDiffuse(albedo, halfLambert, bundle, ml, litMask);

    // Glossy PBR cornea specular + subtle environment reflection
    color += WWPoiEvaluateSpecular(brdf, input, mainLight, _SpecularStrength * corneaCoverage, _ReflectionStrength * corneaCoverage, _ReceiveShadowStrength);

    // Focused anime cornea catchlight
    if (_CorneaHighlightStrength > 0.001h)
    {
        float3 corneaNormal = GetPoiCorneaNormal(varying.uv, input.normalWS, varying.tangentWS);
        float3 halfDir = SafeNormalize((float3)mainLight.direction + input.viewDirectionWS);
        float alignErr = 1.0 - saturate(dot(corneaNormal, halfDir));
        float width = max((float)_CorneaHighlightSize, 0.02);
        half glint = (half)exp2(-4.0 * alignErr / (width * width));
        half litSide = saturate(dot(input.normalWS, mainLight.direction));
        half vis = mainLight.distanceAttenuation * lerp(1.0h, mainLight.shadowAttenuation, _ReceiveShadowStrength) * litSide;
        color += mainLight.color * _CorneaHighlightColor.rgb * (_CorneaHighlightStrength * corneaCoverage * glint * vis);
    }

    color += WWPoiEvaluateAdditionalLights(albedo, brdf, input, shadowMask, ao, _SpecularStrength * corneaCoverage);
#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    color += varying.vertexLighting * albedo * 0.5h;
#endif

    outColor = half4(MixFog(color, input.fogCoord), 1.0h);
#if defined(_WRITE_RENDERING_LAYERS)
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
