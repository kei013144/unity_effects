using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 配列を GPU に渡し、2乗して受け取る。データの往復だけを確かめる最小の例
    /// </summary>
    /// <remarks>コンポーネントの右上のメニューから「GPU で2乗する」を選ぶと、結果が Console に出る</remarks>
    [DisallowMultipleComponent]
    public sealed class SquareNumbers : MonoBehaviour
    {
        #region Inspector設定

        [Tooltip("2乗を計算する SquareNumbers.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        #endregion

        [ContextMenu("GPU で2乗する")]
        public void Calculate()
        {
            int[] numbers = { 1, 2, 3, 4, 5, 6, 7, 8 };

            // 個数と、1個あたりのバイト数を指定して GPU 側に配列を確保する
            using GraphicsBuffer buffer = new(GraphicsBuffer.Target.Structured, numbers.Length, sizeof(int));
            buffer.SetData(numbers);

            int kernel = m_computeShader.FindKernel("Square");
            m_computeShader.SetBuffer(kernel, "_Numbers", buffer);
            m_computeShader.SetInt("_Count", numbers.Length);
            m_computeShader.Dispatch(kernel, (numbers.Length + 63) / 64, 1, 1);

            // GPU の計算が終わるまで、ここで C# が止まる
            buffer.GetData(numbers);
            Debug.Log(string.Join(", ", numbers));
        }
    }
}
