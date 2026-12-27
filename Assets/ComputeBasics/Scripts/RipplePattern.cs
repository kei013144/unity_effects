using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// コンピュートシェーダーで画像を計算し、付いている物体に貼る
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Renderer))]
    public sealed class RipplePattern : MonoBehaviour
    {
        #region 定数

        private static readonly int s_resultId = Shader.PropertyToID("_Result");
        private static readonly int s_sizeId = Shader.PropertyToID("_Size");
        private static readonly int s_secondsId = Shader.PropertyToID("_Seconds");

        #endregion

        #region Inspector設定

        [Tooltip("模様を計算する RipplePattern.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("画像の1辺の画素数。8 の倍数にする")]
        [SerializeField] private int m_size = 1024;

        #endregion

        #region メンバ変数

        private RenderTexture m_texture;
        private int m_kernel;

        #endregion

        private void OnEnable()
        {
            m_kernel = m_computeShader.FindKernel("Draw");

            // enableRandomWrite を付けないと、コンピュートシェーダーから書き込めない
            m_texture = new RenderTexture(m_size, m_size, 0) { enableRandomWrite = true };
            m_texture.Create();
            GetComponent<Renderer>().material.mainTexture = m_texture;
        }

        private void OnDisable()
        {
            m_texture.Release();
            Destroy(m_texture);
        }

        private void Update()
        {
            m_computeShader.SetTexture(m_kernel, s_resultId, m_texture);
            m_computeShader.SetInt(s_sizeId, m_size);
            m_computeShader.SetFloat(s_secondsId, Time.time);

            // 1組が 8 x 8 画素なので、組の数は画素数を 8 で割った数になる
            m_computeShader.Dispatch(m_kernel, m_size / 8, m_size / 8, 1);
        }
    }
}
