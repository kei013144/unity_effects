using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 決まった間隔で SparkEmitter に粒を放たせる
    /// </summary>
    /// <remarks>自分の位置から、青い矢印（Z）の向きに出す</remarks>
    [DisallowMultipleComponent]
    public sealed class SparkTimer : MonoBehaviour
    {
        #region Inspector設定

        [Tooltip("火花を出す部品")]
        [SerializeField] private SparkEmitter m_sparks;

        [Tooltip("何秒ごとに出すか")]
        [SerializeField] private float m_interval = 0.6f;

        [Tooltip("1回に出す粒の数")]
        [SerializeField] private int m_count = 1500;

        [Tooltip("出す場所を、毎回この範囲でずらす（メートル）")]
        [SerializeField] private Vector3 m_range;

        [Tooltip("色。1回ごとに順番に使う")]
        [SerializeField, ColorUsage(false, true)] private Color[] m_colors = { new(9f, 4.2f, 1.2f) };

        #endregion

        #region メンバ変数

        private float m_seconds;
        private int m_index;

        #endregion

        private void Update()
        {
            m_seconds += Time.deltaTime;
            if (m_seconds < m_interval)
                return;

            m_seconds = 0f;
            Vector3 offset = Vector3.Scale(m_range, new Vector3(Random.value - 0.5f, Random.value - 0.5f, Random.value - 0.5f));
            m_sparks.Burst(transform.position + offset, transform.forward, m_colors[m_index++ % m_colors.Length], m_count);
        }
    }
}
