#ifndef WW_ZZZ_COMMON_INCLUDED
#define WW_ZZZ_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

// ============================================================================
// Global pipeline uniforms driven by WWZZZRendererFeature / WWZZZPipelineVolume
// ============================================================================
TEXTURE2D(_ZZZHairShadowMaskTex);
SAMPLER(sampler_ZZZHairShadowMaskTex);

TEXTURE3D(_ZZZCharacterLutTex);
SAMPLER(sampler_ZZZCharacterLutTex);

float _ZZZCharacterLutEnabled;
float _ZZZCharacterLutIntensity;
float _ZZZCharacterLutExposure;
float _ZZZCharacterLutSize;
float _ZZZHairShadowEnabled;
float _ZZZShowcaseMode;
float4 _ZZZGlobalEntityParams; // x = entity_7, y = entity_8, z = entity_13, w = avatarLightAlpha
float4 _ZZZGlobalRimStyle;     // x = heightStyle, y = unused, z = tintStyle, w = lumStyle
float4 _ZZZGlobalRimColor;     // rgb = global rim tint, a = global rim intensity
float4 _ZZZGlobalAmbientColor; // rgb = showcase ambient color, a = ambient blend

// ============================================================================
// Utility Math (matching Blender_ZZZToonShading native DXBC ports)
// ============================================================================
float WWZZZSmooth01(float x)
{
    float t = saturate(x);
    return t * t * (3.0 - 2.0 * t);
}

// Exact RGB -> HSV -> value darken -> RGB used by Outline PS12 & Face Nose Line
// (native_outline.py / native_face.py nose_hsv, preserving 1e-4 epsilons)
half3 WWZZZNativeDarkenHSV(half3 c, half ndlLitFactor)
{
    half r = c.r;
    half g = c.g;
    half b = c.b;

    half k1 = (g < b) ? 0.0h : 1.0h;
    half4 p = lerp(half4(b, g, -1.0h, 0.666666687h), half4(g, b, 0.0h, -0.333333313h), k1);

    half k2 = (r < p.x) ? 0.0h : 1.0h;
    half4 q = lerp(half4(p.x, p.y, p.w, r), half4(r, p.y, p.z, p.x), k2);

    half d = q.x - min(q.w, q.y);
    half h = abs(q.z + (q.w - q.y) / (6.0h * d + 0.0001h));
    half s = d / (q.x + 0.0001h);
    half v = q.x * (0.8h - 0.2h * (1.0h + (q.x - s)));
    v *= ndlLitFactor;

    half3 wave = saturate(abs(frac(h + half3(1.0h, 0.666666687h, 0.333333343h)) * 6.0h - 3.0h) - 1.0h);
    return v * (1.0h + s * (wave - 1.0h));
}

// ============================================================================
// DeferredShadingForCharacter PS26 32^3 Log2 Character LUT Sampling
// ============================================================================
float3 WWZZZApplyCharacterLUT3D(float3 linearRGB, float exposure, float lutSize)
{
    float size = max(lutSize, 2.0);
    // Exact PS26 Log2 encoding from native_color.py
    float3 encoded = saturate(0.0734997839 * log2(max(1e-30, linearRGB * (exposure * 5.55555582) + 0.0479959995)) + 0.386036009);
    float3 uvw = (encoded * (size - 1.0) + 0.5) / size;
    return SAMPLE_TEXTURE3D_LOD(_ZZZCharacterLutTex, sampler_ZZZCharacterLutTex, uvw, 0).rgb;
}

// ============================================================================
// ZZZ Native 5-Material-ID Lookup (M.R slots: ~1.0, 0.7, 0.5, 0.3, 0.0 -> ID 0..4)
// ============================================================================
int WWZZZDecodeMaterialId(float matIdR)
{
    int slot = (int)max(4.0 - floor(saturate(matIdR) * 5.0), 0.0);
    return clamp(slot, 0, 4);
}

