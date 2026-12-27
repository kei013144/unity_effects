using UnityEngine;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 雷を落とす。枝分かれした稲妻を作り、床、水面、体をその光で照らす
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Lightning : MonoBehaviour
    {
        #region 定数

        // Lightning.hlsl の MAX_BOLT_POINTS と合わせる
        private const int k_maxBoltPoints = 32;

        // 線分を半分に割る回数。1回ごとに折れ目が倍に増える
        private const int k_splitCount = 4;

        private static readonly int s_boltPointsId = Shader.PropertyToID("_BoltPoints");
        private static readonly int s_boltPointCountId = Shader.PropertyToID("_BoltPointCount");
        private static readonly int s_boltColorId = Shader.PropertyToID("_BoltColor");
        private static readonly int s_lightningLightId = Shader.PropertyToID("_LightningLight");

        #endregion

        #region Inspector設定

        [Header("参照（必須）")]
        [Tooltip("稲妻の幹。残りの線は枝に使う")]
        [SerializeField] private LineRenderer[] m_lines;

        [Tooltip("体を照らすライト。稲妻の途中に置かれ、輪郭を光らせる")]
        [SerializeField] private Light m_light;

        [Tooltip("雷が落ちたときに波を立てる水面。空なら波は立たない")]
        [SerializeField] private WaterSurface m_water;

        [Header("稲妻")]
        [Tooltip("稲妻が始まる高さ（ワールド座標の Y）")]
        [SerializeField] private float m_topY = 5.5f;

        [Tooltip("折れ曲がりの大きさ（メートル）。上げるほど大きくうねる")]
        [SerializeField, Range(0f, 1f)] private float m_jaggedness = 0.55f;

        [Tooltip("光の色と強さ")]
        [SerializeField, ColorUsage(false, true)] private Color m_color = new(3.2f, 4.6f, 8f);

        [Tooltip("体を照らすライトの強さ")]
        [SerializeField, Min(0f)] private float m_lightIntensity = 60f;

        [Tooltip("明るさの移り変わり。横は落ちてからの秒数、縦は明るさの割合。山を並べると、またたいて見える")]
        [SerializeField] private AnimationCurve m_flicker = new(new Keyframe(0f, 1f), new Keyframe(0.05f, 0.35f), new Keyframe(0.09f, 0.95f), new Keyframe(0.17f, 0.25f), new Keyframe(0.21f, 0.6f), new Keyframe(0.5f, 0f));

        #endregion

        #region メンバ変数

        private readonly Vector4[] m_shaderPoints = new Vector4[k_maxBoltPoints];
        private readonly Vector3[] m_points = new Vector3[(1 << k_splitCount) + 1];
        private System.Random m_random;
        private float m_seconds = float.MaxValue;

        #endregion

        private void OnEnable() => TurnOff();

        private void OnDisable() => TurnOff();

        /// <summary>
        /// target に雷を落とす。同じ seed なら同じ形になる
        /// </summary>
        public void Strike(Vector3 target, int seed)
        {
            m_random = new System.Random(seed);
            m_seconds = 0f;
            Vector3 top = new(target.x + Range(-0.9f, 0.9f), m_topY, target.z);
            BuildPath(top, target, m_jaggedness);
            for (int i = 0; i < m_points.Length; i++)
                m_shaderPoints[i] = m_points[i];

            Shader.SetGlobalVectorArray(s_boltPointsId, m_shaderPoints);
            Shader.SetGlobalInteger(s_boltPointCountId, m_points.Length);
            SetLine(m_lines[0]);
            m_light.transform.position = Vector3.Lerp(top, target, 0.55f);

            Vector3[] trunk = (Vector3[])m_points.Clone();
            for (int i = 1; i < m_lines.Length; i++)
            {
                // 幹の途中から、斜め下へ短い枝を伸ばす
                Vector3 start = trunk[(int)Range(2f, trunk.Length * 0.7f)];
                float side = i % 2 == 0 ? 1f : -1f;
                BuildPath(start, start + new Vector3(side * Range(0.4f, 1.1f), Range(-1.5f, -0.6f), Range(-0.3f, 0.1f)), m_jaggedness * 0.5f);
                SetLine(m_lines[i]);
            }

            if (m_water != null)
                m_water.AddRipple(new Vector2(target.x, target.z), 0.05f, 0.14f);
        }

        private void LateUpdate()
        {
            if (m_seconds > m_flicker[m_flicker.length - 1].time)
            {
                TurnOff();
                return;
            }

            float brightness = Mathf.Max(m_flicker.Evaluate(m_seconds), 0f);
            m_seconds += Time.deltaTime;
            Color color = m_color * brightness;
            Shader.SetGlobalVector(s_boltColorId, new Vector4(color.r, color.g, color.b, 0.014f));
            Vector3 lightPosition = m_light.transform.position;
            Shader.SetGlobalVector(s_lightningLightId, new Vector4(lightPosition.x, lightPosition.y, lightPosition.z, brightness));
            m_light.enabled = true;
            m_light.intensity = m_lightIntensity * brightness;

            // 床に落ちる影は、稲妻を上から下への1本の線とみなして求める
            Vector3 bottom = m_shaderPoints[m_points.Length - 1];
            StageRayTracing.SetLaser(m_shaderPoints[0], bottom + Vector3.up * 0.15f, color, 0.02f);
            foreach (LineRenderer line in m_lines)
                line.enabled = true;
        }

        private void TurnOff()
        {
            Shader.SetGlobalVector(s_boltColorId, Vector4.zero);
            Shader.SetGlobalVector(s_lightningLightId, Vector4.zero);
            StageRayTracing.ClearLaser();
            if (m_light != null)
                m_light.enabled = false;

            foreach (LineRenderer line in m_lines)
            {
                if (line != null)
                    line.enabled = false;
            }
        }

        // 両端を結ぶ線の真ん中をずらすことを繰り返す。ずらす幅を半分ずつ減らすと、稲妻らしい形になる
        private void BuildPath(Vector3 start, Vector3 end, float offset)
        {
            int last = m_points.Length - 1;
            m_points[0] = start;
            m_points[last] = end;
            for (int stride = last; stride > 1; stride /= 2)
            {
                for (int i = 0; i < last; i += stride)
                {
                    Vector3 middle = (m_points[i] + m_points[i + stride]) * 0.5f;
                    m_points[i + stride / 2] = middle + new Vector3(Range(-offset, offset), Range(-offset, offset) * 0.3f, Range(-offset, offset) * 0.25f);
                }

                offset *= 0.5f;
            }
        }

        private void SetLine(LineRenderer line)
        {
            line.positionCount = m_points.Length;
            line.SetPositions(m_points);
        }

        private float Range(float min, float max) => Mathf.Lerp(min, max, (float)m_random.NextDouble());
    }
}
