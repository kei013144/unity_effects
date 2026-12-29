Shader "UnityEffects/Sparks"
{
    // 火花を、進む向きに伸びた光の線として描く
    Properties
    {
        _Width("太さ（メートル）", Float) = 0.004
        _Stretch("伸び。何秒分の動きを線にするか", Float) = 0.02
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            // 光なので、後ろの色に足し合わせる
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Spark.hlsl"

            StructuredBuffer<Spark> _Sparks;

            CBUFFER_START(UnityPerMaterial)
                float _Width;
                float _Stretch;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 corner : TEXCOORD0;
                float3 color : TEXCOORD1;
            };

            // 三角形2枚で四角形を作る6つの角
            static const float2 k_corners[6] = { float2(-1, -1), float2(-1, 1), float2(1, 1), float2(-1, -1), float2(1, 1), float2(1, -1) };

            Varyings Vert(uint vertexId : SV_VertexID)
            {
                // 頂点6個で1粒。何番目の粒の、どの角なのかを番号から求める
                Spark spark = _Sparks[vertexId / 6];
                float2 corner = k_corners[vertexId % 6];

                // 寿命の終わった粒は、大きさを 0 にして見えなくする
                Varyings output = (Varyings)0;
                if (spark.age >= spark.life)
                    return output;

                // 進む向きに長く、カメラから見て横に細い四角形にする
                float3 along = normalize(spark.velocity);
                float3 side = normalize(cross(along, GetCameraPositionWS() - spark.position));

                // 速い粒ほど、長い線にする。長さは _Stretch 秒の間に進む距離
                float streakLength = length(spark.velocity) * _Stretch;
                float halfLength = _Width + streakLength * 0.5;
                float3 position = spark.position + side * corner.x * _Width + along * corner.y * halfLength;

                // 火花の熱さ。飛び出した直後が 1 で、消えるときに 0 になる
                float heat = 1.0 - spark.age / spark.life;
                output.positionCS = TransformWorldToHClip(position);
                output.corner = corner;

                // 冷めるにつれて、赤く、暗くする
                float3 coolingTint = lerp(float3(1.0, 0.15, 0.03), 1.0, heat);
                output.color = spark.color * coolingTint * heat;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // 端へ行くほど暗くして、四角い形を目立たなくする
                float2 fade = 1.0 - input.corner * input.corner;
                return half4(input.color * fade.x * fade.y, 1.0);
            }
            ENDHLSL
        }
    }
}
