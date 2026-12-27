#ifndef SAND_COLLAPSE_COMMON_INCLUDED
#define SAND_COLLAPSE_COMMON_INCLUDED

// 崩れる砂の共通部品。計算（.compute）と描画（.shader）が同じ形・同じ高さを見るために共有する
#include "Assets/SandDissolve/Shaders/SandCut.hlsl"

#define GRAIN_WAITING 0
#define GRAIN_MOVING 1
#define GRAIN_SETTLED 2
#define GRAIN_GONE 3

// 32 バイト。C# の k_grainStride と合わせる
struct Grain
{
    float3 position;
    float contactSeconds;
    float3 velocity;
    uint state;
};

// 砂山の1マス。16 バイト。高さは _FloorY から測る
struct PileCell
{
    float height;

    // 雪崩れている最中なら 1、止まるにつれ 0 へ
    float flow;

    // 下にある地面の高さ
    float ground;

    // 一番上にある粒の色。0 ならまだ砂が無い
    uint color;
};

StructuredBuffer<PileCell> _Pile;

// ボクセルごとの色。一番近い体の表面から写したもの。0 なら色なし
StructuredBuffer<uint> _VoxelColors;

// 中身が詰まっているボクセルの番号の一覧
StructuredBuffer<uint> _SolidVoxels;
int _SolidCount;

// 体を小さな箱（ボクセル）で区切り、中身の詰まり具合を入れたもの。0 = 外、1 = 中
StructuredBuffer<float> _Density;
float3 _VoxelOrigin;
float3 _VoxelCount;
float _VoxelSize;

float _FloorY;
float2 _GridOrigin;
float _GridCellSize;
int _GridSize;
float _GrainRadius;

// 粒ごとの 0 〜 1 の乱数。番号が同じなら毎回同じ値
float GrainRandom(uint id, uint salt)
{
    uint x = id * 747796405u + salt * 2891336453u + 1u;
    x = ((x >> ((x >> 28u) + 4u)) ^ x) * 277803737u;
    x = (x >> 22u) ^ x;
    return (x >> 8u) * (1.0 / 16777216.0);
}

// 粒がもともと入っていたボクセルの番号。粒の番号から毎回同じ答えが出るので、粒に色を持たせなくて済む
uint GetGrainVoxel(uint id)
{
    return _SolidVoxels[min((uint)(GrainRandom(id, 1) * _SolidCount), (uint)_SolidCount - 1)];
}

float ReadDensity(int3 voxel)
{
    int3 count = (int3)_VoxelCount;
    if (any(voxel < 0) || any(voxel >= count))
        return 0.0;

    return _Density[(voxel.y * count.z + voxel.z) * count.x + voxel.x];
}

// その場所の体の詰まり具合。0.5 が体の表面
float SampleDensity(float3 position)
{
    float3 p = (position - _VoxelOrigin) / _VoxelSize - 0.5;
    int3 voxel = (int3)floor(p);
    float3 t = p - voxel;
    float x00 = lerp(ReadDensity(voxel), ReadDensity(voxel + int3(1, 0, 0)), t.x);
    float x10 = lerp(ReadDensity(voxel + int3(0, 1, 0)), ReadDensity(voxel + int3(1, 1, 0)), t.x);
    float x01 = lerp(ReadDensity(voxel + int3(0, 0, 1)), ReadDensity(voxel + int3(1, 0, 1)), t.x);
    float x11 = lerp(ReadDensity(voxel + int3(0, 1, 1)), ReadDensity(voxel + int3(1, 1, 1)), t.x);
    return lerp(lerp(x00, x10, t.y), lerp(x01, x11, t.y), t.z);
}

float2 ReadPile(int2 cell)
{
    cell = clamp(cell, 0, _GridSize - 1);
    PileCell pile = _Pile[cell.y * _GridSize + cell.x];
    return float2(pile.height, pile.ground);
}

// マスとマスの間をなめらかにつないだ砂山。x = 表面の高さ、y = 地面の高さ
float2 SamplePileCell(float2 xz)
{
    float2 p = (xz - _GridOrigin) / _GridCellSize - 0.5;
    int2 cell = (int2)floor(p);
    float2 t = p - cell;
    float2 bottom = lerp(ReadPile(cell), ReadPile(cell + int2(1, 0)), t.x);
    float2 top = lerp(ReadPile(cell + int2(0, 1)), ReadPile(cell + int2(1, 1)), t.x);
    float2 pile = lerp(bottom, top, t.y);

    // 計算範囲の外に砂山は無い。端の高さを延長すると、見えない台地ができて粒が宙に浮く
    bool isInside = all(p >= 0.0) && all(p <= _GridSize - 1.0);
    return isInside ? pile : pile.yy;
}

float SamplePile(float2 xz)
{
    return SamplePileCell(xz).x;
}

// 砂山の傾き。隣との高さの差から求める
float2 SamplePileGradient(float2 xz)
{
    float2 step = float2(_GridCellSize, 0.0);
    return float2(SamplePile(xz + step.xy) - SamplePile(xz - step.xy),
                  SamplePile(xz + step.yx) - SamplePile(xz - step.yx)) / (2.0 * _GridCellSize);
}

#endif
