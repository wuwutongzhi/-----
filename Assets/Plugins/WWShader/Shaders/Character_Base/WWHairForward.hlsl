#ifndef WW_HAIR_FORWARD_INCLUDED
#define WW_HAIR_FORWARD_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

struct HairAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct HairVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    half3 normalWS : TEXCOORD1;
    float2 uv : TEXCOORD2;
    half3 vertexSH : TEXCOORD3;
    half4 tangentWS : TEXCOORD4;
    half fogFactor : TEXCOORD5;
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    float4 shadowCoord : TEXCOORD6;
#endif
#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    half3 vertexLighting : TEXCOORD7;
#endif
    UNITY_VERTEX_OUTPUT_STEREO
};

HairVaryings HairVertex(HairAttributes input)
{
    HairVaryings output = (HairVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs normal = GetVertexNormalInputs(input.normalOS, input.tangentOS);
    output.positionCS = position.positionCS;
    output.positionWS = position.positionWS;
    output.normalWS = normal.normalWS;
    output.tangentWS = half4(normal.tangentWS, input.tangentOS.w * GetOddNegativeScale());
    output.uv = input.uv;
    output.vertexSH = SampleSHVertex(normal.normalWS);

#if !defined(_FOG_FRAGMENT)
    output.fogFactor = ComputeFogFactor(output.positionCS.z);
#endif
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    output.shadowCoord = GetShadowCoord(position);
#endif
#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    output.vertexLighting = VertexLighting(position.positionWS, normal.normalWS);
#endif
    return output;
}

// The highlight peaks when the light/view half-vector crosses the selected strand axis.
half3 EvaluateHairLight(BRDFData brdf, InputData input, Light source, float3 strandAxis, half strandCoverage)
{
    half3 pbr = LightingPhysicallyBased(brdf, source, input.normalWS, input.viewDirectionWS);
    float3 halfDirection = SafeNormalize((float3)source.direction + input.viewDirectionWS);
    float alignment = dot(strandAxis, halfDirection);
    float scaledAlignment = alignment / max((float)_HighlightWidth, 0.02);
    half band = exp2(-scaledAlignment * scaledAlignment);
    half facingLight = saturate(dot(input.normalWS, source.direction));
    half visibility = source.distanceAttenuation * source.shadowAttenuation * facingLight;
    half highlight = _HighlightStrength * strandCoverage * band * visibility;
    return pbr + source.color * _HighlightColor.rgb * highlight;
}

void HairFragment(
    HairVaryings varying,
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

    // Rebuild the texture basis on the deformed mesh. Degenerate tangents fade back to PBR.
    float3 tangent = varying.tangentWS.xyz - input.normalWS * dot(input.normalWS, varying.tangentWS.xyz);
    float3 bitangent = cross(input.normalWS, tangent) * varying.tangentWS.w;
    float3 strand = lerp(tangent, bitangent, _StrandsAlongV);
    // Black uses the material axis; gray and white encode the two directions of U.
    half paintedAxis = SAMPLE_TEXTURE2D(_StrandDirectionMap, sampler_StrandDirectionMap, varying.uv).r;
    if (paintedAxis > 0.25)
        strand = paintedAxis > 0.75 ? -tangent : tangent;
    half strandCoverage = saturate(dot(strand, strand) * 4.0);
    float3 strandAxis = SafeNormalize(SafeNormalize(strand) + input.normalWS * _HighlightShift);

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
        lighting.mainLightColor = EvaluateHairLight(brdf, input, mainLight, strandAxis, strandCoverage);

#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light additionalLight = GetAdditionalLight(lightIndex, input, shadowMask, ao);
    #if defined(_LIGHT_LAYERS)
        if (IsMatchingLightLayer(additionalLight.layerMask, meshLayers))
    #endif
            lighting.additionalLightsColor += EvaluateHairLight(brdf, input, additionalLight, strandAxis, strandCoverage);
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
