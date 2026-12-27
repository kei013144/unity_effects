Shader "UnityEffects/ImpactParticles"
{
    // 火花とガラスの粉。テクスチャを使わず、式で形を作る
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }

            // 光として足し合わせる
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/CharacterStage/Shaders/ImpactParticle.hlsl"

            StructuredBuffer<Particle> _Particles;
            float3 _SparkColor;
            float _ShutterSeconds;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 corner : TEXCOORD0;
                nointerpolation float3 color : TEXCOORD1;
                nointerpolation float kind : TEXCOORD2;
            };

            static const float2 k_corners[6] = { float2(-1, -1), float2(1, 1), float2(-1, 1), float2(-1, -1), float2(1, -1), float2(1, 1) };

            Varyings Vert(uint vertexId : SV_VertexID)
            {
                Varyings output = (Varyings)0;
                Particle particle = _Particles[vertexId / 6];
                if (particle.life <= 0.0 || particle.age >= particle.life)
                    return output;

                float2 corner = k_corners[vertexId % 6];
                float3 position = particle.position;
                float3 toCamera = GetCameraPositionWS() - position;
                float cameraDistance = max(length(toCamera), 0.05);
                float pixel = cameraDistance / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y);
                float remaining = 1.0 - particle.age / particle.life;

                // レンズのすぐ前の粒は大きな塊に見えるので消す
                float nearFade = smoothstep(0.35, 1.1, cameraDistance);
                float3 color;
                if ((int)particle.kind == KIND_SPARK)
                {
                    // 進む向きに引き伸ばす。1画素より細い分は暗くして、太さを保つ
                    float radius = max(particle.radius, pixel);
                    float3 along = normalize(particle.velocity + float3(0.0, 1e-4, 0.0));
                    float3 side = normalize(cross(along, toCamera / cameraDistance) + float3(1e-5, 0.0, 0.0));
                    position += side * (corner.x * radius) + along * (corner.y * (radius + length(particle.velocity) * _ShutterSeconds * 0.5));
                    color = _SparkColor * lerp(float3(0.8, 0.12, 0.03), 1.0, remaining * remaining) * (particle.radius / radius) * smoothstep(0.0, 0.25, remaining);
                }
                else
                {
                    // 平らな粉が回り、光をこちらへ返した瞬間だけ強く光る
                    float flash = pow(abs(sin(particle.age * (6.0 + 14.0 * particle.random) + particle.random * 90.0)), 14.0);
                    float radius = max(particle.radius * (1.0 + flash), pixel);
                    position += (UNITY_MATRIX_I_V._m00_m10_m20 * corner.x + UNITY_MATRIX_I_V._m01_m11_m21 * corner.y) * radius;
                    color = lerp(float3(0.35, 0.75, 1.3), float3(1.3, 1.0, 0.7), frac(particle.random * 7.0)) * (0.12 + 7.0 * flash) * saturate(particle.radius * 2.0 / radius) * remaining;
                }

                output.positionCS = TransformWorldToHClip(position);
                output.corner = corner;
                output.color = color * nearFade;
                output.kind = particle.kind;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 fade = saturate(1.0 - input.corner * input.corner);
                float disc = saturate(1.0 - dot(input.corner, input.corner));
                float shape = (int)input.kind == KIND_SPARK ? fade.x * fade.y : disc * disc * 1.6;
                return half4(input.color * (shape * GetPreExposureMultiplier()), 0.0);
            }
            ENDHLSL
        }
    }
}
