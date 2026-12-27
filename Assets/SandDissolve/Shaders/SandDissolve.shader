Shader "UnityEffects/SandDissolve"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (0.76, 0.6, 0.38, 1)
        _Smoothness("Smoothness", Range(0, 1)) = 0.15
        [HDR] _EdgeColor("Edge Color", Color) = (1, 0.2, 0.03, 1)

        // ここから下は SandDissolveController が毎回上書きする
        [HideInInspector] _Progress("Progress", Range(0, 1)) = 0
        [HideInInspector] _HeightMin("Height Min", Float) = -0.5
        [HideInInspector] _HeightMax("Height Max", Float) = 0.5
        [HideInInspector] _NoiseScale("Noise Scale", Float) = 6
        [HideInInspector] _NoiseStrength("Noise Strength", Float) = 0.4
        [HideInInspector] _GrainScale("Grain Scale", Float) = 130
        [HideInInspector] _GrainRatio("Grain Ratio", Range(0, 1)) = 0.35
        [HideInInspector] _EdgeWidth("Edge Width", Float) = 0.06
        [HideInInspector] _EdgeIntensity("Edge Intensity", Float) = 4
        [HideInInspector] _FromBottom("From Bottom", Float) = 0
        [HideInInspector] _Stretch("Stretch", Range(0, 1)) = 0
        [HideInInspector] _StretchHeight("Stretch Height", Float) = 3
        [HideInInspector] _StretchThinness("Stretch Thinness", Range(0, 1)) = 0.9
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }

        // 穴の向こうに内側の面が見えるよう、裏面も描く
        Cull Off

        // 本体の色
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 3.5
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

            #include "Assets/SandDissolve/Shaders/SandDissolveCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionOS = input.positionOS.xyz;
                output.positionWS = TransformObjectToWorld(ApplyStretch(input.positionOS.xyz));
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                float dissolveDistance = GetDissolveDistance(input.positionOS);
                clip(dissolveDistance);

                // 境目に近いほど 1 になる。幅が 0 のときは光らせない
                half edge = _EdgeWidth > 0.0 ? 1.0 - smoothstep(0.0, _EdgeWidth, dissolveDistance) : 0.0;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normalize(input.normalWS) * (isFrontFace ? 1.0 : -1.0);
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.bakedGI = SampleSH(inputData.normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);
                inputData.preExposureMultiplier = GetPreExposureMultiplier();

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = _BaseColor.rgb;
                surfaceData.smoothness = _Smoothness;
                surfaceData.occlusion = 1.0;
                surfaceData.alpha = 1.0;
                surfaceData.emission = _EdgeColor.rgb * (edge * _EdgeIntensity);

                half3 color = UniversalFragmentPBR(inputData, surfaceData, false, true, false, false, true, false, true).rgb;
                return half4(ClampExposed(inputData.preExposureMultiplier * color), 1.0);
            }
            ENDHLSL
        }

        // 影。本体と同じ場所を消すので、影も一緒に崩れる
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Assets/SandDissolve/Shaders/SandDissolveCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                float3 positionWS = TransformObjectToWorld(ApplyStretch(input.positionOS.xyz));
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif

                Varyings output;
                output.positionOS = input.positionOS.xyz;
                output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS)));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                ClipDissolve(input.positionOS);
                return 0;
            }
            ENDHLSL
        }

        // 深度だけを書くパス。被写界深度などの後処理が使う
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Assets/SandDissolve/Shaders/SandDissolveCommon.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings output;
                output.positionOS = positionOS.xyz;
                output.positionCS = TransformObjectToHClip(ApplyStretch(positionOS.xyz));
                return output;
            }

            half Frag(Varyings input) : SV_Target
            {
                ClipDissolve(input.positionOS);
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
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Assets/SandDissolve/Shaders/SandDissolveCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionOS = input.positionOS.xyz;
                output.positionCS = TransformObjectToHClip(ApplyStretch(input.positionOS.xyz));
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                ClipDissolve(input.positionOS);
                float3 normalWS = normalize(input.normalWS) * (isFrontFace ? 1.0 : -1.0);
                return half4(PackNormalWSToTexture(normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
