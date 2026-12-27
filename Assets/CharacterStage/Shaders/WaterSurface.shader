Shader "UnityEffects/WaterSurface"
{
    // 浅い水面。映り込みと、水を通して見える足や水底を、レイトレーシングで求める
    Properties
    {
        _Absorption("Absorption (1/m)", Vector) = (4, 1.1, 0.5, 0)
        _ScatterColor("Scatter Color", Color) = (0.03, 0.26, 0.36, 1)
        _CausticStrength("Caustic Strength", Range(0, 2)) = 1.3
        _Highlight("Highlight", Range(0, 20)) = 6
        _Reflectance("Reflectance Boost", Range(0, 1)) = 0.35

        [Header(Copied from TrainingGrid)]
        _WallColor("Wall Color", Color) = (0.2, 0.21, 0.25, 1)
        _FloorColor("Floor Color", Color) = (0.32, 0.33, 0.37, 1)
        _MajorColor("Major Line Color", Color) = (0.62, 0.64, 0.7, 1)
        _MinorColor("Minor Line Color", Color) = (0.11, 0.115, 0.14, 1)
        _CellSize("Cell Size (m)", Float) = 0.5
        _Divisions("Divisions", Float) = 5
        _MajorWidth("Major Line Width (m)", Float) = 0.008
        _MinorWidth("Minor Line Width (m)", Float) = 0.004
        _ShadowDarkness("Shadow Darkness", Range(0, 1)) = 0.55
        _WallZ("Wall Z (m)", Float) = 3.9
    }

    SubShader
    {
        // 不透明な物を描き終えた絵を読むので、半透明の順番で描く
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _STAGE_RAY_TRACED
            #pragma require inlineraytracing : _STAGE_RAY_TRACED

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Assets/CharacterStage/Shaders/StageGrid.hlsl"

            CBUFFER_START(UnityPerMaterial)
            STAGE_GRID_PROPERTIES
            float4 _Absorption;
            half4 _ScatterColor;
            half _CausticStrength;
            half _Highlight;
            half _Reflectance;
            half _ShadowDarkness;
            float _WallZ;
            CBUFFER_END

            #define STAGE_GRID_FUNCTIONS
            #include "Assets/CharacterStage/Shaders/StageGrid.hlsl"
            #include "Assets/CharacterStage/Shaders/StageRayTracing.hlsl"
            #include "Assets/CharacterStage/Shaders/Lightning.hlsl"

            Texture2D<float4> _WaterSurface;
            SamplerState sampler_WaterSurface;
            float2 _WaterOrigin;
            float _WaterSize;
            float _FloorY;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            // 体の一点が画面に映っていれば、その色を使う。隠れていれば部位の平均の色で代える
            // レイで分かるのは当たった場所だけで、テクスチャの色までは分からないため
            float3 GetBodyColor(float3 position, uint bodyPart)
            {
                float3 average = _BodyColors[min(bodyPart, MAX_BODY_PARTS - 1)].rgb * 0.5;
                float4 positionCS = TransformWorldToHClip(position);
                float2 uv = positionCS.xy / positionCS.w * 0.5 + 0.5;
                #if UNITY_UV_STARTS_AT_TOP
                uv.y = 1.0 - uv.y;
                #endif
                if (positionCS.w <= 0.0 || any(uv <= 0.0) || any(uv >= 1.0))
                    return average;

                float seenDepth = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float visible = 1.0 - smoothstep(0.03, 0.08, abs(seenDepth - positionCS.w));
                return lerp(average, SampleSceneColor(uv) / GetPreExposureMultiplier(), visible);
            }

            float3 GetReflection(float3 position, float3 direction)
            {
                float wallDistance = direction.z > 1e-3 ? (_WallZ - position.z) / direction.z : 1e5;
                float maxDistance = min(wallDistance, 30.0);
                uint bodyPart;
                float hitDistance = TraceBody(position, direction, maxDistance, false, bodyPart);
                if (hitDistance >= 0.0)
                    return GetBodyColor(position + direction * hitDistance, bodyPart) + GetBoltGlow(position, direction, hitDistance);

                float3 onWall = position + direction * maxDistance;
                float3 wall = GetGridColor(onWall.xy, max(maxDistance, 0.1) * 0.004, _WallColor.rgb);
                float3 toBolt = _BoltPoints[0].xyz - onWall;
                wall *= 1.0 + _BoltColor.rgb * 0.25 / (1.0 + dot(toBolt.xx, toBolt.xx) * 0.2);
                return lerp(wall, _WallColor.rgb * 0.4, smoothstep(8.0, 25.0, wallDistance)) + GetBoltGlow(position, direction, maxDistance);
            }

            float3 GetUnderwater(float3 position, float3 direction, float2 pixelSize, float noise)
            {
                float floorDistance = (position.y - _FloorY) / max(-direction.y, 0.05);
                uint bodyPart;
                float hitDistance = TraceBody(position, direction, floorDistance, false, bodyPart);
                float3 color;
                float distanceInWater = floorDistance;
                if (hitDistance >= 0.0)
                {
                    distanceInWater = hitDistance;
                    color = GetBodyColor(position + direction * hitDistance, bodyPart);
                }
                else
                {
                    float3 onFloor = position + direction * floorDistance;
                    color = GetGridColor(onFloor.xz, pixelSize, _FloorColor.rgb);
                    float shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(onFloor));
                    float2 uv = (onFloor.xz - _WaterOrigin) / _WaterSize;
                    float focus = _WaterSurface.SampleLevel(sampler_WaterSurface, uv, 0).w;

                    // 影の中には光が届かないので、網目模様も出ない
                    color *= (1.0 - _ShadowDarkness * (1.0 - shadow)) * max(1.0 + (focus - 1.0) * _CausticStrength * shadow, 0.3);

                    // 落雷やレーザーの光。影はレイで求めるので、体の影が水底にくっきり落ちる
                    color += (GetGridColor(onFloor.xz, pixelSize, _FloorColor.rgb) + 0.04) * GetLaserLight(onFloor, float3(0.0, 1.0, 0.0), noise) * lerp(1.0, focus, 0.7);
                }

                // 水は赤い光から先に吸い込むので、深いほど青緑に見える
                float3 transmittance = exp(-_Absorption.rgb * distanceInWater);
                return color * transmittance + _ScatterColor.rgb * (1.0 - transmittance);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 position = input.positionWS;
                float2 uv = (position.xz - _WaterOrigin) / _WaterSize;
                float2 pixelSize = fwidth(position.xz);
                float2 slope = _WaterSurface.Sample(sampler_WaterSurface, uv).xy * all(uv == saturate(uv));
                float3 normal = normalize(float3(-slope.x, 1.0, -slope.y));
                float3 view = GetWorldSpaceNormalizeViewDir(position);

                // 遠くでは、カメラから見えない裏向きの波が出る。少し起こして表に向ける
                normal = normalize(normal + view * max(0.02 - dot(normal, view), 0.0));

                float3 reflected = reflect(-view, normal);
                reflected.y = max(reflected.y, 0.01);
                float3 color = GetUnderwater(position, refract(-view, normal, 1.0 / 1.333), pixelSize, InterleavedGradientNoise(input.positionCS.xy, 0));

                // 正面から見ると水底が、浅い角度で見ると映り込みがよく見える
                // 本物の水は正面でほとんど映らない。絵として見せるため、_Reflectance で映り込みを足す
                float facing = saturate(dot(view, normal));
                float fresnel = 0.02 + 0.98 * pow(1.0 - facing, 5.0);
                fresnel = lerp(fresnel, sqrt(fresnel), _Reflectance);
                color = lerp(color, GetReflection(position, normalize(reflected)), fresnel);

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(position));
                float highlight = pow(saturate(dot(normalize(reflected), mainLight.direction)), 400.0);
                color += mainLight.color * (highlight * _Highlight * mainLight.shadowAttenuation);
                return half4(color * GetPreExposureMultiplier(), 1.0);
            }
            ENDHLSL
        }
    }
}
