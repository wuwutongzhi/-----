#ifndef WW_POIYOMI_COMMON_INCLUDED
#define WW_POIYOMI_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

struct WWPoiMultilayerParams
{
    half3 shadow1Color;
    half shadow1Border;
    half shadow1Blur;
    half shadow1Receive;

    half3 shadow2Color;
    half shadow2Border;
    half shadow2Blur;
    half shadow2Receive;

    half3 borderColor;
    half borderRange;

    half ignoreAmbientInShadow;
    half minLightBrightness;
    half lightBrightnessCap;
};

struct WWPoiRimParams
{
    half4 color;          // rgb = color, a = strength
    half border;
    half blur;
    half fresnelPower;
    half dirStrength;
    half shadowMask;
    half mainColorMix;
};

struct WWPoiLightBundle
{
    half3 directLight;    // OpenLit-style SH9 + directional light
    half3 ambientLight;   // Indirect SH9
    half castShadow;
};

// OpenLit / LilToon-style light color synthesis:
// Keeps the lit side bright and clean even under soft low-intensity studio lights,
// while clamping excessive highlights via lightBrightnessCap.
WWPoiLightBundle WWPoiBuildLightBundle(
    Light mainLight,
    half3 bakedGI,
    half receiveShadowStrength,
    half minLightBrightness,
    half lightBrightnessCap)
{
    WWPoiLightBundle bundle;
    half3 shAmbient = max(bakedGI, half3(0.0h, 0.0h, 0.0h));
    half3 rawDirect = mainLight.color * mainLight.distanceAttenuation;
    half3 combinedDirect = shAmbient + rawDirect;

    // Enforce a minimum brightness floor so characters never crush to black in dark scenes.
    half3 minFloor = half3(minLightBrightness, minLightBrightness, minLightBrightness);
    combinedDirect = max(combinedDirect, minFloor);
    shAmbient = max(shAmbient, minFloor * 0.5h);

    // Optional luminance cap preserves hue while preventing blown-out skin/white shirts.
    if (lightBrightnessCap > 0.0h)
    {
        half maxComp = max(combinedDirect.r, max(combinedDirect.g, combinedDirect.b));
        if (maxComp > lightBrightnessCap)
            combinedDirect *= (lightBrightnessCap / maxComp);
    }

    bundle.directLight = combinedDirect;
    bundle.ambientLight = shAmbient;
    bundle.castShadow = lerp(1.0h, mainLight.shadowAttenuation, receiveShadowStrength);
    return bundle;
}

// Smooth cel-step helper (0 = fully in shadow, 1 = fully lit).
half WWPoiStepShadow(half lightValue, half border, half blur)
{
    half halfBlur = max(blur * 0.5h, 0.001h);
    return smoothstep(border - halfBlur, border + halfBlur, lightValue);
}

// Poiyomi Multilayer Math core:
// 1st shadow + 2nd deep shadow + warm/colored terminator border band + ambient-pollution rejection.
// Returns final lit diffuse color (albedo already applied) and outputs litMask (0..1) for downstream rim/specular.
half3 WWPoiEvaluateMultilayerDiffuse(
    half3 albedo,
    half lightMap,
    WWPoiLightBundle bundle,
    WWPoiMultilayerParams p,
    out half litMask)
{
    // Layer 1 transition
    half l1Input = lightMap * lerp(1.0h, bundle.castShadow, p.shadow1Receive);
    half shadow1Lit = WWPoiStepShadow(l1Input, p.shadow1Border, p.shadow1Blur);

    // Layer 2 deep shadow transition
    half l2Input = lightMap * lerp(1.0h, bundle.castShadow, p.shadow2Receive);
    half shadow2Lit = WWPoiStepShadow(l2Input, p.shadow2Border, p.shadow2Blur);

    // Clean shadow light color: reject muddy grey scene ambient according to ignoreAmbientInShadow.
    half3 shadowLightBase = lerp(bundle.ambientLight, bundle.directLight, p.ignoreAmbientInShadow);

    // Compose 1st and 2nd shadow tint multipliers (vivid hue-shifted shadows instead of desaturated grey).
    half3 shadowTint1 = lerp(p.shadow1Color, half3(1.0h, 1.0h, 1.0h), shadow1Lit);
    half3 shadowTint2 = lerp(p.shadow2Color, half3(1.0h, 1.0h, 1.0h), shadow2Lit);
    half3 combinedTint = shadowTint1 * shadowTint2;

    // Terminator border band right along the 1st shadow edge (simulates skin SSS / stylized cel edge).
    if (p.borderRange > 0.001h)
    {
        half borderWidth = max(p.borderRange, 0.005h);
        half distFromEdge = abs(l1Input - p.shadow1Border) / borderWidth;
        half borderBand = saturate(1.0h - distFromEdge);
        borderBand = borderBand * borderBand;
        // Blend terminator tint softly across the boundary without darkening highlights.
        combinedTint = lerp(combinedTint, combinedTint * p.borderColor + p.borderColor * (0.25h * borderBand), borderBand * 0.65h);
    }

    half3 lightColor = lerp(shadowLightBase, bundle.directLight, shadow1Lit);
    litMask = shadow1Lit;
    return albedo * lightColor * combinedTint;
}

