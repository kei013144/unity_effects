#ifndef SAND_CUT_INCLUDED
#define SAND_CUT_INCLUDED

// 崩れる面の形。この面より上の体は、もう砂になって無くなっている。砂のほか、影や映り込みの計算からも使う
#include "Assets/SandDissolve/Shaders/SandNoise.hlsl"

// 1 なら、崩れる面より上の体は消えている。0 なら体は全部残っている
float _SandCutEnabled;

float3 _CutCenter;
float _CutNoiseScale;

// 崩れる面の傾き。風上から先に崩すのに使う
float2 _CutTilt;
float _CutApexY;
float _CutSlope;
float _CutNoise;

// まだ固まっている砂の上面の高さ。山形（円すい）にノイズを足した面が、時間とともに下がっていく
float GetCutY(float2 xz)
{
    float ridges = (ValueNoise(float3(xz * _CutNoiseScale, 7.0)) - 0.5) * 2.0;
    float lumps = (ValueNoise(float3(xz * (_CutNoiseScale * 3.7), 19.0)) - 0.5) * 0.5;
    float2 toPoint = xz - _CutCenter.xz;
    return _CutApexY - _CutSlope * length(toPoint) + dot(_CutTilt, toPoint) + (ridges + lumps) * _CutNoise;
}

#endif
