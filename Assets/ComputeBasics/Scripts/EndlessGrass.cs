using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// カメラの周りに草を生やす。草の形と位置はマスの番号から決まるので、どこまで進んでも、戻ってきても同じ草がある
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public sealed class EndlessGrass : MonoBehaviour
    {
        #region 定数

        // 草1本の段の数。EndlessGrass.shader の k_segments と合わせる
        private const int k_segments = 5;

        private static readonly int s_bladesId = Shader.PropertyToID("_Blades");
        private static readonly int s_visibleBladesId = Shader.PropertyToID("_VisibleBlades");
        private static readonly int s_firstCellId = Shader.PropertyToID("_FirstCell");
        private static readonly int s_cellsId = Shader.PropertyToID("_Cells");
        private static readonly int s_cellSizeId = Shader.PropertyToID("_CellSize");
        private static readonly int s_heightId = Shader.PropertyToID("_Height");
        private static readonly int s_randomnessId = Shader.PropertyToID("_Randomness");
        private static readonly int s_cameraPositionId = Shader.PropertyToID("_CameraPosition");
        private static readonly int s_viewProjectionId = Shader.PropertyToID("_ViewProjection");
        private static readonly int s_groundShapeId = Shader.PropertyToID("_GroundShape");
        private static readonly int s_playerId = Shader.PropertyToID("_Player");

        #endregion

        #region Inspector設定

        [Header("参照（必須）")]
        [Tooltip("草を並べる EndlessGrass.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("草を描くマテリアル。シェーダーは UnityEffects/EndlessGrass")]
        [SerializeField] private Material m_material;

        [Tooltip("草を見るカメラ。このカメラの周りに草が生える")]
        [SerializeField] private Camera m_camera;

        [Header("参照（空でもよい）")]
        [Tooltip("草がよける相手。空ならよけない")]
        [SerializeField] private Transform m_player;

        [Tooltip("草が生える地面。空なら高さ 0 の平らな地面に生える")]
        [SerializeField] private EndlessGround m_ground;

        [Header("草")]
        [Tooltip("1辺のマスの数。8 の倍数にする。1024 なら約100万マスを調べる")]
        [SerializeField, Range(8, 2048)] private int m_cells = 1024;

        [Tooltip("1マスの大きさ（メートル）。小さいほど草が密になり、生える範囲は狭くなる")]
        [SerializeField, Range(0.02f, 1f)] private float m_cellSize = 0.08f;

        [Tooltip("草の高さの目安（メートル）")]
        [SerializeField, Range(0.05f, 2f)] private float m_height = 0.45f;

        [Tooltip("位置、高さ、向きのばらつき。0 にすると、同じ草がきれいに並ぶ")]
        [SerializeField, Range(0f, 1f)] private float m_randomness = 1f;

        [Tooltip("草がよける半径（メートル）")]
        [SerializeField, Range(0.1f, 3f)] private float m_playerRadius = 0.7f;

        [Tooltip("草の範囲をカメラについてこさせる。オフにすると、草原に端ができる")]
        [SerializeField] private bool m_isEndless = true;

        #endregion

        #region メンバ変数

        private GraphicsBuffer m_blades;
        private GraphicsBuffer m_arguments;
        private MaterialPropertyBlock m_properties;
        private int m_kernel;

        #endregion

        private void OnEnable()
        {
            m_kernel = m_computeShader.FindKernel("PlaceBlades");

            // 全部のマスの草が写っても入る大きさにしておく
            int stride = sizeof(float) * 8;
            m_blades = new GraphicsBuffer(GraphicsBuffer.Target.Append, m_cells * m_cells, stride);

            // 描画の注文書。草1本の頂点の数だけを決めておき、本数は GPU に書いてもらう
            m_arguments = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 1, GraphicsBuffer.IndirectDrawArgs.size);
            m_arguments.SetData(new[] { new GraphicsBuffer.IndirectDrawArgs { vertexCountPerInstance = k_segments * 6 } });

            m_properties = new MaterialPropertyBlock();
            m_properties.SetBuffer(s_visibleBladesId, m_blades);
        }

        private void OnDisable()
        {
            m_blades.Dispose();
            m_arguments.Dispose();
        }

        // カメラが動き終わったあとの位置で、草を並べる
        private void LateUpdate()
        {
            Vector3 center = m_camera.transform.position;
            Place(center);
            Draw(center);
        }

        private void Place(Vector3 center)
        {
            // カメラのいるマスを真ん中にして、左手前の角のマスの番号を求める
            Vector2Int cameraCell = m_isEndless
                ? new Vector2Int(Mathf.FloorToInt(center.x / m_cellSize), Mathf.FloorToInt(center.z / m_cellSize))
                : Vector2Int.zero;
            m_computeShader.SetInts(s_firstCellId, cameraCell.x - m_cells / 2, cameraCell.y - m_cells / 2);

            m_computeShader.SetInt(s_cellsId, m_cells);
            m_computeShader.SetFloat(s_cellSizeId, m_cellSize);
            m_computeShader.SetFloat(s_heightId, m_height);
            m_computeShader.SetFloat(s_randomnessId, m_randomness);
            m_computeShader.SetVector(s_cameraPositionId, m_isEndless ? center : Vector3.zero);
            m_computeShader.SetMatrix(s_viewProjectionId, m_camera.projectionMatrix * m_camera.worldToCameraMatrix);

            // 高さの式に使う値。地面がないときは丘の高さを 0 にする
            m_computeShader.SetVector(s_groundShapeId, m_ground != null ? m_ground.Shape : new Vector4(0f, 1f, 0f, 0f));

            // よける相手がいないときは、届かないほど遠くに置く
            Vector4 player = m_player != null ? m_player.position : Vector3.one * 1e6f;
            player.w = m_playerRadius;
            m_computeShader.SetVector(s_playerId, player);

            // 前のフレームの草を捨ててから、積み直す
            m_blades.SetCounterValue(0);
            m_computeShader.SetBuffer(m_kernel, s_bladesId, m_blades);
            m_computeShader.Dispatch(m_kernel, m_cells / 8, m_cells / 8, 1);
        }

        private void Draw(Vector3 center)
        {
            // 積まれた本数を、注文書の「何本描くか」（先頭から4バイト目）に写す
            GraphicsBuffer.CopyCount(m_blades, m_arguments, sizeof(uint));

            RenderParams renderParams = new(m_material)
            {
                matProps = m_properties,
                worldBounds = new Bounds(center, Vector3.one * (m_cells * m_cellSize * 2f)),
                receiveShadows = true,
            };
            Graphics.RenderPrimitivesIndirect(renderParams, MeshTopology.Triangles, m_arguments);
        }
    }
}
