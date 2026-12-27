#ifndef LIGHTNING_INCLUDED
#define LIGHTNING_INCLUDED

// 稲妻の折れ線。床や水面への映り込みを、光線と線分の距離から求める
#define MAX_BOLT_POINTS 32

float4 _BoltPoints[MAX_BOLT_POINTS];
int _BoltPointCount;

// rgb = 色 x 明るさ、a = 太さ（メートル）
float4 _BoltColor;

float3 GetBoltGlow(float3 origin, float3 direction, float maxDistance)
{
    float3 glow = 0.0;
    if (_BoltColor.b <= 0.0)
        return glow;

    for (int i = 0; i + 1 < _BoltPointCount; i++)
    {
        float3 start = _BoltPoints[i].xyz;
        float3 along = _BoltPoints[i + 1].xyz - start;
        float3 offset = origin - start;
        float b = dot(direction, along);
        float c = dot(along, along);
        float d = dot(direction, offset);
        float e = dot(along, offset);
        float3 nearest = start + along * saturate((e - b * d) / max(c - b * b, 1e-5));
        float onRay = dot(nearest - origin, direction);
        if (onRay <= 0.0 || onRay > maxDistance)
            continue;

        float gap = length(origin + direction * onRay - nearest);
        float width = _BoltColor.a + onRay * 0.003;
        glow = max(glow, _BoltColor.rgb * (exp(-gap * gap / (width * width)) + 0.12 * width / (gap + width)));
    }

    return glow;
}

#endif
