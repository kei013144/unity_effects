using UnityEngine;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 雨を降らせる。粒ごとにレイを1本飛ばし、体に当たれば体の上で、当たらなければ水面で跳ねる
    /// </summary>
    /// <remarks>粒の計算は GPU だけで行い、CPU には読み戻さない</remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(10)]
    public sealed class Rainfall : MonoBehaviour
    {
        #region 定数

        // RainDrop.hlsl の RainDrop の大きさ（バイト）
        private const int k_dropStride = 32;

        // Rain.shader の PIECES_PER_DROP、Rainfall.compute の MAX_DRIP_POINTS と合わせる
        private const int k_piecesPerDrop = 6;
        private const int k_maxDripPoints = 16;

        // 体から滴るしずくに使う粒の数
        private const int k_dripCount = 160;

        private static readonly int s_dropsId = Shader.PropertyToID("_Drops");
        private static readonly int s_dropsRwId = Shader.PropertyToID("_DropsRW");
        private static readonly int s_dripPointsId = Shader.PropertyToID("_DripPoints");
        private static readonly int s_dripPointCountId = Shader.PropertyToID("_DripPointCount");
        private static readonly int s_dripCountId = Shader.PropertyToID("_DripCount");
        private static readonly int s_activeCountId = Shader.PropertyToID("_ActiveCount");
        private static readonly int s_rainSecondsId = Shader.PropertyToID("_RainSeconds");
        private static readonly int s_previousSecondsId = Shader.PropertyToID("_PreviousSeconds");
        private static readonly int s_waterYId = Shader.PropertyToID("_WaterY");
        private static readonly int s_topYId = Shader.PropertyToID("_TopY");
        private static readonly int s_fallSpeedId = Shader.PropertyToID("_FallSpeed");
        private static readonly int s_fallDirectionId = Shader.PropertyToID("_FallDirection");
        private static readonly int s_rainAreaId = Shader.PropertyToID("_RainArea");
        private static readonly int s_rippleDepthId = Shader.PropertyToID("_RippleDepth");
        private static readonly int s_shutterSecondsId = Shader.PropertyToID("_ShutterSeconds");
        private static readonly int s_accelStructId = Shader.PropertyToID("_StageAccelStruct");

        #endregion

        #region Inspector設定

        [Header("参照（必須）")]
        [Tooltip("雨粒を計算する Rainfall.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("雨粒としぶきを描く Rain.shader")]
        [SerializeField] private Shader m_shader;

        [Tooltip("波を立てる水面")]
        [SerializeField] private WaterSurface m_water;

        [Tooltip("体の形を持つ部品。空なら雨は体を突き抜ける")]
        [SerializeField] private StageRayTracing m_stageRayTracing;

        [Tooltip("しずくが垂れる場所。手や髪の先の骨を入れる。16 個まで")]
        [SerializeField] private Transform[] m_dripPoints;

        [Header("雨")]
        [Tooltip("同時に存在する粒の数。増やすほど激しい雨になる。変えたら Play し直す")]
        [SerializeField, Range(256, 65536)] private int m_dropCount = 12288;

        [Tooltip("雨の強さ。0 でやみ、1 で全部の粒が降る")]
        [SerializeField, Range(0f, 1f)] private float m_intensity = 1f;

        [Tooltip("落ちる速さ（m/s）。本物の大粒の雨は 9 くらい")]
        [SerializeField, Range(1f, 12f)] private float m_fallSpeed = 8f;

        [Tooltip("横から吹く風の割合（XZ）。0 で真下に落ちる")]
        [SerializeField] private Vector2 m_wind = new(0.08f, 0.02f);

        [Tooltip("降る範囲（メートル）。x と y が左手前、z と w が右奥の XZ 座標")]
        [SerializeField] private Vector4 m_area = new(-3.6f, -3.2f, 3.6f, 3.6f);

        [Tooltip("降り始める高さ（ワールド座標の Y）")]
        [SerializeField] private float m_topY = 4.5f;

        [Tooltip("粒が水面をへこませる深さ。粒の半径に対する倍率")]
        [SerializeField, Range(0f, 5f)] private float m_rippleDepth = 1.1f;

        #endregion

        #region メンバ変数

        private readonly Vector4[] m_dripPositions = new Vector4[k_maxDripPoints];
        private GraphicsBuffer m_drops;
        private Material m_material;
        private float m_seconds;
        private int m_kernel;

        #endregion

        /// <summary>
        /// 雨の強さ（0 〜 1）
        /// </summary>
        public float Intensity { get => m_intensity; set => m_intensity = Mathf.Clamp01(value); }

        private void OnEnable()
        {
            m_kernel = m_computeShader.FindKernel("UpdateDrops");
            m_material = new Material(m_shader) { hideFlags = HideFlags.HideAndDontSave };
            m_drops = new GraphicsBuffer(GraphicsBuffer.Target.Structured, m_dropCount, k_dropStride);
            m_drops.SetData(new byte[m_dropCount * k_dropStride]);

            // 全部の粒を「跳ね終わった」状態から始める。0 のままだと、最初のフレームで一斉に波を立ててしまう
            m_seconds = 10f;
        }

        private void OnDisable()
        {
            m_drops?.Dispose();
            m_drops = null;
            Destroy(m_material);
        }

        private void LateUpdate()
        {
            float previousSeconds = m_seconds;
            m_seconds += Time.deltaTime;
            Vector3 fallDirection = new Vector3(m_wind.x, -1f, m_wind.y).normalized;

            int dripPointCount = Mathf.Min(m_dripPoints.Length, k_maxDripPoints);
            for (int i = 0; i < dripPointCount; i++)
                m_dripPositions[i] = m_dripPoints[i].position;

            m_water.BindImpulses(m_computeShader, m_kernel);
            if (m_stageRayTracing != null && m_stageRayTracing.AccelerationStructure != null)
                m_computeShader.SetRayTracingAccelerationStructure(m_kernel, s_accelStructId, m_stageRayTracing.AccelerationStructure);

            m_computeShader.SetBuffer(m_kernel, s_dropsRwId, m_drops);
            m_computeShader.SetVectorArray(s_dripPointsId, m_dripPositions);
            m_computeShader.SetInt(s_dripPointCountId, dripPointCount);
            m_computeShader.SetInt(s_dripCountId, k_dripCount);
            m_computeShader.SetInt(s_activeCountId, Mathf.RoundToInt(m_dropCount * m_intensity));
            m_computeShader.SetFloat(s_rainSecondsId, m_seconds);
            m_computeShader.SetFloat(s_previousSecondsId, previousSeconds);
            m_computeShader.SetFloat(s_waterYId, m_water.SurfaceY);
            m_computeShader.SetFloat(s_topYId, m_topY);
            m_computeShader.SetFloat(s_fallSpeedId, m_fallSpeed);
            m_computeShader.SetVector(s_fallDirectionId, fallDirection);
            m_computeShader.SetVector(s_rainAreaId, m_area);
            m_computeShader.SetFloat(s_rippleDepthId, m_rippleDepth);
            m_computeShader.Dispatch(m_kernel, (m_dropCount + 63) / 64, 1, 1);

            m_material.SetBuffer(s_dropsId, m_drops);
            m_material.SetFloat(s_rainSecondsId, m_seconds);
            m_material.SetFloat(s_fallSpeedId, m_fallSpeed);
            m_material.SetVector(s_fallDirectionId, fallDirection);
            m_material.SetFloat(s_shutterSecondsId, 0.014f * Time.timeScale);
            RenderParams renderParams = new(m_material) { worldBounds = new Bounds(transform.position, Vector3.one * 16f) };
            Graphics.RenderPrimitives(renderParams, MeshTopology.Triangles, m_dropCount * k_piecesPerDrop * 6);
        }
    }
}