// Decode ZZZ N/_LightTex (RG = XY normal, B = shadow bias)
float3 WWZZZDecodeNormalAndBias(float3 lightTexRGB, float bumpScale, bool isBackFace, out float shadowBias)
{
    float2 xy = (lightTexRGB.rg * 2.0 - 1.004) * bumpScale;
    float z = sqrt(saturate(1.0 - dot(xy, xy)));
    // PS1119 flips only N*z on backfaces while retaining T*x and B*y
    z *= isBackFace ? -1.0 : 1.0;
    shadowBias = 2.0 * (2.0 * lightTexRGB.b - 1.0);
    return float3(xy, z);
}

// ============================================================================
// NapAvatarUI PS1119 Seven-Band Shadow Weight Redistribution (native_lighting.py)
// ============================================================================
struct WWZZZShadowTintSet
{
    half3 shallowColor;
    half3 shadowColor;
    half3 shallowTint;
    half3 shallowFadeTint;
    half3 shadowTint;
    half3 shadowFadeTint;
    half3 sssTint;
    half3 frontTint;
};

struct WWZZZShadowResult
{
    half3 rampLight;   // Combined lighting multiplier (dark + bright bands)
    half litFactor;    // [0..1] lit mask for specular / rim masking
    half sssFactor;    // [0..1] subsurface / terminator band factor
};

WWZZZShadowResult WWZZZEvaluateSevenBandShadow(
    float shadowSignal,      // Signed N.L + shadowBias + vertexTilt
    float smoothness,        // Band transition width a (> 1e-5)
    float visibility,        // [0..1] shadow map / self-shadow visibility
    float vertexAlpha,       // Vertex alpha modulation
    WWZZZShadowTintSet tints,
    half3 lightColor,
    float distanceAtten,
    bool useEntityInfoY)
{
    float a = max(smoothness, 1e-4);
    float s = shadowSignal;

    // Raw 7 band weights from NapAvatarUI fragment 156 (native_lighting.py lines 99-109)
    float den = max(2.0 - 3.0 * a, 1e-4);
    float three = 3.0 * s;
    float q = (3.0 + three) / den;
    float u = (1.0 + three - 1.5 * a) / den;
    float v = (three - 1.0 - 4.5 * a) / den;
    float t = (s + 0.333299994) / a + 0.5;
    float m = (s - 0.333299994) / a + 0.5;
    float n = m - 1.0;

    float deep  = saturate(1.0 - q);
    float fade  = saturate(min(1.0 - t, q));
    float sf    = saturate(min(t, 1.0 - u));
    float sh    = saturate(min(1.0 - m, u));
    float ss    = saturate(min(1.0 - n, m));
    float front = saturate(min(n, 1.0 - v));
    float lit   = saturate(v);

    // Entity redistribution driven by visibility
    float entity7 = _ZZZGlobalEntityParams.x > 0.0001 ? _ZZZGlobalEntityParams.x : 1.0;
    float entity8 = _ZZZGlobalEntityParams.y > 0.0001 ? _ZZZGlobalEntityParams.y : 1.0;
    float entity13 = _ZZZGlobalEntityParams.z;
    float avatarAlpha = _ZZZGlobalEntityParams.w > 0.0001 ? _ZZZGlobalEntityParams.w : 1.0;

    float twice = 2.0 * saturate(visibility);
    float rx = saturate(min(twice, 2.0 - twice));
    float ry = saturate(twice - 1.0);
    float rz = saturate(1.0 - twice);

    if (useEntityInfoY)
    {
        float k = avatarAlpha * entity8;
        float ty = rx * k;
        float tz = ry + (rz + rx) * (1.0 - k);
        rz = rz * k + (ty + tz) * (1.0 - entity7);
        rx = ty * entity7;
        ry = tz * entity7;
    }
    else
    {
        rx *= entity8;
        rz *= entity8;
    }

    sf    = sf + rz * (1.0 - deep - fade - sf);
    sh    = sh * (rx + ry);
    ss    = ss * (rx + ry) + (front + lit) * rx;
    front = front * ry;
    lit   = lit * ry;

    float v7x = 1.0 - entity13 * vertexAlpha;
    float df = v7x * deep;
    fade = fade + (1.0 - v7x) * deep;

    // Combine 6 tints into dark / mid / bright terms
    half3 dark = (tints.shadowFadeTint * (half)df + tints.shadowTint * (half)fade) * tints.shadowColor;
    half3 mid = (tints.shallowFadeTint * (half)sf + tints.shallowTint * (half)sh) * tints.shallowColor;
    dark += mid;

    half3 bright = tints.sssTint * (half)ss + tints.frontTint * (half)front + (half)lit;

    float att = distanceAtten + entity8 * (1.0 - distanceAtten);
    half3 scaledLight = lightColor * (half)att;
    half maxComp = max(max(lightColor.r, lightColor.g), lightColor.b);
    half normFactor = min(1.0h, 1.0h / (maxComp + 1e-6h));

    WWZZZShadowResult res;
    res.rampLight = dark * (scaledLight * normFactor) + bright * scaledLight;
    res.litFactor = (half)saturate(lit + front + ss * 0.5);
    res.sssFactor = (half)saturate(ss + sf * 0.25);
    return res;
}

