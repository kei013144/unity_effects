using UnityEngine;

namespace UnityEffects.Grassland
{
    /// <summary>
    /// カメラの周りに草を生やし、風になびかせる。草の位置はマスの番号から決まるので、戻ってくれば同じ草がある
    /// </summary>
    /// <remarks>配置と、写らない草の除外は GPU だけで行う。何本残ったかも CPU には読み戻さない</remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public sealed class GrassField : MonoBehaviour
    {
        #region 定数

        // Grassland.hlsl の GrassBlade の大きさ（バイト）
        private const int k_bladeStride = 48;

        // 距離の段階。1つ上がるごとに、マスの大きさと半径が2倍になる
        private const int k_levelCount = 6;
        private const float k_cellSize = 0.05f;
        private const float k_firstRadius = 12f;

        // 1段階で調べるマスの数。直径 24m / 5cm の 480 に、端の余裕を足して 8 の倍数にする
        private const int k_cellsPerSide = 488;

        // この段階までは曲がりのなめらかな草で描く
        private const int k_nearLevelCount = 2;
        private const int k_nearSegments = 6;
        private const int k_farSegments = 3;
        private const int k_maxBlades = 700000;

        private static readonly int s_bladesId = Shader.PropertyToID("_Blades");
        private static readonly int s_visibleBladesId = Shader.PropertyToID("_VisibleBlades");
        private static readonly int s_segmentsId = Shader.PropertyToID("_Segments");
        private static readonly int s_faceCameraId = Shader.PropertyToID("_FaceCamera");
        private static readonly int s_levelId = Shader.PropertyToID("_Level");
        private static readonly int s_firstCellId = Shader.PropertyToID("_FirstCell");
        private static readonly int s_cellSizeId = Shader.PropertyToID("_CellSize");
        private static readonly int s_innerRadiusId = Shader.PropertyToID("_InnerRadius");
        private static readonly int s_outerRadiusId = Shader.PropertyToID("_OuterRadius");
        private static readonly int s_cameraId = Shader.PropertyToID("_GrassCamera");
        private static readonly int s_frustumPlanesId = Shader.PropertyToID("_FrustumPlanes");
        private static readonly int s_bladeHeightId = Shader.PropertyToID("_BladeHeight");
        private static readonly int s_bladeWidthId = Shader.PropertyToID("_BladeWidth");
        private static readonly int s_avoidId = Shader.PropertyToID("_Avoid");
        private static readonly int s_windId = Shader.PropertyToID("_GrassWind");
        private static readonly int s_secondsId = Shader.PropertyToID("_GrassSeconds");

        #endregion

        #region Inspector設定

        [Header("参照（必須）")]
        [Tooltip("草を配置する GrassField.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("草を描く GrassBlade.shader")]
        [SerializeField] private Shader m_shader;

        [Tooltip("草が生える丘")]
        [SerializeField] private HillShape m_hills;

        [Tooltip("草を見るカメラ。撮影中は無効になり Camera.main では見つからないので、ここで指定する")]
        [SerializeField] private Camera m_camera;

        [Tooltip("草が避ける相手。空なら避けない")]
        [SerializeField] private Transform m_character;

        [Header("草")]
        [Tooltip("草の高さの目安（m）。大きいほど深い草むらになる")]
        [SerializeField, Range(0.1f, 1.5f)] private float m_height = 0.5f;

        [Tooltip("草の幅（m）。大きいほど地面が隠れ、太い葉に見える")]
        [SerializeField, Range(0.002f, 0.03f)] private float m_width = 0.009f;

        [Tooltip("キャラクターの足元で草が倒れる半径（m）")]
        [SerializeField, Range(0f, 2f)] private float m_avoidRadius = 0.5f;

        [Header("風")]
        [Tooltip("風が吹いていく向き（度）。0 で奥（+Z）、90 で右（+X）")]
        [SerializeField, Range(0f, 360f)] private float m_windAngle = 72f;

        [Tooltip("突風の帯が進む速さ（m/s）")]
        [SerializeField, Range(0f, 30f)] private float m_windSpeed = 8f;

        [Tooltip("風の強さ。大きいほど草が深く倒れる。0 で無風")]
        [SerializeField, Range(0f, 2f)] private float m_windStrength = 0.85f;

        #endregion

        #region メンバ変数

        private readonly Plane[] m_planes = new Plane[6];
        private readonly Vector4[] m_planeVectors = new Vector4[6];
        private GraphicsBuffer m_nearBlades;
        private GraphicsBuffer m_farBlades;
        private GraphicsBuffer m_nearArguments;
        private GraphicsBuffer m_farArguments;
        private Material m_nearMaterial;
        private Material m_farMaterial;
        private float m_seconds;
        private int m_kernel;

        #endregion

        /// <summary>
        /// 草が生える一番遠い距離（m）
        /// </summary>
        public static float Reach => k_firstRadius * (1 << (k_levelCount - 1));

        /// <summary>
        /// その場所の風。向きと強さは、草を倒している風と同じ
        /// </summary>
        public Vector3 GetWind(Vector3 position)
        {
            float angle = m_windAngle * Mathf.Deg2Rad;
            Vector2 direction = new(Mathf.Sin(angle), Mathf.Cos(angle));
            float gust = WindGust.GetStrength(new Vector2(position.x, position.z), direction, m_seconds * m_windSpeed);
            return new Vector3(direction.x, 0f, direction.y) * (m_windStrength * (0.16f + 0.85f * gust));
        }

        private void OnEnable()
        {
            m_kernel = m_computeShader.FindKernel("PlaceBlades");
            m_seconds = 0f;
            m_nearBlades = new GraphicsBuffer(GraphicsBuffer.Target.Append, k_maxBlades, k_bladeStride);
            m_farBlades = new GraphicsBuffer(GraphicsBuffer.Target.Append, k_maxBlades, k_bladeStride);
            m_nearArguments = CreateArguments(k_nearSegments);
            m_farArguments = CreateArguments(k_farSegments);
            m_nearMaterial = CreateMaterial(m_nearBlades, k_nearSegments, 0.45f);
            m_farMaterial = CreateMaterial(m_farBlades, k_farSegments, 1f);
        }

        private void OnDisable()
        {
            m_nearBlades?.Dispose();
            m_farBlades?.Dispose();
            m_nearArguments?.Dispose();
            m_farArguments?.Dispose();
            Destroy(m_nearMaterial);
            Destroy(m_farMaterial);
        }

        private void Update()
        {
            m_seconds += Time.deltaTime;
            float angle = m_windAngle * Mathf.Deg2Rad;
            Shader.SetGlobalVector(s_windId, new Vector4(Mathf.Sin(angle), Mathf.Cos(angle), m_windSpeed, m_windStrength));
            Shader.SetGlobalFloat(s_secondsId, m_seconds);
        }

        // カメラは Update で動く。動き終わった位置で配置を決める
        private void LateUpdate()
        {
            PlaceBlades(m_camera);
            Bounds bounds = new(m_camera.transform.position, Vector3.one * (Reach * 2f + 100f));
            Draw(m_nearMaterial, m_nearArguments, bounds);
            Draw(m_farMaterial, m_farArguments, bounds);
        }

        private void PlaceBlades(Camera view)
        {
            Vector3 center = view.transform.position;
            GeometryUtility.CalculateFrustumPlanes(view, m_planes);
            for (int i = 0; i < m_planes.Length; i++)
            {
                Vector3 normal = m_planes[i].normal;
                m_planeVectors[i] = new Vector4(normal.x, normal.y, normal.z, m_planes[i].distance);
            }

            m_hills.Bind(m_computeShader);
            m_computeShader.SetVector(s_cameraId, center);
            m_computeShader.SetVectorArray(s_frustumPlanesId, m_planeVectors);
            m_computeShader.SetFloat(s_cellSizeId, k_cellSize);
            m_computeShader.SetFloat(s_bladeHeightId, m_height);
            m_computeShader.SetFloat(s_bladeWidthId, m_width);
            Vector4 avoid = m_character != null ? m_character.position : Vector3.zero;
            avoid.w = m_character != null ? Mathf.Max(m_avoidRadius, 1e-3f) : 1e-3f;
            m_computeShader.SetVector(s_avoidId, avoid);

            m_nearBlades.SetCounterValue(0);
            m_farBlades.SetCounterValue(0);
            for (int level = 0; level < k_levelCount; level++)
            {
                float cellSize = k_cellSize * (1 << level);
                float radius = k_firstRadius * (1 << level);
                m_computeShader.SetInt(s_levelId, level);
                m_computeShader.SetInts(s_firstCellId, Mathf.FloorToInt(center.x / cellSize) - k_cellsPerSide / 2, Mathf.FloorToInt(center.z / cellSize) - k_cellsPerSide / 2);
                m_computeShader.SetFloat(s_innerRadiusId, level == 0 ? 0f : radius * 0.5f);
                m_computeShader.SetFloat(s_outerRadiusId, radius);
                m_computeShader.SetBuffer(m_kernel, s_bladesId, level < k_nearLevelCount ? m_nearBlades : m_farBlades);
                m_computeShader.Dispatch(m_kernel, k_cellsPerSide / 8, k_cellsPerSide / 8, 1);
            }

            // 積まれた本数を、描画命令の「何本描くか」（先頭から4バイト目）に写す
            GraphicsBuffer.CopyCount(m_nearBlades, m_nearArguments, sizeof(uint));
            GraphicsBuffer.CopyCount(m_farBlades, m_farArguments, sizeof(uint));
        }

        private static void Draw(Material material, GraphicsBuffer arguments, Bounds bounds)
        {
            RenderParams renderParams = new(material) { worldBounds = bounds, receiveShadows = true };
            Graphics.RenderPrimitivesIndirect(renderParams, MeshTopology.Triangles, arguments);
        }

        private static GraphicsBuffer CreateArguments(int segments)
        {
            GraphicsBuffer buffer = new(GraphicsBuffer.Target.IndirectArguments, 1, GraphicsBuffer.IndirectDrawArgs.size);
            buffer.SetData(new[] { new GraphicsBuffer.IndirectDrawArgs { vertexCountPerInstance = (uint)segments * 6 } });
            return buffer;
        }

        private Material CreateMaterial(GraphicsBuffer blades, int segments, float faceCamera)
        {
            Material material = new(m_shader) { hideFlags = HideFlags.HideAndDontSave };
            material.SetBuffer(s_visibleBladesId, blades);
            material.SetInteger(s_segmentsId, segments);
            material.SetFloat(s_faceCameraId, faceCamera);
            return material;
        }
    }
}
