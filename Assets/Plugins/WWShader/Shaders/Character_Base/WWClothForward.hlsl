#ifndef WW_CLOTH_FORWARD_INCLUDED
#define WW_CLOTH_FORWARD_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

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

half3 EvaluateClothLight(BRDFData brdf, InputData inputData, Light light, half3 sheenColor)
{
    half3 pbr = LightingPhysicallyBased(brdf, light, inputData.normalWS, inputData.viewDirectionWS);
    float nDotL = saturate(dot(inputData.normalWS, light.direction));
    float attenuation = light.distanceAttenuation * light.shadowAttenuation;
    if (nDotL <= 0.0 || attenuation <= 0.0)
        return pbr;

    // Cloth fibers reflect light near grazing angles. The visibility term keeps the lobe soft.
    float nDotV = max(saturate(dot(inputData.normalWS, inputData.viewDirectionWS)), 0.002);
    float3 halfDirection = SafeNormalize(light.direction + inputData.viewDirectionWS);
    float nDotH = saturate(dot(inputData.normalWS, halfDirection));
    float distribution = D_Charlie(nDotH, max(_SheenRoughness, 0.1h));
    float visibility = V_Ashikhmin(nDotL, nDotV);
    float sheen = distribution * visibility * nDotL;
    return pbr + sheenColor * light.color * (sheen * attenuation);
}

half4 EvaluateClothPBR(InputData inputData, SurfaceData surface)
{
    // Dark threads still catch light, while the source albedo tints the fiber reflection.
    half3 fiberTint = 0.25h + 0.75h * sqrt(saturate(surface.albedo));
    half3 sheenColor = _SheenColor.rgb * fiberTint * (_SheenStrength * (1.0h - surface.metallic));

    BRDFData brdf;
    InitializeBRDFData(surface, brdf);
    half4 shadowMask = CalculateShadowMask(inputData);
    AmbientOcclusionFactor ao = CreateAmbientOcclusionFactor(inputData, surface);
    Light mainLight = GetMainLight(inputData, shadowMask, ao);
    MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI);

    LightingData lighting = CreateLightingData(inputData, surface);
    lighting.giColor = GlobalIllumination(brdf, (BRDFData)0, 0, inputData.bakedGI,
        ao.indirectAmbientOcclusion, inputData.positionWS, inputData.normalWS,
        inputData.viewDirectionWS, inputData.normalizedScreenSpaceUV);

    uint meshLayers = GetMeshRenderingLayer();
#if defined(_LIGHT_LAYERS)
    if (IsMatchingLightLayer(mainLight.layerMask, meshLayers))
#endif
        lighting.mainLightColor = EvaluateClothLight(brdf, inputData, mainLight, sheenColor);

#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light additionalLight = GetAdditionalLight(lightIndex, inputData, shadowMask, ao);
    #if defined(_LIGHT_LAYERS)
        if (IsMatchingLightLayer(additionalLight.layerMask, meshLayers))
    #endif
            lighting.additionalLightsColor += EvaluateClothLight(brdf, inputData, additionalLight, sheenColor);
    LIGHT_LOOP_END
#endif
#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    lighting.vertexLightingColor += inputData.vertexLighting * brdf.diffuse;
#endif

    half4 color = CalculateFinalColor(lighting, surface.alpha);
#if REAL_IS_HALF
    return min(color, HALF_MAX);
#else
    return color;
#endif
}

half4 WWClothFragmentPBR(InputData inputData, SurfaceData surface)
{
    half4 color = half4(0.0h, 0.0h, 0.0h, 1.0h);
    if (_SheenStrength > 0.0h && surface.metallic < 1.0h)
        color = EvaluateClothPBR(inputData, surface);
    else
        color = UniversalFragmentPBR(inputData, surface);
    return color;
}

// Keep URP's forward vertex and fragment scaffolding, replacing only the lighting evaluation.
#define UniversalFragmentPBR WWClothFragmentPBR
#include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
#undef UniversalFragmentPBR

#endif
