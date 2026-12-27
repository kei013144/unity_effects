#ifndef SAND_DISSOLVE_COMMON_INCLUDED
#define SAND_DISSOLVE_COMMON_INCLUDED

// 全パス共通の部品。本体・影・深度のどのパスも、同じ計算で同じ場所を消す
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Assets/SandDissolve/Shaders/SandNoise.hlsl"

CBUFFER_START(UnityPerMaterial)
    half4 _BaseColor;
    half4 _EdgeColor;
    half _Smoothness;
    float _Progress;
    float _HeightMin;
    float _HeightMax;
    float _NoiseScale;
    float _NoiseStrength;
    float _GrainScale;
    float _GrainRatio;
    float _EdgeWidth;
    float _EdgeIntensity;
    float _FromBottom;
    float _Stretch;
    float _StretchHeight;
    float _StretchThinness;
CBUFFER_END

// 高さを 0（足元）〜 1（頭）に直す
float GetHeight01(float3 positionOS)
{
    return saturate((positionOS.y - _HeightMin) / max(_HeightMax - _HeightMin, 1e-4));
}

// 体を上へ引き伸ばして細くする。_Stretch が 0 なら元の形のまま
// 頭ほど先に伸び、足元は遅れて付いてくる。法線は伸ばす前のものを使うので、陰影は近似
float3 ApplyStretch(float3 positionOS)
{
    float height = GetHeight01(positionOS);
    float amount = smoothstep(0.0, 1.0, saturate(_Stretch * 2.0 - (1.0 - height)));
    positionOS.xz *= 1.0 - amount * _StretchThinness;
    positionOS.y += amount * height * _StretchHeight;
    return positionOS;
}

// 消える境目までの距離。マイナスなら消えている、0 付近が境目、プラスなら残っている
float GetDissolveDistance(float3 positionOS)
{
    // 上から消すか、下から消すか
    float height = GetHeight01(positionOS);
    height = lerp(height, 1.0 - height, _FromBottom);

    // 大きなうねりと、砂粒くらいの細かいばらつきを混ぜる
    float wave = ValueNoise(positionOS * _NoiseScale);
    float grain = Hash31(floor(positionOS * _GrainScale) + 100.0);
    float noise = lerp(wave, grain, _GrainRatio) - 0.5;

    // Progress が 0 なら全部残り、1 なら全部消えるよう、ノイズと光る幅のぶん範囲を広げる
    float margin = 0.5 * _NoiseStrength;
    float border = lerp(1.0 + margin + _EdgeWidth + 0.001, -margin - 0.001, _Progress);
    return border - (height + noise * _NoiseStrength);
}

// 境目より上の画素を捨てる
void ClipDissolve(float3 positionOS)
{
    clip(GetDissolveDistance(positionOS));
}

#endif
