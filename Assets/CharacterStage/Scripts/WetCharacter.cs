using UnityEngine;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 体を雨に濡らす。色が濃くなり、つやが出て、水の筋が流れ落ちる
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WetCharacter : MonoBehaviour
    {
        #region 定数

        private static readonly int s_wetnessId = Shader.PropertyToID("_Wetness");

        #endregion

        #region Inspector設定

        [Tooltip("濡れた体のシェーダー（WetBody）")]
        [SerializeField] private Shader m_shader;

        [Tooltip("濡れ具合。0 で乾いた体、1 でずぶ濡れ")]
        [SerializeField, Range(0f, 1f)] private float m_wetness = 1f;

        #endregion

        #region メンバ変数

        private PosedBody m_body;

        #endregion

        /// <summary>
        /// 濡れ具合（0 〜 1）
        /// </summary>
        public float Wetness { get => m_wetness; set => m_wetness = Mathf.Clamp01(value); }

        // 部位の平均の色を StageRayTracing が元のマテリアルから読んだあとで替える
        private void Start()
        {
            m_body = new PosedBody(gameObject);
            m_body.SwapMaterials(m_shader);
        }

        private void LateUpdate()
        {
            foreach (Material material in m_body.Materials)
                material.SetFloat(s_wetnessId, m_wetness);
        }

        private void OnDestroy() => m_body?.Restore();
    }
}
