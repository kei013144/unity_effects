using UnityEngine;

namespace UnityEffects.SandDissolve
{
    /// <summary>
    /// 物体を上から砂状に消していく操作盤。Play していなくても、値を動かせばその場で見た目が変わる
    /// </summary>
    /// <remarks>UnityEffects/SandDissolve シェーダーのマテリアルを付けた Renderer と同じ物体に付ける</remarks>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Renderer))]
    public sealed class SandDissolveController : MonoBehaviour
    {
        #region 定数

        private static readonly int s_progressId = Shader.PropertyToID("_Progress");
        private static readonly int s_heightMinId = Shader.PropertyToID("_HeightMin");
        private static readonly int s_heightMaxId = Shader.PropertyToID("_HeightMax");
        private static readonly int s_noiseScaleId = Shader.PropertyToID("_NoiseScale");
        private static readonly int s_noiseStrengthId = Shader.PropertyToID("_NoiseStrength");
        private static readonly int s_grainScaleId = Shader.PropertyToID("_GrainScale");
        private static readonly int s_grainRatioId = Shader.PropertyToID("_GrainRatio");
        private static readonly int s_edgeWidthId = Shader.PropertyToID("_EdgeWidth");
        private static readonly int s_edgeIntensityId = Shader.PropertyToID("_EdgeIntensity");
        private static readonly int s_fromBottomId = Shader.PropertyToID("_FromBottom");
        private static readonly int s_stretchId = Shader.PropertyToID("_Stretch");
        private static readonly int s_stretchHeightId = Shader.PropertyToID("_StretchHeight");
        private static readonly int s_stretchThinnessId = Shader.PropertyToID("_StretchThinness");

        #endregion

        #region Inspector設定

        [Header("学習ステップ")]
        [Tooltip("どこまでの処理を使うか。Clip は高さだけ、Noise はざらつき、Glow は光る境目まで")]
        [SerializeField] private SandDissolveStep m_step = SandDissolveStep.Glow;

        [Header("進み具合")]
        [Tooltip("0 で全部残り、1 で全部消える。上げるほど上から消えていく")]
        [SerializeField, Range(0f, 1f)] private float m_progress;

        [Tooltip("オンにすると、足元から先に消えていく")]
        [SerializeField] private bool m_fromBottom;

        [Tooltip("オンにすると、Play 中に消える・戻るを自動でくり返す")]
        [SerializeField] private bool m_autoPlay = true;

        [Tooltip("自動再生で 0 から 1 まで進む秒数。大きいほどゆっくり崩れる")]
        [SerializeField, Min(0.1f)] private float m_durationSeconds = 3f;

        [Header("ざらつき（Noise 以降）")]
        [Tooltip("境目の乱れの大きさ。0 でまっすぐ、上げるほど上下に大きく乱れる")]
        [SerializeField, Range(0f, 1f)] private float m_noiseStrength = 0.4f;

        [Tooltip("大きなうねりの細かさ。上げるほど模様が細かくなる")]
        [SerializeField, Range(1f, 30f)] private float m_noiseScale = 6f;

        [Tooltip("砂粒の細かさ。上げるほど粒が小さくなる")]
        [SerializeField, Range(10f, 200f)] private float m_grainScale = 130f;

        [Tooltip("うねりと砂粒の混ぜ具合。0 でうねりだけ、1 で砂粒だけ")]
        [SerializeField, Range(0f, 1f)] private float m_grainRatio = 0.35f;

        [Header("光る境目（Glow）")]
        [Tooltip("光る帯の幅。上げるほど太く光る")]
        [SerializeField, Range(0f, 0.3f)] private float m_edgeWidth = 0.06f;

        [Tooltip("光の強さ。1 を超えたぶんが Bloom でにじむ")]
        [SerializeField, Range(0f, 20f)] private float m_edgeIntensity = 4f;

        [Header("引き伸ばし（ワープ用）")]
        [Tooltip("0 で元の形、1 で上へ伸びきって細い線になる。頭から先に伸びる")]
        [SerializeField, Range(0f, 1f)] private float m_stretch;

        [Tooltip("伸びる高さ。物体のローカル座標での長さなので、拡大した物体ではその倍率ぶん長くなる")]
        [SerializeField, Range(0f, 10f)] private float m_stretchHeight = 3f;

