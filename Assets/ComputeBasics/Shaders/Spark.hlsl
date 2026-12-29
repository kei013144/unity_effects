#ifndef SPARK_INCLUDED
#define SPARK_INCLUDED

// 火花1粒。Spark.cs と、項目の順番と型を合わせる
struct Spark
{
    float3 position; // 今の位置
    float3 velocity; // 1秒に進む向きと距離
    float3 color;    // 生まれたときの色
    float age;       // 生まれてからの秒数
    float life;      // 消えるまでの秒数
};

#endif
