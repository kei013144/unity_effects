Shader "UnityEffects/LaserBeam"
{
    // レーザーの光の筋。LineRenderer が作る帯に、白い芯と青いにじみを足し算で重ねる
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _LaserColor;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // 帯の中心で 0、端で 1
                float side = abs(input.uv.y * 2.0 - 1.0);
                float core = smoothstep(0.3, 0.1, side);
                float halo = pow(saturate(1.0 - side), 3.0);

                // エネルギーが流れて見えるように、明るさの波を走らせる
                float pulse = 1.0 + 0.35 * sin(input.uv.x * 40.0 - _Time.y * 12.0);
                float3 color = _LaserColor.rgb * (core * 3.0 + halo) * pulse + core * 1.5;
                return half4(color * GetPreExposureMultiplier(), 0.0);
            }
            ENDHLSL
        }
    }
}
