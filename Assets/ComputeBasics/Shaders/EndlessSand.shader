Shader "UnityEffects/EndlessSand"
{
    // 丘の高さに、画像に残った足跡の高さを足して砂漠を描く
    Properties
    {
        _SandColor("砂の色", Color) = (0.76, 0.60, 0.40, 1)
        _Ripple("風紋の高さ（メートル）", Range(0, 0.02)) = 0.006
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "EndlessGround.hlsl"

        TEXTURE2D(_Trail);
        SAMPLER(sampler_linear_repeat);

        // xy が足跡を残す範囲の真ん中、z が範囲の1辺（メートル）
        float4 _TrailArea;

        CBUFFER_START(UnityPerMaterial)
            float4 _SandColor;
            float _Ripple;
        CBUFFER_END

        // 足跡の高さ。画像は同じ絵がくり返すので、世界の位置をそのまま割って読める
        float TrailHeight(float2 xz)
        {
            float2 offset = abs(xz - _TrailArea.xy) / (_TrailArea.z * 0.5);
            float inside = 1.0 - smoothstep(0.85, 0.98, max(offset.x, offset.y));
            return SAMPLE_TEXTURE2D_LOD(_Trail, sampler_linear_repeat, xz / _TrailArea.z, 0).r * inside;
        }

        // 足跡と風紋。踏んだ所は風紋が消える
        float SandDetail(float2 xz)
        {
            float trail = TrailHeight(xz);
            float bend = sin(xz.x * 0.9 + sin(xz.y * 0.7) * 1.3) * 1.6 + sin(xz.y * 1.7 + xz.x * 0.4) * 0.5;
            float ripple = sin(xz.y * 34.0 + xz.x * 9.0 + bend);
            return trail + (ripple - 0.35 * ripple * ripple) * _Ripple * saturate(1.0 - abs(trail) * 60.0);
        }

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float fog : TEXCOORD1;
        };

        Varyings Vert(float3 position : POSITION)
        {
            Varyings output;
            output.positionWS = TransformObjectToWorld(position);
            output.positionWS.y = GroundHeight(output.positionWS.xz) + TrailHeight(output.positionWS.xz);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.fog = ComputeFogFactor(output.positionCS.z);
            return output;
        }

        float3 SandNormal(float3 positionWS)
        {
            // 遠くでは風紋が画素より細かくなり、ちらつく。離れるほど弱める
            float detail = saturate(1.6 - length(positionWS - GetCameraPositionWS()) / 12.0);
            float2 xz = positionWS.xz;
            float gap = 0.007;
            float x = SandDetail(xz + float2(gap, 0.0)) - SandDetail(xz - float2(gap, 0.0));
            float z = SandDetail(xz + float2(0.0, gap)) - SandDetail(xz - float2(0.0, gap));
            float3 ground = GroundNormal(xz);
            return normalize(ground - float3(x, 0.0, z) / (gap * 2.0) * detail);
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

            // 太陽へ向かって少しずつ進み、途中の砂のほうが高ければ陰になる
            float TraceSun(float2 xz, float3 toSun)
            {
                float start = TrailHeight(xz);
                float light = 1.0;
                for (int i = 1; i <= 12; i++)
                {
                    float travel = i * 0.009;
                    float above = start + toSun.y * travel - TrailHeight(xz + toSun.xz * travel);
                    light = min(light, saturate(1.0 + above / 0.012));
                }
                return light;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 normal = SandNormal(input.positionWS);
                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float sunlight = saturate(dot(normal, light.direction)) * light.shadowAttenuation * TraceSun(input.positionWS.xz, light.direction);
                // 足跡の底は、空の光も届きにくい
                float open = 1.0 - saturate(-TrailHeight(input.positionWS.xz) * 14.0) * 0.6;
                float3 color = _SandColor.rgb * (light.color * (sunlight * lerp(1.0, open, 0.5)) + SampleSH(normal) * open);
                return half4(MixFog(color, input.fog), 1.0);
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
            float Frag(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "DepthNormalsOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings input) : SV_Target { return half4(SandNormal(input.positionWS), 0.0); }
            ENDHLSL
        }
    }
}
