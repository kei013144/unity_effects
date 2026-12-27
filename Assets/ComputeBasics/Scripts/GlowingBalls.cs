using System.Runtime.InteropServices;
using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// C# で動かした球の配列を GPU に渡し、光る球として画像に描く
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Renderer))]
    public sealed class GlowingBalls : MonoBehaviour
    {
        #region 定数

        private static readonly int s_ballsId = Shader.PropertyToID("_Balls");
        private static readonly int s_ballCountId = Shader.PropertyToID("_BallCount");
        private static readonly int s_resultId = Shader.PropertyToID("_Result");
        private static readonly int s_sizeId = Shader.PropertyToID("_Size");

        #endregion

        #region Inspector設定

        [Tooltip("球を描く GlowingBalls.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("画像の1辺の画素数。8 の倍数にする")]
        [SerializeField] private int m_size = 1024;

        [Tooltip("球の数。増やすほど1画素あたりの計算が増える")]
        [Range(1, 256)]
        [SerializeField] private int m_ballCount = 48;

        #endregion

        #region メンバ変数

        private Ball[] m_balls;
        private GraphicsBuffer m_ballBuffer;
        private RenderTexture m_texture;
        private int m_kernel;

        #endregion

        private void OnEnable()
        {
            m_kernel = m_computeShader.FindKernel("Draw");
            m_balls = new Ball[m_ballCount];
            m_ballBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, m_ballCount, Marshal.SizeOf<Ball>());

            m_texture = new RenderTexture(m_size, m_size, 0) { enableRandomWrite = true };
            m_texture.Create();
            GetComponent<Renderer>().material.mainTexture = m_texture;
        }

        private void OnDisable()
        {
            // GPU のメモリはガベージコレクションで片付かないので、自分で解放する
            m_ballBuffer.Dispose();
            m_texture.Release();
            Destroy(m_texture);
        }

        private void Update()
        {
            for (int i = 0; i < m_balls.Length; i++)
                m_balls[i] = MoveBall(i, Time.time);

            m_ballBuffer.SetData(m_balls);
            m_computeShader.SetBuffer(m_kernel, s_ballsId, m_ballBuffer);
            m_computeShader.SetInt(s_ballCountId, m_balls.Length);
            m_computeShader.SetTexture(m_kernel, s_resultId, m_texture);
            m_computeShader.SetInt(s_sizeId, m_size);
            m_computeShader.Dispatch(m_kernel, m_size / 8, m_size / 8, 1);
        }

        // 球ごとに速さと色を変えて、輪を描くように動かす
        private Ball MoveBall(int index, float seconds)
        {
            float ratio = index / (float)m_balls.Length;
            float angle = ratio * Mathf.PI * 2f + seconds * 0.4f;
            float distance = 0.3f + 0.1f * Mathf.Sin(ratio * Mathf.PI * 10f + seconds);
            Color color = Color.HSVToRGB(ratio, 0.75f, 1f);
            return new Ball
            {
                Position = new Vector2(0.5f + distance * Mathf.Cos(angle), 0.5f + distance * Mathf.Sin(angle)),
                Radius = 0.008f + 0.004f * Mathf.Sin(ratio * Mathf.PI * 14f),
                Color = new Vector3(color.r, color.g, color.b),
            };
        }
    }
}
