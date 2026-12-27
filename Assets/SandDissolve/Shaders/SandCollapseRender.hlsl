#ifndef SAND_COLLAPSE_RENDER_INCLUDED
#define SAND_COLLAPSE_RENDER_INCLUDED

// 崩れる砂の描画部品。頂点の位置はメッシュではなく、頂点番号とバッファーから作る
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
#include "Assets/SandDissolve/Shaders/SandCollapseCommon.hlsl"

// C# の定数と合わせる
#define CAP_COLUMNS 160
#define CAP_ROWS 160

StructuredBuffer<Grain> _Grains;
half4 _SandColor;

// 0 で全部砂の色、1 で元の体の色のまま
half _ColorKeep;

struct SandVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS : TEXCOORD1;

    // xy = 粒の板の中での位置（-1 〜 1）、z = 粒ごとの乱数、w = 積もった粒なら 1
    float4 grain : TEXCOORD2;

    // 粒の色（詰めたまま）
    nointerpolation uint color : TEXCOORD3;
};

static const float2 k_corners[6] = { float2(0, 0), float2(0, 1), float2(1, 1), float2(0, 0), float2(1, 1), float2(1, 0) };

// 頂点番号から、ワールド座標での位置と法線を作る。描かない頂点は false を返す
bool GetSandVertex(uint vertexId, out SandVaryings output)
{
    output = (SandVaryings)0;
    uint quad = vertexId / 6;
    float2 corner = k_corners[vertexId % 6];

#if defined(_LAYER_CAP)
    // 崩れている上面のふた。これが無いと中が空洞に見える
    float2 uv = (float2(quad % CAP_COLUMNS, quad / CAP_COLUMNS) + corner) / float2(CAP_COLUMNS, CAP_ROWS);
    float2 xz = _VoxelOrigin.xz + uv * _VoxelCount.xz * _VoxelSize;
    float2 e = float2(0.02, 0.0);
    float y = GetCutY(xz);
    output.positionWS = float3(xz.x, y, xz.y);
    output.normalWS = normalize(float3(y - GetCutY(xz + e.xy), e.x, y - GetCutY(xz + e.yx)));

#elif defined(_LAYER_PILE)
    // 砂山。マスの中心どうしをつないだ面
    uint width = _GridSize - 1;
    float2 cell = float2(quad % width, quad / width) + corner;
    float2 xz = _GridOrigin + (cell + 0.5) * _GridCellSize;
    output.positionWS = float3(xz.x, _FloorY + ReadPile((int2)cell).x, xz.y);
    output.normalWS = float3(0, 1, 0);

#else
    // 粒。いつもカメラ（影のパスではライト）を向く小さな板
    Grain grain = _Grains[quad];
    if (grain.state == GRAIN_WAITING || grain.state == GRAIN_GONE)
        return false;

    bool isSettled = grain.state == GRAIN_SETTLED;
    float radius = _GrainRadius * lerp(0.55, 1.3, GrainRandom(quad, 110));
    if (isSettled && grain.position.y + radius < _FloorY + SamplePile(grain.position.xz))
        return false;

    float2 offset = corner * 2.0 - 1.0;
    output.positionWS = grain.position + (UNITY_MATRIX_V[0].xyz * offset.x + UNITY_MATRIX_V[1].xyz * offset.y) * radius;
    output.grain = float4(offset, GrainRandom(quad, 111), isSettled ? 1.0 : 0.0);
    output.color = _VoxelColors[GetGrainVoxel(quad)];
#endif
    return true;
}

// 固まっている砂か砂山の表面から 3cm 以内か
bool IsNearSurface(float3 position)
{
    bool isOnBody = position.y < GetCutY(position.xz) + 0.03 && SampleDensity(position) > 0.1;
    return isOnBody || position.y < _FloorY + SamplePile(position.xz) + 0.03;
}

