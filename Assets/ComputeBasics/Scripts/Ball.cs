using System.Runtime.InteropServices;
using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// GPU に渡す球1個分のデータ
    /// </summary>
    /// <remarks>GlowingBalls.compute の Ball と、項目の順番と型を合わせる</remarks>
    [StructLayout(LayoutKind.Sequential)]
    public struct Ball
    {
        /// <summary>画像の中の位置。左下が 0、右上が 1</summary>
        public Vector2 Position;

        /// <summary>球の半径。画像の1辺を 1 とする</summary>
        public float Radius;

        /// <summary>球の色</summary>
        public Vector3 Color;
    }
}
