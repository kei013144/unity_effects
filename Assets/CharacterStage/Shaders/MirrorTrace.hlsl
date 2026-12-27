#ifndef MIRROR_TRACE_INCLUDED
#define MIRROR_TRACE_INCLUDED

// 鏡とガラスのある部屋のレイトレーシング。鏡に当たれば跳ね返り、ガラスに当たれば通り抜けて、色が決まるまで進む
// 使う側で Lighting.hlsl を先に include する
#define STAGE_GRID_PROPERTIES
static const float _CellSize = 0.5;
static const float _Divisions = 5.0;
static const float _MajorWidth = 0.008;
static const float _MinorWidth = 0.004;
static const float4 _MajorColor = float4(0.055, 0.06, 0.075, 1.0);
static const float4 _MinorColor = float4(0.022, 0.024, 0.032, 1.0);
#define STAGE_GRID_FUNCTIONS
#include "Assets/CharacterStage/Shaders/StageGrid.hlsl"

// 部屋の大きさ（メートル）。床は y = 0
static const float3 k_roomMin = float3(-6.0, 0.0, -6.0);
static const float3 k_roomMax = float3(6.0, 5.0, 6.0);

// GlassPane.cs、BodySurface.cs と合わせる
#define GLASS_PART 61
#define MIRROR_PART 62
#define MAX_SUB_MESHES 8

// 鏡どうしで跳ね返り続けないように、曲がる回数を区切る
#define MAX_BOUNCES 7

// 照明の明るさ。割れる瞬間に強める
float _RoomLight;

struct BodyPart
{
    float4 color;
    float4 textureTransform;
    uint firstCorner;
    uint slice;
    float cutoff;
    float padding;
};

struct BodyCorner
{
    float2 uv;
    uint vertex;
};

StructuredBuffer<BodyPart> _BodyPartTable;
StructuredBuffer<BodyCorner> _BodyCorners;
StructuredBuffer<float3> _BodyNormals;
Texture2DArray<float4> _BodyTextures;
SamplerState sampler_BodyTextures;

// 部屋の中から進んだとき、壁に着くまでの距離と、その壁の向き
float GetRoomDistance(float3 origin, float3 direction, out float3 normal)
{
    float3 toWall = ((direction > 0.0 ? k_roomMax : k_roomMin) - origin) / (abs(direction) > 1e-5 ? direction : 1e-5);
    float nearest = min(toWall.x, min(toWall.y, toWall.z));
    normal = nearest == toWall.x ? float3(-sign(direction.x), 0.0, 0.0)
        : nearest == toWall.y ? float3(0.0, -sign(direction.y), 0.0) : float3(0.0, 0.0, -sign(direction.z));
    return max(nearest, 0.0);
}

// 端をぼかした長方形。照明の形に使う
float SoftBox(float2 offset, float2 halfSize, float softness)
{
    float2 inside = smoothstep(halfSize + softness, halfSize - softness, abs(offset));
    return inside.x * inside.y;
}

