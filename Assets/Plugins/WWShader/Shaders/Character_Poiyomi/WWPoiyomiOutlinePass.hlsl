#ifndef WW_POIYOMI_OUTLINE_PASS_INCLUDED
#define WW_POIYOMI_OUTLINE_PASS_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

struct WWPoiOutlineAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct WWPoiOutlineVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    half3 vertexSH : TEXCOORD1;
    half fogFactor : TEXCOORD2;
    UNITY_VERTEX_OUTPUT_STEREO
};

WWPoiOutlineVaryings WWPoiOutlineVertex(WWPoiOutlineAttributes input)
{
    WWPoiOutlineVaryings output = (WWPoiOutlineVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    // Collapse degenerate outline geometry cleanly when outline width is zero.
    if (_OutlineWidth <= 0.0001h)
    {
        output.positionCS = float4(0.0, 0.0, 0.0, 0.0);
        return output;
    }

    float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
    float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

    // Poiyomi-style distance-stabilized outline expansion (1.0 = 1cm, 0.1 = 1mm).
    float camDist = distance(GetCameraPositionWS(), posWS);
    float distScale = lerp(1.0, clamp(camDist, 0.35, max((float)_OutlineMaxDistance, 0.5)), saturate((float)_OutlineDistanceScale));
    float widthMeters = (float)_OutlineWidth * 0.01 * distScale;

    posWS += normalWS * widthMeters;
    output.positionCS = TransformWorldToHClip(posWS);
    output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
    output.vertexSH = SampleSHVertex(normalWS);

#if !defined(_FOG_FRAGMENT)
    output.fogFactor = ComputeFogFactor(output.positionCS.z);
#endif
    return output;
}

half4 WWPoiOutlineFragment(WWPoiOutlineVaryings varying) : SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varying);

    half3 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, varying.uv).rgb * _BaseColor.rgb;
    half3 outlineCol = lerp(_OutlineColor.rgb, _OutlineColor.rgb * baseTex, _OutlineTintMix);

    if (_OutlineLit > 0.001h)
    {
        Light mainLight = GetMainLight();
        half3 lightTint = saturate(varying.vertexSH + mainLight.color * 0.75h);
        lightTint = max(lightTint, half3(0.35h, 0.35h, 0.35h));
        outlineCol *= lerp(half3(1.0h, 1.0h, 1.0h), lightTint, _OutlineLit);
    }

    outlineCol = MixFog(outlineCol, varying.fogFactor);
    return half4(outlineCol, 1.0h);
}

#endif
