Shader "UnityEffects/ScanVoxels"
{
    // 体を分解した立方体。位置は経過時間だけから決まるので、粒の状態を保存するバッファーは要らない
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Back

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        #include "Assets/SandDissolve/Shaders/SandNoise.hlsl"

        StructuredBuffer<uint> _SolidVoxels;
        StructuredBuffer<uint> _VoxelColors;
        float3 _VoxelOrigin;
        float3 _VoxelCount;
        float _VoxelSize;
        float3 _BodyCenter;
        float4 _ScanColor;

        // x = 経過秒、y = 分解にかける秒数、z = 組み立てを始める秒、w = 組み立てにかける秒数
        float4 _ScanTimes;
        float _FlySeconds;
        float _FlyDistance;

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            nointerpolation half3 albedo : TEXCOORD2;

            // xy = 面の中での位置、z = 光る強さ
            float3 face : TEXCOORD3;
        };

        static const float2 k_corners[6] = { float2(-1, -1), float2(1, 1), float2(-1, 1), float2(-1, -1), float2(1, -1), float2(1, 1) };

        Varyings Vert(uint vertexId : SV_VertexID)
        {
            Varyings output = (Varyings)0;
            uint index = _SolidVoxels[vertexId / 36];
            uint3 count = (uint3)_VoxelCount;
            float3 cell = float3(index % count.x, index / (count.x * count.z), (index / count.x) % count.z);
            float3 home = _VoxelOrigin + (cell + 0.5) * _VoxelSize;

            // 上から順に離れ、下から順に戻る
            float height = saturate((home.y - _VoxelOrigin.y) / (_VoxelCount.y * _VoxelSize));
            float leave = _ScanTimes.y * (1.0 - height);
            float back = _ScanTimes.z + _ScanTimes.w * height;
            float time = _ScanTimes.x;
            if (time < leave || time > back)
                return output;

            float away = smoothstep(leave, leave + _FlySeconds, time) * (1.0 - smoothstep(back - _FlySeconds, back, time));
            float3 random = float3(Hash31(cell + 3.1), Hash31(cell + 17.7), Hash31(cell + 41.3));

            // 体の軸の周りを、外へ広がりながら回る
            float3 fromAxis = home - _BodyCenter;
            float radius = length(fromAxis.xz);
            float angle = atan2(fromAxis.z, fromAxis.x) + away * (0.6 + random.y * 1.8) + away * time * 0.35;
            radius += away * _FlyDistance * (0.35 + random.x);
            float3 position = float3(_BodyCenter.x + cos(angle) * radius, 0.0, _BodyCenter.z + sin(angle) * radius);
            position.y = max(home.y + away * (0.12 + 0.3 * (random.z - 0.3) + 0.03 * sin(time * 2.0 + random.x * 20.0)), _VoxelSize);

            uint faceIndex = (vertexId % 36) / 6;
            float2 corner = k_corners[vertexId % 6];
            float side = faceIndex % 2 == 0 ? 1.0 : -1.0;
            uint axis = faceIndex / 2;
            float3 normal = axis == 0 ? float3(side, 0, 0) : axis == 1 ? float3(0, side, 0) : float3(0, 0, side);
            float3 tangent = axis == 0 ? float3(0, 0, -side) : axis == 1 ? float3(side, 0, 0) : float3(side, 0, 0);
            float3 bitangent = cross(normal, tangent) * -1.0;
            float3 local = normal - tangent * corner.x + bitangent * corner.y;

            // 離れている間は、立方体も回る
            float spin = away * (random.x * 6.0 + time * (random.y - 0.5) * 3.0);
            float2 rotation = float2(sin(spin), cos(spin));
            local.xz = float2(local.x * rotation.y - local.z * rotation.x, local.x * rotation.x + local.z * rotation.y);
            normal.xz = float2(normal.x * rotation.y - normal.z * rotation.x, normal.x * rotation.x + normal.z * rotation.y);

            output.positionWS = position + local * _VoxelSize * 0.5 * lerp(1.0, 0.72, away);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.normalWS = normal;
            uint packed = _VoxelColors[index];
            output.albedo = SRGBToLinear(half3(packed & 255, (packed >> 8) & 255, (packed >> 16) & 255) / 255.0);
            float flash = exp(-(time - leave) * 3.0) + exp(-(back - time) * 3.0);
            output.face = float3(corner, flash);
            return output;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _LIGHT_FALLOFF_QUADRATIC
            #pragma multi_compile _ _EXPOSURE
            #include "Assets/SandDissolve/Shaders/SandLighting.hlsl"

            half4 Frag(Varyings input) : SV_Target
            {
                half4 color = ShadeSand(input.positionCS, input.positionWS, input.normalWS, input.albedo, 0.4);

                // 立方体のふちを光らせる。離れた直後と戻る直前は全体も光る
                float2 toEdge = abs(input.face.xy);
                float edge = smoothstep(0.75, 0.95, max(toEdge.x, toEdge.y));
                float3 glow = _ScanColor.rgb * (edge * (0.25 + input.face.z) + input.face.z * 0.5);
                return half4(color.rgb + glow * GetPreExposureMultiplier(), 1.0);
            }
            ENDHLSL
        }

        // 影
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            half4 Frag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
