#ifndef GRASS_LIGHTING_INCLUDED
#define GRASS_LIGHTING_INCLUDED

// 草と地面で同じ色を使う。遠くで草が途切れても、地面との境目が見えない

// 株ごとの色。tone が大きいほど枯れ草に近い
float3 GrassTipColor(float tone)
{
    return lerp(float3(0.135, 0.215, 0.042), float3(0.40, 0.31, 0.095), tone * tone * 0.85);
}

// 丘の斜面が太陽を向いているか。草は影を落とさないので、日陰の斜面をこれで暗くする
float HillSunlight(float2 xz)
{
    return smoothstep(-0.38, 0.28, dot(HillNormal(xz), _SunDirection));
}

float3 SkyAmbient(float up)
{
    return lerp(_SkyHorizon * 0.30, _SkyZenith * 0.75 + _SkyHorizon * 0.22, up);
}

// 逆光の強さ。太陽のほうを見ているほど 1 に近い
float Backlight(float3 toCamera)
{
    return pow(saturate(dot(-toCamera, _SunDirection) * 0.5 + 0.5), 5.0);
}

#endif
