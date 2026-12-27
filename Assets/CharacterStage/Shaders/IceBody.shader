Shader "UnityEffects/IceBody"
{
    // 足元から凍っていく体と、割れた氷の破片
    Properties
    {
        _BaseMap("Base Map", 2D) = "white" {}
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _AlphaCutoff("Alpha Cutoff", Float) = 0
        _IceColor("Ice Color", Color) = (0.42, 0.72, 0.95, 1)
        _FrostScale("Frost Scale", Float) = 9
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

            // 破片のマテリアルは実行中に作る。shader_feature だと、使う素材が無いとみなされてビルドで消えてしまう
            #pragma multi_compile_local _ _DEBRIS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _LIGHT_FALLOFF_QUADRATIC
            #pragma multi_compile _ _EXPOSURE
            #include "Assets/CharacterStage/Shaders/BodyEffect.hlsl"
            #include "Assets/SandDissolve/Shaders/SandLighting.hlsl"

            half4 _IceColor;
            float _FrostScale;
            float _IceFrontY;

            half4 Frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                half4 baseColor = SampleBaseAndClip(input);
                float3 normalWS = GetFacingNormal(input, isFrontFace);
                float3 rest = input.rest.xyz;

                // 凍った所と凍っていない所の境目を、ノイズでぎざぎざにする
                float coarse = ValueNoise(rest * _FrostScale);
                float fine = ValueNoise(rest * _FrostScale * 5.3);
                float ice = smoothstep(-0.02, 0.05, _IceFrontY - rest.y + (coarse - 0.5) * 0.25 + (fine - 0.5) * 0.08);
                float frontGlow = ice * (1.0 - ice) * 4.0;

                // 霜は、2つのノイズの差が小さい所に出る細い筋
                float veins = 1.0 - smoothstep(0.0, 0.06, abs(ValueNoise(rest * _FrostScale * 2.1) - ValueNoise(rest * _FrostScale * 2.1 + 31.0)));
                float frost = saturate(veins * 0.6 + smoothstep(0.55, 0.9, fine) * 0.35 + saturate(normalWS.y) * 0.35);

                // 断面は元の絵を持たないので、氷だけの色にする
                float isInside = input.rest.w;
                half3 iceColor = lerp(lerp(baseColor.rgb, _IceColor.rgb, 0.55), _IceColor.rgb * 0.9, isInside);
                iceColor = lerp(iceColor, half3(0.85, 0.93, 1.0), frost * 0.7);

                float3 bump = float3(coarse, fine, ValueNoise(rest * _FrostScale * 3.0 + 9.0)) - 0.5;
                float3 iceNormal = normalize(normalWS + bump * 0.35);
                half4 color = ShadeSand(input.positionCS, input.positionWS, lerp(normalWS, iceNormal, ice),
                                        lerp(baseColor.rgb, iceColor, ice), lerp(0.3, 0.88 - frost * 0.4, ice));

                // 氷の中を抜けてくる光の代わり。輪郭ほど明るい
                float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float rim = pow(1.0 - saturate(dot(view, iceNormal)), 3.0);
                float3 glow = _IceColor.rgb * (ice * (rim * 0.7 + 0.06) + frontGlow * 0.8);
                return half4(color.rgb + glow * GetPreExposureMultiplier(), 1.0);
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
            #pragma multi_compile_local _ _DEBRIS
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
            #pragma multi_compile_local _ _DEBRIS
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
            #pragma multi_compile_local _ _DEBRIS
            #define BODY_PASS_DEPTH
            #include "Assets/CharacterStage/Shaders/BodyEffect.hlsl"
            ENDHLSL
        }
    }
}
