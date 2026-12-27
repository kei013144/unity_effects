Shader "UnityEffects/Rain"
{
    // 雨粒としぶき。位置は時刻から計算し、頂点バッファを使わない
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+1" }

        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Assets/SandDissolve/Shaders/SandNoise.hlsl"
            #include "Assets/CharacterStage/Shaders/RainDrop.hlsl"

            // Rainfall.cs の k_piecesPerDrop と合わせる。0 番が落ちてくる粒、残りがしぶき
            #define PIECES_PER_DROP 6

            StructuredBuffer<RainDrop> _Drops;
            float _RainSeconds;
            float _FallSpeed;
            float3 _FallDirection;

            // 1枚の絵に写る時間の長さ（秒）。時間が止まると 0 になり、粒が丸く見える
            float _ShutterSeconds;
            float4 _LightningLight;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 corner : TEXCOORD0;
                nointerpolation float opacity : TEXCOORD1;
                nointerpolation float3 light : TEXCOORD2;
            };

            static const float2 k_corners[6] = { float2(-1, -1), float2(1, 1), float2(-1, 1), float2(-1, -1), float2(1, -1), float2(1, 1) };

            Varyings Vert(uint vertexId : SV_VertexID)
            {
                Varyings output = (Varyings)0;
                uint quad = vertexId / 6;
                uint piece = quad % PIECES_PER_DROP;
                float2 corner = k_corners[vertexId % 6];
                RainDrop drop = _Drops[quad / PIECES_PER_DROP];
                float seconds = _RainSeconds - drop.landSeconds;
                if (drop.surface == SURFACE_NONE || seconds > SPLASH_SECONDS)
                    return output;

                float radius = drop.radius;
                float3 position = drop.landing;
                float3 velocity;
                if (piece == 0)
                {
                    if (seconds > 0.0)
                        return output;

                    if (drop.dripHeight > 0.0)
                    {
                        // 落ち始めるまでは、垂れる場所にぶら下がって少しずつふくらむ
                        float fallSeconds = sqrt(2.0 * drop.dripHeight / 9.81);
                        float falling = max(seconds + fallSeconds, 0.0);
                        position.y += drop.dripHeight - 4.905 * falling * falling;
                        velocity = float3(0.0, -9.81 * falling, 0.0);
                        radius *= saturate(1.2 + (seconds + fallSeconds) * 1.5);
                    }
                    else
                    {
                        velocity = _FallDirection * _FallSpeed;
                        position += velocity * seconds;
                    }
                }
                else
                {
                    if (seconds <= 0.0)
                        return output;

                    float3 random = float3(Hash31(float3(drop.random * 900.0, piece, 1.0)), Hash31(float3(piece, drop.random * 700.0, 2.0)), Hash31(float3(3.0, piece, drop.random * 800.0)));
                    float angle = (piece + random.x) * (TWO_PI / (PIECES_PER_DROP - 1));
                    float power = sqrt(drop.radius / 0.004);
                    float outward = (0.25 + 0.55 * random.y) * power;
                    velocity = float3(cos(angle) * outward, (0.5 + 1.0 * random.z) * power, sin(angle) * outward);
                    position += velocity * seconds;
                    position.y -= 4.905 * seconds * seconds;
                    velocity.y -= 9.81 * seconds;
                    radius *= 0.35 + 0.35 * random.z;
                    if (drop.surface == SURFACE_WATER && position.y < drop.landing.y)
                        return output;
                }

                float3 toCamera = GetCameraPositionWS() - position;
                float cameraDistance = length(toCamera);
                toCamera /= cameraDistance;
                if (cameraDistance < 0.5)
                    return output;

                // 1画素より細い粒は、太さを1画素にして薄くする。ちらつきを防ぐため
                float pixelRadius = cameraDistance / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y);
                float drawRadius = max(radius, pixelRadius);

                float3 along = normalize(velocity - toCamera * dot(velocity, toCamera) + float3(0.0, 1e-4, 0.0));
                float3 side = normalize(cross(along, toCamera));
                float stretch = length(velocity) * _ShutterSeconds * 0.5;
                position += side * (corner.x * drawRadius) + along * (corner.y * (drawRadius + stretch));
                output.positionCS = TransformWorldToHClip(position);
                output.corner = corner;

                // 速く動く粒は、写っている間に通り過ぎるので薄く見える
                output.opacity = saturate(radius / drawRadius) * saturate(drawRadius * 6.0 / (drawRadius + stretch) + 0.12);
                float3 toLightning = _LightningLight.xyz - position;
                output.light = 0.02 + _LightningLight.w * float3(0.55, 0.75, 1.0) / (1.0 + dot(toLightning, toLightning) * 0.15);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float squared = dot(input.corner, input.corner);
                clip(1.0 - squared);
                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);

                // 水滴はレンズの働きをして、向こうの景色が上下左右さかさまに見える
                float3 color = SampleSceneColor(saturate(uv - input.corner * float2(0.05, 0.09))) / GetPreExposureMultiplier();
                float rim = squared * squared;
                float2 toHighlight = input.corner - float2(-0.35, 0.4);
                float highlight = exp(-dot(toHighlight, toHighlight) * 14.0);
                color = color * (1.1 - 0.4 * rim) + (0.05 + input.light) * (0.35 + 1.2 * rim + 4.0 * highlight);
                float edge = 1.0 - smoothstep(0.7, 1.0, squared);
                float opacity = input.opacity * edge;
                return half4(color * GetPreExposureMultiplier() * opacity, opacity);
            }
            ENDHLSL
        }
    }
}
