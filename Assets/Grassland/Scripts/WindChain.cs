using System;
using UnityEngine;

namespace UnityEffects.Grassland
{
    /// <summary>
    /// 風で揺らす、ひとつながりの骨
    /// </summary>
    [Serializable]
    public struct WindChain
    {
        [Tooltip("付け根の骨。ここから先端の骨までが揺れる")]
        public Transform Root;

        [Tooltip("元の形に戻る力。大きいほど硬く、揺れが速くなる")]
        public float Stiffness;

        [Tooltip("風の受けやすさ。大きいほど大きくなびく")]
        public float WindScale;

        [Tooltip("骨1本が元の向きから曲がれる角度（度）。布の突き抜けを防ぐ")]
        public float MaxAngle;
    }
}
