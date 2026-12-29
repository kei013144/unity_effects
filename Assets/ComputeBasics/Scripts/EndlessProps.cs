using UnityEngine;
using UnityEngine.Rendering;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 木と岩を GPU で作って並べる。形は最初に1回だけ、置き場所は毎フレーム計算し、遠くからフェードで現れる
    /// </summary>
    /// <remarks>当たり判定はない。ぶつかる物は EndlessField で並べる</remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public sealed class EndlessProps : MonoBehaviour
    {
        #region 定数

        // 木と岩の形の種類。数を増やすと、同じ形が目立たなくなる
        private const int k_shapes = 4;

        // 1つ分の頂点の数。EndlessProps.compute の #define と合わせる
        private const int k_branchVertices = 63 * 4 * 8 * 6;
        private const int k_leafVertices = 672 * 6;
        private const int k_rockVertices = 6 * 14 * 14 * 6;

        private const int k_leafImageSize = 512;
        private const int k_vertexStride = sizeof(float) * 9;
        private const int k_propStride = sizeof(float) * 7;

        private static readonly int s_verticesId = Shader.PropertyToID("_Vertices");
        private static readonly int s_leafImageId = Shader.PropertyToID("_LeafImage");
        private static readonly int s_leafImageSizeId = Shader.PropertyToID("_LeafImageSize");
        private static readonly int s_treesId = Shader.PropertyToID("_Trees");
        private static readonly int s_rocksId = Shader.PropertyToID("_Rocks");
        private static readonly int s_firstCellId = Shader.PropertyToID("_FirstCell");
        private static readonly int s_cellSizeId = Shader.PropertyToID("_CellSize");
        private static readonly int s_treeRateId = Shader.PropertyToID("_TreeRate");
        private static readonly int s_rockRateId = Shader.PropertyToID("_RockRate");
        private static readonly int s_shapesId = Shader.PropertyToID("_Shapes");
        private static readonly int s_fadeId = Shader.PropertyToID("_Fade");
        private static readonly int s_groundShapeId = Shader.PropertyToID("_GroundShape");
        private static readonly int s_propVerticesId = Shader.PropertyToID("_PropVertices");
        private static readonly int s_visiblePropsId = Shader.PropertyToID("_VisibleProps");
        private static readonly int s_vertexCountId = Shader.PropertyToID("_VertexCount");
        private static readonly int s_leafTextureId = Shader.PropertyToID("_LeafTexture");

        #endregion

        #region Inspector設定

        [Header("参照（必須）")]
        [Tooltip("木と岩を作る EndlessProps.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("幹のマテリアル。シェーダーは UnityEffects/EndlessProps、種類は Bark")]
        [SerializeField] private Material m_barkMaterial;

        [Tooltip("葉のマテリアル。種類は Leaf")]
        [SerializeField] private Material m_leafMaterial;

        [Tooltip("岩のマテリアル。種類は Rock")]
        [SerializeField] private Material m_rockMaterial;

        [Tooltip("この Transform の周りに木と岩を並べる")]
        [SerializeField] private Transform m_player;

        [Header("参照（空でもよい）")]
        [Tooltip("木と岩を立たせる地面。空なら高さ 0 に置く")]
        [SerializeField] private EndlessGround m_ground;

        [Header("置き方")]
        [Tooltip("1辺のマスの数。8 の倍数にする")]
        [SerializeField, Range(8, 64)] private int m_cells = 16;

        [Tooltip("1マスの大きさ（メートル）。大きいほど、まばらになり、遠くまで並ぶ")]
        [SerializeField, Range(2f, 20f)] private float m_cellSize = 7f;

        [Tooltip("木が生えるマスの割合")]
        [SerializeField, Range(0f, 0.5f)] private float m_treeRate = 0.22f;

        [Tooltip("岩が置かれるマスの割合")]
        [SerializeField, Range(0f, 0.5f)] private float m_rockRate = 0.18f;

        [Tooltip("うっすら見え始めてから、はっきり見えるまでの距離（メートル）。0 に近いほど急に現れる")]
        [SerializeField, Range(0.1f, 40f)] private float m_fadeLength = 20f;

        #endregion

        #region メンバ変数

        private GraphicsBuffer m_branches;
        private GraphicsBuffer m_leaves;
        private GraphicsBuffer m_rockVertices;
        private GraphicsBuffer m_trees;
        private GraphicsBuffer m_rocks;
        private GraphicsBuffer m_arguments;
        private RenderTexture m_leafImage;
        private MaterialPropertyBlock[] m_properties;
        private int m_placeKernel;

        #endregion

        private void OnEnable()
        {
            m_branches = Build("BuildBranches", k_branchVertices);
            m_leaves = Build("BuildLeaves", k_leafVertices);
            m_rockVertices = Build("BuildRocks", k_rockVertices);
            PaintLeaves();

            m_placeKernel = m_computeShader.FindKernel("PlaceProps");
            m_trees = new GraphicsBuffer(GraphicsBuffer.Target.Append, m_cells * m_cells, k_propStride);
            m_rocks = new GraphicsBuffer(GraphicsBuffer.Target.Append, m_cells * m_cells, k_propStride);

            m_properties = new[]
            {
                CreateProperties(m_branches, k_branchVertices, m_trees),
                CreateProperties(m_leaves, k_leafVertices, m_trees),
                CreateProperties(m_rockVertices, k_rockVertices, m_rocks),
            };

            // 描画の注文書を、幹、葉、岩の3枚分作る
            m_arguments = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 3, GraphicsBuffer.IndirectDrawArgs.size);
            m_arguments.SetData(new[]
            {
                new GraphicsBuffer.IndirectDrawArgs { vertexCountPerInstance = k_branchVertices },
                new GraphicsBuffer.IndirectDrawArgs { vertexCountPerInstance = k_leafVertices },
                new GraphicsBuffer.IndirectDrawArgs { vertexCountPerInstance = k_rockVertices },
            });
        }

        private void OnDisable()
        {
            m_branches.Dispose();
            m_leaves.Dispose();
            m_rockVertices.Dispose();
            m_trees.Dispose();
            m_rocks.Dispose();
            m_arguments.Dispose();
            m_leafImage.Release();
            Destroy(m_leafImage);
        }

        private void LateUpdate()
        {
            Place();
            Draw(m_barkMaterial, m_trees, 0);
            Draw(m_leafMaterial, m_trees, 1);
            Draw(m_rockMaterial, m_rocks, 2);
        }

        // 形を作る。頂点は GPU の中に置いたままにして、描くときに使う
        private GraphicsBuffer Build(string kernelName, int vertexCount)
        {
            GraphicsBuffer vertices = new(GraphicsBuffer.Target.Structured, vertexCount * k_shapes, k_vertexStride);
            int kernel = m_computeShader.FindKernel(kernelName);
            m_computeShader.SetBuffer(kernel, s_verticesId, vertices);
            m_computeShader.Dispatch(kernel, Mathf.CeilToInt(vertices.count / 64f), 1, 1);
            return vertices;
        }

        private void PaintLeaves()
        {
            m_leafImage = new RenderTexture(k_leafImageSize, k_leafImageSize, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                enableRandomWrite = true,
                useMipMap = true,
                autoGenerateMips = false,
            };
            m_leafImage.Create();

            int kernel = m_computeShader.FindKernel("PaintLeaves");
            m_computeShader.SetFloat(s_leafImageSizeId, k_leafImageSize);
            m_computeShader.SetTexture(kernel, s_leafImageId, m_leafImage);
            m_computeShader.Dispatch(kernel, k_leafImageSize / 8, k_leafImageSize / 8, 1);

            // 遠くの葉がちらつかないように、縮めた画像も作る
            m_leafImage.GenerateMips();
        }

        private void Place()
        {
            Vector3 center = m_player.position;
            m_computeShader.SetInts(s_firstCellId,
                Mathf.FloorToInt(center.x / m_cellSize) - m_cells / 2, Mathf.FloorToInt(center.z / m_cellSize) - m_cells / 2);
            m_computeShader.SetFloat(s_cellSizeId, m_cellSize);
            m_computeShader.SetFloat(s_treeRateId, m_treeRate);
            m_computeShader.SetFloat(s_rockRateId, m_rockRate);
            m_computeShader.SetInt(s_shapesId, k_shapes);
            m_computeShader.SetVector(s_groundShapeId, m_ground != null ? m_ground.Shape : new Vector4(0f, 1f, 0f, 0f));

            // 並べる範囲の端より1マス手前で消し終える。範囲の外から急に現れる木がなくなる
            float end = (m_cells / 2 - 1) * m_cellSize;
            m_computeShader.SetVector(s_fadeId, new Vector4(center.x, center.z, Mathf.Max(end - m_fadeLength, 0f), end));

            m_trees.SetCounterValue(0);
            m_rocks.SetCounterValue(0);
            m_computeShader.SetBuffer(m_placeKernel, s_treesId, m_trees);
            m_computeShader.SetBuffer(m_placeKernel, s_rocksId, m_rocks);
            m_computeShader.Dispatch(m_placeKernel, m_cells / 8, m_cells / 8, 1);
        }

        private MaterialPropertyBlock CreateProperties(GraphicsBuffer vertices, int vertexCount, GraphicsBuffer props)
        {
            MaterialPropertyBlock properties = new();
            properties.SetBuffer(s_propVerticesId, vertices);
            properties.SetBuffer(s_visiblePropsId, props);
            properties.SetInteger(s_vertexCountId, vertexCount);
            properties.SetTexture(s_leafTextureId, m_leafImage);
            return properties;
        }

        // order は注文書の何枚目を使うか。0 が幹、1 が葉、2 が岩
        private void Draw(Material material, GraphicsBuffer props, int order)
        {
            GraphicsBuffer.CopyCount(props, m_arguments, order * GraphicsBuffer.IndirectDrawArgs.size + sizeof(uint));

            RenderParams renderParams = new(material)
            {
                matProps = m_properties[order],
                worldBounds = new Bounds(m_player.position, Vector3.one * (m_cells * m_cellSize * 1.5f)),
                receiveShadows = true,
                shadowCastingMode = ShadowCastingMode.On,
            };
            Graphics.RenderPrimitivesIndirect(renderParams, MeshTopology.Triangles, m_arguments, 1, order);
        }
    }
}
