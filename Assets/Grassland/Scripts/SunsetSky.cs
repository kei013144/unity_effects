using UnityEngine;

namespace UnityEffects.Grassland
{
    /// <summary>
    /// 夕焼けの色を決め、空、草、地面、かすみに同じ値を配る
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-30)]
    public sealed class SunsetSky : MonoBehaviour
    {
        #region 定数

        private static readonly int s_sunDirectionId = Shader.PropertyToID("_SunDirection");
        private static readonly int s_sunColorId = Shader.PropertyToID("_SunColor");
        private static readonly int s_zenithId = Shader.PropertyToID("_SkyZenith");
        private static readonly int s_horizonId = Shader.PropertyToID("_SkyHorizon");
        private static readonly int s_glowId = Shader.PropertyToID("_SkyGlow");
        private static readonly int s_hazeDistanceId = Shader.PropertyToID("_HazeDistance");

        #endregion

        #region Inspector設定

        [Tooltip("太陽になる平行光。向きと色をそのまま使う")]
        [SerializeField] private Light m_sun;

        [Tooltip("真上の空の色")]
        [SerializeField, ColorUsage(false, true)] private Color m_zenith = new(0.32f, 0.45f, 0.68f);

        [Tooltip("地平線の空の色。遠くの草原もこの色に近づく")]
        [SerializeField, ColorUsage(false, true)] private Color m_horizon = new(0.90f, 0.62f, 0.50f);

        [Tooltip("太陽の周りに足す色。明るいほど逆光が強く見える")]
        [SerializeField, ColorUsage(false, true)] private Color m_glow = new(1.25f, 0.62f, 0.32f);

        [Tooltip("かすみが濃くなるまでの距離（m）。小さいほど近くからかすむ")]
        [SerializeField, Range(50f, 2000f)] private float m_hazeDistance = 430f;

        #endregion

        private void OnEnable() => SendColors();

        private void LateUpdate() => SendColors();

        private void SendColors()
        {
            Shader.SetGlobalVector(s_sunDirectionId, -m_sun.transform.forward);
            Shader.SetGlobalVector(s_sunColorId, m_sun.color.linear * m_sun.intensity);
            Shader.SetGlobalVector(s_zenithId, m_zenith.linear);
            Shader.SetGlobalVector(s_horizonId, m_horizon.linear);
            Shader.SetGlobalVector(s_glowId, m_glow.linear);
            Shader.SetGlobalFloat(s_hazeDistanceId, m_hazeDistance);
        }
    }
}
