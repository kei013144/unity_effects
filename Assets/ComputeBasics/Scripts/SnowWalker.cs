using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 付いているキャラクターの両足で、雪を踏む
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SnowWalker : MonoBehaviour
    {
        #region Inspector設定

        [Tooltip("踏む雪")]
        [SerializeField] private SnowFloor m_floor;

        [Tooltip("足の骨を調べる Animator。Humanoid のモデルが必要")]
        [SerializeField] private Animator m_animator;

        [Tooltip("足の幅の半分（メートル）。大きいほど太い足跡になる")]
        [SerializeField] private float m_radius = 0.042f;

        [Tooltip("足首の骨から、かかとの裏までの高さ（メートル）")]
        [SerializeField] private float m_ankleHeight = 0.079f;

        [Tooltip("つま先の骨から、つま先の裏までの高さ（メートル）")]
        [SerializeField] private float m_toeHeight = 0.026f;

        [Tooltip("つま先の骨から、靴の先までの長さ（メートル）")]
        [SerializeField] private float m_toeLength = 0.045f;

        [Tooltip("かかとがこの高さより低いとき、足が着いたとみなす（メートル）")]
        [SerializeField] private float m_landHeight = 0.05f;

        [Tooltip("足がこの速さより遅いとき、足が止まったとみなす（メートル毎秒）。大きくすると、足を引きずった溝になる")]
        [SerializeField] private float m_landSpeed = 0.8f;

        #endregion

        #region メンバ変数

        private Vector3 m_lastLeft;
        private Vector3 m_lastRight;

        #endregion

        // Animator が足を動かし終わったあとに踏む
        private void LateUpdate()
        {
            PressFoot(HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, ref m_lastLeft);
            PressFoot(HumanBodyBones.RightFoot, HumanBodyBones.RightToes, ref m_lastRight);
        }

        private void PressFoot(HumanBodyBones ankleBone, HumanBodyBones toeBone, ref Vector3 lastHeel)
        {
            Vector3 heel = m_animator.GetBoneTransform(ankleBone).position;
            Vector3 toe = m_animator.GetBoneTransform(toeBone).position;
            heel.y -= m_ankleHeight;
            toe.y -= m_toeHeight;
            toe += (toe - heel).normalized * m_toeLength;

            Vector3 move = heel - lastHeel;
            move.y = 0f;
            lastHeel = heel;

            // 足を前へ運ぶ間も踏むと、足跡ではなく1本の溝になる。着いて止まっている間だけ踏む
            bool isLanded = heel.y < m_landHeight && move.magnitude < m_landSpeed * Time.deltaTime;
            if (isLanded)
                m_floor.Press(heel, toe, m_radius);
        }
    }
}
