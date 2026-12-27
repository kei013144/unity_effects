Shader "UnityEffects/GrassBlade"
{
    // 草1本ずつ。位置と形は GrassField.compute の結果から作り、メッシュは使わない
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Off

        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex GrassVertex
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Assets/Grassland/Shaders/GrassBlade.hlsl"
            #include "Assets/Grassland/Shaders/GrassLighting.hlsl"

            half4 Frag(Varyings input) : SV_Target
            {
                float t = input.blade.x;
                float gust = input.blade.z;
                float isFar = smoothstep(30.0, 170.0, length(GetCameraPositionWS() - input.positionWS));
                float isEar = input.blade.w * smoothstep(0.68, 0.8, t) * (1.0 - isFar);
                float3 toCamera = normalize(GetCameraPositionWS() - input.positionWS);
                float3 normal = normalize(input.normalWS);
                normal *= dot(normal, toCamera) < 0.0 ? -1.0 : 1.0;

                float3 tipColor = GrassTipColor(input.blade.y);
                float3 albedo = lerp(tipColor * float3(0.35, 0.5, 0.4), tipColor, smoothstep(0.0, 0.8, t));
                albedo = lerp(albedo, float3(0.62, 0.48, 0.27), isEar);

                // 風で寝た草は、つやのある面が上を向いて明るく見える。これが風の波になる
                albedo *= 0.80 + 0.65 * gust * t;

                float shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(input.positionWS));
                shadow = lerp(shadow, 1.0, GetMainLightShadowFade(input.positionWS));
                float sunlight = shadow * HillSunlight(input.ground);

                // 根元は周りの草に囲まれて暗い
                float open = lerp(0.10, 1.0, t * sqrt(t));

                // 遠くの草は1画素に何本も重なる。明暗をならし、ちらつきを抑える
                open = lerp(open, 0.62, isFar);
                float diffuse = saturate(dot(normal, _SunDirection) * 0.7 + 0.3);
                float through = Backlight(toCamera) * (2.1 + 1.4 * isEar);
                float3 halfway = normalize(toCamera + _SunDirection);
                float gloss = pow(saturate(dot(normal, halfway)), 28.0) * 0.10 * t;

                float3 color = albedo * _SunColor * sunlight * open * (diffuse * 1.7 + through * float3(1.0, 1.05, 0.65));
                color += _SunColor * (gloss * sunlight);
                color += albedo * SkyAmbient(saturate(normal.y * 0.5 + 0.5)) * open;
                return half4(ApplyHaze(color, input.positionWS, GetCameraPositionWS()) * GetPreExposureMultiplier(), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            // 被写界深度などが、草の奥の地面ではなく草の深度を使うために必要
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex GrassVertex
            #pragma fragment Frag
            #include "Assets/Grassland/Shaders/GrassBlade.hlsl"

            float Frag(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "DepthNormalsOnly" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex GrassVertex
            #pragma fragment Frag
            #include "Assets/Grassland/Shaders/GrassBlade.hlsl"

            // 細い草の法線をそのまま書くと、足元の環境遮蔽がざらつく。上向きにそろえる
            half4 Frag(Varyings input) : SV_Target { return half4(0.0, 1.0, 0.0, 0.0); }
            ENDHLSL
        }
    }
}
