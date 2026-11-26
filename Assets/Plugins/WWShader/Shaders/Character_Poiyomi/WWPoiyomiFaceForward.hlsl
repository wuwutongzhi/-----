#ifndef WW_POIYOMI_FACE_FORWARD_INCLUDED
#define WW_POIYOMI_FACE_FORWARD_INCLUDED

#include "WWPoiyomiCommon.hlsl"

struct PoiFaceAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PoiFaceVaryings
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

PoiFaceVaryings PoiFaceVertex(PoiFaceAttributes input)
{
    PoiFaceVaryings output = (PoiFaceVaryings)0;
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

// Mirror-safe SDF evaluation (works cleanly with Clamp-mode textures and falls back outside mask).
half PoiFaceEvaluateSDF(float2 uv, float3 mainLightDir, out half coverage)
{
    float3 forward = _FaceForwardWS.xyz;
    float3 up = _FaceUpWS.xyz;
    float3 right = cross(up, forward);
    if (dot(right, right) < 0.0001)
    {
        forward = TransformObjectToWorldDir(float3(0.0, 0.0, 1.0));
        up = TransformObjectToWorldDir(float3(0.0, 1.0, 0.0));
        right = cross(up, forward);
    }
    up = normalize(up);
    right = normalize(right);
    forward = cross(right, up);

    float3 planarLight = mainLightDir - up * dot(up, mainLightDir);
    float planarLen = length(planarLight);
    float3 dir = planarLight / max(planarLen, 0.0001);

    float angle = acos(clamp(dot(forward, dir), -1.0, 1.0));
    float frontToBack = angle * INV_PI;
    float width = _FaceSDFSoftness * 0.5;
    float threshold = lerp(1.0 + width, -width, frontToBack);

    float original = SAMPLE_TEXTURE2D(_FaceSDF, sampler_FaceSDF, uv).r;
    float mirrored = SAMPLE_TEXTURE2D(_FaceSDF, sampler_FaceSDF, float2(1.0 - uv.x, uv.y)).r;
    coverage = smoothstep(0.005, 0.04, max(original, mirrored)) * smoothstep(0.05, 0.35, planarLen);

    bool mirror = dot(right, dir) < 0.0;
    float faceThreshold = (mirror != (_FaceFlipSDF > 0.5)) ? mirrored : original;
    return smoothstep(faceThreshold - width, faceThreshold + width, threshold);
}

void PoiFaceFragment(
    PoiFaceVaryings varying,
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

    BRDFData brdf;
    InitializeBRDFData(surface, brdf);
    AmbientOcclusionFactor ao = CreateAmbientOcclusionFactor(input, surface);
    half4 shadowMask = CalculateShadowMask(input);
    Light mainLight = GetMainLight(input, shadowMask, ao);
    MixRealtimeAndBakedGI(mainLight, input.normalWS, input.bakedGI);

    WWPoiLightBundle bundle = WWPoiBuildLightBundle(
        mainLight, input.bakedGI, _ReceiveShadowStrength, _MinLightBrightness, _LightBrightnessCap);

    // Base Half-Lambert light map, optionally blended with mirror-safe Face SDF.
    half halfLambert = saturate(dot(input.normalWS, mainLight.direction) * 0.5h + 0.5h);
    half lightMap = halfLambert;
    if (_FaceSDFStrength > 0.001h)
    {
        half sdfCoverage = 0.0h;
        half sdfLit = PoiFaceEvaluateSDF(varying.uv, mainLight.direction, sdfCoverage);
        lightMap = lerp(halfLambert, sdfLit, _FaceSDFStrength * sdfCoverage);
    }

    WWPoiMultilayerParams ml;
    ml.shadow1Color = _Shadow1Color.rgb;
    ml.shadow1Border = _Shadow1Border;
    ml.shadow1Blur = _Shadow1Blur;
    ml.shadow1Receive = 1.0h;
    ml.shadow2Color = _Shadow2Color.rgb;
    ml.shadow2Border = _Shadow2Border;
    ml.shadow2Blur = _Shadow2Blur;
    ml.shadow2Receive = 0.6h;
    ml.borderColor = _ShadowBorderColor.rgb;
    ml.borderRange = _ShadowBorderRange;
    ml.ignoreAmbientInShadow = _IgnoreAmbientInShadow;
    ml.minLightBrightness = _MinLightBrightness;
    ml.lightBrightnessCap = _LightBrightnessCap;

    half litMask = 1.0h;
    half3 color = WWPoiEvaluateMultilayerDiffuse(albedo, lightMap, bundle, ml, litMask);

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

    color += WWPoiEvaluateAdditionalLights(albedo, brdf, input, shadowMask, ao, 0.0h);
#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    color += varying.vertexLighting * albedo * 0.5h;
#endif

    outColor = half4(MixFog(color, input.fogCoord), 1.0h);
#if defined(_WRITE_RENDERING_LAYERS)
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