// ============================================================================
// NapAvatarUI HDR Rim Calculation & G-Buffer Encoding (native_lighting.py)
// ============================================================================
float3 WWZZZComputeNativeHDRRim(
    float3 normalWS,
    float3 viewWS,
    float3 lightDirWS,
    float camDistance,
    float skinFlag,
    float hairFlag,
    float3 diffuseRGB,
    float3 f0RGB,
    float metallic,
    float3 rampColor,
    float3 sunColor,
    float3 matRimColor,
    float matRimGain,
    float visibility)
{
    float4 style = _ZZZGlobalRimStyle;
    if (dot(style, style) < 1e-4)
        style = float4(1.0, 0.0, 1.0, 1.0);

    float3 globalRimTint = dot(_ZZZGlobalRimColor.rgb, _ZZZGlobalRimColor.rgb) > 1e-4 ? _ZZZGlobalRimColor.rgb : float3(1.0, 1.0, 1.0);
    float globalRimIntensity = _ZZZGlobalRimColor.a > 1e-4 ? _ZZZGlobalRimColor.a : 1.0;
    float entity8 = _ZZZGlobalEntityParams.y > 0.0001 ? _ZZZGlobalEntityParams.y : 1.0;

    float q = pow(saturate((1.0 - dot(viewWS, lightDirWS)) * 0.5), 2.0);
    float ra = 0.5 + 0.5 * q;

    float z = 0.5 + 0.5 * normalWS.y; // Unity +Y up (Blender +Z up)
    z = WWZZZSmooth01(lerp(z * z, z, skinFlag));
    float z5 = pow(max(z, 0.0), 5.0);
    float zf = lerp(0.7 + 0.3 * z5, 1.0 - 0.5 * z5, skinFlag);
    float height = 0.1 + style.x * (z * zf - 0.1);

    float lit = 0.05 + 0.95 * visibility * saturate(dot(normalWS, lightDirWS));
    float amp = ra * height * lit * saturate(0.6 + visibility + 0.4 * entity8);

    float d = min(1.0, camDistance / 12.0);
    float lower = lerp(0.65, 0.75, skinFlag) - 0.45 * d;
    float fresnel = WWZZZSmooth01((1.0 - saturate(dot(viewWS, normalWS)) - lower) / lerp(0.3, 0.2, skinFlag));

    float grey = dot(sunColor, float3(0.3, 0.6, 0.1));
    float3 chosen = lerp(float3(grey, grey, grey), sunColor, skinFlag);
    float lum = lerp(grey, dot(sunColor, float3(0.33, 0.33, 0.33)), skinFlag);
    float3 sun8 = pow(max(chosen, 0.0), 8.0);
    float3 tint = sun8 * (lum / max(0.01, dot(sun8, float3(0.7, 0.7, 0.7))));
    tint = lerp(rampColor, tint, visibility);
    tint = lerp(tint, rampColor, pow(q, 20.0));
    tint = lerp(rampColor, tint, style.z);

    float diffLum = dot(diffuseRGB, float3(0.33, 0.33, 0.33));
    float k = 0.1 * (1.0 - 0.2 * style.w * diffLum * diffLum);
    float3 dirCol = pow(clamp(diffuseRGB, 0.0, 1.0), 0.2);
    dirCol *= rsqrt(max(6.1035156e-5, dot(dirCol, dirCol)));

    float3 energy = lerp(dirCol * k, f0RGB, metallic) * (48.0 * globalRimIntensity);
    float3 result = tint * energy * matRimColor;

    float fade = 1.0 - 0.7 * saturate(0.2 * camDistance - 1.0);
    result *= amp * fresnel * fade;

    float total = dot(result, float3(1.0, 1.0, 1.0));
    result *= (1.0 + 0.05 * total * total);
    result *= lerp(1.0, 0.2, hairFlag);
    result *= globalRimTint * matRimGain;
    return max(result, 0.0);
}

