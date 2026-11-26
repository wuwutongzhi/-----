#ifndef WW_POIYOMI_CLOTH_FORWARD_INCLUDED
#define WW_POIYOMI_CLOTH_FORWARD_INCLUDED

#include "WWPoiyomiCommon.hlsl"

static const half _Surface = 0.0h;

void InitializeStandardLitSurfaceData(float2 uv, out SurfaceData surface)
{
    surface = (SurfaceData)0;
    surface.albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb * _BaseColor.rgb;
    surface.normalTS = SampleNormal(uv, TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), _BumpScale);
    surface.occlusion = 1.0h;
    surface.alpha = 1.0h;

#if defined(_METALLICSPECGLOSSMAP)
    half4 packed = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, uv);
    surface.metallic = packed.r;
    surface.smoothness = packed.a * _Smoothness;
#else
    surface.metallic = _Metallic;
    surface.smoothness = _Smoothness;
#endif
}

half3 EvaluatePoiClothSheen(InputData inputData, Light light, half3 albedo, half metallic)
{
    if (_SheenStrength <= 0.001h || metallic >= 0.999h)
        return half3(0.0h, 0.0h, 0.0h);

    float nDotL = saturate(dot(inputData.normalWS, light.direction));
    float atten = light.distanceAttenuation * lerp(1.0, light.shadowAttenuation, (float)_ReceiveShadowStrength);
    if (nDotL <= 0.0 || atten <= 0.0)
        return half3(0.0h, 0.0h, 0.0h);

    float nDotV = max(saturate(dot(inputData.normalWS, inputData.viewDirectionWS)), 0.002);
    float3 halfDir = SafeNormalize(light.direction + inputData.viewDirectionWS);
    float nDotH = saturate(dot(inputData.normalWS, halfDir));
    float distribution = D_Charlie(nDotH, max(_SheenRoughness, 0.1h));
    float visibility = V_Ashikhmin(nDotL, nDotV);
    half sheen = (half)(distribution * visibility * nDotL * atten);

    half3 fiberTint = 0.25h + 0.75h * sqrt(saturate(albedo));
    half3 sheenColor = _SheenColor.rgb * fiberTint * (_SheenStrength * (1.0h - metallic));
    return sheenColor * light.color * sheen;
}

half4 WWPoiClothFragment(InputData inputData, SurfaceData surface)
{
    BRDFData brdf;
    InitializeBRDFData(surface, brdf);
    half4 shadowMask = CalculateShadowMask(inputData);
    AmbientOcclusionFactor ao = CreateAmbientOcclusionFactor(inputData, surface);
    Light mainLight = GetMainLight(inputData, shadowMask, ao);
    MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI);

    WWPoiLightBundle bundle = WWPoiBuildLightBundle(
        mainLight, inputData.bakedGI, _ReceiveShadowStrength, _MinLightBrightness, _LightBrightnessCap);

    // Metallic surfaces darken diffuse naturally while letting specular/reflections carry the look.
    half3 diffuseAlbedo = surface.albedo * (1.0h - surface.metallic * 0.85h);
    half halfLambert = saturate(dot(inputData.normalWS, mainLight.direction) * 0.5h + 0.5h);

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
    half3 color = WWPoiEvaluateMultilayerDiffuse(diffuseAlbedo, halfLambert, bundle, ml, litMask);

    // GGX specular + environment reflection (highlights leather shoes, buttons, and metallic trim)
    color += WWPoiEvaluateSpecular(brdf, inputData, mainLight, _SpecularStrength, _ReflectionStrength, _ReceiveShadowStrength);

    // Grazing-angle Charlie fabric sheen
    color += EvaluatePoiClothSheen(inputData, mainLight, surface.albedo, surface.metallic);

    // Directional LilToon-style rim light
    WWPoiRimParams rim;
    rim.color = _RimColor;
    rim.border = _RimBorder;
    rim.blur = _RimBlur;
    rim.fresnelPower = _RimFresnelPower;
    rim.dirStrength = _RimDirStrength;
    rim.shadowMask = _RimShadowMask;
    rim.mainColorMix = _RimMainStrength;
    color += WWPoiEvaluateRimLight(surface.albedo, inputData.normalWS, inputData.viewDirectionWS, mainLight.direction, bundle.directLight, litMask, rim);

    color += WWPoiEvaluateAdditionalLights(diffuseAlbedo, brdf, inputData, shadowMask, ao, _SpecularStrength);
#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    color += inputData.vertexLighting * diffuseAlbedo * 0.5h;
#endif

#if REAL_IS_HALF
    return half4(min(color, HALF_MAX), surface.alpha);
#else
    return half4(color, surface.alpha);
#endif
}

// Keep URP's LitForwardPass vertex/TBN/fog scaffolding while swapping in Poiyomi cloth shading.
#define UniversalFragmentPBR WWPoiClothFragment
#include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
#undef UniversalFragmentPBR

#endif
