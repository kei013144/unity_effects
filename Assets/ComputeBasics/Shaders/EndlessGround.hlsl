#ifndef ENDLESS_GROUND_INCLUDED
#define ENDLESS_GROUND_INCLUDED

// 地形の形。x が丘の高さ、y が段差1段の高さ、z が段差の混ざり具合（0 で段差なし）
// EndlessGround.cs が渡す
float4 _GroundShape;

// 地面の高さ（メートル）。EndlessGround.cs の GetHeight と同じ式
float GroundHeight(float2 xz)
{
    // 向きと細かさの違う波を足すと、なだらかな丘になる
    float height = sin(xz.x * 0.050 + xz.y * 0.021);
    height += sin(xz.x * -0.031 + xz.y * 0.072 + 1.3) * 0.6;
    height += sin(xz.x * 0.110 + xz.y * 0.090 + 4.0) * 0.35;
    height *= _GroundShape.x;

    // 高さを1段ごとに区切る。1段のうち9割は平らで、残りの1割で一気に上る
    float level = height / _GroundShape.y;
    float stepped = (floor(level) + smoothstep(0.9, 1.0, frac(level))) * _GroundShape.y;

    // 段差のある場所と、なだらかな場所を混ぜる
    float ledge = smoothstep(-0.2, 0.4, sin(xz.x * 0.037 - xz.y * 0.029)) * _GroundShape.z;
    return lerp(height, stepped, ledge);
}

// 地面の向き。隣との高さの差から求める。y が小さいほど急な斜面
float3 GroundNormal(float2 xz)
{
    float gap = 0.05;
    float x = GroundHeight(xz + float2(gap, 0.0)) - GroundHeight(xz - float2(gap, 0.0));
    float z = GroundHeight(xz + float2(0.0, gap)) - GroundHeight(xz - float2(0.0, gap));
    return normalize(float3(-x, gap * 2.0, -z));
}

#endif
