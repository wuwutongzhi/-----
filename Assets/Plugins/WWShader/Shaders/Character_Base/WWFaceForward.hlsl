#ifndef WW_FACE_FORWARD_INCLUDED
#define WW_FACE_FORWARD_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

struct FaceAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct FaceVaryings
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

FaceVaryings FaceVertex(FaceAttributes input)
{
    FaceVaryings output = (FaceVaryings)0;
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
    output.vertexLighting = VertexLighting(output.positionWS, output.normalWS);
#endif
    return output;
}

// The authored map stores the threshold above which each texel receives light.
half FaceSDFLight(float2 uv, float3 planarLight, float3 forward, float3 right, out half coverage)
{
    float horizontalLength = length(planarLight);
    float3 direction = planarLight / max(horizontalLength, 0.0001);
    float angle = acos(clamp(dot(forward, direction), -1.0, 1.0));
    float frontToBack = angle * INV_PI;
    float width = _FaceSDFSoftness * 0.5;
    float threshold = lerp(1.0 + width, -width, frontToBack);

    // The cheeks are asymmetric in the map. Areas outside both sides keep normal PBR lighting.
    float original = SAMPLE_TEXTURE2D(_FaceSDF, sampler_FaceSDF, uv).r;
    float mirrored = SAMPLE_TEXTURE2D(_FaceSDF, sampler_FaceSDF, float2(1.0 - uv.x, uv.y)).r;
    coverage = smoothstep(0.005, 0.04, max(original, mirrored));

    bool mirror = dot(right, direction) < 0.0;
    float faceThreshold = (mirror != (_FaceFlipSDF > 0.5)) ? mirrored : original;
    return smoothstep(faceThreshold - width, faceThreshold + width, threshold);
}

half3 EvaluateFaceMainLight(BRDFData brdf, InputData input, Light mainLight, float2 uv)
{
    half3 pbr = LightingPhysicallyBased(brdf, mainLight, input.normalWS, input.viewDirectionWS);
    if (_FaceSDFStrength <= 0.0)
        return pbr;

    float3 forward = _FaceForwardWS.xyz;
    float3 up = _FaceUpWS.xyz;
    float3 right = cross(up, forward);
    if (dot(right, right) < 0.0001)
    {
        forward = TransformObjectToWorldDir(float3(0, 0, 1));
        up = TransformObjectToWorldDir(float3(0, 1, 0));
        right = cross(up, forward);
    }
    up = normalize(up);
    right = normalize(right);
    forward = cross(right, up);
    float3 lightDirection = mainLight.direction;
    float3 planarLight = lightDirection - up * dot(up, lightDirection);

    half coverage;
    half lit = FaceSDFLight(uv, planarLight, forward, right, coverage);
    half3 faceResponse = lerp(_FaceShadowTint.rgb, half3(1, 1, 1), lit);
    half nDotL = saturate(dot(input.normalWS, mainLight.direction));
    half castShadow = lerp(1.0, mainLight.shadowAttenuation, _FaceRealtimeShadowStrength);
    half3 diffuseEnergy = brdf.diffuse * mainLight.color * mainLight.distanceAttenuation;
    half3 pbrDiffuse = diffuseEnergy * (nDotL * mainLight.shadowAttenuation);
    half3 faceDiffuse = diffuseEnergy * faceResponse * castShadow;

    // A nearly vertical light has no stable left or right side. Blend back to PBR there.
    half strength = _FaceSDFStrength * coverage * smoothstep(0.05, 0.35, length(planarLight));
    return pbr + (faceDiffuse - pbrDiffuse) * strength;
}

void FaceFragment(
    FaceVaryings varying,
    out half4 outColor : SV_Target0
#if defined(_WRITE_RENDERING_LAYERS)
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varying);

    SurfaceData surface = (SurfaceData)0;
    float2 baseUV = TRANSFORM_TEX(varying.uv, _BaseMap);
    surface.albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, baseUV).rgb * _BaseColor.rgb;
    surface.smoothness = _Smoothness;
    surface.occlusion = 1.0;
    surface.alpha = 1.0;

    InputData input = (InputData)0;
    input.positionWS = varying.positionWS;
    input.normalWS = NormalizeNormalPerPixel(varying.normalWS);
    input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(varying.positionWS);
    input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(varying.positionCS);
    input.bakedGI = SampleSHPixel(varying.vertexSH, input.normalWS);
    input.fogCoord = InitializeInputDataFog(float4(varying.positionWS, 1), varying.fogFactor);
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

    LightingData light = CreateLightingData(input, surface);
    light.giColor = GlobalIllumination(brdf, (BRDFData)0, 0, input.bakedGI,
        ao.indirectAmbientOcclusion, input.positionWS, input.normalWS,
        input.viewDirectionWS, input.normalizedScreenSpaceUV);

    uint meshLayers = GetMeshRenderingLayer();
#if defined(_LIGHT_LAYERS)
    if (IsMatchingLightLayer(mainLight.layerMask, meshLayers))
#endif
        light.mainLightColor = EvaluateFaceMainLight(brdf, input, mainLight, varying.uv);

#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light additionalLight = GetAdditionalLight(lightIndex, input, shadowMask, ao);
    #if defined(_LIGHT_LAYERS)
        if (IsMatchingLightLayer(additionalLight.layerMask, meshLayers))
    #endif
            light.additionalLightsColor += LightingPhysicallyBased(
                brdf, additionalLight, input.normalWS, input.viewDirectionWS);
    LIGHT_LOOP_END
#endif
#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    light.vertexLightingColor += varying.vertexLighting * brdf.diffuse;
#endif

    half4 color = CalculateFinalColor(light, surface.alpha);
    outColor = half4(MixFog(color.rgb, input.fogCoord), surface.alpha);
#if defined(_WRITE_RENDERING_LAYERS)
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
