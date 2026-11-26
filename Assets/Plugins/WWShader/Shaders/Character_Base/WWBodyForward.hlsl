#ifndef WW_BODY_FORWARD_INCLUDED
#define WW_BODY_FORWARD_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

struct BodyAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct BodyVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    half3 normalWS : TEXCOORD1;
    float2 uv : TEXCOORD2;
    half3 vertexSH : TEXCOORD3;
    half fogFactor : TEXCOORD4;
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    float4 shadowCoord : TEXCOORD5;
#endif
#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    half3 vertexLighting : TEXCOORD6;
#endif
    UNITY_VERTEX_OUTPUT_STEREO
};

BodyVaryings BodyVertex(BodyAttributes input)
{
    BodyVaryings output = (BodyVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
    output.positionCS = position.positionCS;
    output.positionWS = position.positionWS;
    output.normalWS = TransformObjectToWorldNormal(input.normalOS);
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

half3 EvaluateBodyMainLight(BRDFData brdf, InputData input, Light mainLight)
{
    half3 pbr = LightingPhysicallyBased(brdf, mainLight, input.normalWS, input.viewDirectionWS);
    if (_LightWrap <= 0.0 && _TerminatorWarmth <= 0.0)
        return pbr;

    half nDotL = dot(input.normalWS, mainLight.direction);
    half pbrDiffuse = saturate(nDotL);
    half wrappedDiffuse = saturate((nDotL + _LightWrap) / (1.0 + _LightWrap));

    half terminator = 1.0 - smoothstep(0.0, 0.6, abs(nDotL));
    half3 tint = lerp(half3(1.0, 1.0, 1.0), _TerminatorTint.rgb, _TerminatorWarmth * terminator);
    half3 diffuseAdjustment = wrappedDiffuse * tint - pbrDiffuse;

    // Replace the diffuse response while keeping the main light's specular and cast shadows.
    float attenuation = mainLight.distanceAttenuation * mainLight.shadowAttenuation;
    return pbr + brdf.diffuse * mainLight.color * attenuation * diffuseAdjustment;
}

void BodyFragment(
    BodyVaryings varying,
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

    InputData input = (InputData)0;
    input.positionWS = varying.positionWS;
    input.normalWS = NormalizeNormalPerPixel(varying.normalWS);
    input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(varying.positionWS);
    input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(varying.positionCS);
    input.bakedGI = SampleSHPixel(varying.vertexSH, input.normalWS);
    input.fogCoord = InitializeInputDataFog(float4(varying.positionWS, 1), varying.fogFactor);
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
        lighting.mainLightColor = EvaluateBodyMainLight(brdf, input, mainLight);

#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light additionalLight = GetAdditionalLight(lightIndex, input, shadowMask, ao);
    #if defined(_LIGHT_LAYERS)
        if (IsMatchingLightLayer(additionalLight.layerMask, meshLayers))
    #endif
            lighting.additionalLightsColor += LightingPhysicallyBased(
                brdf, additionalLight, input.normalWS, input.viewDirectionWS);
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
