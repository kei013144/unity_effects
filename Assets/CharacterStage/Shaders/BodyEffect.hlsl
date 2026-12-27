#ifndef BODY_EFFECT_INCLUDED
#define BODY_EFFECT_INCLUDED

// 体の見た目を変える表現の共通部品。元のマテリアルの絵を引き継ぎ、_SandCut で消えた部分を捨てる
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Assets/SandDissolve/Shaders/SandCut.hlsl"

TEXTURE2D(_BaseMap);
SAMPLER(sampler_BaseMap);
float4 _BaseMap_ST;
half4 _BaseColor;
half _AlphaCutoff;

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;

    // xyz = 割れる前の位置、w = 割れた断面なら 1。破片のメッシュだけが持つ
    float4 rest : TEXCOORD1;
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS : TEXCOORD1;
    float2 uv : TEXCOORD2;
    float4 rest : TEXCOORD3;
};

Varyings Vert(Attributes input)
{
    Varyings output;
    output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
    output.positionCS = TransformWorldToHClip(output.positionWS);
    output.normalWS = TransformObjectToWorldNormal(input.normalOS);
    output.uv = input.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
#if defined(_DEBRIS)
    output.rest = input.rest;
#else
    output.rest = float4(output.positionWS, 0.0);
#endif
    return output;
}

half4 SampleBaseAndClip(Varyings input)
{
    half4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
    clip(color.a - _AlphaCutoff);
#if !defined(_DEBRIS)
    if (_SandCutEnabled > 0.5)
        clip(GetCutY(input.positionWS.xz) - input.positionWS.y);
#endif
    return color;
}

#if defined(BODY_PASS_SHADOW)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

float3 _LightDirection;
float3 _LightPosition;

Varyings ShadowVert(Attributes input)
{
    Varyings output = Vert(input);
#if _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 lightDirectionWS = normalize(_LightPosition - output.positionWS);
#else
    float3 lightDirectionWS = _LightDirection;
#endif
    float3 biased = ApplyShadowBias(output.positionWS, output.normalWS, lightDirectionWS);
    output.positionCS = ApplyShadowClamping(TransformWorldToHClip(biased));
    return output;
}

half4 ShadowFrag(Varyings input) : SV_Target
{
    SampleBaseAndClip(input);
    return 0;
}
#endif

#if defined(BODY_PASS_DEPTH)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

half DepthFrag(Varyings input) : SV_Target
{
    SampleBaseAndClip(input);
    return input.positionCS.z;
}

half4 DepthNormalsFrag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
{
    SampleBaseAndClip(input);
    return half4(PackNormalWSToTexture(normalize(input.normalWS) * (isFrontFace ? 1.0 : -1.0)), 0.0);
}
#endif

#endif