// 部屋の表面の色。照明も絵として描き、鏡やガラスに映ったときのきらめきになる
float3 GetRoomColor(float3 position, float3 normal, float footprint)
{
    float2 coordinate = abs(normal.y) > 0.5 ? position.xz : abs(normal.x) > 0.5 ? position.zy : position.xy;
    float blur = max(footprint, 0.004);
    if (normal.y < -0.5)
    {
        // 天井。細長い照明を3本並べる
        float strips = SoftBox(float2(position.x, position.z), float2(0.22, 4.4), blur) + SoftBox(float2(abs(position.x) - 3.2, position.z), float2(0.12, 4.4), blur);
        return float3(0.02, 0.026, 0.042) * (1.0 + 1.5 * exp(-abs(position.x) * 0.8)) + float3(0.9, 0.96, 1.1) * (strips * 7.0 * _RoomLight);
    }

    if (normal.y > 0.5)
    {
        float shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(position));
        float falloff = 1.0 / (1.0 + dot(position.xz, position.xz) * 0.06);
        return GetGridColor(coordinate, footprint, float3(0.03, 0.033, 0.045)) * (falloff * lerp(0.4, 1.0, shadow) * (0.7 + 0.3 * _RoomLight));
    }

    // 壁。無地にして、破片の輪郭と映り込みを目立たせる。左右の壁には色の違う縦の照明を立てる
    float3 color = lerp(float3(0.034, 0.042, 0.064), float3(0.014, 0.018, 0.034), position.y / k_roomMax.y);
    float tubeOffset = abs(frac(coordinate.x / 3.0) - 0.5) * 3.0;
    float tube = SoftBox(float2(tubeOffset, coordinate.y - 2.3), float2(0.035, 1.7), blur);
    float3 tubeColor = normal.x > 0.5 ? float3(1.0, 0.42, 0.12) : normal.x < -0.5 ? float3(0.12, 0.55, 1.0) : float3(0.75, 0.85, 1.0);

    // 照明が壁を照らす明かり
    color += tubeColor * (exp(-abs(tubeOffset) * 1.7 - abs(coordinate.y - 1.8) * 0.55) * 0.17 * _RoomLight);
    return color + tubeColor * (tube * (abs(normal.x) > 0.5 ? 9.0 : 5.0) * _RoomLight);
}

struct SceneHit
{
    float distance;
    uint instance;
    float3 normal;
    float3 albedo;
};

float2 GetBodyUv(uint partIndex, uint primitive, float2 barycentrics, out BodyPart part)
{
    part = _BodyPartTable[partIndex];
    uint corner = part.firstCorner + primitive * 3;
    float2 uv = _BodyCorners[corner].uv * (1.0 - barycentrics.x - barycentrics.y) + _BodyCorners[corner + 1].uv * barycentrics.x + _BodyCorners[corner + 2].uv * barycentrics.y;
    return uv * part.textureTransform.xy + part.textureTransform.zw;
}

// 一番近くで当たる物を探す。当たらなければ distance が -1
SceneHit TraceClosest(float3 origin, float3 direction, float maxDistance, float mip)
{
    SceneHit hit = (SceneHit)0;
    hit.distance = -1.0;
#if _STAGE_RAY_TRACED
    RayDesc ray;
    ray.Origin = origin;
    ray.Direction = direction;
    ray.TMin = 0.0;
    ray.TMax = maxDistance;
    UnityRayQuery<RAY_FLAG_FORCE_NON_OPAQUE> query;
    query.TraceRayInline(_StageAccelStruct, RAY_FLAG_NONE, 0xFF, ray);
    BodyPart part;
    while (query.Proceed())
    {
        if (query.CandidateType() != CANDIDATE_NON_OPAQUE_TRIANGLE)
            continue;

        // 目や頬の、絵の透明な部分は素通りさせる
        bool isSolid = true;
        if (query.CandidateInstanceID() < GLASS_PART)
        {
            float2 uv = GetBodyUv(query.CandidateInstanceID() * MAX_SUB_MESHES + query.CandidateGeometryIndex(), query.CandidatePrimitiveIndex(), query.CandidateTriangleBarycentrics(), part);
            isSolid = part.cutoff <= 0.0 || _BodyTextures.SampleLevel(sampler_BodyTextures, float3(uv, part.slice), 0.0).a >= part.cutoff;
        }

        if (isSolid)
            query.CommitNonOpaqueTriangleHit();
    }

    if (query.CommittedStatus() != COMMITTED_TRIANGLE_HIT)
        return hit;

    hit.distance = query.CommittedRayT();
    hit.instance = query.CommittedInstanceID();
    float3x3 toWorld = (float3x3)query.CommittedObjectToWorld3x4();

    // 破片は平らな板なので、向きは板の表の向きだけで足りる
    float3 normal = float3(0.0, 0.0, 1.0);
    if (hit.instance < GLASS_PART)
    {
        float2 barycentrics = query.CommittedTriangleBarycentrics();
        uint primitive = query.CommittedPrimitiveIndex();
        float2 uv = GetBodyUv(hit.instance * MAX_SUB_MESHES + query.CommittedGeometryIndex(), primitive, barycentrics, part);
        hit.albedo = _BodyTextures.SampleLevel(sampler_BodyTextures, float3(uv, part.slice), mip).rgb * part.color.rgb;
        uint corner = part.firstCorner + primitive * 3;
        normal = _BodyNormals[_BodyCorners[corner].vertex] * (1.0 - barycentrics.x - barycentrics.y)
            + _BodyNormals[_BodyCorners[corner + 1].vertex] * barycentrics.x + _BodyNormals[_BodyCorners[corner + 2].vertex] * barycentrics.y;
    }

    normal = mul(toWorld, normal);
    normal *= rsqrt(max(dot(normal, normal), 1e-10));
    hit.normal = dot(normal, direction) > 0.0 ? -normal : normal;
#endif
    return hit;
}

