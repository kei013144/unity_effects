Shader "UnityEffects/EndlessProps"
{
    // EndlessProps.compute が作った幹、葉、岩を描く。メッシュは使わない
    Properties
    {
        [Enum(Bark, 0, Leaf, 1, Rock, 2)] _Kind("種類", Float) = 0
        _BaseColor("色", Color) = (0.4, 0.4, 0.4, 1)
        _SubColor("混ざる色。幹は溝、葉は日の当たる先、岩は上面のこけ", Color) = (0.2, 0.3, 0.1, 1)
        _Wind("葉の揺れ（メートル）", Range(0, 0.3)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "EndlessProps.hlsl"

        StructuredBuffer<PropVertex> _PropVertices;
        StructuredBuffer<Prop> _VisibleProps;
        uint _VertexCount;
        TEXTURE2D(_LeafTexture);
        SAMPLER(sampler_linear_clamp);

        CBUFFER_START(UnityPerMaterial)
            float _Kind;
            float4 _BaseColor;
            float4 _SubColor;
            float _Wind;
        CBUFFER_END

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float3 positionOS : TEXCOORD2;
            float4 uvShadeFade : TEXCOORD3;
            float fog : TEXCOORD4;
        };

        float3 Turn(float3 v, float angle)
        {
            float s, c;
            sincos(angle, s, c);
            return float3(v.x * c + v.z * s, v.y, v.z * c - v.x * s);
        }

        Varyings Vert(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
        {
            Prop prop = _VisibleProps[instanceId];
            PropVertex input = _PropVertices[prop.shape * _VertexCount + vertexId];

            Varyings output;
            output.positionOS = input.position;
            output.positionWS = prop.position + Turn(input.position * prop.scale, prop.angle);
            output.positionWS.xz += float2(0.92, 0.39) * _Wind * sin(_Time.y * 2.2 - dot(output.positionWS, float3(0.6, 0.9, 0.5)));
            output.normalWS = Turn(input.normal, prop.angle);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.uvShadeFade = float4(input.uv, input.shade, prop.fade);
            output.fog = ComputeFogFactor(output.positionCS.z);
            return output;
        }

        // 見えない画素を捨てて、葉の明るさを返す
        float ClipPixel(Varyings input)
        {
            // 薄いほど多くの画素を捨てる。半透明と違い、描く順番を気にしなくてよい
            if (input.uvShadeFade.w < 1.0)
                clip(input.uvShadeFade.w - InterleavedGradientNoise(input.positionCS.xy, 0));
            if (_Kind != 1.0)
                return 1.0;

            float4 leaf = SAMPLE_TEXTURE2D(_LeafTexture, sampler_linear_clamp, input.uvShadeFade.xy);
            clip(leaf.a - 0.4);
            return leaf.r;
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

            // なめらかな、ばらばらの模様
            float Noise(float3 p)
            {
                float3 cell = floor(p);
                float3 t = p - cell;
                t = t * t * (3.0 - 2.0 * t);
                float4 n = float4(0.0, 1.0, 57.0, 58.0) + dot(cell, float3(1.0, 57.0, 113.0));
                float4 low = frac(sin(n) * 43758.5453);
                float4 high = frac(sin(n + 113.0) * 43758.5453);
                float4 z = lerp(low, high, t.z);
                return lerp(lerp(z.x, z.y, t.x), lerp(z.z, z.w, t.x), t.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float leaf = ClipPixel(input);
                float3 normal = normalize(input.normalWS);
                float shade = input.uvShadeFade.z;
                float3 p = input.positionOS;
                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float facing = dot(normal, light.direction);
                float sunlight = saturate(facing) * light.shadowAttenuation;
                float3 albedo;

                if (_Kind == 1.0)
                {
                    // 葉は光を通すので、影の側も少し明るくする
                    albedo = lerp(_BaseColor.rgb, _SubColor.rgb, saturate(shade * leaf * (0.6 + 0.4 * normal.y))) * leaf;
                    sunlight = saturate(facing * 0.6 + 0.4) * lerp(0.35, 1.0, light.shadowAttenuation);
                }
                else if (_Kind == 0.0)
                {
                    // 樹皮。縦に長い模様を溝にする
                    float groove = Noise(float3(p.x * 26.0, p.y * 4.0, p.z * 26.0)) * 0.65 + Noise(float3(p.x * 60.0, p.y * 11.0, p.z * 60.0)) * 0.35;
                    albedo = lerp(_SubColor.rgb, _BaseColor.rgb, smoothstep(0.25, 0.7, groove));
                }
                else
                {
                    // 岩。細かいむらを付け、上を向いた面にこけを生やす
                    float grain = Noise(p * 5.0) * 0.5 + Noise(p * 17.0) * 0.3 + Noise(p * 45.0) * 0.2;
                    albedo = _BaseColor.rgb * lerp(0.6, 1.3, grain);
                    albedo = lerp(albedo, _SubColor.rgb * lerp(0.7, 1.2, grain), smoothstep(0.62, 0.9, normal.y + grain * 0.5 - 0.25));
                }

                float3 color = albedo * shade * (light.color * sunlight + SampleSH(normal));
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

            Varyings VertShadow(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
            {
                Varyings output = Vert(vertexId, instanceId);
                output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(output.positionWS, output.normalWS, _LightDirection)));
                return output;
            }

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
