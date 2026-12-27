using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace UnityEffects.SandDissolve
{
    /// <summary>
    /// キャラクターや物体を砂に変え、粒に崩し、落ちた砂を山として床に残す。Play 中だけ動く
    /// </summary>
    /// <remarks>
    /// 体の一番上の物体に付ける。子も含めた Renderer をまとめて1つの体として扱う。
    /// 進み方は、普通に動く → その瞬間のポーズで止まり砂に変わる → 上から崩れる → 砂山が残る
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class SandCollapse : MonoBehaviour
    {
        #region 定数

        // シェーダー側の Grain 構造体の大きさ（バイト）
        private const int k_grainStride = 32;

        // シェーダー側の PileCell 構造体の大きさ（バイト）
        private const int k_pileStride = 16;

        // 砂山のマス目の数（1辺）。コンピュートシェーダーが 8 マスずつ処理するので 8 の倍数にする
        private const int k_gridSize = 256;

        // シェーダー側の CAP_COLUMNS x CAP_ROWS x 6頂点
        private const int k_capVertexCount = 160 * 160 * 6;
        private const int k_pileVertexCount = (k_gridSize - 1) * (k_gridSize - 1) * 6;

        // 計算の刻み。フレームレートが変わっても崩れ方が変わらないよう固定する
        private const float k_stepSeconds = 1f / 120f;
        private const int k_maxStepsPerFrame = 6;

        // 1刻みで斜面をならす回数
        private const int k_relaxIterations = 24;

        // 砂に変わる直前、動きをゆっくり止めるのにかける秒数
        private const float k_stiffenSeconds = 0.4f;

        // 床を調べるレイを飛ばす、体の底からの高さと、体の底から下へ調べる深さ（メートル）
        private const float k_groundProbeHeight = 1f;
        private const float k_groundProbeDepth = 3f;

        private static readonly int s_grainsId = Shader.PropertyToID("_Grains");
        private static readonly int s_grainsRwId = Shader.PropertyToID("_GrainsRW");
        private static readonly int s_pileId = Shader.PropertyToID("_Pile");
        private static readonly int s_pileRwId = Shader.PropertyToID("_PileRW");
        private static readonly int s_depositId = Shader.PropertyToID("_Deposit");
        private static readonly int s_cellInfoId = Shader.PropertyToID("_CellInfo");
        private static readonly int s_groundId = Shader.PropertyToID("_Ground");
        private static readonly int s_densityId = Shader.PropertyToID("_Density");
        private static readonly int s_solidVoxelsId = Shader.PropertyToID("_SolidVoxels");
        private static readonly int s_solidCountId = Shader.PropertyToID("_SolidCount");
        private static readonly int s_voxelColorsId = Shader.PropertyToID("_VoxelColors");
        private static readonly int s_depositColorId = Shader.PropertyToID("_DepositColor");
        private static readonly int s_iterationId = Shader.PropertyToID("_Iteration");
        private static readonly int s_colorKeepId = Shader.PropertyToID("_ColorKeep");
        private static readonly int s_columnBottomId = Shader.PropertyToID("_ColumnBottom");
        private static readonly int s_voxelOriginId = Shader.PropertyToID("_VoxelOrigin");
        private static readonly int s_voxelCountId = Shader.PropertyToID("_VoxelCount");
        private static readonly int s_voxelSizeId = Shader.PropertyToID("_VoxelSize");
        private static readonly int s_cutCenterId = Shader.PropertyToID("_CutCenter");
        private static readonly int s_cutApexYId = Shader.PropertyToID("_CutApexY");
        private static readonly int s_cutSlopeId = Shader.PropertyToID("_CutSlope");
        private static readonly int s_cutNoiseId = Shader.PropertyToID("_CutNoise");
        private static readonly int s_cutNoiseScaleId = Shader.PropertyToID("_CutNoiseScale");
        private static readonly int s_cutTiltId = Shader.PropertyToID("_CutTilt");
        private static readonly int s_windId = Shader.PropertyToID("_Wind");
        private static readonly int s_windSecondsId = Shader.PropertyToID("_WindSeconds");
        private static readonly int s_windReachId = Shader.PropertyToID("_WindReach");
        private static readonly int s_cutEnabledId = Shader.PropertyToID("_SandCutEnabled");
        private static readonly int s_floorYId = Shader.PropertyToID("_FloorY");
        private static readonly int s_gridOriginId = Shader.PropertyToID("_GridOrigin");
        private static readonly int s_gridCellSizeId = Shader.PropertyToID("_GridCellSize");
        private static readonly int s_gridSizeId = Shader.PropertyToID("_GridSize");
        private static readonly int s_grainRadiusId = Shader.PropertyToID("_GrainRadius");
        private static readonly int s_grainCountId = Shader.PropertyToID("_GrainCount");
        private static readonly int s_deltaTimeId = Shader.PropertyToID("_DeltaTime");
        private static readonly int s_depositHeightId = Shader.PropertyToID("_DepositHeight");
        private static readonly int s_bodyFrictionId = Shader.PropertyToID("_BodyFriction");
        private static readonly int s_pileFrictionId = Shader.PropertyToID("_PileFriction");
        private static readonly int s_startSlopeId = Shader.PropertyToID("_StartSlope");
        private static readonly int s_stopSlopeId = Shader.PropertyToID("_StopSlope");
        private static readonly int s_sandColorId = Shader.PropertyToID("_SandColor");
        private static readonly int s_sandAmountId = Shader.PropertyToID("_SandAmount");
        private static readonly int s_bodyTopId = Shader.PropertyToID("_BodyTop");
        private static readonly int s_baseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int s_baseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int s_cutoffId = Shader.PropertyToID("_Cutoff");
        private static readonly int s_alphaCutoffId = Shader.PropertyToID("_AlphaCutoff");

        #endregion

        #region Inspector設定

        [Header("学習ステップ")]
        [Tooltip("どこまでの処理を使うか。Fall は落ちるだけ、Pile は積もる、Avalanche は斜面が雪崩れるまで。変えたら Space キーで最初から")]
        [SerializeField] private SandCollapseStep m_step = SandCollapseStep.Avalanche;

        [Header("シェーダー")]
        [Tooltip("粒と砂山を計算する SandCollapse.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("粒と砂山を描く SandCollapse.shader")]
        [SerializeField] private Shader m_shader;

        [Tooltip("砂に変わっていく体を描く SandBody.shader")]
        [SerializeField] private Shader m_bodyShader;

        [Header("時間")]
        [Tooltip("砂に変わり始めるまでの秒数。この間はアニメーションが普通に動く")]
        [SerializeField, Min(0f)] private float m_delaySeconds = 2f;

        [Tooltip("足元から頭まで砂の色に変わる秒数。0 なら一瞬で砂になる")]
        [SerializeField, Min(0f)] private float m_sandifySeconds = 1.2f;

        [Tooltip("上から下まで崩れきる秒数。短いほど一気に崩れ落ちる")]
        [SerializeField, Min(0.5f)] private float m_durationSeconds = 5f;

        [Tooltip("崩れきってから最初に戻るまでの秒数。0 なら戻らず、砂山がずっと残る（Space キーでやり直せる）")]
        [SerializeField, Min(0f)] private float m_restartSeconds;

        [Header("砂の動き")]
        [Tooltip("安息角（度）。砂山がこれより急になると雪崩れる。乾いた砂は 34 くらい。上げるほどとがった山になる")]
        [SerializeField, Range(10f, 50f)] private float m_reposeAngle = 34f;

        [Tooltip("一度崩れた斜面が、安息角より何度ゆるくなるまで流れ続けるか。上げるほど、ためてからどっと崩れる")]
        [SerializeField, Range(0f, 10f)] private float m_avalancheAngle = 4f;

        [Tooltip("崩れる面の乱れの大きさ（メートル）。0 でなめらかな円すい、上げるほどでこぼこに崩れる")]
        [SerializeField, Range(0f, 0.3f)] private float m_roughness = 0.08f;

        [Header("床")]
        [Tooltip("砂が積もる床。ここで選んだレイヤーの Collider の上に積もる。無ければ、体の底の高さを床とみなす")]
        [SerializeField] private LayerMask m_groundLayers = ~0;

        [Tooltip("砂山を計算する範囲の1辺（メートル）。広げると遠くまで積もるが、山の形は粗くなる")]
        [SerializeField, Min(1f)] private float m_areaSize = 3f;

        [Tooltip("粒が届く距離（メートル）。風でこれより遠くへ飛んだ粒は消える")]
        [SerializeField, Min(1f)] private float m_reach = 8f;

        [Header("砂の見た目")]
        [Tooltip("体を区切る細かさ。上げるほど指や髪の形が残るが、砂に変わる瞬間の処理が重くなる")]
        [SerializeField, Range(32, 192)] private int m_voxelResolution = 128;

        [Tooltip("粒の数。増やすほど細かい流れになるが、GPU の負荷が増える。変えたら Play し直す")]
        [SerializeField, Range(10000, 1000000)] private int m_grainCount = 524288;

        [Tooltip("描く粒の半径（メートル）。山の体積には影響しない")]
        [SerializeField, Range(0.001f, 0.03f)] private float m_grainRadius = 0.003f;

        [Tooltip("元の色をどれだけ残すか。1 で髪や服の色のままの粒が散らばり、0 で全部が下の砂の色になる")]
        [SerializeField, Range(0f, 1f)] private float m_colorKeep = 1f;

        [Tooltip("元の色を残さないときの砂の色")]
        [SerializeField] private Color m_sandColor = new(0.76f, 0.6f, 0.38f, 1f);

        #endregion

        #region メンバ変数

        private readonly List<Renderer> m_renderers = new();
        private readonly List<Material[]> m_originalMaterials = new();
        private readonly List<Material> m_bodyMaterials = new();
        private Animator m_animator;
        private Material m_capMaterial;
        private Material m_pileMaterial;
        private Material m_grainMaterial;
        private GraphicsBuffer m_grainBuffer;
        private GraphicsBuffer m_pileBuffer;
        private GraphicsBuffer m_nextPileBuffer;
        private GraphicsBuffer m_depositBuffer;
        private GraphicsBuffer m_cellInfoBuffer;
        private GraphicsBuffer m_groundBuffer;
        private GraphicsBuffer m_densityBuffer;
        private GraphicsBuffer m_solidBuffer;
        private GraphicsBuffer m_columnBuffer;
        private GraphicsBuffer m_voxelColorBuffer;
        private GraphicsBuffer m_depositColorBuffer;
        private int m_initGrainsKernel;
        private int m_initPileKernel;
        private int m_moveGrainsKernel;
        private int m_applyDepositKernel;
        private int m_relaxPileKernel;
        private int m_bufferedGrainCount;
        private int m_solidCount;
        private int m_iteration;
        private Vector3 m_voxelOrigin;
        private Vector3 m_voxelCount;
        private float m_voxelSize;
        private float m_bodyVolume;
        private float m_bodyTopY;
        private Vector3 m_cutCenter;
        private float m_cutStartY;
        private float m_cutEndY;
        private float m_cutNoiseScale;
        private Vector2 m_activeCutTilt;
        private float m_floorY;
        private bool m_isSand;
        private float m_elapsedSeconds;
        private float m_simulatedSeconds;
        private float m_pendingSeconds;

        #endregion

        // 砂に吹く風（m/s）。0 なら無風。SandWind などが毎フレーム書き込む
        public Vector3 Wind { get; set; }

        // 崩れる面の傾き。砂に変わる瞬間の値が使われる
        public Vector2 CutTilt { get; set; }

        // 崩れ始めてからの秒数。まだ崩れていなければマイナス
        public float CollapseSeconds => m_isSand ? m_simulatedSeconds - m_sandifySeconds : -1f;

        /// <summary>
        /// 砂を片付け、元の姿で動いている状態からやり直す
        /// </summary>
        public void Restart()
        {
            RestoreBody();
            m_elapsedSeconds = 0f;
            m_simulatedSeconds = 0f;
            m_pendingSeconds = 0f;
        }

        private void OnEnable()
        {
            if (!SystemInfo.supportsComputeShaders || m_computeShader == null || m_shader == null || m_bodyShader == null)
            {
                Debug.LogWarning("SandCollapse: コンピュートシェーダーが使えないか、シェーダーが未設定なので、元の見た目のままにする", this);
                enabled = false;
                return;
            }

            m_initGrainsKernel = m_computeShader.FindKernel("InitGrains");
            m_initPileKernel = m_computeShader.FindKernel("InitPile");
            m_moveGrainsKernel = m_computeShader.FindKernel("MoveGrains");
            m_applyDepositKernel = m_computeShader.FindKernel("ApplyDeposit");
            m_relaxPileKernel = m_computeShader.FindKernel("RelaxPile");

            m_bufferedGrainCount = m_grainCount;
            m_grainBuffer = CreateBuffer(m_bufferedGrainCount, k_grainStride);
            m_pileBuffer = CreateBuffer(k_gridSize * k_gridSize, k_pileStride);
            m_nextPileBuffer = CreateBuffer(k_gridSize * k_gridSize, k_pileStride);
            m_depositColorBuffer = CreateBuffer(k_gridSize * k_gridSize, sizeof(uint));
            m_depositBuffer = CreateBuffer(k_gridSize * k_gridSize, sizeof(int));
            m_cellInfoBuffer = CreateBuffer(k_gridSize * k_gridSize, sizeof(float) * 3);
            m_groundBuffer = CreateBuffer(k_gridSize * k_gridSize, sizeof(float));

            m_capMaterial = CreateMaterial("_LAYER_CAP");
            m_pileMaterial = CreateMaterial("_LAYER_PILE");
            m_grainMaterial = CreateMaterial("_LAYER_GRAIN");

            m_animator = GetComponentInChildren<Animator>();
            Restart();
        }

        private void OnDisable()
        {
            RestoreBody();
            ReleaseBuffer(ref m_grainBuffer);
            ReleaseBuffer(ref m_pileBuffer);
            ReleaseBuffer(ref m_nextPileBuffer);
            ReleaseBuffer(ref m_depositBuffer);
            ReleaseBuffer(ref m_cellInfoBuffer);
            ReleaseBuffer(ref m_groundBuffer);
            ReleaseBuffer(ref m_depositColorBuffer);
            Destroy(m_capMaterial);
            Destroy(m_pileMaterial);
            Destroy(m_grainMaterial);
        }

        // ポーズを写し取るので、Animator と IK がこのフレームの姿勢を決め終わった LateUpdate で動かす
        private void LateUpdate()
        {
            bool isSpacePressed = Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
            bool isLoopEnd = m_restartSeconds > 0f && m_simulatedSeconds > m_sandifySeconds + m_durationSeconds + m_restartSeconds;
            if (isSpacePressed || isLoopEnd)
                Restart();

            if (!m_isSand)
            {
                m_elapsedSeconds += Time.deltaTime;
                if (m_animator != null)
                    m_animator.speed = Mathf.Clamp01((m_delaySeconds - m_elapsedSeconds) / k_stiffenSeconds);

                if (m_elapsedSeconds < m_delaySeconds)
                    return;

                TurnIntoSand();
                if (!m_isSand)
                    return;
            }

            // 処理が重いフレームでは、ためすぎた時間を捨ててゆっくり進める。追いつこうとして余計に重くなるのを防ぐ
            m_pendingSeconds = Mathf.Min(m_pendingSeconds + Time.deltaTime, k_stepSeconds * k_maxStepsPerFrame);
            while (m_pendingSeconds >= k_stepSeconds)
            {
                m_pendingSeconds -= k_stepSeconds;
                m_simulatedSeconds += k_stepSeconds;
                if (m_simulatedSeconds >= m_sandifySeconds)
                    Simulate();
            }

            Draw();
        }

        // 今のポーズで固め、体の中身を粒に置き換える準備をする
        private void TurnIntoSand()
        {
            CollectRenderers();
            if (!BuildVoxels())
            {
                Debug.LogWarning("SandCollapse: 子に表示中のメッシュが無いので、砂にできない", this);
                enabled = false;
                return;
            }

            m_isSand = true;
            m_simulatedSeconds = 0f;
            if (m_animator != null)
                m_animator.enabled = false;

            SwapMaterials();
            m_groundBuffer.SetData(ProbeGround());
            SetSimulationValues();

            m_computeShader.SetBuffer(m_initGrainsKernel, s_grainsRwId, m_grainBuffer);
            m_computeShader.SetBuffer(m_initGrainsKernel, s_solidVoxelsId, m_solidBuffer);
            DispatchGrains(m_initGrainsKernel);

            m_computeShader.SetBuffer(m_initPileKernel, s_pileRwId, m_pileBuffer);
            m_computeShader.SetBuffer(m_initPileKernel, s_depositId, m_depositBuffer);
            m_computeShader.SetBuffer(m_initPileKernel, s_cellInfoId, m_cellInfoBuffer);
            m_computeShader.SetBuffer(m_initPileKernel, s_groundId, m_groundBuffer);
            m_computeShader.SetBuffer(m_initPileKernel, s_depositColorId, m_depositColorBuffer);
            DispatchGrid(m_initPileKernel);
        }

        private void RestoreBody()
        {
            for (int i = 0; i < m_originalMaterials.Count; i++)
            {
                if (m_renderers[i] != null)
                    m_renderers[i].sharedMaterials = m_originalMaterials[i];
            }

            foreach (Material material in m_bodyMaterials)
                Destroy(material);

            m_renderers.Clear();
            m_originalMaterials.Clear();
            m_bodyMaterials.Clear();
            ReleaseBuffer(ref m_densityBuffer);
            ReleaseBuffer(ref m_solidBuffer);
            ReleaseBuffer(ref m_columnBuffer);
            ReleaseBuffer(ref m_voxelColorBuffer);

            if (m_animator != null)
            {
                m_animator.enabled = true;
                m_animator.speed = 1f;
            }

            Shader.SetGlobalFloat(s_cutEnabledId, 0f);
            m_isSand = false;
        }

        private void CollectRenderers()
        {
            foreach (Renderer candidate in GetComponentsInChildren<Renderer>())
            {
                if (candidate.enabled && candidate is SkinnedMeshRenderer or MeshRenderer)
                    m_renderers.Add(candidate);
            }
        }

        // 子のメッシュを今のポーズのまま1つにまとめ、中身を調べて GPU へ渡す
        private bool BuildVoxels()
        {
            List<Vector3> vertices = new();
            List<int> triangles = new();
            List<Vector2> uvs = new();
            List<SandBodyTexture> textures = new();
            Dictionary<Material, SandBodyTexture> textureCache = new();
            List<Vector3> meshVertices = new();
            List<Vector2> meshUvs = new();
            Mesh bakedMesh = new();

            foreach (Renderer source in m_renderers)
            {
                Mesh mesh = bakedMesh;
                if (source is SkinnedMeshRenderer skinned)
                    skinned.BakeMesh(bakedMesh, true);
                else
                    mesh = source.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;

                if (mesh == null || !mesh.isReadable)
                    continue;

                int firstVertex = vertices.Count;
                Matrix4x4 toWorld = source.transform.localToWorldMatrix;
                mesh.GetVertices(meshVertices);
                foreach (Vector3 vertex in meshVertices)
                    vertices.Add(toWorld.MultiplyPoint3x4(vertex));

                mesh.GetUVs(0, meshUvs);
                for (int i = 0; i < meshVertices.Count; i++)
                    uvs.Add(i < meshUvs.Count ? meshUvs[i] : Vector2.zero);

                Material[] materials = source.sharedMaterials;
                for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
                {
                    Material material = subMesh < materials.Length ? materials[subMesh] : null;
                    if (material == null)
                        continue;

                    if (!textureCache.TryGetValue(material, out SandBodyTexture texture))
                    {
                        texture = CreateBodyTexture(material);
                        textureCache.Add(material, texture);
                    }

                    int[] indices = mesh.GetTriangles(subMesh);
                    for (int i = 0; i < indices.Length; i++)
                    {
                        triangles.Add(firstVertex + indices[i]);
                        if (i % 3 == 0)
                            textures.Add(texture);
                    }
                }
            }

            Destroy(bakedMesh);
            if (triangles.Count == 0)
                return false;

            SandBodyVoxels voxels = new(vertices, triangles, uvs, textures, m_voxelResolution);
            m_voxelOrigin = voxels.Origin;
            m_voxelCount = voxels.Count;
            m_voxelSize = voxels.VoxelSize;
            m_solidCount = voxels.SolidIndices.Length;
            m_bodyVolume = voxels.Volume;

            m_densityBuffer = CreateBuffer(voxels.Density.Length, sizeof(float));
            m_densityBuffer.SetData(voxels.Density);
            m_solidBuffer = CreateBuffer(m_solidCount, sizeof(uint));
            m_solidBuffer.SetData(voxels.SolidIndices);
            m_columnBuffer = CreateBuffer(voxels.ColumnBottoms.Length, sizeof(float));
            m_columnBuffer.SetData(voxels.ColumnBottoms);
            m_voxelColorBuffer = CreateBuffer(voxels.Colors.Length, sizeof(uint));
            m_voxelColorBuffer.SetData(voxels.Colors);

            MeasureCut(vertices);
            return true;
        }

        // 崩れる面（山形）が、体に触れない高さから始まり、体を全部通り過ぎて終わるように高さを決める
        private void MeasureCut(List<Vector3> vertices)
        {
            Vector3 size = m_voxelCount * m_voxelSize;
            m_cutCenter = m_voxelOrigin + size * 0.5f;
            m_cutNoiseScale = 6f / Mathf.Max(size.x, size.z);
            m_bodyTopY = m_voxelOrigin.y + size.y;

            float slope = GetReposeSlope();
            m_activeCutTilt = CutTilt;
            m_cutStartY = float.MinValue;
            m_cutEndY = float.MaxValue;
            foreach (Vector3 vertex in vertices)
            {
                float distance = new Vector2(vertex.x - m_cutCenter.x, vertex.z - m_cutCenter.z).magnitude;
                float tilt = Vector2.Dot(m_activeCutTilt, new Vector2(vertex.x - m_cutCenter.x, vertex.z - m_cutCenter.z));
                m_cutStartY = Mathf.Max(m_cutStartY, vertex.y + slope * distance - tilt);
                m_cutEndY = Mathf.Min(m_cutEndY, vertex.y - Mathf.Max(0f, tilt));
            }

            float margin = m_roughness * 1.3f + m_voxelSize * 2f;
            m_cutStartY += margin;
            m_cutEndY -= margin;
        }

        // 元のマテリアルの絵と色を引き継いだ、砂に変われるマテリアルに差し替える
        private void SwapMaterials()
        {
            Dictionary<Material, Material> replacements = new();
            foreach (Renderer target in m_renderers)
            {
                Material[] originals = target.sharedMaterials;
                Material[] swapped = new Material[originals.Length];
                for (int i = 0; i < originals.Length; i++)
                {
                    Material original = originals[i];
                    if (original == null)
                        continue;

                    if (!replacements.TryGetValue(original, out swapped[i]))
                    {
                        swapped[i] = CreateBodyMaterial(original);
                        replacements.Add(original, swapped[i]);
                    }
                }

                m_originalMaterials.Add(originals);
                target.sharedMaterials = swapped;
            }
        }

        private static SandBodyTexture CreateBodyTexture(Material material)
        {
            bool hasMap = material.HasProperty(s_baseMapId);
            Texture texture = hasMap ? material.GetTexture(s_baseMapId) : null;
            Vector2 scale = hasMap ? material.GetTextureScale(s_baseMapId) : Vector2.one;
            Vector2 offset = hasMap ? material.GetTextureOffset(s_baseMapId) : Vector2.zero;
            Color tint = material.HasProperty(s_baseColorId) ? material.GetColor(s_baseColorId) : Color.white;
            return new SandBodyTexture(texture, scale, offset, tint, GetAlphaCutoff(material));
        }

        private static float GetAlphaCutoff(Material material) => material.IsKeywordEnabled("_ALPHATEST_ON") ? material.GetFloat(s_cutoffId) : 0f;

        private Material CreateBodyMaterial(Material original)
        {
            Material material = new(m_bodyShader) { hideFlags = HideFlags.HideAndDontSave };
            if (original.HasProperty(s_baseMapId) && original.GetTexture(s_baseMapId) != null)
            {
                material.SetTexture(s_baseMapId, original.GetTexture(s_baseMapId));
                material.SetTextureScale(s_baseMapId, original.GetTextureScale(s_baseMapId));
                material.SetTextureOffset(s_baseMapId, original.GetTextureOffset(s_baseMapId));
            }

            if (original.HasProperty(s_baseColorId))
                material.SetColor(s_baseColorId, original.GetColor(s_baseColorId));

            material.SetFloat(s_alphaCutoffId, GetAlphaCutoff(original));
            m_bodyMaterials.Add(material);
            return material;
        }

        // 砂山のマスごとに真下へレイを飛ばし、段差を含めた地面の高さを調べる。一番低い所を床の高さ（m_floorY）にする
        private float[] ProbeGround()
        {
            float[] heights = new float[k_gridSize * k_gridSize];
            float bodyBottomY = m_voxelOrigin.y + m_voxelSize * 2f;
            float lowestY = float.MaxValue;
            Vector2 origin = GetGridOrigin();
            float cellSize = m_areaSize / k_gridSize;
            for (int y = 0; y < k_gridSize; y++)
            {
                for (int x = 0; x < k_gridSize; x++)
                {
                    Vector3 from = new(origin.x + (x + 0.5f) * cellSize, bodyBottomY + k_groundProbeHeight, origin.y + (y + 0.5f) * cellSize);
                    bool isHit = Physics.Raycast(from, Vector3.down, out RaycastHit hit, k_groundProbeHeight + k_groundProbeDepth, m_groundLayers, QueryTriggerInteraction.Ignore);

                    // 体に付いた Collider は床ではない
                    bool isGround = isHit && !hit.transform.IsChildOf(transform);
                    heights[y * k_gridSize + x] = isGround ? hit.point.y : float.NaN;
                    if (isGround)
                        lowestY = Mathf.Min(lowestY, hit.point.y);
                }
            }

            m_floorY = lowestY < float.MaxValue ? lowestY : bodyBottomY;
            for (int i = 0; i < heights.Length; i++)
                heights[i] = float.IsNaN(heights[i]) ? 0f : heights[i] - m_floorY;

            return heights;
        }

        // 1刻み分：粒を動かす → 止まった粒の体積を山に足す → 急な斜面をならす
        private void Simulate()
        {
            SetSimulationValues();

            m_computeShader.SetBuffer(m_moveGrainsKernel, s_grainsRwId, m_grainBuffer);
            m_computeShader.SetBuffer(m_moveGrainsKernel, s_pileId, m_pileBuffer);
            m_computeShader.SetBuffer(m_moveGrainsKernel, s_depositId, m_depositBuffer);
            m_computeShader.SetBuffer(m_moveGrainsKernel, s_densityId, m_densityBuffer);
            m_computeShader.SetBuffer(m_moveGrainsKernel, s_depositColorId, m_depositColorBuffer);
            m_computeShader.SetBuffer(m_moveGrainsKernel, s_voxelColorsId, m_voxelColorBuffer);
            m_computeShader.SetBuffer(m_moveGrainsKernel, s_solidVoxelsId, m_solidBuffer);
            DispatchGrains(m_moveGrainsKernel);

            m_computeShader.SetBuffer(m_applyDepositKernel, s_pileRwId, m_pileBuffer);
            m_computeShader.SetBuffer(m_applyDepositKernel, s_depositId, m_depositBuffer);
            m_computeShader.SetBuffer(m_applyDepositKernel, s_depositColorId, m_depositColorBuffer);
            m_computeShader.SetBuffer(m_applyDepositKernel, s_cellInfoId, m_cellInfoBuffer);
            m_computeShader.SetBuffer(m_applyDepositKernel, s_columnBottomId, m_columnBuffer);
            DispatchGrid(m_applyDepositKernel);

            if (m_step < SandCollapseStep.Avalanche)
                return;

            m_computeShader.SetBuffer(m_relaxPileKernel, s_cellInfoId, m_cellInfoBuffer);
            for (int i = 0; i < k_relaxIterations; i++)
            {
                // 読む側と書く側を分ける。同じバッファーだと、隣のマスが更新前か更新後かで結果が変わってしまう
                m_computeShader.SetInt(s_iterationId, ++m_iteration);
                m_computeShader.SetBuffer(m_relaxPileKernel, s_pileId, m_pileBuffer);
                m_computeShader.SetBuffer(m_relaxPileKernel, s_pileRwId, m_nextPileBuffer);
                DispatchGrid(m_relaxPileKernel);
                (m_pileBuffer, m_nextPileBuffer) = (m_nextPileBuffer, m_pileBuffer);
            }
        }

        private void SetSimulationValues()
        {
            float cellSize = m_areaSize / k_gridSize;
            float grainVolume = m_bodyVolume / m_bufferedGrainCount;
            float stopSlope = Mathf.Tan(Mathf.Max(1f, m_reposeAngle - m_avalancheAngle) * Mathf.Deg2Rad);
            float cutSlope = GetReposeSlope();

            m_computeShader.SetVector(s_voxelOriginId, m_voxelOrigin);
            m_computeShader.SetVector(s_voxelCountId, m_voxelCount);
            m_computeShader.SetFloat(s_voxelSizeId, m_voxelSize);
            m_computeShader.SetInt(s_solidCountId, m_solidCount);
            m_computeShader.SetVector(s_cutCenterId, m_cutCenter);
            m_computeShader.SetFloat(s_cutApexYId, GetCutApexY());
            m_computeShader.SetFloat(s_cutSlopeId, cutSlope);
            m_computeShader.SetFloat(s_cutNoiseId, m_roughness);
            m_computeShader.SetFloat(s_cutNoiseScaleId, m_cutNoiseScale);
            m_computeShader.SetVector(s_cutTiltId, m_activeCutTilt);
            m_computeShader.SetVector(s_windId, Wind);
            m_computeShader.SetFloat(s_windSecondsId, m_simulatedSeconds);
            m_computeShader.SetFloat(s_windReachId, m_reach);
            m_computeShader.SetFloat(s_floorYId, m_floorY);
            m_computeShader.SetVector(s_gridOriginId, GetGridOrigin());
            m_computeShader.SetFloat(s_gridCellSizeId, cellSize);
            m_computeShader.SetInt(s_gridSizeId, k_gridSize);
            m_computeShader.SetFloat(s_grainRadiusId, m_grainRadius);
            m_computeShader.SetInt(s_grainCountId, m_bufferedGrainCount);
            m_computeShader.SetFloat(s_deltaTimeId, k_stepSeconds);

            // 粒1つの体積をマスの面積で割ると、足す高さになる。落ちるだけのステップでは足さない
            m_computeShader.SetFloat(s_depositHeightId, m_step >= SandCollapseStep.Pile ? grainVolume / (cellSize * cellSize) : 0f);

            // 体の上では必ずすべり落ちるよう、斜面の傾きより摩擦を小さくする
            m_computeShader.SetFloat(s_bodyFrictionId, cutSlope * 0.5f);
            m_computeShader.SetFloat(s_pileFrictionId, stopSlope);
            m_computeShader.SetFloat(s_startSlopeId, cutSlope);
            m_computeShader.SetFloat(s_stopSlopeId, stopSlope);
        }

        private float GetReposeSlope() => Mathf.Tan(m_reposeAngle * Mathf.Deg2Rad);

        private float GetCutApexY() => Mathf.Lerp(m_cutStartY, m_cutEndY, (m_simulatedSeconds - m_sandifySeconds) / m_durationSeconds);

        private Vector2 GetGridOrigin() => new(m_cutCenter.x - m_areaSize * 0.5f, m_cutCenter.z - m_areaSize * 0.5f);

        private void Draw()
        {
            ShareCut();
            float sandAmount = m_sandifySeconds > 0f ? Mathf.Clamp01(m_simulatedSeconds / m_sandifySeconds) : 1f;
            foreach (Material material in m_bodyMaterials)
            {
                SetSharedValues(material);
                material.SetFloat(s_sandAmountId, sandAmount);
                material.SetFloat(s_bodyTopId, m_bodyTopY);
            }

            if (m_simulatedSeconds < m_sandifySeconds)
                return;

            // 頂点の位置はシェーダーが決めるので、Unity には砂が届く範囲を箱で教える
            Bounds bounds = new(new Vector3(m_cutCenter.x, m_floorY, m_cutCenter.z), Vector3.one * (m_reach * 2f));
            bounds.Encapsulate(new Vector3(m_cutCenter.x, m_bodyTopY, m_cutCenter.z));

            DrawLayer(m_capMaterial, bounds, k_capVertexCount);
            DrawLayer(m_pileMaterial, bounds, k_pileVertexCount);
            DrawLayer(m_grainMaterial, bounds, m_bufferedGrainCount * 6);
        }

        // 床や壁のシェーダーが、崩れて無くなった部分を影や映り込みから除けるように、崩れる面を全シェーダーへ知らせる
        private void ShareCut()
        {
            Shader.SetGlobalFloat(s_cutEnabledId, 1f);
            Shader.SetGlobalVector(s_cutCenterId, m_cutCenter);
            Shader.SetGlobalFloat(s_cutApexYId, GetCutApexY());
            Shader.SetGlobalFloat(s_cutSlopeId, GetReposeSlope());
            Shader.SetGlobalFloat(s_cutNoiseId, m_roughness);
            Shader.SetGlobalFloat(s_cutNoiseScaleId, m_cutNoiseScale);
            Shader.SetGlobalVector(s_cutTiltId, m_activeCutTilt);
        }

        private void SetSharedValues(Material material)
        {
            material.SetVector(s_cutCenterId, m_cutCenter);
            material.SetFloat(s_cutApexYId, GetCutApexY());
            material.SetFloat(s_cutSlopeId, GetReposeSlope());
            material.SetFloat(s_cutNoiseId, m_roughness);
            material.SetFloat(s_cutNoiseScaleId, m_cutNoiseScale);
            material.SetVector(s_cutTiltId, m_activeCutTilt);
            material.SetFloat(s_floorYId, m_floorY);
            material.SetColor(s_sandColorId, m_sandColor);
            material.SetFloat(s_colorKeepId, m_colorKeep);
        }

        private void DrawLayer(Material material, Bounds bounds, int vertexCount)
        {
            SetSharedValues(material);
            material.SetBuffer(s_grainsId, m_grainBuffer);
            material.SetBuffer(s_pileId, m_pileBuffer);
            material.SetBuffer(s_densityId, m_densityBuffer);
            material.SetBuffer(s_voxelColorsId, m_voxelColorBuffer);
            material.SetBuffer(s_solidVoxelsId, m_solidBuffer);
            material.SetInteger(s_solidCountId, m_solidCount);
            material.SetVector(s_voxelOriginId, m_voxelOrigin);
            material.SetVector(s_voxelCountId, m_voxelCount);
            material.SetFloat(s_voxelSizeId, m_voxelSize);
            material.SetVector(s_gridOriginId, GetGridOrigin());
            material.SetFloat(s_gridCellSizeId, m_areaSize / k_gridSize);
            material.SetInteger(s_gridSizeId, k_gridSize);
            material.SetFloat(s_grainRadiusId, m_grainRadius);

            RenderParams parameters = new(material)
            {
                worldBounds = bounds,
                layer = gameObject.layer,
                shadowCastingMode = ShadowCastingMode.On,
                receiveShadows = true,
                lightProbeUsage = LightProbeUsage.BlendProbes,
            };
            Graphics.RenderPrimitives(parameters, MeshTopology.Triangles, vertexCount);
        }

        private void DispatchGrains(int kernel) => m_computeShader.Dispatch(kernel, (m_bufferedGrainCount + 63) / 64, 1, 1);

        private void DispatchGrid(int kernel) => m_computeShader.Dispatch(kernel, k_gridSize / 8, k_gridSize / 8, 1);

        private static GraphicsBuffer CreateBuffer(int count, int stride) => new(GraphicsBuffer.Target.Structured, count, stride);

        private static void ReleaseBuffer(ref GraphicsBuffer buffer)
        {
            buffer?.Release();
            buffer = null;
        }

        private Material CreateMaterial(string layerKeyword)
        {
            Material material = new(m_shader) { hideFlags = HideFlags.HideAndDontSave };

            // 何も有効にしないと先頭の _LAYER_CAP が選ばれるので、必ず1つ有効にする
            material.EnableKeyword(layerKeyword);
            return material;
        }
    }
}
