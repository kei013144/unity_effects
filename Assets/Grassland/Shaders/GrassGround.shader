Shader "UnityEffects/GrassGround"
{
    // 草の下の地面。カメラを中心にした円形のメッシュを、丘の高さまで動かす
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+10" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Assets/Grassland/Shaders/Grassland.hlsl"
        #include "Assets/Grassland/Shaders/GrassLighting.hlsl"

        // 草が生える一番遠い距離（m）
        float _GrassReach;

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
        };

        Varyings Vert(float3 position : POSITION)
        {
            Varyings output;
            float2 xz = position.xz + GetCameraPositionWS().xz;

            // 遠くはメッシュが粗く、草の根元が埋まることがある。その分だけ下げる
            output.positionWS = float3(xz.x, HillHeight(xz) - 0.01 - length(position.xz) * 0.0006, xz.y);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            return output;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            half4 Frag(Varyings input) : SV_Target
            {
                float2 xz = input.positionWS.xz;
                float3 offset = GetCameraPositionWS() - input.positionWS;
                float cameraDistance = length(offset);
                float3 toCamera = offset / cameraDistance;

                // 近くは草の根元の暗い色、遠くは草の先をならした色
                float far = smoothstep(0.06, 0.8, cameraDistance / _GrassReach);
                float tone = saturate(0.2 + SmoothNoise(xz / 19.0, 7u) * 0.6);
                float gust = GustStrength(xz);
                float3 albedo = GrassTipColor(tone) * lerp(0.16, 0.56 + 0.40 * gust, far);

                float shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(input.positionWS));
                shadow = lerp(shadow, 1.0, GetMainLightShadowFade(input.positionWS));
                float sunlight = shadow * HillSunlight(xz);
                float3 color = albedo * _SunColor * sunlight * (lerp(0.45, 0.85, far) + Backlight(toCamera) * 2.1 * far * float3(1.0, 1.05, 0.65));
                color += albedo * SkyAmbient(1.0) * lerp(0.4, 0.8, far);
                return half4(ApplyHaze(color, input.positionWS, GetCameraPositionWS()) * GetPreExposureMultiplier(), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            float Frag(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "DepthNormalsOnly" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings input) : SV_Target { return half4(HillNormal(input.positionWS.xz), 0.0); }
            ENDHLSL
        }
    }
}
