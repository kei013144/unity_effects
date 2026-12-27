using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 組の大きさだけを変えて、同じ仕事にかかる時間を比べる
    /// </summary>
    /// <remarks>コンポーネントの右上のメニューから「組の大きさを比べる」を選ぶと、結果が Console に出る</remarks>
    [DisallowMultipleComponent]
    public sealed class GroupSizeBenchmark : MonoBehaviour
    {
        #region 定数

        private const int k_repeat = 1000;

        private static readonly string[] s_kernels = { "Size1", "Size8", "Size64", "Size8x8" };

        #endregion

        #region Inspector設定

        [Tooltip("組の大きさが違うカーネルを並べた GroupSize.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("画像の横の画素数。組の大きさで割り切れなくてもよい")]
        [SerializeField] private int m_width = 1920;

        [Tooltip("画像の縦の画素数。組の大きさで割り切れなくてもよい")]
        [SerializeField] private int m_height = 1080;

        #endregion

        [ContextMenu("組の大きさを比べる")]
        public void Compare()
        {
            RenderTexture texture = new(m_width, m_height, 0) { enableRandomWrite = true };
            texture.Create();
            m_computeShader.SetInt("_Width", m_width);
            m_computeShader.SetInt("_Height", m_height);
            foreach (string kernelName in s_kernels)
            {
                int kernel = m_computeShader.FindKernel(kernelName);
                m_computeShader.SetTexture(kernel, "_Result", texture);
                Draw(kernel, texture, 10);

                Stopwatch stopwatch = Stopwatch.StartNew();
                Draw(kernel, texture, k_repeat);
                Debug.Log($"{kernelName}  {stopwatch.Elapsed.TotalMilliseconds / k_repeat:F4} ms");
            }

            texture.Release();
            DestroyImmediate(texture);
        }

        private void Draw(int kernel, RenderTexture texture, int repeat)
        {
            // 組の大きさはシェーダーに書いた値を読む。C# 側に同じ数字を書かずに済む
            m_computeShader.GetKernelThreadGroupSizes(kernel, out uint sizeX, out uint sizeY, out _);
            int groupsX = Mathf.CeilToInt(m_width / (float)sizeX);
            int groupsY = Mathf.CeilToInt(m_height / (float)sizeY);
            for (int i = 0; i < repeat; i++)
                m_computeShader.Dispatch(kernel, groupsX, groupsY, 1);

            AsyncGPUReadback.Request(texture, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion();
        }
    }
}