// 描かない部分を捨て、面の向きを仕上げる
float3 ClipAndGetNormal(SandVaryings input)
{
#if defined(_LAYER_CAP)
    clip(SampleDensity(input.positionWS) - 0.45);
    return normalize(input.normalWS);

#elif defined(_LAYER_PILE)
    // 砂がごく薄い所は粒の大きさでまだらに抜き、ふちを散らばった砂に見せる
    float2 pile = SamplePileCell(input.positionWS.xz);
    clip(pile.x - pile.y - 0.0005 - 0.006 * Hash31(float3(floor(input.positionWS.xz / 0.009), 5.0)));
    float2 gradient = SamplePileGradient(input.positionWS.xz);
    return normalize(float3(-gradient.x, 1.0, -gradient.y));

#else
    float squared = dot(input.grain.xy, input.grain.xy);
    clip(1.0 - squared);
    float3 normal = normalize(mul(float3(input.grain.xy, sqrt(saturate(1.0 - squared))), (float3x3)UNITY_MATRIX_V));

    // 積もった粒は砂山の向きに寄せ、粒だけが浮いて見えるのを防ぐ
    float2 gradient = SamplePileGradient(input.positionWS.xz);
    float3 pileNormal = normalize(float3(-gradient.x, 1.0, -gradient.y));
    return normalize(lerp(normal, pileNormal, 0.6 * input.grain.w));
#endif
}

// 詰めた色（1色 4 バイト、sRGB）を、計算に使うリニアの色に戻す。0 なら砂の色
half3 UnpackSandColor(uint packed)
{
    if (packed == 0)
        return _SandColor.rgb;

    half3 color = half3(packed & 255, (packed >> 8) & 255, (packed >> 16) & 255) / 255.0;
    return lerp(_SandColor.rgb, SRGBToLinear(color), _ColorKeep);
}

// 粒ごとの色のばらつき。明るさを少しずつ変え、たまに黒っぽい粒と白っぽい粒を混ぜる
half3 GetMineralColor(half3 baseColor, float random)
{
    half3 color = baseColor * lerp(0.75, 1.2, frac(random * 37.0));
    color = random > 0.96 ? baseColor * 0.4 : color;
    return random < 0.05 ? lerp(baseColor, half3(1, 0.95, 0.86), 0.45) : color;
}

// 固まった砂と砂山の、その粒の色。近くのマスからくじ引きで選ぶので、色が混ざらず粒のまま散らばる
half3 PickSandColor(float3 positionWS, float3 random)
{
#if defined(_LAYER_PILE)
    float2 xz = positionWS.xz + (random.xy - 0.5) * _GridCellSize * 5.0;
    int2 cell = clamp((int2)floor((xz - _GridOrigin) / _GridCellSize), 0, _GridSize - 1);
    return UnpackSandColor(_Pile[cell.y * _GridSize + cell.x].color);
#elif defined(_LAYER_CAP)
    int3 count = (int3)_VoxelCount;
    int3 voxel = clamp((int3)floor((positionWS - _VoxelOrigin) / _VoxelSize + (random - 0.5) * 2.0), 0, count - 1);
    return UnpackSandColor(_VoxelColors[(voxel.y * count.z + voxel.z) * count.x + voxel.x]);
#else
    return _SandColor.rgb;
#endif
}

// 面の砂粒もよう。粒ごとに色と向きを変える
// 遠くて1画素より小さくなる粒は、画素に見える大きさまで2倍ずつまとめ、色の差を弱める。離れてもざらつきが消えない
void ApplySandDetail(float3 positionWS, float pixelSize, inout float3 normalWS, inout half3 albedo, out half smoothness)
{
    float level = max(0.0, round(log2(max(pixelSize, 1e-6) / 0.005)));
    float3 cell = floor(positionWS / (0.003 * exp2(level)));
    float random = Hash31(cell);
    float visible = max(1.0 - 0.2 * level, 0.4);

    float3 randoms = float3(random, Hash31(cell + 17.0), Hash31(cell + 41.0));
    float3 tilt = randoms - 0.5;
#if defined(_LAYER_PILE) || defined(_LAYER_CAP)
    albedo = PickSandColor(positionWS, randoms);
#endif
    float3 clump = float3(ValueNoise(positionWS * 90.0), ValueNoise(positionWS * 90.0 + 31.0), ValueNoise(positionWS * 90.0 + 67.0)) - 0.5;
    normalWS = normalize(normalWS + tilt * (0.9 * visible) + clump * 0.3);

    half patches = lerp(0.9, 1.08, ValueNoise(positionWS * 4.0));
    albedo = lerp(albedo * 0.97, GetMineralColor(albedo, random), visible) * patches;

    // ごく一部の粒だけなめらかにして、光を返す石英に見せる
    smoothness = Hash31(cell + 83.0) > 0.985 ? 0.65 * visible : 0.08;
}

#endif
