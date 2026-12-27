using System.Runtime.InteropServices;
using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 火花1粒分のデータ
    /// </summary>
    /// <remarks>Spark.hlsl の Spark と、項目の順番と型を合わせる</remarks>
    [StructLayout(LayoutKind.Sequential)]
    public struct Spark
    {
        /// <summary>今の位置</summary>
        public Vector3 Position;

        /// <summary>1秒に進む向きと距離</summary>
        public Vector3 Velocity;

        /// <summary>生まれたときの色</summary>
        public Vector3 Color;

        /// <summary>生まれてからの秒数</summary>
        public float Age;

        /// <summary>消えるまでの秒数。Age がこれを超えた粒は動かさず、描かない</summary>
        public float Life;
    }
}
