Shader "UnityEffects/EndlessGrass"
{
    // 草を1本ずつ描く。形は頂点の番号から作り、メッシュは使わない
    Properties
    {
        _RootColor("根元の色", Color) = (0.03, 0.09, 0.02, 1)
        _TipColor("先端の色", Color) = (0.32, 0.55, 0.10, 1)
        _DryColor("混ざる枯れ草の色", Color) = (0.55, 0.55, 0.16, 1)
        _Width("草の幅（メートル）", Range(0.005, 0.1)) = 0.03
        _Bend("草の曲がり。大きいほど深くおじぎする", Range(0, 1)) = 0.3
        _Wind("風の強さ", Range(0, 2)) = 0.9
        _FlowerRate("花の割合。0.03 で100本に3本が花になる", Range(0, 0.2)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }

            // 裏から見ても消えないようにする
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "EndlessGrass.hlsl"

            StructuredBuffer<Blade> _VisibleBlades;

            CBUFFER_START(UnityPerMaterial)
                float4 _RootColor;
                float4 _TipColor;
                float4 _DryColor;
                float _Width;
                float _Bend;
                float _Wind;
                float _FlowerRate;
            CBUFFER_END

            // 草1本の段の数。EndlessGrass.cs の k_segments と合わせる
            static const float k_segments = 5.0;

            // 1段は三角形2枚。x が左右、y が段の下か上か
            static const float2 k_corners[6] = { float2(-1, 0), float2(-1, 1), float2(1, 1), float2(-1, 0), float2(1, 1), float2(1, 0) };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 color : TEXCOORD2;
                float fog : TEXCOORD3;
            };

            // 風の強さ。-1 〜 1 の波が、風下へ流れていく
            float WindWave(float2 xz, float random)
            {
                float wave = sin(xz.x * 0.35 + xz.y * 0.15 - _Time.y * 2.2);
                wave += sin(xz.x * 0.22 - xz.y * 0.41 - _Time.y * 1.7);
                float flutter = sin(_Time.y * 7.0 + random * 40.0) * 0.15;
                return wave * 0.5 + flutter;
            }

            Varyings Vert(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
            {
                Blade blade = _VisibleBlades[instanceId];
                float2 corner = k_corners[vertexId % 6];

                // 根元が 0、先端が 1
                float t = (vertexId / 6 + corner.y) / k_segments;
                bool isFlower = blade.random > 1.0 - _FlowerRate;

                // 幅。先端へ行くほど細くする。花は、先のほうだけを丸くふくらませる
                float width = _Width * (1.0 - t * t);
                if (isFlower)
                    width = t > 0.7 ? 0.09 : _Width * 0.4;

                // 倒れる向きと大きさ。自分の曲がり、風、足元のよけを足し合わせる
                float2 front = float2(sin(blade.angle), cos(blade.angle));
                float2 lean = front * _Bend * (isFlower ? 0.3 : 1.0);
                float wind = 0.5 + 0.5 * WindWave(blade.position.xz, blade.random);
                lean += normalize(float2(0.35, 0.15)) * _Wind * wind;
                lean += blade.push * 1.5;

                // 先端ほど大きくずらすと、弓なりに曲がる。倒れた分だけ低くする
                float3 side = float3(front.y, 0.0, -front.x);
                float3 position = blade.position + side * corner.x * width * 0.5;
                position.xz += lean * t * t * blade.height;
                position.y += t * blade.height / sqrt(1.0 + dot(lean, lean));

                Varyings output;
                output.positionWS = position;
                output.positionCS = TransformWorldToHClip(position);
                output.normalWS = normalize(float3(-lean.x * t, 1.0, -lean.y * t) + side * corner.x * 0.4);
                output.color = lerp(_RootColor.rgb, lerp(_TipColor.rgb, _DryColor.rgb, blade.random * blade.random), t);
                output.color *= lerp(0.8, 1.35, wind * t);
                if (isFlower && t > 0.7)
                    output.color = lerp(float3(0.85, 0.50, 0.04), float3(0.80, 0.14, 0.32), frac(blade.random * 977.0));
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float sunlight = saturate(dot(normalize(input.normalWS), light.direction)) * light.shadowAttenuation;
                float3 color = input.color * (light.color * sunlight + SampleSH(float3(0.0, 1.0, 0.0)));
                return half4(MixFog(color, input.fog), 1.0);
            }
            ENDHLSL
        }
    }
}
