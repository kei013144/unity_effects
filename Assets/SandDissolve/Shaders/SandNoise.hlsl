#ifndef SAND_NOISE_INCLUDED
#define SAND_NOISE_INCLUDED

// 砂のシェーダーとコンピュートシェーダーが共有するノイズ。URP には依存しない

// 座標から 0 〜 1 のばらばらな値を作る。同じ座標なら毎回同じ値になる
float Hash31(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}

// 格子の角の乱数をなめらかにつないだノイズ（バリューノイズ）。0 〜 1
float ValueNoise(float3 p)
{
    float3 cell = floor(p);
    float3 t = frac(p);
    t = t * t * (3.0 - 2.0 * t);

    float x00 = lerp(Hash31(cell), Hash31(cell + float3(1, 0, 0)), t.x);
    float x10 = lerp(Hash31(cell + float3(0, 1, 0)), Hash31(cell + float3(1, 1, 0)), t.x);
    float x01 = lerp(Hash31(cell + float3(0, 0, 1)), Hash31(cell + float3(1, 0, 1)), t.x);
    float x11 = lerp(Hash31(cell + float3(0, 1, 1)), Hash31(cell + float3(1, 1, 1)), t.x);
    return lerp(lerp(x00, x10, t.y), lerp(x01, x11, t.y), t.z);
}

#endif
