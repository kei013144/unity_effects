#ifndef GRASSLAND_INCLUDED
#define GRASSLAND_INCLUDED

// 草、地面、空、コンピュートシェーダーが共有する計算。URP には依存しない

// HillShape.cs の k_waveCount と合わせる
#define HILL_WAVE_COUNT 5

// 丘を作る波。xy が波の向きと細かさ（ラジアン/m）、z が高さ（m）
float4 _HillWaves[HILL_WAVE_COUNT];

// 風。xy が向き、z が突風の進む速さ（m/s）、w が強さ
float4 _GrassWind;
float _GrassSeconds;

// 太陽のある向きと光の色
float3 _SunDirection;
float3 _SunColor;

// 空の色。真上、地平線、太陽の周り
float3 _SkyZenith;
float3 _SkyHorizon;
float3 _SkyGlow;

// かすみが濃くなるまでの距離（m）
float _HazeDistance;

// GrassField.compute が書き、GrassBlade.hlsl が読む草1本。GrassField.cs の k_bladeStride と合わせる
struct GrassBlade
{
    float3 position;
    float height;
    float2 facing;
    float width;
    float random;
    float2 push;
    float tone;
    float isEar;
};

// どの波も原点で一番高い。だから原点は必ず、平らな丘の頂上になる
float HillHeight(float2 xz)
{
    float height = 0.0;
    for (int i = 0; i < HILL_WAVE_COUNT; i++)
        height += _HillWaves[i].z * (cos(dot(_HillWaves[i].xy, xz)) - 1.0);
    return height;
}

float3 HillNormal(float2 xz)
{
    float2 slope = 0.0;
    for (int i = 0; i < HILL_WAVE_COUNT; i++)
        slope -= _HillWaves[i].xy * (_HillWaves[i].z * sin(dot(_HillWaves[i].xy, xz)));
    return normalize(float3(-slope.x, 1.0, -slope.y));
}

// 整数の座標から、ばらばらな整数を2つ作る（PCG2D）。原点から遠くても精度が落ちない
uint2 HashCell(int2 cell, uint seed)
{
    uint2 v = uint2(cell) * 1664525u + 1013904223u + seed * 747796405u;
    v.x += v.y * 1664525u;
    v.y += v.x * 1664525u;
    v ^= v >> 16u;
    v.x += v.y * 1664525u;
    v.y += v.x * 1664525u;
    v ^= v >> 16u;
    return v;
}

float2 RandomCell(int2 cell, uint seed)
{
    return float2(HashCell(cell, seed) >> 8u) / 16777216.0;
}

// 格子の角の乱数をなめらかにつないだノイズ。0 〜 1
float SmoothNoise(float2 p, uint seed)
{
    int2 cell = int2(floor(p));
    float2 t = frac(p);
    t = t * t * (3.0 - 2.0 * t);
    float bottom = lerp(RandomCell(cell, seed).x, RandomCell(cell + int2(1, 0), seed).x, t.x);
    float top = lerp(RandomCell(cell + int2(0, 1), seed).x, RandomCell(cell + int2(1, 1), seed).x, t.x);
    return lerp(bottom, top, t.y);
}

// 突風の強さ（0 〜 1）。風下へ流れる模様で、風と直角の向きに長い帯になる
float GustStrength(float2 xz)
{
    float2 along = _GrassWind.xy;
    float2 across = float2(-along.y, along.x);
    float2 p = float2(dot(xz, along), dot(xz, across));
    float travel = _GrassSeconds * _GrassWind.z;
    float wide = SmoothNoise(float2((p.x - travel) / 15.0, p.y / 34.0), 11u);
    float narrow = SmoothNoise(float2((p.x - travel * 1.25) / 5.0, p.y / 9.0), 12u);
    return smoothstep(0.28, 0.82, wide * 0.7 + narrow * 0.3);
}

// 太陽の円盤と雲を除いた空の色
float3 SkyColor(float3 direction)
{
    float up = saturate(direction.y);
    float3 color = lerp(_SkyHorizon, _SkyZenith, 1.0 - exp(-up * 4.2));
    float toSun = saturate(dot(direction, _SunDirection) * 0.5 + 0.5);
    color *= lerp(0.55, 1.0, toSun);
    color += _SkyGlow * (0.45 * pow(toSun, 9.0) * exp(-up * 3.0) + 0.6 * pow(toSun, 70.0));
    return color;
}

// 遠くのものほど、その向きの空の色に近づける
float3 ApplyHaze(float3 color, float3 positionWS, float3 cameraWS)
{
    float3 offset = positionWS - cameraWS;
    float cameraDistance = length(offset);
    float3 direction = offset / max(cameraDistance, 1e-4);
    direction.y = max(direction.y, 0.0);
    float amount = 1.0 - exp(-cameraDistance / _HazeDistance);
    return lerp(color, SkyColor(normalize(direction)), amount);
}

#endif
