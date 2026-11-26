#ifndef WW_STOCKING_CUFF_CONTACT_INCLUDED
#define WW_STOCKING_CUFF_CONTACT_INCLUDED

float4 _LeftSkinCuffWS;
float4 _LeftSkinAxisWS;
float4 _RightSkinCuffWS;
float4 _RightSkinAxisWS;
float _SkinCuffWidth;

float WWCuffSkinBand(float3 positionWS, float4 center, float4 axis, out float3 outward)
{
    float3 delta = positionWS - center.xyz;
    float height = dot(delta, axis.xyz);
    float3 radial = delta - height * axis.xyz;
    float distanceFromAxis = length(radial);
    outward = radial / max(distanceFromAxis, 0.001);
    float width = max(_SkinCuffWidth, 0.001);
    float aroundLeg = 1.0 - smoothstep(0.012, 0.030, abs(distanceFromAxis - center.w));
    float contact = 1.0 - smoothstep(0.0, width * 0.72, abs(height - width * 0.16));
    return aroundLeg * contact;
}

float3 WWCuffSkinOffset(float3 positionWS, float4 center, float4 axis)
{
    float3 outward;
    float contact = WWCuffSkinBand(positionWS, center, axis, outward);
    float height = dot(positionWS - center.xyz, axis.xyz);
    float shoulder = 1.0 - smoothstep(0.0, max(_SkinCuffWidth, 0.001),
        abs(height - _SkinCuffWidth * 0.96));
    return outward * axis.w * (shoulder * contact * 0.22 - contact);
}

float3 WWApplyCuffSkin(float3 positionWS)
{
    return positionWS + WWCuffSkinOffset(positionWS, _LeftSkinCuffWS, _LeftSkinAxisWS)
        + WWCuffSkinOffset(positionWS, _RightSkinCuffWS, _RightSkinAxisWS);
}

float3 WWApplyCuffSkinObject(float3 positionOS)
{
    return TransformWorldToObject(WWApplyCuffSkin(TransformObjectToWorld(positionOS)));
}

half3 WWShadeCuffSkin(float3 positionWS, half3 color)
{
    float3 outward;
    float left = WWCuffSkinBand(positionWS, _LeftSkinCuffWS, _LeftSkinAxisWS, outward) * _LeftSkinAxisWS.w;
    float right = WWCuffSkinBand(positionWS, _RightSkinCuffWS, _RightSkinAxisWS, outward) * _RightSkinAxisWS.w;
    half pressure = saturate(max(left, right) * 160.0);
    return lerp(color, color * half3(0.98, 0.79, 0.77), pressure);
}

#endif