        [Tooltip("細くなる度合い。0 で太さはそのまま、1 で太さがなくなる")]
        [SerializeField, Range(0f, 1f)] private float m_stretchThinness = 0.9f;

        #endregion

        #region メンバ変数

        private Renderer m_renderer;
        private MaterialPropertyBlock m_propertyBlock;
        private Bounds m_originalBounds;
        private float m_elapsedSeconds;

        #endregion

        // 0 で全部残り、1 で全部消える
        public float Progress
        {
            get => m_progress;
            set => m_progress = Mathf.Clamp01(value);
        }

        // 0 で元の形、1 で伸びきる
        public float Stretch
        {
            get => m_stretch;
            set => m_stretch = Mathf.Clamp01(value);
        }

        private void OnEnable()
        {
            m_elapsedSeconds = 0f;
            Apply();
        }

        private void OnDisable()
        {
            if (m_renderer == null)
                return;

            // 上書きを外し、マテリアルの元の値と元の範囲に戻す
            m_renderer.SetPropertyBlock(null);
            m_renderer.ResetLocalBounds();
            m_renderer = null;
        }

        private void OnValidate()
        {
            if (isActiveAndEnabled)
                Apply();
        }

        // ほかのスクリプトが Update で変えた値を同じフレームで反映するため、LateUpdate で渡す
        private void LateUpdate()
        {
            if (Application.isPlaying && m_autoPlay)
            {
                m_elapsedSeconds += Time.deltaTime;
                m_progress = Mathf.PingPong(m_elapsedSeconds / m_durationSeconds, 1f);
            }

            // OnValidate は Inspector で変えたときしか呼ばれない。Animator などから変えた値も届くよう毎回渡す
            Apply();
        }

        /// <summary>
        /// 今の設定をシェーダーへ渡す
        /// </summary>
        /// <remarks>MaterialPropertyBlock を使うので、マテリアルのファイルは書き換わらず、同じマテリアルの物体を別々に崩せる</remarks>
        private void Apply()
        {
            if (m_renderer == null)
            {
                m_renderer = GetComponent<Renderer>();
                m_renderer.ResetLocalBounds();
                m_originalBounds = m_renderer.localBounds;
            }

            m_propertyBlock ??= new MaterialPropertyBlock();

            bool usesNoise = m_step >= SandDissolveStep.Noise;
            bool usesGlow = m_step >= SandDissolveStep.Glow;

            // シェーダーで伸ばした形を Unity は知らない。範囲を広げないと、元の位置が画面外に出たとき伸びた部分ごと消される
            Bounds stretchedBounds = m_originalBounds;
            stretchedBounds.Encapsulate(m_originalBounds.max + Vector3.up * (m_stretch * m_stretchHeight));
            m_renderer.localBounds = stretchedBounds;

            m_propertyBlock.SetFloat(s_progressId, m_progress);
            m_propertyBlock.SetFloat(s_heightMinId, m_originalBounds.min.y);
            m_propertyBlock.SetFloat(s_heightMaxId, m_originalBounds.max.y);
            m_propertyBlock.SetFloat(s_noiseScaleId, m_noiseScale);
            m_propertyBlock.SetFloat(s_noiseStrengthId, usesNoise ? m_noiseStrength : 0f);
            m_propertyBlock.SetFloat(s_grainScaleId, m_grainScale);
            m_propertyBlock.SetFloat(s_grainRatioId, m_grainRatio);
            m_propertyBlock.SetFloat(s_edgeWidthId, usesGlow ? m_edgeWidth : 0f);
            m_propertyBlock.SetFloat(s_edgeIntensityId, usesGlow ? m_edgeIntensity : 0f);
            m_propertyBlock.SetFloat(s_fromBottomId, m_fromBottom ? 1f : 0f);
            m_propertyBlock.SetFloat(s_stretchId, m_stretch);
            m_propertyBlock.SetFloat(s_stretchHeightId, m_stretchHeight);
            m_propertyBlock.SetFloat(s_stretchThinnessId, m_stretchThinness);
            m_renderer.SetPropertyBlock(m_propertyBlock);
        }
    }
}
