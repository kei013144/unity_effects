using UnityEngine;

namespace UnityEffects.SandDissolve
{
    /// <summary>
    /// 砂に風を吹かせる。風上から体が崩れ、積もった砂山も突風で吹き飛ぶ
    /// </summary>
    /// <remarks>SandCollapse と同じ物体に付ける。オフにすると無風に戻り、ただ崩れ落ちる表現になる</remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-5)]
    [RequireComponent(typeof(SandCollapse))]
    public sealed class SandWind : MonoBehaviour
    {
        #region Inspector設定

        [Tooltip("風の向き（度）。0 で画面の奥（+Z）、90 で右（+X）へ吹く")]
        [SerializeField, Range(-180f, 180f)] private float m_directionDegrees = 80f;

        [Tooltip("一番強いときの風速（m/s）。2 より弱いと、積もった砂は動かない")]
        [SerializeField, Range(0f, 20f)] private float m_speed = 7f;

        [Tooltip("上向きの風の割合。上げるほど砂が高く舞い上がる")]
        [SerializeField, Range(0f, 1f)] private float m_lift = 0.15f;

        [Tooltip("風の強さの移り変わり。横は崩れ始めてからの秒数、縦は風速の割合（0 〜 1）")]
        [SerializeField] private AnimationCurve m_strength = new(new Keyframe(0f, 0.25f), new Keyframe(3f, 0.45f), new Keyframe(6f, 0.3f), new Keyframe(7.5f, 1f), new Keyframe(20f, 1f));

        [Tooltip("強さの揺らぎ。0 で一定、上げるほど吹いたり弱まったりする")]
        [SerializeField, Range(0f, 1f)] private float m_gust = 0.35f;

        [Tooltip("風上から先に崩れる度合い。0 で上から均等に、上げるほど風上側から斜めに削られる")]
        [SerializeField, Range(0f, 5f)] private float m_windwardErosion = 1.5f;

        #endregion

        #region メンバ変数

        private SandCollapse m_sand;

        #endregion

        private void Awake()
        {
            m_sand = GetComponent<SandCollapse>();
        }

        private void OnDisable()
        {
            m_sand.Wind = Vector3.zero;
            m_sand.CutTilt = Vector2.zero;
        }

        private void LateUpdate()
        {
            float radians = m_directionDegrees * Mathf.Deg2Rad;
            Vector3 direction = new(Mathf.Sin(radians), 0f, Mathf.Cos(radians));

            // 崩れる面は、風下へ行くほど高くする。すると風上側が先に面より上に出て崩れる
            m_sand.CutTilt = new Vector2(direction.x, direction.z) * m_windwardErosion;

            float seconds = m_sand.CollapseSeconds;
            if (seconds < 0f)
            {
                m_sand.Wind = Vector3.zero;
                return;
            }

            float gust = 1f + (Mathf.PerlinNoise(seconds * 1.7f, 0.5f) * 2f - 1f) * m_gust;
            m_sand.Wind = (direction + Vector3.up * m_lift) * (m_speed * m_strength.Evaluate(seconds) * gust);
        }
    }
}
