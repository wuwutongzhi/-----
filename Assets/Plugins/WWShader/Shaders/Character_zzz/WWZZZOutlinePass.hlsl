#ifndef WW_ZZZ_OUTLINE_PASS_INCLUDED
#define WW_ZZZ_OUTLINE_PASS_INCLUDED

#include "WWZZZCommon.hlsl"

struct WWZZZOutlineAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv0 : TEXCOORD0;
    float4 uv3 : TEXCOORD3;   // Optional baked tangent-space smooth normal (ZZZ / SmoothNormalBaker)
    half4 color : COLOR;      // Optional ZZZ vertex color (R = width weight, G = Z bias)
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct WWZZZOutlineVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 normalWS : TEXCOORD1;
    half3 vertexSH : TEXCOORD2;
    half fogFactor : TEXCOORD3;
    UNITY_VERTEX_OUTPUT_STEREO
};

float3 WWZZZResolveOutlineNormalOS(WWZZZOutlineAttributes input)
{
    // If baked smooth normal is enabled and valid in UV3, decode it in tangent space
    if (_OutlineUseBakedNormal > 0.5h && dot(input.uv3.xyz, input.uv3.xyz) > 0.001)
    {
        float3 nOS = normalize(input.normalOS);
        float3 tOS = normalize(input.tangentOS.xyz - nOS * dot(nOS, input.tangentOS.xyz));
        float3 bOS = normalize(cross(nOS, tOS) * input.tangentOS.w);
        float3 bakedTS = normalize(input.uv3.xyz);
        return normalize(tOS * bakedTS.x + bOS * bakedTS.y + nOS * bakedTS.z);
    }
    return normalize(input.normalOS);
}

WWZZZOutlineVaryings WWZZZOutlineVertex(WWZZZOutlineAttributes input)
{
    WWZZZOutlineVaryings output = (WWZZZOutlineVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    if (_OutlineWidth <= 0.0001h)
    {
        output.positionCS = float4(0.0, 0.0, 0.0, 0.0);
        return output;
    }

    float3 outlineNormalOS = WWZZZResolveOutlineNormalOS(input);
    float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
    float3 normalWS = TransformObjectToWorldNormal(outlineNormalOS);

    // Optional ZZZ vertex color R width modulation (default 1.0 when vertex color absent/white)
    float vtxWidthWeight = lerp(1.0, saturate((float)input.color.r * 2.0), saturate((float)_OutlineVertexColorWeight));

    // Distance-stabilized screen-friendly width expansion (ZZZ VS4 inspired)
    float camDist = distance(GetCameraPositionWS(), posWS);
    float distScale = lerp(1.0, clamp(camDist, 0.4, max((float)_OutlineMaxDistance, 0.6)), saturate((float)_OutlineDistanceScale));
    float widthMeters = (float)_OutlineWidth * 0.0035 * distScale * vtxWidthWeight;

    posWS += normalWS * widthMeters;

    // Optional Z-offset along view ray (prevents hair/face outline poking)
    float3 viewDirWS = SafeNormalize(GetCameraPositionWS() - posWS);
    float zBias = (float)_OutlineZOffset * 0.005 * lerp(1.0, (float)input.color.g, saturate((float)_OutlineVertexColorWeight));
    posWS -= viewDirWS * zBias;

    output.positionCS = TransformWorldToHClip(posWS);
    output.uv = TRANSFORM_TEX(input.uv0, _BaseMap);
    output.normalWS = normalWS;
    output.vertexSH = SampleSHVertex(normalWS);

#if !defined(_FOG_FRAGMENT)
    output.fogFactor = ComputeFogFactor(output.positionCS.z);
#endif
    return output;
}

half4 WWZZZOutlineFragment(WWZZZOutlineVaryings varying) : SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varying);

    half3 diffuse = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, varying.uv).rgb * _BaseColor.rgb;
    half3 outlineTint = _OutlineColor.rgb;
    half outlineAlpha = _OutlineColor.a;

#if defined(_ZZZ_NATIVE_MAPS) && defined(WW_ZZZ_HAS_MATERIAL_ID)
    half matIdR = SAMPLE_TEXTURE2D(_OtherDataTex, sampler_OtherDataTex, varying.uv).r;
    int slot = WWZZZDecodeMaterialId(matIdR);
    if (slot == 1)      { outlineTint = _OutlineColor2.rgb; outlineAlpha = _OutlineColor2.a; }
    else if (slot == 2) { outlineTint = _OutlineColor3.rgb; outlineAlpha = _OutlineColor3.a; }
    else if (slot == 3) { outlineTint = _OutlineColor4.rgb; outlineAlpha = _OutlineColor4.a; }
    else if (slot == 4) { outlineTint = _OutlineColor5.rgb; outlineAlpha = _OutlineColor5.a; }
#endif

    // Exact Outline PS12 colour math (native_outline.py)
    Light mainLight = GetMainLight();
    half ndl = dot(normalize(varying.normalWS), mainLight.direction);
    half litFactor = 0.5h + 0.5h * saturate(10.000001h * (ndl - 0.28h));

    half3 surface = lerp(half3(1.0h, 1.0h, 1.0h), diffuse, outlineAlpha);
    half3 hsvDarkened = WWZZZNativeDarkenHSV(surface, litFactor);
    half3 rgb = hsvDarkened * outlineTint;

    // Light color normalization matching PS12
    half3 lightCol = mainLight.color;
    half maxL = max(lightCol.r, max(lightCol.g, lightCol.b));
    half3 normLight = lightCol / max(1.0h, maxL);

    half3 amb = max(varying.vertexSH, half3(0.12h, 0.12h, 0.12h));
    half3 litOutline = rgb * normLight * 0.78h + rgb * amb * 0.45h;
    half3 finalCol = lerp(rgb, litOutline, _OutlineLit);

    finalCol = MixFog(finalCol, varying.fogFactor);
    return half4(finalCol, 1.0h);
}

#endif
