#ifndef WW_SOFT_CONTACT_DEFORM_INCLUDED
#define WW_SOFT_CONTACT_DEFORM_INCLUDED

float WWSoftContactFalloff(float2 offset)
{
    // A rounded profile with a flat slope at the center and at the edge.
    float weight = saturate(1.0 - dot(offset, offset));
    return weight * weight * weight;
}

float3 WWSoftContactOffset(float3 positionWS, float3 normalWS, float mask, out float pressure)
{
    float3 contactNormal = _SoftContactNormal.xyz;
    float3 axis = _SoftContactAxis.xyz;
    float3 across = cross(contactNormal, axis);
    float3 delta = positionWS - _SoftContactCenter.xyz;
    float radius = _SoftContactCenter.w;
    float2 patch = float2(dot(delta, axis), dot(delta, across)) / radius;
    float height = dot(delta, contactNormal);
    float facing = smoothstep(0.18, 0.7, dot(normalWS, contactNormal));
    float weight = _SoftContactNormal.w * mask * facing;
    weight *= 1.0 - smoothstep(radius * 0.28, radius * 0.86, abs(height));

    // Drag slightly stretches the footprint and carries nearby skin along with it.
    float2 pull = float2(dot(_SoftContactPull.xyz, axis), dot(_SoftContactPull.xyz, across)) / radius;
    float2 stretched = patch - pull * (0.25 + max(0.0, dot(patch, pull)));
    float core = WWSoftContactFalloff(stretched);
    float border = length(stretched);
    float rim = smoothstep(0.27, 0.58, border) * (1.0 - smoothstep(0.58, 1.05, border));
    float press = -core + 0.16 * rim;

    // Two finger pads press inward while the skin caught between them rises.
    float2 finger = float2(stretched.x, stretched.y * 1.08);
    float left = WWSoftContactFalloff((finger + float2(0.48, 0)) / float2(0.47, 0.72));
    float right = WWSoftContactFalloff((finger - float2(0.48, 0)) / float2(0.47, 0.72));
    float ridge = WWSoftContactFalloff(finger / float2(0.52, 0.78));
    float pinch = 0.62 * ridge - 0.69 * (left + right);
    float squeeze = 0.27 * (left - right) - 0.40 * finger.x * ridge;
    float mode = _SoftContactAxis.w;
    float amount = _SoftContactPull.w * weight;
    pressure = weight * lerp(core, max(0.65 * ridge, left + right), mode);

    return (contactNormal * lerp(press, pinch, mode) + axis * (squeeze * mode)) * amount
        + _SoftContactPull.xyz * weight * WWSoftContactFalloff(patch * 0.88);
}

bool WWSoftContactDeform(inout float3 positionWS, inout float3 normalWS, float2 uv, out float pressure)
{
    pressure = 0.0;
    float3 delta = positionWS - _SoftContactCenter.xyz;
    if (_SoftContactNormal.w <= 0.0 || dot(delta, delta) > 2.56 * _SoftContactCenter.w * _SoftContactCenter.w)
        return false;

    float mask = SAMPLE_TEXTURE2D_LOD(_SoftMask, sampler_SoftMask, TRANSFORM_TEX(uv, _SoftMask), 0).r;
    if (mask <= 0.0)
        return false;
    float3 offset = WWSoftContactOffset(positionWS, normalWS, mask, pressure);

    // Differentiate the same deformation used for the silhouette so grazing light follows it.
    float3 reference = abs(normalWS.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0);
    float3 tangent = normalize(cross(reference, normalWS));
    float3 bitangent = cross(normalWS, tangent);
    float stepSize = max(0.0002, _SoftContactCenter.w * 0.025);
    float ignored;
    float3 du = tangent * stepSize + WWSoftContactOffset(positionWS + tangent * stepSize, normalWS, mask, ignored) - offset;
    float3 dv = bitangent * stepSize + WWSoftContactOffset(positionWS + bitangent * stepSize, normalWS, mask, ignored) - offset;
    normalWS = normalize(cross(du, dv));
    positionWS += offset;
    return true;
}

#endif
