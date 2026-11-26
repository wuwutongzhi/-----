#ifndef WW_ZZZ_AUX_PASS_INCLUDED
#define WW_ZZZ_AUX_PASS_INCLUDED

#include "WWZZZCommon.hlsl"

// ============================================================================
// Auxiliary G-Buffer Pass (LightMode = "ZZZAuxData")
// Runs at 1x non-MSAA after Opaques so Deferred Character LUT, Screen-Space
// Depth Rim (PS26), and Eye-Through-Hair Composite work cleanly alongside
// URP 8x MSAA without MRT format conflicts.
//
// MRT Outputs:
//   SV_Target0 (RGBA16F): rgb = Encoded HDR Rim, a = LUT Weight (1 = full LUT, 0 = exempt)
//   SV_Target1 (RGBA16F): xy  = View-space cross(N, V), z = saturate(NdotV), w = Rim Width Scale
//   SV_Target2 (RGBA8)  : r   = Skin Flag, g = Rim Surface Enable, b = Hair Transmittance, a = Character Mask
// ============================================================================

struct WWZZZAuxAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv0 : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct WWZZZAuxVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS : TEXCOORD1;
    float4 tangentWS : TEXCOORD2;
    float2 uv : TEXCOORD3;
    UNITY_VERTEX_OUTPUT_STEREO
};

struct WWZZZAuxOutput
{
    half4 rimAndLut : SV_Target0;
    half4 rimGeometry : SV_Target1;
    half4 masks : SV_Target2;
};

WWZZZAuxVaryings WWZZZAuxVertex(WWZZZAuxAttributes input)
{
    WWZZZAuxVaryings output = (WWZZZAuxVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs nrm = GetVertexNormalInputs(input.normalOS, input.tangentOS);

    output.positionCS = pos.positionCS;
    output.positionWS = pos.positionWS;
    output.normalWS = nrm.normalWS;
    output.tangentWS = float4(nrm.tangentWS, input.tangentOS.w * GetOddNegativeScale());
    output.uv = TRANSFORM_TEX(input.uv0, _BaseMap);
    return output;
}

WWZZZAuxOutput WWZZZAuxFragment(WWZZZAuxVaryings varying, bool isFrontFace : SV_IsFrontFace)
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varying);

    float3 normalWS = normalize(varying.normalWS);
    if (!isFrontFace)
        normalWS = -normalWS;

    float3 viewWS = GetWorldSpaceNormalizeViewDir(varying.positionWS);
    float camDist = distance(GetCameraPositionWS(), varying.positionWS);
    Light mainLight = GetMainLight();

    half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, varying.uv).rgb * _BaseColor.rgb;
    float skinFlag = 0.0;
    float hairFlag = 0.0;
    float rimSurface = _RimSurfaceEnable;
    float rimWidthScale = max(_RimWidthScale, 0.05);
    float metallic = 0.0;
    half lutWeight = _CharacterLutWeight;
    half hairTransmittance = 0.0h;

#if defined(WW_ZZZ_KIND_BODY)
    skinFlag = _IsSkinMaterial;
    metallic = _Metallic;
    #if defined(_ZZZ_NATIVE_MAPS)
        half4 otherM = SAMPLE_TEXTURE2D(_OtherDataTex, sampler_OtherDataTex, varying.uv);
        half4 otherA = SAMPLE_TEXTURE2D(_OtherDataTex2, sampler_OtherDataTex2, varying.uv);
        int matId = WWZZZDecodeMaterialId(otherM.r);
        skinFlag = (abs((float)matId - _SkinMatId) < 0.25) ? 1.0 : 0.0;
        metallic = otherM.g * _Metallic;
        rimWidthScale *= lerp(0.5, 1.5, otherA.g);
        if (_UseEmission > 0.5h)
        {
            half3 dummyEmit;
            half emitLutW;
            WWZZZEvaluateEmission(albedo, _EmissionColor.rgb, otherA.b, _UseMatCap > 0.5h, dummyEmit, emitLutW);
            lutWeight *= emitLutW;
        }
    #elif defined(_ZZZ_STANDARD_MAPS)
        metallic = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, varying.uv).r * _Metallic;
    #endif
#elif defined(WW_ZZZ_KIND_FACE)
    skinFlag = 1.0;
#elif defined(WW_ZZZ_KIND_HAIR)
    hairFlag = 1.0;
    half hairOpacity = _HairEyeOcclusion;
    #if defined(_ZZZ_NATIVE_MAPS)
        hairOpacity = SAMPLE_TEXTURE2D(_OtherDataTex2, sampler_OtherDataTex2, varying.uv).r;
    #endif
    hairTransmittance = _HairEyeThroughStrength * WWZZZEvaluateHairTransmittance(_FaceForwardWS.xyz, viewWS, hairOpacity);
#elif defined(WW_ZZZ_KIND_EYE)
    rimSurface = 0.0;
#endif

    half3 f0 = lerp(half3(0.04h, 0.04h, 0.04h), albedo, (half)metallic);
    float3 hdrRim = float3(0.0, 0.0, 0.0);
    if (rimSurface > 0.01)
    {
        hdrRim = WWZZZComputeNativeHDRRim(
            normalWS,
            viewWS,
            mainLight.direction,
            camDist,
            skinFlag,
            hairFlag,
            albedo,
            f0,
            metallic,
            albedo,
            mainLight.color,
            _RimColor.rgb,
            _RimGain,
            1.0);
    }

    // View-space cross(N, V) used by PS26 depth rim tap orientation
    // Unity view space looks down -Z just like Blender camera space
    float3 crossVS = TransformWorldToViewDir(cross(normalWS, viewWS), false);
    float ndv = saturate(dot(normalWS, viewWS));

    WWZZZAuxOutput o;
    o.rimAndLut = half4(WWZZZEncodeRim(hdrRim), lutWeight);
    o.rimGeometry = half4((half)crossVS.x, (half)crossVS.y, (half)ndv, (half)rimWidthScale);
    o.masks = half4((half)skinFlag, (half)rimSurface, hairTransmittance, 1.0h);
    return o;
}

#endif
