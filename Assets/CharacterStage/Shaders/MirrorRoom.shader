Shader "UnityEffects/MirrorRoom"
{
    // 鏡とガラスの場面の部屋。立方体を内側から見て、大きさは MirrorTrace.hlsl の値に合わせる
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Front

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _STAGE_RAY_TRACED
            #pragma require inlineraytracing : _STAGE_RAY_TRACED
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/CharacterStage/Shaders/StageRayTracing.hlsl"
            #include "Assets/CharacterStage/Shaders/MirrorTrace.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings Vert(float4 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = -normalOS;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 position = input.positionWS;
                float3 normal = normalize(input.normalWS);
                float3 toCamera = _WorldSpaceCameraPos - position;
                float distance = length(toCamera);
                float3 color = GetRoomColor(position, normal, distance * 0.0012);
                if (normal.y > 0.5)
                {
                    float3 view = toCamera / distance;
                    float fresnel = GetFresnel(view.y, 0.06) * 0.7;
                    color = lerp(color, TraceScene(position + normal * 0.001, reflect(-view, normal), distance), fresnel);
                }

                return half4(color * GetPreExposureMultiplier(), 1.0);
            }
            ENDHLSL
        }

        // 深度と法線を書くパス
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode" = "DepthNormalsOnly" }

            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings output;
                output.positionCS = TransformWorldToHClip(TransformObjectToWorld(positionOS.xyz));
                output.normalWS = -normalOS;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(normalize(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
