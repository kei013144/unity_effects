Shader "UnityEffects/EndlessItem"
{
    // EndlessField で並べる木と岩。FBX に付けて使う。プレイヤーから遠いほど、画素を多く間引いて薄く見せる
    Properties
    {
        [MainTexture] _BaseMap("テクスチャ", 2D) = "white" {}
        [MainColor] _BaseColor("色", Color) = (1, 1, 1, 1)
        _Cutoff("切り抜きの境目。葉は 0.4、幹と岩は 0", Range(0, 1)) = 0
        _Backlight("光の透け具合。葉は 0.4、幹と岩は 0", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseColor;
            float _Cutoff;
            float _Backlight;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        // xy がプレイヤーの位置、z が薄くなり始める距離、w が消える距離。EndlessField.cs が渡す
        float4 _FieldFade;

        struct Attributes
        {
            float3 position : POSITION;
            float3 normal : NORMAL;
            float2 uv : TEXCOORD0;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float fog : TEXCOORD2;
            float2 uv : TEXCOORD3;
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            output.positionWS = TransformObjectToWorld(input.position);
            output.normalWS = TransformObjectToWorldNormal(input.normal);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.fog = ComputeFogFactor(output.positionCS.z);
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            return output;
        }

        // 遠いほど多くの画素を捨てる。半透明と違い、描く順番を気にしなくてよい
        // 残った画素には、テクスチャの色を返す
        float3 ClipPixel(Varyings input)
        {
            float4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
            clip(color.a - _Cutoff);

            // EndlessField がないときは、いつも全部を描く
            if (_FieldFade.w <= 0.0)
                return color.rgb;

            float alpha = 1.0 - smoothstep(_FieldFade.z, _FieldFade.w, distance(input.positionWS.xz, _FieldFade.xy));
            if (alpha < 1.0)
                clip(alpha - InterleavedGradientNoise(input.positionCS.xy, 0));
            return color.rgb;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            half4 Frag(Varyings input) : SV_Target
            {
                float3 albedo = ClipPixel(input);
                float3 normal = normalize(input.normalWS);
                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float sunlight = saturate(lerp(dot(normal, light.direction), 1.0, _Backlight)) * lerp(light.shadowAttenuation, 1.0, _Backlight * 0.8);
                float3 color = albedo * (light.color * sunlight + SampleSH(normal));
                return half4(MixFog(color, input.fog), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex VertShadow
            #pragma fragment Frag

            float3 _LightDirection;

            Varyings VertShadow(Attributes input)
            {
                Varyings output = Vert(input);
                output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(output.positionWS, output.normalWS, _LightDirection)));
                return output;
            }

            // 消えかけの木は、影も一緒に薄くする
            half4 Frag(Varyings input) : SV_Target
            {
                ClipPixel(input);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float Frag(Varyings input) : SV_Target
            {
                ClipPixel(input);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "DepthNormalsOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings input) : SV_Target
            {
                ClipPixel(input);
                return half4(normalize(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
