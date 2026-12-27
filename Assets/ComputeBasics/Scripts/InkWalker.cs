using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 付いているキャラクターが歩いた床を、インクで塗る
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InkWalker : MonoBehaviour
    {
        #region Inspector設定

        [Tooltip("塗る床")]
        [SerializeField] private InkFloor m_floor;

        [Tooltip("インクの色")]
        [SerializeField] private Color m_color = Color.red;

        [Tooltip("インク1滴の半径（メートル）。大きいほど太い道になる")]
        [SerializeField] private float m_radius = 0.35f;

        [Tooltip("何メートル進むたびにインクを落とすか。大きくすると、しみが1つずつ離れる")]
        [SerializeField] private float m_interval = 0.2f;

        #endregion

        #region メンバ変数

        private Vector3 m_lastPosition;

        #endregion

        private void Start()
        {
            Drop();
        }

        private void Update()
        {
            if (Vector3.Distance(transform.position, m_lastPosition) >= m_interval)
                Drop();
        }

        private void Drop()
        {
            m_lastPosition = transform.position;
            m_floor.Paint(transform.position, m_radius, m_color);
        }
    }
}
