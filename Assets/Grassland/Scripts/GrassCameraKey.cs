using System;
using UnityEngine;

namespace UnityEffects.Grassland
{
    /// <summary>
    /// 草原のカメラが決まった秒数に通る点
    /// </summary>
    [Serializable]
    public struct GrassCameraKey
    {
        [Tooltip("この点を通る秒数")]
        public float Seconds;

        [Tooltip("カメラの位置（m）。Y は地面からの高さ")]
        public Vector3 Position;

        [Tooltip("カメラが見る点（m）。Y はその場所の地面からの高さ")]
        public Vector3 Target;

        [Tooltip("画角（度）。小さいほど望遠になる")]
        public float FieldOfView;

        [Tooltip("カメラの傾き（度）")]
        public float Roll;

        [Tooltip("ピントを合わせる距離（m）")]
        public float FocusDistance;
    }
}
