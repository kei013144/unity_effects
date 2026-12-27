using UnityEngine;

namespace UnityEffects.Grassland
{
    /// <summary>
    /// 丘の形を決め、地面を描く。高さは式で求めるので、どこまで進んでも地面が続く
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-30)]
    public sealed class HillShape : MonoBehaviour
    {
        #region 定数

        // Grassland.hlsl の HILL_WAVE_COUNT と合わせる
        private const int k_waveCount = 5;

        // 地面のメッシュ。カメラから離れるほど輪の間隔が広がる
        private const int k_ringCount = 240;
        private const int k_segmentCount = 384;
        private const float k_firstRadius = 0.5f;
        private const float k_lastRadius = 3500f;

        private static readonly int s_wavesId = Shader.PropertyToID("_HillWaves");
        private static readonly int s_grassReachId = Shader.PropertyToID("_GrassReach");

        #endregion

        #region Inspector設定

        [Header("参照（必須）")]
        [Tooltip("地面を描く GrassGround.shader")]
        [SerializeField] private Shader m_shader;

        [Header("丘")]
        [Tooltip("丘を作る波。x が向き（度）、y が山から山までの長さ（m）、z が高さ（m）。高さを増やすほど起伏が激しくなる")]
        [SerializeField] private Vector3[] m_waves =
        {
            new(20f, 310f, 7f),
            new(105f, 190f, 4.5f),
            new(62f, 118f, 2.4f),
            new(148f, 83f, 0.8f),
            new(0f, 47f, 0.12f),
        };

        #endregion

        #region メンバ変数

        private readonly Vector4[] m_waveVectors = new Vector4[k_waveCount];
        private Material m_material;
        private Mesh m_mesh;

        #endregion

        /// <summary>
        /// 地面の高さ。Grassland.hlsl の HillHeight と同じ式
        /// </summary>
        public float GetHeight(float x, float z)
        {
            float height = 0f;
            foreach (Vector4 wave in m_waveVectors)
                height += wave.z * (Mathf.Cos(wave.x * x + wave.y * z) - 1f);
            return height;
        }

        /// <summary>
        /// 丘の形をコンピュートシェーダーに渡す
        /// </summary>
        public void Bind(ComputeShader shader) => shader.SetVectorArray(s_wavesId, m_waveVectors);

        private void OnEnable()
        {
            UpdateWaves();
            m_material = new Material(m_shader) { hideFlags = HideFlags.HideAndDontSave };
            m_mesh = CreateDisc();
        }

        private void OnDisable()
        {
            Destroy(m_material);
            Destroy(m_mesh);
        }

        private void LateUpdate()
        {
            UpdateWaves();
            m_material.SetFloat(s_grassReachId, GrassField.Reach);

            // 頂点はシェーダーがカメラの周りへ動かすので、範囲の判定で消されないように広く取る
            RenderParams renderParams = new(m_material) { worldBounds = new Bounds(Vector3.zero, Vector3.one * 1e5f), receiveShadows = true };
            Graphics.RenderMesh(renderParams, m_mesh, 0, Matrix4x4.identity);
        }

        private void UpdateWaves()
        {
            for (int i = 0; i < k_waveCount; i++)
            {
                Vector3 wave = i < m_waves.Length ? m_waves[i] : new Vector3(0f, 1f, 0f);
                float fineness = 2f * Mathf.PI / Mathf.Max(wave.y, 1f);
                float angle = wave.x * Mathf.Deg2Rad;
                m_waveVectors[i] = new Vector4(Mathf.Cos(angle) * fineness, Mathf.Sin(angle) * fineness, wave.z, 0f);
            }

            Shader.SetGlobalVectorArray(s_wavesId, m_waveVectors);
        }

        private static Mesh CreateDisc()
        {
            Vector3[] vertices = new Vector3[1 + k_ringCount * k_segmentCount];
            int[] indices = new int[k_segmentCount * 3 + (k_ringCount - 1) * k_segmentCount * 6];
            int written = 0;
            for (int ring = 0; ring < k_ringCount; ring++)
            {
                float radius = k_firstRadius * Mathf.Pow(k_lastRadius / k_firstRadius, ring / (k_ringCount - 1f));
                for (int segment = 0; segment < k_segmentCount; segment++)
                {
                    float angle = segment * 2f * Mathf.PI / k_segmentCount;
                    vertices[1 + ring * k_segmentCount + segment] = new Vector3(Mathf.Sin(angle) * radius, 0f, Mathf.Cos(angle) * radius);

                    int next = (segment + 1) % k_segmentCount;
                    int outer = 1 + ring * k_segmentCount;
                    if (ring == 0)
                    {
                        indices[written++] = 0;
                        indices[written++] = outer + segment;
                        indices[written++] = outer + next;
                        continue;
                    }

                    int inner = outer - k_segmentCount;
                    indices[written++] = inner + segment;
                    indices[written++] = outer + segment;
                    indices[written++] = outer + next;
                    indices[written++] = inner + segment;
                    indices[written++] = outer + next;
                    indices[written++] = inner + next;
                }
            }

            Mesh mesh = new() { hideFlags = HideFlags.HideAndDontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.triangles = indices;
            return mesh;
        }
    }
}
