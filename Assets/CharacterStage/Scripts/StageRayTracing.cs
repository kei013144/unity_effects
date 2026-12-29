using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 床のシェーダーがレイを飛ばせるように、キャラクターの形をレイトレーシング用の構造にして毎フレーム渡す
    /// </summary>
    /// <remarks>レイトレーシングに対応していない GPU では、体の映り込みとレーザーの影が無くなるだけで、ほかは同じ絵になる</remarks>
    [DisallowMultipleComponent]
    public sealed class StageRayTracing : MonoBehaviour
    {
        #region 定数

        // StageRayTracing.hlsl の MAX_BODY_PARTS、DEBRIS_PART と合わせる
        private const int k_maxBodyParts = 64;
        private const int k_debrisPart = 63;

        // レイと重なるビットが1つも無い物は、当たり判定から外れる
        private const uint k_visibleMask = 0xFF;
        private const uint k_hiddenMask = 0;

        private static readonly int s_startId = Shader.PropertyToID("_LaserStart");
        private static readonly int s_endId = Shader.PropertyToID("_LaserEnd");
        private static readonly int s_colorId = Shader.PropertyToID("_LaserColor");
        private static readonly int s_enabledId = Shader.PropertyToID("_LaserEnabled");
        private static readonly int s_bodyColorsId = Shader.PropertyToID("_BodyColors");
        private static readonly int s_accelStructId = Shader.PropertyToID("_StageAccelStruct");
        private static readonly int s_baseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int s_baseColorId = Shader.PropertyToID("_BaseColor");

        #endregion

        #region Inspector設定

        [Tooltip("床に映り、レーザーを遮るキャラクター")]
        [SerializeField] private GameObject m_body;

        [Tooltip("オンで影と映り込みをレイトレーシングで計算。オフにすると、レイトレーシングが無いときの絵と見比べられる")]
        [SerializeField] private bool m_useRayTracing = true;

        #endregion

        #region メンバ変数

        private RayTracingAccelerationStructure m_accelStruct;
        private GlobalKeyword m_rayTracedKeyword;
        private readonly List<Renderer> m_debris = new();
        private readonly List<(int Handle, Transform Transform)> m_shownPieces = new();
        private readonly List<Renderer> m_bodyParts = new();
        private readonly Vector4[] m_bodyColors = new Vector4[k_maxBodyParts];

        #endregion

        /// <summary>
        /// 体の形。レイトレーシングが使えないときは null
        /// </summary>
        public RayTracingAccelerationStructure AccelerationStructure => m_useRayTracing ? m_accelStruct : null;

        /// <summary>
        /// 登録した体の部位。並び順が、レイの当たり判定で返る番号になる
        /// </summary>
        public IReadOnlyList<Renderer> BodyParts => m_bodyParts;

        private void OnEnable()
        {
            m_rayTracedKeyword = GlobalKeyword.Create("_STAGE_RAY_TRACED");
            if (SystemInfo.supportsInlineRayTracing && m_body != null)
                RegisterBody();
        }

        private void OnDisable()
        {
            ClearLaser();
            Shader.SetKeyword(m_rayTracedKeyword, false);
            m_debris.Clear();
            m_shownPieces.Clear();
            m_bodyParts.Clear();
            m_accelStruct?.Dispose();
            m_accelStruct = null;
        }

        /// <summary>
        /// start から end へ伸びるレーザーで、床と壁を照らす。影はレイトレーシングで落ちる
        /// </summary>
        public static void SetLaser(Vector3 start, Vector3 end, Color linearColor, float radius)
        {
            Shader.SetGlobalVector(s_startId, start);
            Shader.SetGlobalVector(s_endId, end);
            Shader.SetGlobalVector(s_colorId, new Vector4(linearColor.r, linearColor.g, linearColor.b, radius));
            Shader.SetGlobalFloat(s_enabledId, 1f);
        }

        public static void ClearLaser() => Shader.SetGlobalFloat(s_enabledId, 0f);

        /// <summary>
        /// 体から分かれた破片を、影と映り込みに加える
        /// </summary>
        public void AddDebris(Renderer piece, Color color)
        {
            if (m_accelStruct == null)
                return;

            AddPiece(piece, k_debrisPart);
            m_bodyColors[k_debrisPart] = color.linear;
            Shader.SetGlobalVectorArray(s_bodyColorsId, m_bodyColors);
        }

        /// <summary>
        /// 動く物を、番号を付けて加える。レイを飛ばす側は、当たった物の番号で種類を見分ける
        /// </summary>
        public void AddPiece(Renderer piece, uint partNumber)
        {
            if (m_accelStruct == null)
                return;

            piece.rayTracingMode = RayTracingMode.DynamicTransform;

            // 2つ目からのサブメッシュは、板の裏や側面。レイは表の面だけに当てれば足りる
            var flags = new RayTracingSubMeshFlags[piece.sharedMaterials.Length];
            flags[0] = RayTracingSubMeshFlags.Enabled;
            m_accelStruct.AddInstance(piece, flags, false, false, 0xFF, partNumber);
            m_debris.Add(piece);
        }

        /// <summary>
        /// あとで見せる物を、レイに当たらない状態で先に加えておく。返した番号を <see cref="ShowPiece"/> に渡すと見える
        /// </summary>
        /// <remarks>
        /// 初めて加えた形は、レイを当てるための構造を作るのに時間がかかる。割れた瞬間にまとめて加えると映像が止まる。
        /// Renderer で加えると、非表示の間は構造が作られないので、メッシュで加える
        /// </remarks>
        public int PreparePiece(Mesh mesh, Material material, Matrix4x4 matrix, uint partNumber)
        {
            if (m_accelStruct == null)
                return -1;

            // 1つ目のサブメッシュ（板の表）だけにレイを当てる
            var config = new RayTracingMeshInstanceConfig(mesh, 0, material)
            {
                subMeshFlags = RayTracingSubMeshFlags.Enabled,
                enableTriangleCulling = false,
                dynamicGeometry = false,
                mask = k_hiddenMask,
            };
            return m_accelStruct.AddInstance(config, matrix, null, partNumber);
        }

        /// <summary>
        /// <see cref="PreparePiece"/> で加えておいた物をレイに当たるようにし、piece の動きに合わせる
        /// </summary>
        public void ShowPiece(int pieceId, Transform piece)
        {
            if (m_accelStruct == null || pieceId < 0)
                return;

            // 登録しておいた破片に、レイが当たるようにする
            m_accelStruct.UpdateInstanceMask(pieceId, k_visibleMask);
            m_shownPieces.Add((pieceId, piece));
        }

        public void RemovePiece(Renderer piece)
        {
            if (m_debris.Remove(piece))
                m_accelStruct?.RemoveInstance(piece);
        }

        /// <summary>
        /// 加えた破片を全部外す。破片を消す前に呼ぶ
        /// </summary>
        public void ClearDebris()
        {
            foreach (Renderer piece in m_debris)
            {
                if (piece != null)
                    m_accelStruct?.RemoveInstance(piece);
            }

            m_debris.Clear();
        }

        // IK が姿勢を決め終わったあとに渡す
        private void LateUpdate()
        {
            bool isRayTraced = m_useRayTracing && m_accelStruct != null;
            Shader.SetKeyword(m_rayTracedKeyword, isRayTraced);
            if (!isRayTraced)
                return;

            // 骨で動く部位も、基準の骨が回ると位置と向きが変わる。渡さないと、映り込みだけ別の姿勢になる
            foreach (Renderer part in m_bodyParts)
                m_accelStruct.UpdateInstanceTransform(part);

            foreach (Renderer piece in m_debris)
                m_accelStruct.UpdateInstanceTransform(piece);

            // 飛んでいる破片の、今の位置と向きを渡す。pieceId は登録したときに受け取った番号
            foreach ((int pieceId, Transform piece) in m_shownPieces)
                m_accelStruct.UpdateInstanceTransform(pieceId, piece.localToWorldMatrix);

            // 骨で動く体は形が毎フレーム変わるので、レイを当てるための構造も作り直す
            m_accelStruct.Build();
            Shader.SetGlobalRayTracingAccelerationStructure(s_accelStructId, m_accelStruct);
        }

        // 体の部位を1つずつ登録し、番号と平均の色を結び付ける
        private void RegisterBody()
        {
            var settings = new RayTracingAccelerationStructure.Settings
            {
                managementMode = RayTracingAccelerationStructure.ManagementMode.Manual,
                rayTracingModeMask = RayTracingAccelerationStructure.RayTracingModeMask.Everything,
                layerMask = ~0,
            };
            m_accelStruct = new RayTracingAccelerationStructure(settings);

            uint partIndex = 0;
            foreach (Renderer part in m_body.GetComponentsInChildren<Renderer>())
            {
                if (!part.enabled || part is not (SkinnedMeshRenderer or MeshRenderer) || partIndex >= k_debrisPart)
                    continue;

                part.rayTracingMode = part is SkinnedMeshRenderer ? RayTracingMode.DynamicGeometry : RayTracingMode.DynamicTransform;
                var flags = new RayTracingSubMeshFlags[part.sharedMaterials.Length];
                System.Array.Fill(flags, RayTracingSubMeshFlags.Enabled);
                m_accelStruct.AddInstance(part, flags, false, false, 0xFF, partIndex);
                m_bodyColors[partIndex] = GetAverageColor(part.sharedMaterial);
                m_bodyParts.Add(part);
                partIndex++;
            }

            Shader.SetGlobalVectorArray(s_bodyColorsId, m_bodyColors);
        }

        // テクスチャを半分ずつ縮め、最後の1画素を平均の色とする
        private static Color GetAverageColor(Material material)
        {
            if (material == null)
                return Color.gray;

            Color baseColor = material.HasColor(s_baseColorId) ? material.GetColor(s_baseColorId).linear : Color.white;
            Texture texture = material.HasTexture(s_baseMapId) ? material.GetTexture(s_baseMapId) : null;
            if (texture == null)
                return baseColor;

            var steps = new List<RenderTexture>();
            Texture source = texture;
            for (int size = 512; size >= 1; size /= 2)
            {
                RenderTexture step = RenderTexture.GetTemporary(size, size, 0, GraphicsFormat.R16G16B16A16_SFloat);
                Graphics.Blit(source, step);
                steps.Add(step);
                source = step;
            }

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = steps[^1];
            var pixel = new Texture2D(1, 1, GraphicsFormat.R16G16B16A16_SFloat, TextureCreationFlags.None);
            pixel.ReadPixels(new Rect(0f, 0f, 1f, 1f), 0, 0);
            Color average = pixel.GetPixel(0, 0);
            RenderTexture.active = previous;

            Destroy(pixel);
            foreach (RenderTexture step in steps)
                RenderTexture.ReleaseTemporary(step);

            return average * baseColor;
        }
    }
}
