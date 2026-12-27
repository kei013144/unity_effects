Shader "UnityEffects/WetBody"
{
    // 雨に濡れた体。色が濃くなり、水の筋が流れ落ちる
    Properties
    {
        _BaseMap("Base Map", 2D) = "white" {}
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _AlphaCutoff("Alpha Cutoff", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Cull Off

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _LIGHT_FALLOFF_QUADRATIC
            #pragma multi_compile _ _EXPOSURE
            #include "Assets/CharacterStage/Shaders/BodyEffect.hlsl"
            #include "Assets/SandDissolve/Shaders/SandLighting.hlsl"

            #include "Assets/SandDissolve/Shaders/SandNoise.hlsl"

            float _Wetness;

            // 表面を伝う水の厚み。縦に長く引き伸ばしたノイズを下へ流す
            float GetWaterFilm(float3 position)
            {
                float wobble = ValueNoise(position * 14.0) * 0.6;
                float3 coordinate = float3(position.x * 85.0 + wobble, position.y * 7.0 + _Time.y * 2.2, position.z * 85.0);
                float speed = ValueNoise(float3(position.xz * 40.0, 5.0));
                coordinate.y += _Time.y * speed * 2.0;
                return smoothstep(0.62, 0.86, ValueNoise(coordinate)) + 0.35 * smoothstep(0.75, 0.9, ValueNoise(position * 170.0));
            }

            half4 Frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                half4 baseColor = SampleBaseAndClip(input);
                float3 normalWS = GetFacingNormal(input, isFrontFace);

                // 水の筋の厚みの差から、表面の傾きを作る
                float film = GetWaterFilm(input.positionWS);
                float3 dx = ddx(input.positionWS);
                float3 dy = ddy(input.positionWS);
                float3 r1 = cross(dy, normalWS);
                float3 r2 = cross(normalWS, dx);
                float determinant = dot(dx, r1);
                float3 slope = sign(determinant) * (ddx(film) * r1 + ddy(film) * r2) * 0.0015;
                float3 wetNormal = normalize(abs(determinant) * normalWS - slope * _Wetness + normalWS * 1e-12);

                // 濡れると光が中に入り込み、色が濃く暗くなる
                half3 albedo = baseColor.rgb * lerp(1.0, 0.62, _Wetness) * lerp(1.0, baseColor.rgb, _Wetness * 0.25);
                return ShadeSand(input.positionCS, input.positionWS, wetNormal, albedo, lerp(0.3, 0.78 + 0.14 * saturate(film), _Wetness));
            }
            ENDHLSL
        }

        // 影
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #define BODY_PASS_SHADOW
            #include "Assets/CharacterStage/Shaders/BodyEffect.hlsl"
            ENDHLSL
        }

        // 深度だけを書くパス
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #define BODY_PASS_DEPTH
            #include "Assets/CharacterStage/Shaders/BodyEffect.hlsl"
            ENDHLSL
        }

        // 深度と法線を書くパス。SSAO（すき間の暗がり）が使う
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode" = "DepthNormalsOnly" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment DepthNormalsFrag
            #define BODY_PASS_DEPTH
            #include "Assets/CharacterStage/Shaders/BodyEffect.hlsl"
            ENDHLSL
        }
    }
}