// LilToon-style directional Fresnel Rim Light:
// Wraps softly on the lit silhouette side and blends smoothly with base albedo.
half3 WWPoiEvaluateRimLight(
    half3 albedo,
    half3 normalWS,
    half3 viewDirWS,
    half3 mainLightDir,
    half3 mainLightColor,
    half litMask,
    WWPoiRimParams rim)
{
    if (rim.color.a <= 0.001h)
        return half3(0.0h, 0.0h, 0.0h);

    half nDotV = saturate(dot(normalWS, viewDirWS));
    half fresnel = pow(max(1.0h - nDotV, 0.0001h), max(rim.fresnelPower, 0.1h));

    half halfBlur = max(rim.blur * 0.5h, 0.005h);
    half rimMask = smoothstep(rim.border - halfBlur, rim.border + halfBlur, fresnel);

    // Light-direction masking concentrates rim highlights on the side facing the key light.
    half lightAlign = saturate(dot(normalWS, mainLightDir) * 0.5h + 0.5h);
    half dirMask = lerp(1.0h, smoothstep(0.2h, 0.8h, lightAlign), rim.dirStrength);

    // Shadow masking prevents rim light from glowing unnaturally deep inside occluded shadows.
    half shadowAtten = lerp(1.0h, litMask, rim.shadowMask);

    half3 rimTint = lerp(rim.color.rgb, rim.color.rgb * max(albedo, half3(0.25h, 0.25h, 0.25h)), rim.mainColorMix);
    half3 lightMod = lerp(half3(1.0h, 1.0h, 1.0h), max(mainLightColor, half3(0.5h, 0.5h, 0.5h)), 0.5h);

    return rimTint * lightMod * (rimMask * dirMask * shadowAtten * rim.color.a);
}

// Clean stylized GGX specular + subtle environment reflection (compact replacement for Poiyomi Mochie BRDF).
half3 WWPoiEvaluateSpecular(
    BRDFData brdf,
    InputData inputData,
    Light mainLight,
    half specularStrength,
    half reflectionStrength,
    half shadowInfluence)
{
    if (specularStrength <= 0.001h && reflectionStrength <= 0.001h)
        return half3(0.0h, 0.0h, 0.0h);

    half3 result = half3(0.0h, 0.0h, 0.0h);

    if (specularStrength > 0.001h)
    {
        half nDotL = saturate(dot(inputData.normalWS, mainLight.direction));
        half atten = mainLight.distanceAttenuation * lerp(1.0h, mainLight.shadowAttenuation, shadowInfluence);
        half specTerm = DirectBRDFSpecular(brdf, inputData.normalWS, mainLight.direction, inputData.viewDirectionWS);
        result += brdf.specular * mainLight.color * (specTerm * nDotL * atten * specularStrength);
    }

    if (reflectionStrength > 0.001h)
    {
        half3 reflectVector = reflect(-inputData.viewDirectionWS, inputData.normalWS);
        half nDotV = saturate(dot(inputData.normalWS, inputData.viewDirectionWS));
        half fresnelTerm = Pow4(1.0h - nDotV);
        half3 envSpec = GlossyEnvironmentReflection(reflectVector, inputData.positionWS, brdf.perceptualRoughness, 1.0h, inputData.normalizedScreenSpaceUV);
        result += envSpec * EnvironmentBRDFSpecular(brdf, fresnelTerm) * reflectionStrength;
    }

    return result;
}

// Soft Half-Lambert additional point/spot light contribution so extra scene lights integrate cleanly.
half3 WWPoiEvaluateAdditionalLights(
    half3 albedo,
    BRDFData brdf,
    InputData inputData,
    half4 shadowMask,
    AmbientOcclusionFactor ao,
    half specularStrength)
{
    half3 total = half3(0.0h, 0.0h, 0.0h);
#if defined(_ADDITIONAL_LIGHTS)
    uint meshLayers = GetMeshRenderingLayer();
    uint pixelLightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, ao);
    #if defined(_LIGHT_LAYERS)
        if (IsMatchingLightLayer(light.layerMask, meshLayers))
    #endif
        {
            half atten = light.distanceAttenuation * light.shadowAttenuation;
            half halfLambert = saturate(dot(inputData.normalWS, light.direction) * 0.5h + 0.5h);
            half toonStep = smoothstep(0.25h, 0.75h, halfLambert);
            total += albedo * light.color * (toonStep * atten * 0.65h);
            if (specularStrength > 0.001h)
            {
                half nDotL = saturate(dot(inputData.normalWS, light.direction));
                half specTerm = DirectBRDFSpecular(brdf, inputData.normalWS, light.direction, inputData.viewDirectionWS);
                total += brdf.specular * light.color * (specTerm * nDotL * atten * specularStrength * 0.75h);
            }
        }
    LIGHT_LOOP_END
#endif
    return total;
}

#endif
