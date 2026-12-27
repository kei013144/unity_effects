using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 踏むとへこむ雪の床。雪の高さを画像に残し、その高さまで面を動かす
    /// </summary>
    /// <remarks>InkFloor と同じ仕組みで、色の代わりに高さを書き込む</remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class SnowFloor : MonoBehaviour
    {
        #region 定数

        // 面を分ける数。1辺あたり
        private const int k_gridCount = 640;

        // 一番外の頂点を遠くへ引き伸ばし、雪原が続いて見えるようにする距離（m）
        private const float k_farDistance = 120f;

        private static readonly int s_snowId = Shader.PropertyToID("_Snow");
        private static readonly int s_sizeId = Shader.PropertyToID("_Size");
        private static readonly int s_widthId = Shader.PropertyToID("_Width");
        private static readonly int s_depthId = Shader.PropertyToID("_Depth");
        private static readonly int s_heelId = Shader.PropertyToID("_Heel");
        private static readonly int s_toeId = Shader.PropertyToID("_Toe");
        private static readonly int s_radiusId = Shader.PropertyToID("_Radius");

        #endregion

        #region Inspector設定

        [Tooltip("雪を押し下げる SnowFloor.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("画像の1辺の画素数。8 の倍数にする。大きいほど足跡のふちが細かくなる")]
        [SerializeField] private int m_size = 2048;

        [Tooltip("足跡が残る範囲の1辺（メートル）。広げるほど足跡は粗くなる")]
        [SerializeField] private float m_width = 7f;

        [Tooltip("積もった雪の高さ（メートル）。大きいほど深く沈む")]
        [SerializeField, Range(0.02f, 0.3f)] private float m_depth = 0.075f;

        #endregion

        #region メンバ変数

        private RenderTexture m_texture;
        private Mesh m_mesh;
        private int m_kernel;

        #endregion

        private void OnEnable()
        {
            m_kernel = m_computeShader.FindKernel("Press");

            // 色ではなく高さを1つだけ入れるので、赤だけの画像にする
            m_texture = new RenderTexture(m_size, m_size, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear)
            {
                enableRandomWrite = true,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            m_texture.Create();

            // 全部の画素を、踏む前の雪の高さにしておく
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = m_texture;
            GL.Clear(false, true, new Color(m_depth, 0f, 0f, 0f));
            RenderTexture.active = previous;

            m_mesh = CreateGrid();
            GetComponent<MeshFilter>().sharedMesh = m_mesh;
            Material material = GetComponent<Renderer>().material;
            material.SetTexture(s_snowId, m_texture);
            material.SetFloat(s_widthId, m_width);
            material.SetFloat(s_depthId, m_depth);
        }

        private void OnDisable()
        {
            m_texture.Release();
            Destroy(m_texture);
            Destroy(m_mesh);
        }

        /// <summary>
        /// 足の裏の高さまで雪を押し下げる。足が雪より高いときは何も起きない
        /// </summary>
        /// <param name="heel">かかとの裏の位置</param>
        /// <param name="toe">つま先の裏の位置</param>
        /// <param name="radius">足の幅の半分（メートル）</param>
        public void Press(Vector3 heel, Vector3 toe, float radius)
        {
            m_computeShader.SetTexture(m_kernel, s_snowId, m_texture);
            m_computeShader.SetInt(s_sizeId, m_size);
            m_computeShader.SetFloat(s_widthId, m_width);
            m_computeShader.SetFloat(s_depthId, m_depth);
            m_computeShader.SetVector(s_heelId, ToFloor(heel));
            m_computeShader.SetVector(s_toeId, ToFloor(toe));
            m_computeShader.SetFloat(s_radiusId, radius);
            m_computeShader.Dispatch(m_kernel, m_size / 8, m_size / 8, 1);
        }

        // ワールドの位置を、床の左手前の角から測った位置に直す。z には床からの高さを入れる
        private Vector3 ToFloor(Vector3 position)
        {
            Vector3 local = transform.InverseTransformPoint(position);
            return new Vector3(local.x + m_width * 0.5f, local.z + m_width * 0.5f, local.y);
        }

        private Mesh CreateGrid()
        {
            int side = k_gridCount + 1;
            Vector3[] vertices = new Vector3[side * side];
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = new Vector3(GetGridPosition(i % side), 0f, GetGridPosition(i / side));

            int[] indices = new int[k_gridCount * k_gridCount * 6];
            int written = 0;
            for (int y = 0; y < k_gridCount; y++)
            {
                for (int x = 0; x < k_gridCount; x++)
                {
                    int corner = y * side + x;
                    indices[written++] = corner;
                    indices[written++] = corner + side;
                    indices[written++] = corner + 1;
                    indices[written++] = corner + 1;
                    indices[written++] = corner + side;
                    indices[written++] = corner + side + 1;
                }
            }

            Mesh mesh = new() { hideFlags = HideFlags.HideAndDontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.triangles = indices;
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(k_farDistance * 2f, 2f, k_farDistance * 2f));
            return mesh;
        }

        private float GetGridPosition(int index)
        {
            if (index == 0)
                return -k_farDistance;
            return index == k_gridCount ? k_farDistance : ((float)index / k_gridCount - 0.5f) * m_width;
        }
    }
}
