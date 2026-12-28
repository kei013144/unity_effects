#ifndef ENDLESS_GRASS_INCLUDED
#define ENDLESS_GRASS_INCLUDED

// 草1本。EndlessGrass.compute が書き、EndlessGrass.shader が読む
struct Blade
{
    float3 position;
    float height;
    float angle;
    float random;
    float2 push;
};

#endif
