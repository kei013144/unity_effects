Shader "UnityEffects/SandCollapse"
{
    // 値はすべて SandCollapse スクリプトが渡す
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_local _LAYER_CAP _LAYER_PILE _LAYER_GRAIN
        #include "Assets/SandDissolve/Shaders/SandCollapseRender.hlsl"

        // 面積 0 の三角形は描かれない。同じ点に集めて消す
        #define HIDDEN_POSITION float4(2.0, 2.0, 2.0, 1.0)

        SandVaryings Vert(uint vertexId : SV_VertexID)
        {
            SandVaryings output;
            bool isVisible = GetSandVertex(vertexId, output);
            output.positionCS = isVisible ? TransformWorldToHClip(output.positionWS) : HIDDEN_POSITION;
            return output;
        }
        ENDHLSL

        // 本体の色
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _LIGHT_FALLOFF_QUADRATIC
            #pragma multi_compile _ _EXPOSURE

            #include "Assets/SandDissolve/Shaders/SandLighting.hlsl"

            half4 Frag(SandVaryings input) : SV_Target
            {
                float pixelSize = length(fwidth(input.positionWS));
                float3 normalWS = ClipAndGetNormal(input);

                half3 albedo = _SandColor.rgb;
                half smoothness = 0.1;
            #if defined(_LAYER_GRAIN)
                albedo = GetMineralColor(UnpackSandColor(input.color), input.grain.z);
            #else
                ApplySandDetail(input.positionWS, pixelSize, normalWS, albedo, smoothness);
            #endif
                return ShadeSand(input.positionCS, input.positionWS, normalWS, albedo, smoothness);
            }
            ENDHLSL
        }

        // 影。落ちている粒も砂山も影を落とす
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            SandVaryings ShadowVert(uint vertexId : SV_VertexID)
            {
                SandVaryings output;
                bool isVisible = GetSandVertex(vertexId, output);
            #if defined(_LAYER_GRAIN)
                // 表面すれすれの粒の影は省く。影の画素より細かく、斜面が黒くざらつくだけになる
                isVisible = isVisible && !IsNearSurface(_Grains[vertexId / 6].position);
            #endif
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - output.positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif
                float3 biased = ApplyShadowBias(output.positionWS, lightDirectionWS, lightDirectionWS);
                output.positionCS = isVisible ? ApplyShadowClamping(TransformWorldToHClip(biased)) : HIDDEN_POSITION;
                return output;
            }

            half4 Frag(SandVaryings input) : SV_Target
            {
                ClipAndGetNormal(input);
                return 0;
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

            half Frag(SandVaryings input) : SV_Target
            {
                ClipAndGetNormal(input);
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

            half4 Frag(SandVaryings input) : SV_Target
            {
                return half4(PackNormalWSToTexture(ClipAndGetNormal(input)), 0.0);
            }
            ENDHLSL
        }
    }
}
