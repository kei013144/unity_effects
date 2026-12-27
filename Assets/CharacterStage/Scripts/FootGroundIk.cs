using UnityEngine;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 足を地面の高さと傾きに合わせる。段差の上でも足が浮いたり埋まったりしなくなる
    /// </summary>
    /// <remarks>Humanoid の Animator と同じ物体に付け、Animator Controller のレイヤーで IK Pass をオンにする</remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class FootGroundIk : MonoBehaviour
    {
        #region Inspector設定

        [Tooltip("IK の効き具合。0 でアニメーションのまま、1 で足を完全に地面へ合わせる")]
        [SerializeField, Range(0f, 1f)] private float m_weight = 1f;

        [Tooltip("地面とみなすレイヤー")]
        [SerializeField] private LayerMask m_groundLayers = ~0;

        [Tooltip("足を上げ下げできる高さ（メートル）。これより高い段差は無視する")]
        [SerializeField, Range(0.05f, 0.6f)] private float m_maxStepHeight = 0.35f;

        [Tooltip("地面の高さに追いつく速さ。小さいほどゆっくり合わせ、大きいほど段差でカクッと動く")]
        [SerializeField, Range(1f, 30f)] private float m_followSpeed = 12f;

        #endregion

        #region メンバ変数

        private Animator m_animator;
        private float m_leftOffset;
        private float m_rightOffset;
        private float m_hipOffset;

        #endregion

        private void Awake()
        {
            m_animator = GetComponent<Animator>();
        }

        // Animator がポーズを決めたあと、IK を解く直前に Unity が呼ぶ
        private void OnAnimatorIK(int layerIndex)
        {
            Vector3 leftNormal = UpdateOffset(AvatarIKGoal.LeftFoot, ref m_leftOffset);
            Vector3 rightNormal = UpdateOffset(AvatarIKGoal.RightFoot, ref m_rightOffset);

            // 低いほうの足が届くよう、先に腰を下げる。足だけ動かすと、低い足が伸びきっても地面に届かない
            float hipTarget = Mathf.Min(0f, m_leftOffset, m_rightOffset);
            m_hipOffset = Mathf.Lerp(m_hipOffset, hipTarget, GetFollowRatio());
            m_animator.bodyPosition += Vector3.up * (m_hipOffset * m_weight);

            ApplyFoot(AvatarIKGoal.LeftFoot, m_leftOffset, leftNormal);
            ApplyFoot(AvatarIKGoal.RightFoot, m_rightOffset, rightNormal);
        }

        // 足の真下の地面が、体の足元より何メートル高いかを調べる。地面の向きを返す
        private Vector3 UpdateOffset(AvatarIKGoal goal, ref float offset)
        {
            Vector3 from = m_animator.GetIKPosition(goal);
            from.y = transform.position.y + m_maxStepHeight;

            float target = 0f;
            Vector3 normal = Vector3.up;
            if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, m_maxStepHeight * 2f, m_groundLayers, QueryTriggerInteraction.Ignore))
            {
                target = hit.point.y - transform.position.y;
                normal = hit.normal;
            }

            offset = Mathf.Lerp(offset, target, GetFollowRatio());
            return normal;
        }

        // アニメーションの足の高さに、地面の高さの差だけを足す。足を上げる動きはそのまま残る
        private void ApplyFoot(AvatarIKGoal goal, float offset, Vector3 normal)
        {
            m_animator.SetIKPositionWeight(goal, m_weight);
            m_animator.SetIKRotationWeight(goal, m_weight);
            m_animator.SetIKPosition(goal, m_animator.GetIKPosition(goal) + Vector3.up * offset);
            m_animator.SetIKRotation(goal, Quaternion.FromToRotation(Vector3.up, normal) * m_animator.GetIKRotation(goal));
        }

        // フレームレートが変わっても同じ速さで近づく割合
        private float GetFollowRatio() => 1f - Mathf.Exp(-m_followSpeed * Time.deltaTime);
    }
}
