#ifndef SAND_LIGHTING_INCLUDED
#define SAND_LIGHTING_INCLUDED

// 砂山・粒・砂になった体が共有するライティング
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

half4 ShadeSand(float4 positionCS, float3 positionWS, float3 normalWS, half3 albedo, half smoothness)
{
    SurfaceData surfaceData = (SurfaceData)0;
    surfaceData.albedo = albedo;
    surfaceData.smoothness = smoothness;
    surfaceData.occlusion = 1.0;
    surfaceData.alpha = 1.0;

    InputData inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.positionCS = positionCS;
    inputData.normalWS = normalWS;
    inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(positionWS);
    inputData.shadowCoord = TransformWorldToShadowCoord(positionWS);
    inputData.bakedGI = SampleSH(normalWS);
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    inputData.shadowMask = half4(1, 1, 1, 1);
    inputData.preExposureMultiplier = GetPreExposureMultiplier();

    half3 color = UniversalFragmentPBR(inputData, surfaceData, false, true, false, false, true, false, true).rgb;
    return half4(ClampExposed(inputData.preExposureMultiplier * color), 1.0);
}

#endif
