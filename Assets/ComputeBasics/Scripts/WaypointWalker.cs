using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 決めた点を順番に回り、同じ速さで歩き続ける
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WaypointWalker : MonoBehaviour
    {
        #region Inspector設定

        [Tooltip("歩くモーションを再生する Animator")]
        [SerializeField] private Animator m_animator;

        [Tooltip("再生する Animator のステート名")]
        [SerializeField] private string m_state = "WALK00_F";

        [Tooltip("回る点。最後まで行くと最初に戻る")]
        [SerializeField] private Vector3[] m_points = { };

        [Tooltip("進む速さ（メートル毎秒）。モーションの歩幅と合わないと、足が床を滑って見える")]
        [SerializeField] private float m_speed = 1.5f;

        [Tooltip("1秒に向きを変えられる角度。小さいほど大きな弧を描いて曲がる")]
        [SerializeField] private float m_turnSpeed = 120f;

        #endregion

        #region メンバ変数

        private int m_next;

        #endregion

        private void Start()
        {
            m_animator.Play(m_state);
        }

        private void Update()
        {
            Vector3 toPoint = m_points[m_next] - transform.position;
            toPoint.y = 0f;
            if (toPoint.magnitude < 0.6f)
                m_next = (m_next + 1) % m_points.Length;

            Quaternion look = Quaternion.LookRotation(toPoint);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, m_turnSpeed * Time.deltaTime);
            transform.position += m_speed * Time.deltaTime * transform.forward;
        }
    }
}
