#ifndef WW_POIYOMI_HAIR_FORWARD_INCLUDED
#define WW_POIYOMI_HAIR_FORWARD_INCLUDED

#include "WWPoiyomiCommon.hlsl"

struct PoiHairAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PoiHairVaryings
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

PoiHairVaryings PoiHairVertex(PoiHairAttributes input)
{
    PoiHairVaryings output = (PoiHairVaryings)0;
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

// Stylized Kajiya-Kay anisotropic ring band with smooth toon shaping (Poiyomi Angel Ring).
half EvaluatePoiHairBand(
    float3 strandDir,
    float3 normalWS,
    float3 halfDir,
    float shift,
    float width,
    half edge,
    half blur)
{
    float3 shiftedStrand = SafeNormalize(strandDir + normalWS * shift);
    float alignment = dot(shiftedStrand, halfDir);
    float scaled = alignment / max(width, 0.02);
    half rawBand = (half)exp2(-scaled * scaled);
    half halfBlur = max(blur * 0.5h, 0.01h);
    return smoothstep(edge - halfBlur, edge + halfBlur, rawBand);
}

void PoiHairFragment(
    PoiHairVaryings varying,
    out half4 outColor : SV_Target0
#if defined(_WRITE_RENDERING_LAYERS)
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varying);

    float2 baseUV = TRANSFORM_TEX(varying.uv, _BaseMap);
    half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, baseUV).rgb * _BaseColor.rgb;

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

    // Rebuild strand axis from tangent/bitangent with optional per-strand direction override.
    float3 tangent = varying.tangentWS.xyz - input.normalWS * dot(input.normalWS, varying.tangentWS.xyz);
    float3 bitangent = cross(input.normalWS, tangent) * varying.tangentWS.w;
    float3 strand = lerp(tangent, bitangent, _StrandsAlongV);
    half paintedAxis = SAMPLE_TEXTURE2D(_StrandDirectionMap, sampler_StrandDirectionMap, varying.uv).r;
    if (paintedAxis > 0.25h)
        strand = paintedAxis > 0.75h ? -tangent : tangent;
    half strandCoverage = saturate(dot(strand, strand) * 4.0h);
    float3 strandDir = SafeNormalize(strand);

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
    ml.shadow2Receive = 0.65h;
    ml.borderColor = _ShadowBorderColor.rgb;
    ml.borderRange = _ShadowBorderRange;
    ml.ignoreAmbientInShadow = _IgnoreAmbientInShadow;
    ml.minLightBrightness = _MinLightBrightness;
    ml.lightBrightnessCap = _LightBrightnessCap;

    half litMask = 1.0h;
    half3 color = WWPoiEvaluateMultilayerDiffuse(albedo, halfLambert, bundle, ml, litMask);

    // Dual-layer stylized anisotropic hair highlight (Poiyomi Angel Ring)
    float2 noiseUV = TRANSFORM_TEX(varying.uv, _AnisoNoiseMap);
    float jitter = (SAMPLE_TEXTURE2D(_AnisoNoiseMap, sampler_AnisoNoiseMap, noiseUV).r - 0.5) * (float)_AnisoNoiseStrength;
    float3 halfDir = SafeNormalize((float3)mainLight.direction + input.viewDirectionWS);
    half shadowFade = lerp(1.0h, litMask * bundle.castShadow, _AnisoHideInShadow);
    half3 lightColorMix = lerp(half3(1.0h, 1.0h, 1.0h), bundle.directLight, 0.6h);

    half band1 = EvaluatePoiHairBand(strandDir, input.normalWS, halfDir, (float)_HighlightShift + jitter, (float)_HighlightWidth, _HighlightEdge, _HighlightBlur);
    half band2 = EvaluatePoiHairBand(strandDir, input.normalWS, halfDir, (float)_Highlight2Shift + jitter * 0.7, (float)_Highlight2Width, _HighlightEdge + 0.05h, _HighlightBlur + 0.06h);

    half3 hairTint1 = lerp(_HighlightColor.rgb, _HighlightColor.rgb * max(albedo * 2.0h, half3(0.35h, 0.35h, 0.35h)), 0.25h);
    half3 hairTint2 = lerp(_Highlight2Color.rgb, _Highlight2Color.rgb * max(albedo * 2.0h, half3(0.35h, 0.35h, 0.35h)), 0.25h);
    half3 anisoSpec = (hairTint1 * (band1 * _HighlightStrength) + hairTint2 * (band2 * _Highlight2Strength)) * lightColorMix * (strandCoverage * shadowFade);
    color += anisoSpec;

    // Directional LilToon-style rim light
    WWPoiRimParams rim;
    rim.color = _RimColor;
    rim.border = _RimBorder;
    rim.blur = _RimBlur;
    rim.fresnelPower = _RimFresnelPower;
    rim.dirStrength = _RimDirStrength;
    rim.shadowMask = _RimShadowMask;
    rim.mainColorMix = _RimMainStrength;
    color += WWPoiEvaluateRimLight(albedo, input.normalWS, input.viewDirectionWS, mainLight.direction, bundle.directLight, litMask, rim);

    color += WWPoiEvaluateAdditionalLights(albedo, brdf, input, shadowMask, ao, 0.2h);
#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    color += varying.vertexLighting * albedo * 0.5h;
#endif

    outColor = half4(MixFog(color, input.fogCoord), 1.0h);
#if defined(_WRITE_RENDERING_LAYERS)
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
