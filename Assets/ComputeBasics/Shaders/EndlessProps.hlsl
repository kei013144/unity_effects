#ifndef ENDLESS_PROPS_INCLUDED
#define ENDLESS_PROPS_INCLUDED

// 木や岩の形を作る頂点。EndlessProps.compute が最初に1回だけ書く
struct PropVertex
{
    float3 position;
    float shade;
    float3 normal;
    float2 uv;
};

// 木や岩の1つ分。EndlessProps.compute が毎フレーム書く
struct Prop
{
    float3 position;
    float scale;
    float angle;
    float fade;
    uint shape;
};

#endif
