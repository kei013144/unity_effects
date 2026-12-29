using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 走る速さに合わせて歩幅を広げ、着地した足をその場に止める。足が地面を滑って見えなくなる
    /// </summary>
    /// <remarks>Humanoid の Animator と同じ物体に付け、Animator Controller のレイヤーで IK Pass をオンにする</remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class EndlessStride : MonoBehaviour
    {
        #region 定数

        // 足を離したあと、元の動きへ戻る速さ。大きいほど早く戻る
        private const float k_releaseSpeed = 18f;

        #endregion

        #region Inspector設定

        [Tooltip("足を乗せる地面")]
        [SerializeField] private EndlessGround m_ground;

        [Tooltip("歩幅を何倍にするか。モーションの足が地面を蹴る速さの何倍で進むかに合わせる。1 でモーションのまま")]
        [SerializeField, Range(1f, 3f)] private float m_strideScale = 2f;

        [Tooltip("体の真下から前後に、足を着けていられる距離（メートル）。広げすぎると、脚が伸びきって足が浮く")]
        [SerializeField, Range(0.1f, 0.6f)] private float m_reach = 0.34f;

        [Tooltip("足を振り出せる一番遠い距離（メートル）")]
        [SerializeField, Range(0.3f, 0.9f)] private float m_maxSwing = 0.5f;

        [Tooltip("モーションの足がこの高さより低いとき、着地できるとみなす（メートル）")]
        [SerializeField, Range(0f, 0.3f)] private float m_landHeight = 0.13f;

        #endregion

        #region メンバ変数

        // 左足と右足の順に並べる
        private readonly float[] m_lastForwards = new float[2];
        private readonly bool[] m_isStanding = new bool[2];
        private readonly Vector3[] m_standPoints = new Vector3[2];
        private readonly Vector3[] m_offsets = new Vector3[2];
        private Animator m_animator;

        #endregion

        private void Awake()
        {
            m_animator = GetComponent<Animator>();
        }

        // Animator がポーズを決めたあと、IK を解く直前に Unity が呼ぶ
        private void OnAnimatorIK(int layerIndex)
        {
            MoveFoot(0, AvatarIKGoal.LeftFoot);
            MoveFoot(1, AvatarIKGoal.RightFoot);
        }

        private void MoveFoot(int foot, AvatarIKGoal goal)
        {
            Vector3 motion = transform.InverseTransformPoint(m_animator.GetIKPosition(goal));
            bool isMovingBack = motion.z < m_lastForwards[foot];
            m_lastForwards[foot] = motion.z;

            float forward = Stretch(motion.z * m_strideScale);
            Vector3 target = transform.TransformPoint(new Vector3(motion.x, motion.y, forward));

            if (!m_isStanding[foot] && isMovingBack && motion.y < m_landHeight && Mathf.Abs(forward) < m_reach)
            {
                m_isStanding[foot] = true;
                m_standPoints[foot] = target + m_offsets[foot];
            }

            // 体が先へ進み、足が後ろに離れすぎたら地面から離す
            if (m_isStanding[foot] && transform.InverseTransformPoint(m_standPoints[foot]).z < -m_reach)
                m_isStanding[foot] = false;

            // 離したあとは、ずれを少しずつ減らして元の動きへ戻す。急に戻すと足が飛ぶ
            if (m_isStanding[foot])
                m_offsets[foot] = Vector3.ProjectOnPlane(m_standPoints[foot] - target, Vector3.up);
            else
                m_offsets[foot] *= Mathf.Exp(-k_releaseSpeed * Time.deltaTime);

            target += m_offsets[foot];
            target.y += m_ground.GetHeight(target.x, target.z) - transform.position.y;
            m_animator.SetIKPositionWeight(goal, 1f);
            m_animator.SetIKPosition(goal, target);
            m_animator.SetIKRotationWeight(goal, 1f);
            m_animator.SetIKRotation(goal, m_animator.GetIKRotation(goal));
        }

        // 着地する範囲はそのまま、その先はなだらかに m_maxSwing へ近づける。脚の長さを超えて振り出さない
        private float Stretch(float forward)
        {
            float distance = Mathf.Abs(forward);
            float room = m_maxSwing - m_reach;
            if (distance <= m_reach || room <= 0f)
                return forward;

            return Mathf.Sign(forward) * (m_reach + room * (1f - Mathf.Exp(-(distance - m_reach) / room)));
        }
    }
}
