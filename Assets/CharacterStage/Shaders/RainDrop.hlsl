#ifndef RAIN_DROP_INCLUDED
#define RAIN_DROP_INCLUDED

// 1つの雨粒。落ちる先と時刻だけを持ち、途中の位置は時刻から計算する
struct RainDrop
{
    float3 landing;
    float landSeconds;

    // 体から滴るしずくの、落ち始めの高さ（水面から）。空から降る雨は 0
    float dripHeight;
    float radius;
    float surface;
    float random;
};

#define SURFACE_WATER 0.0
#define SURFACE_BODY 1.0
#define SURFACE_NONE 2.0

// 跳ねたしぶきが見えている秒数
#define SPLASH_SECONDS 0.4

#endif
