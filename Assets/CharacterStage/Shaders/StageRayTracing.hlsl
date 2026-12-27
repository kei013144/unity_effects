#ifndef STAGE_RAY_TRACING_INCLUDED
#define STAGE_RAY_TRACING_INCLUDED

// ステージのレイトレーシング部品。体への当たり判定と、線の形をしたレーザーの光を求める
#include "Assets/SandDissolve/Shaders/SandCut.hlsl"

#define LASER_SAMPLES 10
#define MAX_BODY_PARTS 64

// 体から分かれた破片の番号。崩れる面の影響を受けない
#define DEBRIS_PART 63

float4 _LaserStart;
float4 _LaserEnd;

// rgb = 色 x 強さ、a = ビームの半径
float4 _LaserColor;
float _LaserEnabled;

// 部位ごとの平均の色。映り込みで使う
float4 _BodyColors[MAX_BODY_PARTS];

#if _STAGE_RAY_TRACED
#include <UnityRayQuery.cginc>
RaytracingAccelerationStructure _StageAccelStruct;

// レイを飛ばし、当たるまでの距離を返す。当たらなければ -1。砂になって崩れた部分は素通りさせる
float TraceBody(float3 origin, float3 direction, float maxDistance, bool isAnyHitEnough, out uint bodyPart)
{
    RayDesc ray;
    ray.Origin = origin;
    ray.Direction = direction;
    ray.TMin = 0.0;
    ray.TMax = maxDistance;

    UnityRayQuery<RAY_FLAG_FORCE_NON_OPAQUE> query;
    query.TraceRayInline(_StageAccelStruct, isAnyHitEnough ? RAY_FLAG_ACCEPT_FIRST_HIT_AND_END_SEARCH : RAY_FLAG_NONE, 0xFF, ray);
    while (query.Proceed())
    {
        if (query.CandidateType() != CANDIDATE_NON_OPAQUE_TRIANGLE)
            continue;

        float3 position = origin + direction * query.CandidateTriangleRayT();
        bool isBody = query.CandidateInstanceID() < DEBRIS_PART;
        if (!isBody || _SandCutEnabled < 0.5 || position.y < GetCutY(position.xz))
            query.CommitNonOpaqueTriangleHit();
    }

    bodyPart = 0;
    if (query.CommittedStatus() != COMMITTED_TRIANGLE_HIT)
        return -1.0;

    bodyPart = query.CommittedInstanceID();
    return query.CommittedRayT();
}
#else
// レイトレーシングが使えない GPU では、何にも遮られないとみなす
float TraceBody(float3 origin, float3 direction, float maxDistance, bool isAnyHitEnough, out uint bodyPart)
{
    bodyPart = 0;
    return -1.0;
}
#endif

// レーザー全体から届く光。線の上の点をいくつか選び、それぞれへレイを飛ばして遮られていないか調べる
// 点は、見える角度が等間隔になるように選ぶ。近い所に多く集まるので、少ない本数でもざらつきにくい
float3 GetLaserLight(float3 position, float3 normal, float noise)
{
    if (_LaserEnabled < 0.5)
        return 0.0;

    float3 origin = position + normal * 0.003;
    float3 along = _LaserEnd.xyz - _LaserStart.xyz;
    float laserLength = length(along);
    along /= laserLength;

    // position から線へ下ろした垂線の足と、その長さ
    float foot = dot(position - _LaserStart.xyz, along);
    float3 nearest = _LaserStart.xyz + along * foot;
    float distanceToLine = max(length(position - nearest), 0.01);
    float angleStart = atan(-foot / distanceToLine);
    float angleEnd = atan((laserLength - foot) / distanceToLine);

    float sum = 0.0;
    for (int i = 0; i < LASER_SAMPLES; i++)
    {
        float angle = lerp(angleStart, angleEnd, (i + noise) / LASER_SAMPLES);
        float3 toLight = nearest + along * (tan(angle) * distanceToLine) - origin;
        float lightDistance = length(toLight);
        float3 direction = toLight / lightDistance;
        float facing = dot(normal, direction);
        uint bodyPart;
        if (facing > 0.0 && TraceBody(origin, direction, lightDistance, true, bodyPart) < 0.0)
            sum += facing;
    }

    return _LaserColor.rgb * (sum / LASER_SAMPLES * (angleEnd - angleStart) / distanceToLine);
}

// 視線のそばをレーザーが通るとき、どれだけ光って見えるか。maxDistance より奥のレーザーは隠れている
float3 GetLaserGlow(float3 origin, float3 direction, float maxDistance)
{
    if (_LaserEnabled < 0.5)
        return 0.0;

    // 視線とレーザーが一番近づく2点を求める
    float3 along = _LaserEnd.xyz - _LaserStart.xyz;
    float3 offset = origin - _LaserStart.xyz;
    float b = dot(direction, along);
    float c = dot(along, along);
    float d = dot(direction, offset);
    float e = dot(along, offset);
    float onLaser = saturate((e - b * d) / max(c - b * b, 1e-5));
    float3 nearest = _LaserStart.xyz + along * onLaser;
    float onRay = dot(nearest - origin, direction);
    if (onRay <= 0.0 || onRay > maxDistance)
        return 0.0;

    float gap = length(origin + direction * onRay - nearest);
    float width = _LaserColor.a + onRay * 0.004;
    return _LaserColor.rgb * (exp(-gap * gap / (width * width)) + 0.05 * width / (gap + width));
}

#endif
