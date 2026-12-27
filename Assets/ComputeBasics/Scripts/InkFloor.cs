using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// インクで塗れる床。塗った色を画像に残し、床のマテリアルに貼る
    /// </summary>
    /// <remarks>Quad に付け、X を 90 度回して床にする。Quad は 1 辺が 1 なので、中の位置がそのまま画像の位置になる</remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Renderer))]
    public sealed class InkFloor : MonoBehaviour
    {
        #region 定数

        private static readonly int s_floorId = Shader.PropertyToID("_Floor");
        private static readonly int s_sizeId = Shader.PropertyToID("_Size");
        private static readonly int s_centerId = Shader.PropertyToID("_Center");
        private static readonly int s_radiusId = Shader.PropertyToID("_Radius");
        private static readonly int s_colorId = Shader.PropertyToID("_Color");
        private static readonly int s_seedId = Shader.PropertyToID("_Seed");

        #endregion

        #region Inspector設定

        [Tooltip("床を塗る InkFloor.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("画像の1辺の画素数。8 の倍数にする。大きいほどインクのふちが細かくなる")]
        [SerializeField] private int m_size = 1024;

        [Tooltip("塗る前の床の色")]
        [SerializeField] private Color m_floorColor = Color.white;

        #endregion

        #region メンバ変数

        private RenderTexture m_texture;
        private int m_kernel;

        #endregion

        /// <summary>床に貼っている画像。ほかのコンピュートシェーダーから塗るときに使う</summary>
        public RenderTexture Texture => m_texture;

        private void OnEnable()
        {
            m_kernel = m_computeShader.FindKernel("Paint");

            // enableRandomWrite を付けないと、コンピュートシェーダーから書き込めない
            m_texture = new RenderTexture(m_size, m_size, 0) { enableRandomWrite = true };
            m_texture.Create();
            GetComponent<Renderer>().material.mainTexture = m_texture;

            // 作ったばかりの画像を、床の色で塗りつぶしておく。GL.Clear はリニアの色を受け取る
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = m_texture;
            GL.Clear(false, true, m_floorColor.linear);
            RenderTexture.active = previous;
        }

        private void OnDisable()
        {
            m_texture.Release();
            Destroy(m_texture);
        }

        /// <summary>
        /// 床にインクを1回落とす
        /// </summary>
        /// <param name="worldPosition">落とす場所</param>
        /// <param name="radius">しみの半径（メートル）</param>
        /// <param name="color">インクの色</param>
        public void Paint(Vector3 worldPosition, float radius, Color color)
        {
            // Quad の中の位置は -0.5 〜 0.5 なので、0.5 を足して 0 〜 1 にする
            Vector3 local = transform.InverseTransformPoint(worldPosition);
            Vector2 center = new(local.x + 0.5f, local.y + 0.5f);

            m_computeShader.SetTexture(m_kernel, s_floorId, m_texture);
            m_computeShader.SetInt(s_sizeId, m_size);
            m_computeShader.SetVector(s_centerId, center);
            m_computeShader.SetFloat(s_radiusId, radius / transform.lossyScale.x);
            m_computeShader.SetVector(s_colorId, color);
            m_computeShader.SetFloat(s_seedId, Random.value);
            m_computeShader.Dispatch(m_kernel, m_size / 8, m_size / 8, 1);
        }
    }
}
