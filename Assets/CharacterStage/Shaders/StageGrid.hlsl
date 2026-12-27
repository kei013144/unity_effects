// 升目の絵の計算。床と壁の描画と、床に映った壁の描画が同じ式を使う
// 1回目の include で変数の一覧を、STAGE_GRID_FUNCTIONS を定義した2回目で関数を取り込む
#ifndef STAGE_GRID_PROPERTIES
#define STAGE_GRID_PROPERTIES \
    half4 _WallColor; \
    half4 _FloorColor; \
    half4 _MajorColor; \
    half4 _MinorColor; \
    float _CellSize; \
    float _Divisions; \
    float _MajorWidth; \
    float _MinorWidth;
#endif

#if defined(STAGE_GRID_FUNCTIONS) && !defined(STAGE_GRID_INCLUDED)
#define STAGE_GRID_INCLUDED

// 等間隔の線。1画素より細い線は、太さを1画素に広げて薄くする。遠くでちらつくのを防ぐ
float2 GridLines(float2 coordinate, float2 pixel, float width)
{
    float2 drawWidth = clamp(width, pixel, 0.5);
    float2 toLine = abs(frac(coordinate + 0.5) - 0.5);
    float2 lines = 1.0 - smoothstep(drawWidth * 0.5 - pixel * 0.5, drawWidth * 0.5 + pixel, toLine);
    lines *= saturate(width / drawWidth);
    return lerp(lines, width, saturate(pixel * 2.0 - 1.0));
}

float3 GetGridColor(float2 coordinate, float2 pixelSize, float3 baseColor)
{
    float minorSize = _CellSize / _Divisions;
    float2 minorLines = GridLines(coordinate / minorSize, pixelSize / minorSize, _MinorWidth / minorSize);
    float2 majorLines = GridLines(coordinate / _CellSize, pixelSize / _CellSize, _MajorWidth / _CellSize);
    float3 color = lerp(baseColor, _MinorColor.rgb, max(minorLines.x, minorLines.y));
    return lerp(color, _MajorColor.rgb, max(majorLines.x, majorLines.y));
}

#endif
