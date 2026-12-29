using System.Runtime.InteropServices;
using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 火花をコンピュートシェーダーで動かして描く
    /// </summary>
    /// <remarks>使う側は Burst を呼ぶだけでよい。粒の位置は GPU だけが知っていて、C# には戻さない</remarks>
    [DisallowMultipleComponent]
    public sealed class SparkEmitter : MonoBehaviour
    {
        #region 定数

        // 同時に出せる粒の数。64 の倍数にする
        private const int k_capacity = 16384;

        private static readonly int s_sparksId = Shader.PropertyToID("_Sparks");
        private static readonly int s_capacityId = Shader.PropertyToID("_Capacity");
        private static readonly int s_firstId = Shader.PropertyToID("_First");
        private static readonly int s_countId = Shader.PropertyToID("_Count");
        private static readonly int s_originId = Shader.PropertyToID("_Origin");
        private static readonly int s_directionId = Shader.PropertyToID("_Direction");
        private static readonly int s_colorId = Shader.PropertyToID("_Color");
        private static readonly int s_seedId = Shader.PropertyToID("_Seed");
        private static readonly int s_deltaTimeId = Shader.PropertyToID("_DeltaTime");
        private static readonly int s_gravityId = Shader.PropertyToID("_Gravity");
        private static readonly int s_floorYId = Shader.PropertyToID("_FloorY");
        private static readonly int s_targetId = Shader.PropertyToID("_Target");
        private static readonly int s_floorId = Shader.PropertyToID("_Floor");
        private static readonly int s_floorSizeId = Shader.PropertyToID("_FloorSize");
        private static readonly int s_worldToFloorId = Shader.PropertyToID("_WorldToFloor");

        #endregion

        #region Inspector設定

        [Header("基本設定")]
        [Tooltip("粒を放つ計算と動かす計算が入った Sparks.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("粒を描くマテリアル。シェーダーは UnityEffects/Sparks")]
        [SerializeField] private Material m_material;

        [Tooltip("粒が跳ねる床の高さ（メートル）")]
        [SerializeField] private float m_floorY;

        [Header("カーネルの選択")]
        [Tooltip("粒を放つカーネル。EmitFirework にすると丸く開く")]
        [SerializeField] private string m_emitName = "Emit";

        [Tooltip("粒を動かすカーネル。MoveCharge で引き寄せ、MoveInk で床を塗る")]
        [SerializeField] private string m_moveName = "Move";

        [Header("一部のカーネルだけが使う参照")]
        [Tooltip("MoveCharge で粒を引き寄せる場所。ほかのカーネルでは使わない")]
        [SerializeField] private Transform m_target;

        [Tooltip("MoveInk で塗る床。ほかのカーネルでは使わない")]
        [SerializeField] private InkFloor m_inkFloor;

        #endregion

        #region メンバ変数

        private GraphicsBuffer m_sparks;
        private MaterialPropertyBlock m_properties;
        private int m_emitKernel;
        private int m_moveKernel;
        private int m_nextIndex;

        #endregion

        private void OnEnable()
        {
            m_emitKernel = m_computeShader.FindKernel(m_emitName);
            m_moveKernel = m_computeShader.FindKernel(m_moveName);

            // 火花 16,384 粒分のデータを入れる場所を、GPU に用意する
            m_sparks = new GraphicsBuffer(GraphicsBuffer.Target.Structured, k_capacity, Marshal.SizeOf<Spark>());

            // 最初は全部 0 にする。Life が 0 の粒は「もう消えた粒」なので、画面には出ない
            m_sparks.SetData(new Spark[k_capacity]);
            m_properties = new MaterialPropertyBlock();
            m_properties.SetBuffer(s_sparksId, m_sparks);
        }

        private void OnDisable()
        {
            // GPU のメモリはガベージコレクションで片付かないので、自分で解放する
            m_sparks.Dispose();
        }

        /// <summary>
        /// 火花を一度に放つ
        /// </summary>
        /// <param name="position">放つ場所</param>
        /// <param name="direction">飛びやすい向き。長さは 1 にする</param>
        /// <param name="color">色。1 より大きくすると、Bloom で光って見える</param>
        /// <param name="count">粒の数</param>
        public void Burst(Vector3 position, Vector3 direction, Color color, int count)
        {
            m_computeShader.SetBuffer(m_emitKernel, s_sparksId, m_sparks);
            m_computeShader.SetInt(s_capacityId, k_capacity);
            m_computeShader.SetInt(s_firstId, m_nextIndex);
            m_computeShader.SetInt(s_countId, count);
            m_computeShader.SetVector(s_originId, position);
            m_computeShader.SetVector(s_directionId, direction);
            m_computeShader.SetVector(s_colorId, color);
            m_computeShader.SetFloat(s_seedId, Random.value);
            m_computeShader.Dispatch(m_emitKernel, (count + 63) / 64, 1, 1);

            // 次の火花は、この続きの番号から入れる。最後まで使ったら 0 番に戻り、古い粒を上書きする
            m_nextIndex = (m_nextIndex + count) % k_capacity;
        }

        private void LateUpdate()
        {
            m_computeShader.SetBuffer(m_moveKernel, s_sparksId, m_sparks);

            // 前のフレームからの秒数を GPU に渡す
            m_computeShader.SetFloat(s_deltaTimeId, Time.deltaTime);

            // 重力は、プロジェクト設定の値をそのまま渡す
            m_computeShader.SetVector(s_gravityId, Physics.gravity);
            m_computeShader.SetFloat(s_floorYId, m_floorY);
            SetVariation();

            // 全部の粒を動かす。GPU は 64 粒ずつまとめて計算するので、64 で割った数を渡す
            m_computeShader.Dispatch(m_moveKernel, k_capacity / 64, 1, 1);

            // 1粒につき頂点6個。メッシュは使わず、頂点の数だけを伝える
            RenderParams renderParams = new(m_material)
            {
                matProps = m_properties,
                worldBounds = new Bounds(transform.position, Vector3.one * 100f),
            };
            Graphics.RenderPrimitives(renderParams, MeshTopology.Triangles, k_capacity * 6);
        }

        // MoveCharge と MoveInk だけが使う値を渡す
        private void SetVariation()
        {
            if (m_target != null)
                m_computeShader.SetVector(s_targetId, m_target.position);

            if (m_inkFloor != null)
            {
                m_computeShader.SetTexture(m_moveKernel, s_floorId, m_inkFloor.Texture);
                m_computeShader.SetInt(s_floorSizeId, m_inkFloor.Texture.width);
                m_computeShader.SetMatrix(s_worldToFloorId, m_inkFloor.transform.worldToLocalMatrix);
            }
        }
    }
}