// Encode HDR rim into [0,1] for G-Buffer (decoded in PS26 via 25 * rim^2)
half3 WWZZZEncodeRim(float3 hdrRim)
{
    return (half3)min(sqrt(max(hdrRim, 0.0)) * 0.2, 1.0);
}

// ============================================================================
// Hair Head-Sphere Highlight Normal (native_head_sphere.py)
// ============================================================================
void WWZZZEvaluateHeadSphere(
    float3 positionWS,
    float3 normalWS,
    float3 lightDirWS,
    float3 sphereCenterWS,
    float sphereRadius,
    out float3 shapeNormal,
    out float shapeMask)
{
    if (sphereRadius <= 1e-4)
    {
        shapeNormal = normalWS;
        shapeMask = sqrt(saturate(dot(normalWS, lightDirWS) * 0.5 + 0.5));
        return;
    }

    float3 delta = positionWS - sphereCenterWS;
    float dist = length(delta);
    float fade = 1.0 - saturate((dist - sphereRadius) * 20.0);
    float3 sphereN = delta / max(dist, 1e-5);
    // Native PS1119 keeps the blended normal unnormalized for shape highlight
    shapeNormal = normalWS + (sphereN - normalWS) * fade;
    shapeMask = sqrt(saturate(dot(shapeNormal, lightDirWS) * 0.5 + 0.5));
}

// ============================================================================
// Hair View-Dependent Eye-Through Transmittance (native_face_layers.py)
// ============================================================================
half WWZZZEvaluateHairTransmittance(float3 headForwardWS, float3 viewWS, half opacity)
{
    float3 fwd = dot(headForwardWS, headForwardWS) > 1e-4 ? normalize(headForwardWS) : float3(0.0, 0.0, 1.0);
    float factor = saturate((dot(fwd, viewWS) - 0.300000012) * 1.42857146);
    return (half)((1.0 - saturate(opacity)) * factor);
}

// ============================================================================
// PS1119 Emission & 8-bit UNORM LUT Exemption Weight (native_emission.py)
// ============================================================================
void WWZZZEvaluateEmission(
    half3 surfaceRGB,
    half3 emissionTint,
    half auxBlue,
    bool sharedMatCapMask,
    out half3 emittedRGB,
    out half lutWeight)
{
    half mask = saturate(auxBlue);
    if (sharedMatCapMask)
        mask = max(0.0h, 1.25h * (mask - 0.2h));

    emittedRGB = surfaceRGB * emissionTint * mask;
    half avg = dot(emittedRGB, half3(0.3333h, 0.3333h, 0.3333h));
    half encoded = round(255.0h * saturate(avg)) / 255.0h;
    lutWeight = 1.0h - encoded;
}

