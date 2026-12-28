Shader "UnityEffects/EndlessGround"
{
    // 地面の板を、式で決めた高さまで持ち上げる。急な斜面には土の色を出す
    Properties
    {
        _GrassColor("草の下の色", Color) = (0.20, 0.33, 0.07, 1)
        _SoilColor("急な斜面の土の色", Color) = (0.36, 0.25, 0.14, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "EndlessGround.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _GrassColor;
            float4 _SoilColor;
        CBUFFER_END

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
            output.positionWS.y = GroundHeight(output.positionWS.xz);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.fog = ComputeFogFactor(output.positionCS.z);
            return output;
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
                float3 normal = GroundNormal(input.positionWS.xz);
                float3 albedo = lerp(_SoilColor.rgb, _GrassColor.rgb, smoothstep(0.75, 0.9, normal.y));

                // 土の横じま。高さで色を変え、地層のように見せる
                albedo *= 1.0 + 0.12 * sin(input.positionWS.y * 22.0 + sin(input.positionWS.x * 1.3) + sin(input.positionWS.z * 1.7)) * (1.0 - normal.y);

                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float3 color = albedo * (light.color * (saturate(dot(normal, light.direction)) * light.shadowAttenuation) + SampleSH(normal));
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
            half4 Frag(Varyings input) : SV_Target { return half4(GroundNormal(input.positionWS.xz), 0.0); }
            ENDHLSL
        }
    }
}
