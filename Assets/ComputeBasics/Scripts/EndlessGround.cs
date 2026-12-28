using UnityEngine;
using UnityEngine.Rendering;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 丘と段差のある地面。高さは式で決まるので、どこまで進んでも続く
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    public sealed class EndlessGround : MonoBehaviour
    {
        #region 定数

        // 地面の板。真ん中は細かく等間隔に、外側は遠くへ行くほど粗く分ける
        private const int k_fineCount = 480;
        private const int k_coarseCount = 48;
        private const float k_farDistance = 700f;

        private static readonly int s_shapeId = Shader.PropertyToID("_GroundShape");

        #endregion

        #region Inspector設定

        [Tooltip("地面を描くマテリアル")]
        [SerializeField] private Material m_material;

        [Tooltip("この Transform の周りに地面を描く。普通はカメラ")]
        [SerializeField] private Transform m_center;

        [Tooltip("丘の高さ（メートル）。0 で平ら")]
        [SerializeField, Range(0f, 10f)] private float m_hillHeight = 3f;

        [Tooltip("段差1段の高さ（メートル）")]
        [SerializeField, Range(0.2f, 5f)] private float m_stepHeight = 1.2f;

        [Tooltip("段差の混ざり具合。0 で段差のない丘になる")]
        [SerializeField, Range(0f, 1f)] private float m_ledge = 1f;

        [Tooltip("真ん中の頂点の間隔（メートル）。小さいほど細かい形が出るが、細かい範囲は狭くなる")]
        [SerializeField, Range(0.01f, 0.5f)] private float m_spacing = 0.2f;

        #endregion

        #region メンバ変数

        private Mesh m_mesh;

        #endregion

        /// <summary>
        /// シェーダーに渡す地形の形。EndlessGround.hlsl の _GroundShape
        /// </summary>
        public Vector4 Shape => new(m_hillHeight, m_stepHeight, m_ledge, 0f);

        /// <summary>
        /// 地面の高さ。EndlessGround.hlsl の GroundHeight と同じ式
        /// </summary>
        public float GetHeight(float x, float z)
        {
            float height = Mathf.Sin(x * 0.050f + z * 0.021f);
            height += Mathf.Sin(x * -0.031f + z * 0.072f + 1.3f) * 0.6f;
            height += Mathf.Sin(x * 0.110f + z * 0.090f + 4.0f) * 0.35f;
            height *= m_hillHeight;

            float level = height / m_stepHeight;
            float floor = Mathf.Floor(level);
            float stepped = (floor + SmoothStep(0.9f, 1.0f, level - floor)) * m_stepHeight;

            float ledge = SmoothStep(-0.2f, 0.4f, Mathf.Sin(x * 0.037f - z * 0.029f)) * m_ledge;
            return Mathf.Lerp(height, stepped, ledge);
        }

        // HLSL の smoothstep と同じ。Mathf.SmoothStep は引数の意味が違う
        private static float SmoothStep(float from, float to, float value)
        {
            float t = Mathf.Clamp01((value - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        private void OnEnable()
        {
            Shader.SetGlobalVector(s_shapeId, Shape);
            m_mesh = CreateGrid();
        }

        private void OnDisable()
        {
            Destroy(m_mesh);
        }

        private void Update()
        {
            Shader.SetGlobalVector(s_shapeId, Shape);
        }

        private void LateUpdate()
        {
            // 頂点の間隔ずつ動かす。なめらかに動かすと、頂点が段差の上を滑ってちらつく
            Vector3 center = m_center.position;
            Vector3 position = new(Mathf.Round(center.x / m_spacing) * m_spacing, 0f, Mathf.Round(center.z / m_spacing) * m_spacing);

            RenderParams renderParams = new(m_material)
            {
                worldBounds = new Bounds(center, Vector3.one * (k_farDistance * 2f)),
                receiveShadows = true,
                shadowCastingMode = ShadowCastingMode.Off,
            };
            Graphics.RenderMesh(renderParams, m_mesh, 0, Matrix4x4.Translate(position));
        }

        private Mesh CreateGrid()
        {
            int count = k_fineCount + k_coarseCount * 2;
            int side = count + 1;
            Vector3[] vertices = new Vector3[side * side];
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = new Vector3(GetGridPosition(i % side), 0f, GetGridPosition(i / side));

            int[] indices = new int[count * count * 6];
            int written = 0;
            for (int z = 0; z < count; z++)
            {
                for (int x = 0; x < count; x++)
                {
                    int corner = z * side + x;
                    indices[written++] = corner;
                    indices[written++] = corner + side;
                    indices[written++] = corner + 1;
                    indices[written++] = corner + 1;
                    indices[written++] = corner + side;
                    indices[written++] = corner + side + 1;
                }
            }

            Mesh mesh = new() { hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.triangles = indices;
            return mesh;
        }

        private float GetGridPosition(int index)
        {
            float offset = index - (k_fineCount * 0.5f + k_coarseCount);
            float fine = k_fineCount * 0.5f;
            float outside = Mathf.Max(Mathf.Abs(offset) - fine, 0f);
            float near = Mathf.Min(Mathf.Abs(offset), fine) * m_spacing;
            float far = near * Mathf.Pow(k_farDistance / (fine * m_spacing), outside / k_coarseCount);
            return Mathf.Sign(offset) * far;
        }
    }
}
