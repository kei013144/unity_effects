Shader "UnityEffects/SnowFloor"
{
    // 画像に入った雪の高さまで面を持ち上げ、へこみの陰を付ける
    Properties
    {
        _SnowColor ("雪の色", Color) = (0.90, 0.93, 0.98, 1)
        _ShadeColor ("へこみの奥の色", Color) = (0.42, 0.60, 0.92, 1)
        _Sparkle ("きらめきの強さ", Range(0, 4)) = 1.6
        _FogColor ("遠くの色", Color) = (0.62, 0.70, 0.84, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_Snow);
        SAMPLER(sampler_linear_clamp);
        float4 _SnowColor;
        float4 _ShadeColor;
        float4 _FogColor;
        float _Sparkle;
        float _Width;
        float _Depth;

        float Hash(float3 p)
        {
            p = frac(p * 0.1031);
            p += dot(p, p.zyx + 31.32);
            return frac((p.x + p.y) * p.z);
        }

        float Noise(float2 p)
        {
            float2 cell = floor(p);
            float2 t = frac(p);
            t = t * t * (3.0 - 2.0 * t);
            float bottom = lerp(Hash(float3(cell, 1)), Hash(float3(cell + float2(1, 0), 1)), t.x);
            float top = lerp(Hash(float3(cell + float2(0, 1), 1)), Hash(float3(cell + float2(1, 1), 1)), t.x);
            return lerp(bottom, top, t.y);
        }

        // 床の中の位置（メートル）から、雪の高さを読む
        float ReadSnow(float2 position)
        {
            return SAMPLE_TEXTURE2D_LOD(_Snow, sampler_linear_clamp, position / _Width + 0.5, 0).r;
        }

        // 踏んだ跡に、もとからあるゆるい起伏を足した高さ。踏み固めた底は平らに近い
        float SnowHeight(float2 position)
        {
            float snow = ReadSnow(position);
            float drift = Noise(position * 0.9) * 0.05 + Noise(position * 2.7 + 9.0) * 0.016 - 0.033;
            return snow + drift * saturate(snow / _Depth);
        }

        float3 SnowNormal(float2 position)
        {
            float gap = 0.006;
            float x = SnowHeight(position + float2(gap, 0)) - SnowHeight(position - float2(gap, 0));
            float z = SnowHeight(position + float2(0, gap)) - SnowHeight(position - float2(0, gap));
            return normalize(float3(-x, gap * 2.0, -z));
        }

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 local : TEXCOORD1;
        };

        Varyings Vert(float3 position : POSITION)
        {
            Varyings output;
            position.y = SnowHeight(position.xz);
            output.local = position;
            output.positionWS = TransformObjectToWorld(position);
            output.positionCS = TransformWorldToHClip(output.positionWS);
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
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            // 太陽へ向かって少しずつ進み、途中の雪のほうが高ければ陰になる
            float TraceSun(float3 local, float3 toSun)
            {
                float light = 1.0;
                float jitter = InterleavedGradientNoise(local.xz * 900.0, 0);
                for (int i = 0; i < 24; i++)
                {
                    float travel = 0.004 + (i + jitter) * 0.017;
                    float3 p = local + toSun * travel;
                    float above = p.y - SnowHeight(p.xz);
                    light = min(light, saturate(1.0 + above / (0.004 + travel * 0.05)));
                }
                return light;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 position = input.local.xz;
                float3 normal = SnowNormal(position);

                // 面は頂点の間がまっすぐなので、画像の高さとずれる。陰の計算は画像の高さから始める
                input.local.y = SnowHeight(position);
                float3 toCamera = GetCameraPositionWS() - input.positionWS;
                float cameraDistance = length(toCamera);
                toCamera /= cameraDistance;

                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float shadow = sun.shadowAttenuation * TraceSun(input.local, sun.direction);

                // 雪は中で光が散るので、陰の境目がやわらかい
                float diffuse = saturate(dot(normal, sun.direction) * 0.75 + 0.25);

                // 深いほど空の光が届かず、青く見える
                float open = saturate(ReadSnow(position) / _Depth);
                float3 tint = lerp(_ShadeColor.rgb, _SnowColor.rgb, open);
                float3 sky = SampleSH(normal) * lerp(0.55, 1.0, open);
                float3 color = tint * (sky + sun.color * (diffuse * shadow));

                // 雪の粒。向きがたまたま合った粒だけが光る
                float3 cell = float3(floor(position * 260.0), floor(dot(toCamera, float3(37, 53, 41))));
                float glint = step(0.9965, Hash(cell)) * saturate(1.0 - cameraDistance / 9.0);
                color += sun.color * (glint * _Sparkle * shadow);

                float fog = 1.0 - exp(-pow(cameraDistance / 17.0, 2.0));
                color = lerp(color, _FogColor.rgb, fog);
                return half4(color * GetPreExposureMultiplier(), 1.0);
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
            half4 Frag(Varyings input) : SV_Target { return half4(SnowNormal(input.local.xz), 0.0); }
            ENDHLSL
        }
    }
}
