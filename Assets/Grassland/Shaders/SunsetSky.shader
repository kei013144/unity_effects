Shader "UnityEffects/SunsetSky"
{
    // 夕焼けの空。かすみと同じ SkyColor を使うので、地平線で草原と空がつながる
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Grassland/Shaders/Grassland.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vert(float3 position : POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(position);
                output.direction = position;
                return output;
            }

            // 細かさの違うノイズを重ねた雲の濃さ
            float CloudNoise(float2 p)
            {
                float sum = 0.0;
                float weight = 0.5;
                for (uint i = 0u; i < 6u; i++)
                {
                    sum += SmoothNoise(p, 30u + i) * weight;
                    p = float2(p.x * 1.64 - p.y * 1.22, p.x * 1.22 + p.y * 1.64) + 17.3;
                    weight *= 0.5;
                }
                return sum;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float3 color = SkyColor(direction);
                float toSun = saturate(dot(direction, _SunDirection));

                // 高い所にある平らな雲の層。地平線に近いほど重なって見えるので薄める
                float up = max(direction.y, 0.0);
                float2 p = direction.xz / (up + 0.09);
                p.x *= 0.55;
                p += float2(_GrassSeconds * 0.006, 0.0);
                p += (CloudNoise(p * 0.7 + 40.0) - 0.5) * 1.1;
                float density = CloudNoise(p * 0.95);
                float cover = smoothstep(0.47, 0.74, density) * smoothstep(0.015, 0.16, up);
                float thick = smoothstep(0.55, 0.85, density);
                float3 lit = _SkyGlow * (0.42 + 1.5 * pow(toSun, 6.0)) + _SkyHorizon * 0.35;
                float3 shaded = _SkyZenith * 0.75 + _SkyHorizon * 0.22;
                color = lerp(color, lerp(lit, shaded, thick * 0.75), cover * 0.75);

                // 太陽。にじみは後処理のブルームに任せる
                float disc = smoothstep(0.99972, 0.99994, dot(direction, _SunDirection));
                color += _SunColor * (disc * 2.4 + 0.5 * pow(toSun, 1800.0)) * (1.0 - cover * 0.7);
                return half4(color * GetPreExposureMultiplier(), 1.0);
            }
            ENDHLSL
        }
    }
}
