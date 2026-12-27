Shader "UnityEffects/ScanBody"
{
    // 立方体に分解される体。走査面のそばだけを光らせる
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
            #pragma multi_compile _ _STAGE_RAY_TRACED
            #pragma require inlineraytracing : _STAGE_RAY_TRACED
            #include "Assets/CharacterStage/Shaders/BodyEffect.hlsl"
            #include "Assets/SandDissolve/Shaders/SandLighting.hlsl"
            #include "Assets/CharacterStage/Shaders/StageRayTracing.hlsl"

            float4 _ScanColor;
            float _ScanWidth;

            half4 Frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                half4 baseColor = SampleBaseAndClip(input);
                float3 normalWS = GetFacingNormal(input, isFrontFace);
                half4 color = ShadeSand(input.positionCS, input.positionWS, normalWS, baseColor.rgb, 0.3);

                // 走査面に近いほど強く光る
                if (_SandCutEnabled > 0.5)
                    color.rgb += _ScanColor.rgb * exp(-(_CutApexY - input.positionWS.y) / _ScanWidth) * GetPreExposureMultiplier();

                // 体を照らすレーザーの光。髪や腕の影も、レイを飛ばして求める
                float noise = InterleavedGradientNoise(input.positionCS.xy, 0);
                color.rgb += (baseColor.rgb + 0.04) * GetLaserLight(input.positionWS + normalWS * 0.01, normalWS, noise) * 0.45 * GetPreExposureMultiplier();
                return color;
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
