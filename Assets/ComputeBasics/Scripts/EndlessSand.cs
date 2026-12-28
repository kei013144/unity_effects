using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 無限の砂漠に足跡を残す。画像は1枚だけで、離れた場所の画素を進む先へ回して使い回す
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)]
    public sealed class EndlessSand : MonoBehaviour
    {
        #region 定数

        private static readonly int s_trailId = Shader.PropertyToID("_Trail");
        private static readonly int s_trailAreaId = Shader.PropertyToID("_TrailArea");
        private static readonly int s_sizeId = Shader.PropertyToID("_Size");
        private static readonly int s_texelSizeId = Shader.PropertyToID("_TexelSize");
        private static readonly int s_firstId = Shader.PropertyToID("_First");
        private static readonly int s_previousFirstId = Shader.PropertyToID("_PreviousFirst");
        private static readonly int s_feetId = Shader.PropertyToID("_Feet");
        private static readonly int s_depthsId = Shader.PropertyToID("_Depths");
        private static readonly int s_radiusId = Shader.PropertyToID("_Radius");

        #endregion

        #region Inspector設定

        [Tooltip("砂をへこませる EndlessSand.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("この Transform の周りに足跡を残す")]
        [SerializeField] private Transform m_player;

        [Tooltip("画像の1辺の画素数。2 のべき乗にする。大きいほど足跡のふちが細かくなる")]
        [SerializeField] private int m_size = 2048;

        [Tooltip("足跡が残る範囲の1辺（メートル）。広げるほど足跡は粗くなる")]
        [SerializeField] private float m_width = 10f;

        [Tooltip("足の幅の半分（メートル）")]
        [SerializeField, Range(0.01f, 0.3f)] private float m_radius = 0.045f;

        [Tooltip("足跡の深さ（メートル）")]
        [SerializeField, Range(0.01f, 0.2f)] private float m_depth = 0.055f;

        #endregion

        #region メンバ変数

        private readonly Vector4[] m_feet = new Vector4[2];
        private RenderTexture m_trail;
        private Vector2Int m_previousFirst;
        private Vector4 m_depths;
        private int m_kernel;

        #endregion

        /// <summary>
        /// 足を1つ、砂に押しつける。画像に書くのは、このフレームの LateUpdate
        /// </summary>
        /// <param name="foot">0 が左足、1 が右足</param>
        public void Press(int foot, Vector3 heel, Vector3 toe)
        {
            m_feet[foot] = new Vector4(heel.x, heel.z, toe.x, toe.z);
            m_depths[foot] = m_depth;
        }

        private void OnEnable()
        {
            m_kernel = m_computeShader.FindKernel("Press");
            m_trail = new RenderTexture(m_size, m_size, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear)
            {
                enableRandomWrite = true,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat,
            };
            m_trail.Create();

            // 前の範囲を遠くにしておくと、最初のフレームで全部の画素が踏む前の砂になる
            m_previousFirst = Vector2Int.one * 1000000000;
            Shader.SetGlobalTexture(s_trailId, m_trail);
        }

        private void OnDisable()
        {
            m_trail.Release();
            Destroy(m_trail);
        }

        private void LateUpdate()
        {
            // 範囲の左手前の角が、世界の何番目の画素か
            float texelSize = m_width / m_size;
            Vector3 center = m_player.position;
            Vector2Int first = new(Mathf.FloorToInt(center.x / texelSize) - m_size / 2, Mathf.FloorToInt(center.z / texelSize) - m_size / 2);

            m_computeShader.SetTexture(m_kernel, s_trailId, m_trail);
            m_computeShader.SetInt(s_sizeId, m_size);
            m_computeShader.SetFloat(s_texelSizeId, texelSize);
            m_computeShader.SetInts(s_firstId, first.x, first.y);
            m_computeShader.SetInts(s_previousFirstId, m_previousFirst.x, m_previousFirst.y);
            m_computeShader.SetVectorArray(s_feetId, m_feet);
            m_computeShader.SetVector(s_depthsId, m_depths);
            m_computeShader.SetFloat(s_radiusId, m_radius);
            m_computeShader.Dispatch(m_kernel, m_size / 8, m_size / 8, 1);

            Shader.SetGlobalVector(s_trailAreaId, new Vector4(center.x, center.z, m_width, 0f));
            m_previousFirst = first;
            m_depths = Vector4.zero;
        }
    }
}