// ============================================================================
// View-Space MatCap UV & Blending
// ============================================================================
float2 WWZZZGetMatCapUV(float3 normalWS)
{
    float3 normalVS = TransformWorldToViewDir(normalWS, true);
    return normalVS.xy * 0.5 + 0.5;
}

// ============================================================================
// Stylized GGX Specular (compatible with both ZZZ metallic/gloss and Kobeni)
// ============================================================================
half3 WWZZZEvaluateToonSpecular(
    float3 normalWS,
    float3 viewWS,
    float3 lightDirWS,
    half3 lightColor,
    half3 albedo,
    half metallic,
    half smoothness,
    half specMask,
    half specIntensity,
    half3 specColor,
    half litMask)
{
    float3 halfDir = SafeNormalize(lightDirWS + viewWS);
    float ndh = saturate(dot(normalWS, halfDir));
    float ndl = saturate(dot(normalWS, lightDirWS));

    float roughness = max(1.0 - smoothness, 0.06);
    float specPow = exp2(lerp(2.0, 9.5, smoothness));
    float specRaw = pow(ndh, specPow);

    // Subtle toon step + crisp highlight blend
    float stepBand = smoothstep(0.32, 0.32 + roughness * 0.38, specRaw);
    float specTerm = lerp(specRaw * (0.25 + smoothness * 1.2), stepBand, 0.45);

    half3 f0 = lerp(specColor, albedo * specColor * 1.35h, metallic);
    return f0 * lightColor * (half)(specTerm * specMask * specIntensity * lerp(0.18, 1.0, litMask) * smoothstep(0.0, 0.15, ndl));
}

// ============================================================================
// Additional URP Lights (LookDev neon / spot / in-game dynamic lights)
// ============================================================================
half3 WWZZZEvaluateAdditionalLights(
    half3 albedo,
    float3 positionWS,
    float3 normalWS,
    float3 viewWS,
    half smoothness,
    half metallic,
    half4 shadowMask,
    half specIntensity)
{
    half3 result = half3(0.0h, 0.0h, 0.0h);
#if defined(_ADDITIONAL_LIGHTS)
    InputData dummyInput = (InputData)0;
    dummyInput.positionWS = positionWS;
    dummyInput.normalWS = normalWS;
    uint lightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(lightCount)
        Light light = GetAdditionalLight(lightIndex, positionWS, shadowMask);
        half atten = light.distanceAttenuation * light.shadowAttenuation;
        half ndl = saturate(dot(normalWS, light.direction) * 0.5h + 0.5h);
        half toonStep = smoothstep(0.28h, 0.62h, ndl);
        result += albedo * light.color * (atten * toonStep * 0.85h);

        float3 halfDir = SafeNormalize(light.direction + viewWS);
        float spec = pow(saturate(dot(normalWS, halfDir)), exp2(lerp(2.0, 8.0, smoothness)));
        result += lerp(half3(1.0h, 1.0h, 1.0h), albedo, metallic) * light.color * (half)(spec * atten * specIntensity * 0.25);
    LIGHT_LOOP_END
#endif
    return result;
}

// ============================================================================
// Environment Ambient Helper (supports Showcase flat ambient & URP SH)
// ============================================================================
half3 WWZZZEvaluateAmbient(half3 albedo, half3 bakedSH, half3 customAmbient, half ambientWeight, half shadowDarken)
{
    half3 envSH = max(bakedSH, half3(0.05h, 0.05h, 0.05h));
    half3 globalShowcaseAmb = _ZZZGlobalAmbientColor.rgb;
    half3 chosenAmb = lerp(envSH, globalShowcaseAmb, saturate(_ZZZGlobalAmbientColor.a));
    half3 finalAmb = lerp(chosenAmb, customAmbient, saturate(ambientWeight));
    return albedo * finalAmb * shadowDarken;
}

#endif
