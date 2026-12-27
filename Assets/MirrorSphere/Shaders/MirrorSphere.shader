Shader "UnityEffects/MirrorSphere"
{
    // 鏡の球。画素ごとにレイを飛ばし、跳ね返った先に見える色を求める
    Properties
    {
        _Color("Color", Color) = (1, 1, 1, 1)
        _Reflectance("Reflectance", Range(0, 1)) = 0
        [Toggle] _IsFloor("Is Floor", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 5.0
            #pragma require inlineraytracing
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include <UnityRayQuery.cginc>

            // 鏡どうしで跳ね返り続けないように、回数を区切る
            #define MAX_BOUNCES 6

            CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float _Reflectance;
            float _IsFloor;
            CBUFFER_END

            struct Surface
            {
                float3 color;
                float reflectance;
                float3 center;
                float isFloor;
            };

            StructuredBuffer<Surface> _Surfaces;
            RaytracingAccelerationStructure _SceneAccelStruct;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings Vert(float4 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(normalOS);
                return output;
            }

            // レイを1本飛ばす。当たれば距離と物体の番号が分かる。当たらなければ -1
            float Trace(float3 origin, float3 direction, out uint id)
            {
                RayDesc ray;
                ray.Origin = origin;
                ray.Direction = direction;
                ray.TMin = 0.001;
                ray.TMax = 100.0;

                UnityRayQuery<RAY_FLAG_FORCE_OPAQUE> query;
                query.TraceRayInline(_SceneAccelStruct, RAY_FLAG_NONE, 0xFF, ray);
                query.Proceed();

                id = 0;
                if (query.CommittedStatus() != COMMITTED_TRIANGLE_HIT)
                    return -1.0;

                id = query.CommittedInstanceID();
                return query.CommittedRayT();
            }

            // Skybox の色。何にも当たらなかったレイが見る景色
            float3 GetSky(float3 direction)
            {
                float4 sky = SAMPLE_TEXTURECUBE_LOD(_GlossyEnvironmentCubeMap, sampler_GlossyEnvironmentCubeMap, direction, 0.0);
                return DecodeHDREnvironment(sky, _GlossyEnvironmentCubeMap_HDR);
            }

            // 映り込みを除いた、その場所自身の色。影もレイで調べる
            float3 Shade(float3 position, float3 normal, float3 color, float isFloor)
            {
                if (isFloor > 0.5)
                {
                    float2 cell = floor(position.xz * 2.0);
                    color *= fmod(abs(cell.x + cell.y), 2.0) < 0.5 ? 1.0 : 0.35;
                }

                uint id;
                Light light = GetMainLight();
                float lit = saturate(dot(normal, light.direction));
                if (lit > 0.0 && Trace(position + normal * 0.001, light.direction, id) >= 0.0)
                    lit = 0.0;

                return color * (lit * light.color + 0.25);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float3 position = input.positionWS;
                float3 normal = normalize(input.normalWS);
                float3 direction = normalize(position - _WorldSpaceCameraPos);

                Surface surface;
                surface.color = _Color.rgb;
                surface.reflectance = _Reflectance;
                surface.isFloor = _IsFloor;

                float3 result = 0.0;
                float weight = 1.0;
                for (int i = 0; i < MAX_BOUNCES; i++)
                {
                    result += weight * (1.0 - surface.reflectance) * Shade(position, normal, surface.color, surface.isFloor);
                    weight *= surface.reflectance;
                    if (weight < 0.01)
                        break;

                    direction = reflect(direction, normal);
                    uint id;
                    float distance = Trace(position + normal * 0.001, direction, id);
                    if (distance < 0.0)
                    {
                        result += weight * GetSky(direction);
                        break;
                    }

                    // 当たった場所を、次の反射の出発点にする
                    position += direction * distance;
                    surface = _Surfaces[id];
                    normal = surface.isFloor > 0.5 ? float3(0.0, 1.0, 0.0) : normalize(position - surface.center);
                }

                return float4(result * GetPreExposureMultiplier(), 1.0);
            }
            ENDHLSL
        }
    }
}