// 鏡に映った体の明るさ。直接見たときの Lit と同じ、環境光と太陽光の式を使う
float3 ShadeBody(float3 position, float3 normal, float3 albedo)
{
    Light mainLight = GetMainLight(TransformWorldToShadowCoord(position));
    return albedo * 0.96 * (max(SampleSH(normal), 0.0) + mainLight.color * (saturate(dot(normal, mainLight.direction)) * mainLight.shadowAttenuation));
}

float GetFresnel(float facing, float straight)
{
    return straight + (1.0 - straight) * pow(1.0 - saturate(facing), 5.0);
}

// 光を逆向きにたどり、その先に見える色を求める
float3 TraceScene(float3 origin, float3 direction, float travelled)
{
    float3 color = 0.0;
    float3 through = 1.0;
    for (int bounce = 0; bounce < MAX_BOUNCES; bounce++)
    {
        float3 wallNormal;
        float wallDistance = GetRoomDistance(origin, direction, wallNormal);
        SceneHit hit = TraceClosest(origin, direction, wallDistance, clamp(log2(max(travelled, 0.5)), 0.0, 4.0));
        float distance = hit.distance >= 0.0 ? hit.distance : wallDistance;
        float3 position = origin + direction * distance;
        travelled += distance;
        if (hit.distance < 0.0)
        {
            float3 wall = GetRoomColor(position, wallNormal, travelled * 0.0012);
            if (wallNormal.y < 0.5)
                return color + through * wall;

            // 床は磨かれていて、少しだけ映り込む
            float fresnel = GetFresnel(-direction.y, 0.06) * 0.7;
            color += through * wall * (1.0 - fresnel);
            through *= fresnel;
            direction = reflect(direction, wallNormal);
            origin = position + wallNormal * 0.001;
        }
        else if (hit.instance < GLASS_PART)
        {
            return color + through * ShadeBody(position, hit.normal, hit.albedo);
        }
        else if (hit.instance == MIRROR_PART)
        {
            through *= float3(0.9, 0.95, 0.94);
            direction = reflect(direction, hit.normal);
            origin = position + hit.normal * 0.0006;
        }
        else
        {
            // ガラスの破片。表面の映り込みは部屋だけで代え、レイを枝分かれさせない
            float fresnel = GetFresnel(-dot(hit.normal, direction), 0.04);
            float3 reflected = reflect(direction, hit.normal);
            float3 reflectedNormal;
            float reflectedDistance = GetRoomDistance(position, reflected, reflectedNormal);
            color += through * GetRoomColor(position + reflected * reflectedDistance, reflectedNormal, (travelled + reflectedDistance) * 0.0012) * fresnel;
            through *= float3(0.93, 0.975, 0.965) * (1.0 - fresnel);
            origin = position + direction * 0.0006;
        }

        if (max(through.x, max(through.y, through.z)) < 0.03)
            break;
    }

    return color;
}

#endif
