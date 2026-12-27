Shader "UnityEffects/SandBody"
{
    // 砂になっていく体。元のマテリアルの代わりに SandCollapse スクリプトが一時的に付ける
    Properties
    {
        _BaseMap("Base Map", 2D) = "white" {}
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _AlphaCutoff("Alpha Cutoff", Float) = 0
        _SandAmount("Sand Amount", Range(0, 1)) = 0
        _BodyTop("Body Top", Float) = 2
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/SandDissolve/Shaders/SandCollapseRender.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        float4 _BaseMap_ST;
        half4 _BaseColor;
        half _AlphaCutoff;
        half _SandAmount;
        float _BodyTop;

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float2 uv : TEXCOORD2;
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.uv = input.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
            return output;
        }

        // 崩れた所と、テクスチャの透明な所を捨てる
        half4 SampleBaseAndClip(Varyings input)
        {
            half4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
            clip(color.a - _AlphaCutoff);
            clip(GetCutY(input.positionWS.xz) - input.positionWS.y);
            return color;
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

            half4 Frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                float pixelSize = length(fwidth(input.positionWS));
                half4 baseColor = SampleBaseAndClip(input);
                float3 normalWS = normalize(input.normalWS) * (isFrontFace ? 1.0 : -1.0);

                float3 sandNormalWS = normalWS;
                half3 sandColor = lerp(_SandColor.rgb, baseColor.rgb, _ColorKeep);
                half sandSmoothness;
                ApplySandDetail(input.positionWS, pixelSize, sandNormalWS, sandColor, sandSmoothness);

                // 元の絵の明暗を少し残し、顔や服の模様が分かる砂の像にする
                half brightness = sqrt(dot(baseColor.rgb, half3(0.2126, 0.7152, 0.0722)));
                sandColor *= lerp(lerp(0.55, 1.1, brightness), 1.0, _ColorKeep);

                // 足元から頭へ、まだらに砂へ変わっていく
                float height = saturate((input.positionWS.y - _FloorY) / max(_BodyTop - _FloorY, 0.01));
                float order = height * 0.6 + ValueNoise(input.positionWS * 14.0) * 0.3 + Hash31(floor(input.positionWS / 0.004)) * 0.1;
                half sand = smoothstep(order - 0.02, order + 0.02, _SandAmount * 1.06 - 0.03);

                return ShadeSand(input.positionCS, input.positionWS, normalize(lerp(normalWS, sandNormalWS, sand)),
                                 lerp(baseColor.rgb, sandColor, sand), lerp(0.1, sandSmoothness, sand));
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
            #pragma vertex ShadowVert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            Varyings ShadowVert(Attributes input)
            {
                Varyings output = Vert(input);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - output.positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif
                float3 biased = ApplyShadowBias(output.positionWS, output.normalWS, lightDirectionWS);
                output.positionCS = ApplyShadowClamping(TransformWorldToHClip(biased));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                SampleBaseAndClip(input);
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

            half Frag(Varyings input) : SV_Target
            {
                SampleBaseAndClip(input);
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

            half4 Frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                SampleBaseAndClip(input);
                return half4(PackNormalWSToTexture(normalize(input.normalWS) * (isFrontFace ? 1.0 : -1.0)), 0.0);
            }
            ENDHLSL
        }
    }
}
