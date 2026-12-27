Shader "UnityEffects/TrainingGrid"
{
    // 升目の床と壁。線は画像ではなく、ワールド座標から計算して描く
    Properties
    {
        _WallColor("Wall Color", Color) = (0.2, 0.21, 0.25, 1)
        _FloorColor("Floor Color", Color) = (0.32, 0.33, 0.37, 1)
        _MajorColor("Major Line Color", Color) = (0.62, 0.64, 0.7, 1)
        _MinorColor("Minor Line Color", Color) = (0.11, 0.115, 0.14, 1)
        _CellSize("Cell Size (m)", Float) = 0.5
        _Divisions("Divisions", Float) = 5
        _MajorWidth("Major Line Width (m)", Float) = 0.008
        _MinorWidth("Minor Line Width (m)", Float) = 0.004
        _ShadowDarkness("Shadow Darkness", Range(0, 1)) = 0.55
        _Reflection("Floor Reflection", Range(0, 1)) = 0.9
        _LaserReceive("Laser Light", Range(0, 4)) = 1
        _WallZ("Wall Z (m)", Float) = 3.9
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        #include "Assets/CharacterStage/Shaders/StageGrid.hlsl"

        CBUFFER_START(UnityPerMaterial)
        STAGE_GRID_PROPERTIES
        half _ShadowDarkness;
        half _Reflection;
        half _LaserReceive;
        float _WallZ;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            return output;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            // 頂点側にも同じキーワードを付ける。レイを使う画素側だけが新しい形式でコンパイルされると、DX12 では組み合わせて描けない
            #pragma multi_compile _ _STAGE_RAY_TRACED
            #pragma require inlineraytracing : _STAGE_RAY_TRACED

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #define STAGE_GRID_FUNCTIONS
            #include "Assets/CharacterStage/Shaders/StageGrid.hlsl"
            #include "Assets/CharacterStage/Shaders/StageRayTracing.hlsl"


            // 床に映るもの。体に当たれば体の色、当たらなければ奥の壁の升目
            float3 GetReflection(float3 position, float3 direction)
            {
                float wallDistance = (_WallZ - position.z) / max(direction.z, 1e-3);
                float maxDistance = min(wallDistance, 30.0);
                uint bodyPart;
                float hitDistance = TraceBody(position + float3(0.0, 0.003, 0.0), direction, maxDistance, false, bodyPart);

                float3 color;
                if (hitDistance >= 0.0)
                {
                    color = _BodyColors[min(bodyPart, MAX_BODY_PARTS - 1)].rgb * 0.6;
                    maxDistance = hitDistance;
                }
                else
                {
                    float3 onWall = position + direction * wallDistance;
                    color = GetGridColor(onWall.xy, wallDistance * 0.004, _WallColor.rgb);
                }

                return color + GetLaserGlow(position, direction, maxDistance);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 position = input.positionWS;
                float3 normal = normalize(input.normalWS);
                bool isFloor = normal.y > 0.5;
                float2 coordinate = isFloor ? position.xz : position.xy;
                float3 albedo = GetGridColor(coordinate, fwidth(coordinate), isFloor ? _FloorColor.rgb : _WallColor.rgb);

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(position));
                float3 color = albedo * (1.0 - _ShadowDarkness * (1.0 - mainLight.shadowAttenuation));

                float noise = InterleavedGradientNoise(input.positionCS.xy, 0);
                color += (albedo + 0.04) * GetLaserLight(position, normal, noise) * _LaserReceive;

                // 浅い角度で見るほど、床はよく映り込む
                if (isFloor)
                {
                    float3 view = GetWorldSpaceNormalizeViewDir(position);
                    float fresnel = 0.12 + 0.88 * pow(1.0 - saturate(dot(view, normal)), 4.0);
                    color = lerp(color, GetReflection(position, reflect(-view, normal)), fresnel * _Reflection);
                }

                return half4(color * GetPreExposureMultiplier(), 1.0);
            }
            ENDHLSL
        }

        // 深度だけを書くパス
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            half Frag(Varyings input) : SV_Target
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }

        // 深度と法線を書くパス。SSAO（すき間の暗がり）が使う
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode" = "DepthNormalsOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(PackNormalWSToTexture(normalize(input.normalWS)), 0.0);
            }
            ENDHLSL
        }
    }
}
