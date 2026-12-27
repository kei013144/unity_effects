#ifndef IMPACT_PARTICLE_INCLUDED
#define IMPACT_PARTICLE_INCLUDED

// ImpactKind.cs と番号を合わせる
#define KIND_SPARK 0
#define KIND_GLINT 1

// 1粒。age が life を超えると消える
struct Particle
{
    float3 position;
    float radius;
    float3 velocity;
    float age;
    float life;
    float kind;
    float random;
    float drag;
};

#endif
