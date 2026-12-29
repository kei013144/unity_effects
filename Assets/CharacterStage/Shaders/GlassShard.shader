Shader "UnityEffects/GlassShard"
{
    // 鏡とガラスの破片。周りの景色を、レイトレーシングで反射と屈折の両方から求める
    Properties
    {
        [Toggle] _IsMirror("Is Mirror", Float) = 0
        _Thickness("Thickness (m)", Float) = 0.008
        _BevelWidth("Bevel Width (m)", Float) = 0.012
        _BevelTilt("Bevel Tilt", Range(0, 1)) = 0.45
        _Dispersion("Dispersion", Range(0, 0.2)) = 0.09

        // 1 でひびが入った状態。割れるまで縁の傾きを隠しておく
        _Cracked("Cracked", Range(0, 1)) = 0

        // 1 で奥行きを書かない。ガラス越しに見る主役が、ピントのぼけに巻き込まれるのを防ぐ
        [Toggle] _SkipDepth("Skip Depth", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+10" }

        HLSLINCLUDE
        // 全パスで同じ並びにすると、SRP Batcher が大量の破片をまとめて描ける
        #define GLASS_PROPERTIES \
            CBUFFER_START(UnityPerMaterial) \
            float _IsMirror; \
            float _Thickness; \
            float _BevelWidth; \
            float _BevelTilt; \
            float _Dispersion; \
            float _Cracked; \
            float _SkipDepth; \
            CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _STAGE_RAY_TRACED
            #pragma require inlineraytracing : _STAGE_RAY_TRACED
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/CharacterStage/Shaders/StageRayTracing.hlsl"
            #include "Assets/CharacterStage/Shaders/MirrorTrace.hlsl"

            GLASS_PROPERTIES

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;

                // x = 縁までの距離。側面は -1。yz = 縁へ向かう向き
                float3 edge : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 edgeWS : TEXCOORD2;
                float edgeDistance : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.edgeWS = TransformObjectToWorldDir(float3(input.edge.yz, 0.0), false);
                output.edgeDistance = input.edge.x;
                return output;
            }

            // 板に入って出るまでの曲がり方を求め、その先の色を返す
            float3 TraceThrough(float3 position, float3 view, float3 normal, float3 flatNormal, float refraction, float distance)
            {
                float3 inside = refract(-view, normal, 1.0 / refraction);
                float3 outside = refract(inside, flatNormal, refraction);
                if (dot(outside, outside) < 0.5)
                    outside = reflect(inside, flatNormal);

                float along = max(-dot(inside, flatNormal), 0.2);
                float3 exit = position + inside * (_Thickness / along) - flatNormal * 0.0006;
                return TraceScene(exit, normalize(outside), distance);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 position = input.positionWS;
                float3 toCamera = _WorldSpaceCameraPos - position;
                float distance = length(toCamera);
                float3 view = toCamera / distance;
                float3 flatNormal = normalize(input.normalWS);
                bool isSide = input.edgeDistance < -0.5;

                // 縁を斜めに削った形にする。ここで光が大きく曲がり、輪郭が光る
                float bevel = isSide ? 0.0 : _Cracked * (1.0 - smoothstep(0.0, _BevelWidth, input.edgeDistance));

                // 1画素より細くしか見えない縁は、傾きを弱める。遠くの破片が点々とちらつくのを防ぐ
                bevel *= saturate(_BevelWidth / max(fwidth(input.edgeDistance) * 2.0, 1e-5));

                // 縁に近いほど、面の向き（法線）を外側へ傾ける
                float3 normal = normalize(flatNormal + input.edgeWS * (bevel * _BevelTilt));
                normal = normalize(normal + view * max(0.02 - dot(normal, view), 0.0));

                float3 reflected = TraceScene(position + flatNormal * 0.0006, reflect(-view, normal), distance);
                float3 color;
                if (_IsMirror > 0.5 && !isSide)
                {
                    color = reflected * float3(0.9, 0.95, 0.94);
                }
                else
                {
                    float fresnel = GetFresnel(dot(view, normal), 0.04);
                    float3 seen;
                    if (bevel > 0.01)
                    {
                        // 青い光ほど大きく曲がる。色ごとに分けてたどると、縁に虹色がにじむ
                        seen.r = TraceThrough(position, view, normal, flatNormal, 1.52 - _Dispersion, distance).r;
                        seen.g = TraceThrough(position, view, normal, flatNormal, 1.52, distance).g;
                        seen.b = TraceThrough(position, view, normal, flatNormal, 1.52 + _Dispersion, distance).b;
                    }
                    else
                    {
                        seen = TraceThrough(position, view, flatNormal, flatNormal, 1.52, distance);
                    }

                    // 断面は光が長い距離を進むので、ガラスの緑が濃く出る
                    float3 tint = isSide ? float3(0.35, 0.72, 0.66) : float3(0.9, 0.965, 0.95);
                    color = seen * tint * (1.0 - fresnel) + reflected * fresnel;
                    if (isSide)
                        color += float3(0.006, 0.026, 0.024) * _RoomLight;
                }

                return half4(color * GetPreExposureMultiplier(), 1.0);
            }
            ENDHLSL
        }

        // 深度と法線を書くパス。ピントのぼけと動きのぶれが、破片の奥行きを知るのに使う
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode" = "DepthNormalsOnly" }

            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            GLASS_PROPERTIES

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings output;
                output.positionCS = TransformWorldToHClip(TransformObjectToWorld(positionOS.xyz));
                output.normalWS = TransformObjectToWorldNormal(normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                clip(0.5 - _SkipDepth);
                return half4(normalize(input.normalWS), 0.0);
            }
            ENDHLSL
        }

        // 影。鏡は濃く、ガラスは縁だけ落とす
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0

            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            GLASS_PROPERTIES
            float3 _LightDirection;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float edgeDistance : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION, float3 normalOS : NORMAL, float3 edge : TEXCOORD0)
            {
                Varyings output;
                float3 position = ApplyShadowBias(TransformObjectToWorld(positionOS.xyz), TransformObjectToWorldNormal(normalOS), _LightDirection);
                output.positionCS = ApplyShadowClamping(TransformWorldToHClip(position));
                output.edgeDistance = edge.x;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                clip(_IsMirror > 0.5 || input.edgeDistance < 0.006 ? 1.0 : -1.0);
                return 0;
            }
            ENDHLSL
        }
    }
}
