using UnityEngine;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 火花とガラスの粉をコンピュートシェーダーで動かして描く
    /// </summary>
    /// <remarks>粒は輪のように使い回すバッファに書き込む。CPU は「どこから何粒」だけを渡し、位置は一切知らない</remarks>
    [DisallowMultipleComponent]
    public sealed class ImpactParticles : MonoBehaviour
    {
        #region 定数

        // ImpactParticle.hlsl の Particle と同じ大きさ（バイト）
        private const int k_stride = 48;
        private const int k_capacity = 32768;
        private const int k_maxEdges = 1024;

        private static readonly int s_particlesId = Shader.PropertyToID("_Particles");
        private static readonly int s_particlesRwId = Shader.PropertyToID("_ParticlesRW");
        private static readonly int s_edgesId = Shader.PropertyToID("_Edges");
        private static readonly int s_edgeCountId = Shader.PropertyToID("_EdgeCount");
        private static readonly int s_firstId = Shader.PropertyToID("_First");
        private static readonly int s_countId = Shader.PropertyToID("_Count");
        private static readonly int s_capacityId = Shader.PropertyToID("_Capacity");
        private static readonly int s_kindId = Shader.PropertyToID("_Kind");
        private static readonly int s_seedId = Shader.PropertyToID("_Seed");
        private static readonly int s_originId = Shader.PropertyToID("_Origin");
        private static readonly int s_directionId = Shader.PropertyToID("_Direction");
        private static readonly int s_deltaTimeId = Shader.PropertyToID("_DeltaTime");
        private static readonly int s_floorYId = Shader.PropertyToID("_FloorY");
        private static readonly int s_sparkColorId = Shader.PropertyToID("_SparkColor");
        private static readonly int s_shutterSecondsId = Shader.PropertyToID("_ShutterSeconds");

        #endregion

        #region Inspector設定

        [Tooltip("粒を動かす計算（ImpactParticles）")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("粒の見た目（ImpactParticles）")]
        [SerializeField] private Shader m_shader;

        [Tooltip("火花の色。時間がたつと赤く冷める")]
        [SerializeField, ColorUsage(false, true)] private Color m_sparkColor = new(9f, 4.2f, 1.2f);

        [Tooltip("火花が跳ねる床の高さ（メートル）")]
        [SerializeField] private float m_floorY;

        #endregion

        #region メンバ変数

        private Material m_material;
        private GraphicsBuffer m_particles;
        private GraphicsBuffer m_edges;
        private int m_emitKernel;
        private int m_moveKernel;
        private int m_first;
        private int m_seed;

        #endregion

        private void Awake()
        {
            m_particles = new GraphicsBuffer(GraphicsBuffer.Target.Structured, k_capacity, k_stride);
            m_particles.SetData(new byte[k_capacity * k_stride]);
            m_edges = new GraphicsBuffer(GraphicsBuffer.Target.Structured, k_maxEdges, sizeof(float) * 4);
            m_emitKernel = m_computeShader.FindKernel("Emit");
            m_moveKernel = m_computeShader.FindKernel("Move");
            m_material = new Material(m_shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        private void OnDestroy()
        {
            m_particles?.Dispose();
            m_edges?.Dispose();
            Destroy(m_material);
        }

        /// <summary>
        /// origin から count 粒を放つ
        /// </summary>
        public void Burst(ImpactKind kind, Vector3 origin, Vector3 direction, int count) => Emit(kind, origin, direction, count, 0);

        /// <summary>
        /// 割れ目の線の上から放つ。edges は2つで1本の線、xyz がワールド座標
        /// </summary>
        public void BurstFromEdges(ImpactKind kind, Vector4[] edges, Vector3 impact, Vector3 direction, int count)
        {
            int edgeCount = Mathf.Min(edges.Length, k_maxEdges) / 2;
            m_edges.SetData(edges, 0, 0, edgeCount * 2);
            Emit(kind, impact, direction, count, edgeCount);
        }

        private void Emit(ImpactKind kind, Vector3 origin, Vector3 direction, int count, int edgeCount)
        {
            count = Mathf.Min(count, k_capacity);
            m_computeShader.SetBuffer(m_emitKernel, s_particlesRwId, m_particles);
            m_computeShader.SetBuffer(m_emitKernel, s_edgesId, m_edges);
            m_computeShader.SetInt(s_edgeCountId, edgeCount);
            m_computeShader.SetInt(s_firstId, m_first);
            m_computeShader.SetInt(s_countId, count);
            m_computeShader.SetInt(s_capacityId, k_capacity);
            m_computeShader.SetInt(s_kindId, (int)kind);
            m_computeShader.SetInt(s_seedId, ++m_seed);
            m_computeShader.SetVector(s_originId, origin);
            m_computeShader.SetVector(s_directionId, direction.normalized);
            m_computeShader.Dispatch(m_emitKernel, (count + 63) / 64, 1, 1);
            m_first = (m_first + count) % k_capacity;
        }

        private void LateUpdate()
        {
            float realDelta = Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            m_computeShader.SetBuffer(m_moveKernel, s_particlesRwId, m_particles);
            m_computeShader.SetFloat(s_deltaTimeId, realDelta * Time.timeScale);
            m_computeShader.SetFloat(s_floorYId, m_floorY);
            m_computeShader.Dispatch(m_moveKernel, k_capacity / 64, 1, 1);
            m_material.SetBuffer(s_particlesId, m_particles);
            m_material.SetColor(s_sparkColorId, m_sparkColor);
            m_material.SetFloat(s_shutterSecondsId, 0.022f * Mathf.Max(Time.timeScale, 0.25f));
            RenderParams renderParams = new(m_material) { worldBounds = new Bounds(transform.position, Vector3.one * 30f) };
            Graphics.RenderPrimitives(renderParams, MeshTopology.Triangles, k_capacity * 6);
        }
    }
}
