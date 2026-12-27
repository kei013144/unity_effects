using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 同じ模様を C# とコンピュートシェーダーで計算し、かかった時間を比べる
    /// </summary>
    /// <remarks>コンポーネントの右上のメニューから「C# と GPU を比べる」を選ぶと、結果が Console に出る</remarks>
    [DisallowMultipleComponent]
    public sealed class RippleBenchmark : MonoBehaviour
    {
        #region 定数

        private const int k_cpuRepeat = 10;
        private const int k_gpuRepeat = 2000;

        #endregion

        #region Inspector設定

        [Tooltip("模様を計算する RipplePattern.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("画像の1辺の画素数。8 の倍数にする")]
        [SerializeField] private int m_size = 1024;

        #endregion

        [ContextMenu("C# と GPU を比べる")]
        public void Compare()
        {
            Color[] pixels = new Color[m_size * m_size];
            DrawOnCpu(pixels, 0f);
            Stopwatch stopwatch = Stopwatch.StartNew();
            for (int i = 0; i < k_cpuRepeat; i++)
                DrawOnCpu(pixels, i * 0.1f);

            double cpuMilliseconds = stopwatch.Elapsed.TotalMilliseconds / k_cpuRepeat;

            int kernel = m_computeShader.FindKernel("Draw");
            RenderTexture texture = new(m_size, m_size, 0) { enableRandomWrite = true };
            texture.Create();
            m_computeShader.SetTexture(kernel, "_Result", texture);
            m_computeShader.SetInt("_Size", m_size);
            DrawOnGpu(kernel, texture, 1);

            stopwatch.Restart();
            DrawOnGpu(kernel, texture, k_gpuRepeat);
            double gpuMilliseconds = stopwatch.Elapsed.TotalMilliseconds / k_gpuRepeat;
            texture.Release();
            DestroyImmediate(texture);

            Debug.Log($"{m_size} x {m_size}  C# {cpuMilliseconds:F2} ms  GPU {gpuMilliseconds:F4} ms  {cpuMilliseconds / gpuMilliseconds:F0} 倍");
        }

        // GPU は命令を受け取るだけですぐ戻ってくる。全部終わるまで待って、まとめて測る
        private void DrawOnGpu(int kernel, RenderTexture texture, int repeat)
        {
            for (int i = 0; i < repeat; i++)
            {
                m_computeShader.SetFloat("_Seconds", i * 0.1f);
                m_computeShader.Dispatch(kernel, m_size / 8, m_size / 8, 1);
            }

            AsyncGPUReadback.Request(texture, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion();
        }

        private void DrawOnCpu(Color[] pixels, float seconds)
        {
            for (int y = 0; y < m_size; y++)
            {
                for (int x = 0; x < m_size; x++)
                    pixels[y * m_size + x] = GetColor(x, y, seconds);
            }
        }

        // RipplePattern.compute の Draw と同じ式
        private Color GetColor(int x, int y, float seconds)
        {
            Vector2 position = new((x + 0.5f) / m_size, (y + 0.5f) / m_size);
            float height = 0f;
            for (int i = 0; i < 3; i++)
            {
                float angle = i * 2.0944f + 0.5f;
                Vector2 center = new(0.5f + 0.28f * Mathf.Cos(angle), 0.5f + 0.28f * Mathf.Sin(angle));
                height += Mathf.Sin((position - center).magnitude * 90f - seconds * 6f) / 3f;
            }

            return Color.Lerp(new Color(0.01f, 0.03f, 0.08f), new Color(0.25f, 0.75f, 1f), height * 0.5f + 0.5f);
        }
    }
}
