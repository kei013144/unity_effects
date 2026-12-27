#ifndef GRASS_BLADE_INCLUDED
#define GRASS_BLADE_INCLUDED

// 草の形。色を塗るパスと、深度を書くパスで同じ形を使う
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Assets/Grassland/Shaders/Grassland.hlsl"

StructuredBuffer<GrassBlade> _VisibleBlades;
uint _Segments;

// 1 で必ずカメラのほうを向く。遠くの草は横を向くと消えてしまうため
float _FaceCamera;

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS : TEXCOORD1;

    // x: 根元 0 〜 先端 1、y: 株の色、z: 突風の強さ、w: 穂なら 1
    float4 blade : TEXCOORD2;
    nointerpolation float2 ground : TEXCOORD3;
};

static const uint2 k_corners[6] = { uint2(0, 0), uint2(1, 0), uint2(0, 1), uint2(0, 1), uint2(1, 0), uint2(1, 1) };

Varyings GrassVertex(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
{
    GrassBlade blade = _VisibleBlades[instanceId];
    uint2 corner = k_corners[vertexId % 6u];
    float t = float(vertexId / 6u + corner.y) / float(_Segments);
    float side = float(corner.x) * 2.0 - 1.0;

    // 傾き。大きいほど寝る。自分の癖、風、足元のよけを足し合わせる
    float gust = GustStrength(blade.position.xz);
    float phase = blade.random * TWO_PI;
    float flutter = sin(_GrassSeconds * (3.2 + blade.random * 2.4) + phase + dot(blade.position.xz, _GrassWind.xy) * 1.3);
    float2 lean = blade.facing * (0.22 + 0.4 * blade.random) * (1.0 - 0.6 * blade.isEar);
    lean += _GrassWind.xy * _GrassWind.w * (0.16 + 0.85 * gust + flutter * (0.05 + 0.13 * gust));
    lean += blade.push;
    float angle = min(length(lean), 1.35);
    float2 leanDirection = lean / max(length(lean), 1e-4);

    float3 root = blade.position;
    float3 tip = root + float3(leanDirection.x * sin(angle), cos(angle), leanDirection.y * sin(angle)) * blade.height;
    float3 middle = root + float3(leanDirection.x * sin(angle) * 0.22, 0.62, leanDirection.y * sin(angle) * 0.22) * blade.height;
    float3 positionWS = lerp(lerp(root, middle, t), lerp(middle, tip, t), t);
    float3 tangent = normalize(lerp(middle - root, tip - middle, t) + float3(0.0, 1e-4, 0.0));

    float3 toCamera = GetCameraPositionWS() - positionWS;
    float cameraDistance = length(toCamera);
    toCamera /= max(cameraDistance, 1e-4);
    float3 own = float3(-blade.facing.y, 0.0, blade.facing.x);
    float3 facing = normalize(cross(tangent, toCamera) + float3(1e-4, 0.0, 0.0));
    facing *= dot(facing, own) < 0.0 ? -1.0 : 1.0;
    float3 across = normalize(lerp(own, facing, _FaceCamera));

    float profile = 1.0 - t * t;
    if (blade.isEar > 0.5)
        profile = lerp(0.35, 2.3, smoothstep(0.7, 0.82, t)) * (1.0 - smoothstep(0.86, 1.0, t));
    float halfWidth = blade.width * 0.5 * profile;

    // 1画素より細い草はちらつくので、半画素ぶんの太さを残す
    float pixel = cameraDistance / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y);
    halfWidth = max(halfWidth, pixel * 0.6 * (1.0 - t * 0.7));
    positionWS += across * (side * halfWidth);

    float3 normal = normalize(cross(across, tangent));
    Varyings output;
    output.positionCS = TransformWorldToHClip(positionWS);
    output.positionWS = positionWS;

    // 葉の幅の方向に法線を丸め、平らな板に見えないようにする
    output.normalWS = normalize(normal + across * side * 0.55);
    output.blade = float4(t, blade.tone, gust, blade.isEar);
    output.ground = blade.position.xz;
    return output;
}

#endif
