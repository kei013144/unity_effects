using System.Collections.Generic;
using UnityEngine;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 1枚の鏡、またはガラス。<see cref="Shatter"/> で割れて、破片が物理で飛び散る
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GlassPane : MonoBehaviour
    {
        #region 定数

        // MirrorTrace.hlsl の GLASS_PART、MIRROR_PART と合わせる
        private const uint k_glassPart = 61;
        private const uint k_mirrorPart = 62;

        // 破片どうしは当てない。隣と接した状態から始まるので、当てると弾け飛んでしまう
        private const int k_shardLayer = 2;

        private static readonly int s_isMirrorId = Shader.PropertyToID("_IsMirror");
        private static readonly int s_thicknessId = Shader.PropertyToID("_Thickness");
        private static readonly int s_skipDepthId = Shader.PropertyToID("_SkipDepth");
        private static readonly int s_crackedId = Shader.PropertyToID("_Cracked");

        #endregion

        #region Inspector設定

        [Tooltip("破片を映り込みに加える先")]
        [SerializeField] private StageRayTracing m_stageRayTracing;

        [Tooltip("破片の見た目（GlassShard シェーダー）")]
        [SerializeField] private Shader m_shader;

        [Tooltip("オンで鏡、オフで透明なガラス")]
        [SerializeField] private bool m_isMirror;

        [Tooltip("オンにすると、割れる前の板はピントの計算から外れ、板越しの体がぼけない")]
        [SerializeField] private bool m_isFocusThrough;

        [Tooltip("板の幅と高さ（メートル）")]
        [SerializeField] private Vector2 m_size = new(1.5f, 2.7f);

        [Tooltip("板の厚み（メートル）。厚いほど断面の緑が目立つ")]
        [SerializeField, Range(0.002f, 0.03f)] private float m_thickness = 0.008f;

        [Tooltip("破片の数。多いほど細かく割れ、描く負荷も増える")]
        [SerializeField, Range(8, 300)] private int m_pieceCount = 110;

        [Tooltip("衝撃が当たる場所。板の中心からの位置（メートル）で、近いほど細かく速い破片になる")]
        [SerializeField] private Vector2 m_impact = new(0.1f, 0.1f);

        [Tooltip("破片が飛ぶ速さ（メートル毎秒）")]
        [SerializeField, Range(0f, 10f)] private float m_burstSpeed = 3f;

        #endregion

        #region メンバ変数

        private readonly List<Rigidbody> m_shards = new();
        private readonly List<int> m_rayTracingHandles = new();
        private readonly List<Mesh> m_meshes = new();
        private Material m_intactMaterial;
        private Material m_shardMaterial;
        private GameObject m_intact;
        private System.Random m_random;
        private Vector4[] m_edges;

        #endregion

        // 割れる瞬間に重くならないように、破片は最初に全部作っておく
        private void Start()
        {
            m_random = new System.Random(transform.GetSiblingIndex() + 31);
            m_intactMaterial = CreateMaterial(0f);
            m_shardMaterial = CreateMaterial(1f);
            m_intactMaterial.SetFloat(s_skipDepthId, m_isFocusThrough ? 1f : 0f);

            m_intact = CreatePiece(PaneFracture.Split(m_size, m_impact, 1, m_random)[0], m_intactMaterial);
            m_stageRayTracing.AddPiece(m_intact.GetComponent<Renderer>(), Part);
            List<List<Vector2>> polygons = PaneFracture.Split(m_size, m_impact, m_pieceCount, m_random);
            m_edges = CreateEdges(polygons);
            foreach (List<Vector2> polygon in polygons)
            {
                GameObject piece = CreatePiece(polygon, m_shardMaterial);
                piece.SetActive(false);
                Mesh mesh = piece.GetComponent<MeshFilter>().sharedMesh;
                Physics.BakeMesh(mesh.GetEntityId(), true);
                MeshCollider shape = piece.AddComponent<MeshCollider>();
                shape.convex = true;
                shape.sharedMesh = mesh;
                shape.excludeLayers = 1 << k_shardLayer;
                Rigidbody body = piece.AddComponent<Rigidbody>();
                body.mass = 0.1f;
                body.linearDamping = 0.35f;
                body.angularDamping = 0.2f;
                body.maxAngularVelocity = 30f;
                m_shards.Add(body);
                m_rayTracingHandles.Add(m_stageRayTracing.PreparePiece(mesh, m_shardMaterial, piece.transform.localToWorldMatrix, Part));
            }
        }

        private void OnDestroy()
        {
            foreach (Mesh mesh in m_meshes)
                Destroy(mesh);

            Destroy(m_intactMaterial);
            Destroy(m_shardMaterial);
        }

        /// <summary>
        /// 割れ目の線。2つで1本、ワールド座標。火花を出す場所に使う
        /// </summary>
        public Vector4[] Edges => m_edges;

        /// <summary>
        /// 衝撃が当たる場所（ワールド座標）
        /// </summary>
        public Vector3 ImpactPosition => transform.TransformPoint(m_impact);

        private uint Part => m_isMirror ? k_mirrorPart : k_glassPart;

        /// <summary>
        /// 板を割る。破片は板の表（z の正の向き）へ多く飛び、一部は裏へ飛ぶ
        /// </summary>
        public void Shatter()
        {
            if (!m_intact.activeSelf)
                return;

            m_stageRayTracing.RemovePiece(m_intact.GetComponent<Renderer>());
            m_intact.SetActive(false);
            for (int i = 0; i < m_shards.Count; i++)
            {
                Rigidbody shard = m_shards[i];
                // 衝撃点に近い破片ほど 1、離れるほど 0 に近づく
                Vector2 fromImpact = (Vector2)shard.transform.localPosition - m_impact;
                float impactPower = Mathf.Exp(-fromImpact.magnitude * 1.3f);

                // 近い破片ほど速く飛ばす。乱数を掛けて、動きがそろわないようにする
                float forwardSpeed = Mathf.Lerp(0.15f, 1f, impactPower) * Range(0.5f, 1.2f);
                // 4枚に1枚くらいは、裏へ飛ばす
                if (Range(0f, 1f) < 0.25f)
                    forwardSpeed *= -0.45f;

                Vector2 spread = fromImpact / Mathf.Max(fromImpact.magnitude, 0.05f) * (impactPower * Range(0.2f, 0.6f));
                Vector3 velocity = transform.TransformDirection(new Vector3(spread.x, spread.y + 0.12f, forwardSpeed)) * m_burstSpeed;

                // 破片を表示して、速度を渡す。このあとは物理演算が動かす
                shard.gameObject.SetActive(true);
                shard.linearVelocity = velocity;
                shard.angularVelocity = new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f)) * (0.8f + impactPower * 5f);
                m_stageRayTracing.ShowPiece(m_rayTracingHandles[i], shard.transform);
            }
        }

        /// <summary>
        /// カメラの周りと目の前から破片をよける。破片はすぐ脇を流れていくが、主役は隠さない
        /// </summary>
        public void ClearView(Vector3 cameraPosition, Vector3 forward, float length, float radius)
        {
            if (m_intact.activeSelf)
                return;

            foreach (Rigidbody shard in m_shards)
            {
                Vector3 position = shard.transform.position;
                Vector3 nearest = cameraPosition + forward * Mathf.Clamp(Vector3.Dot(position - cameraPosition, forward), 0f, length);
                Vector3 offset = position - nearest;

                // 大きい破片ほど、中心を遠くまでよける
                float needed = radius + shard.GetComponent<Renderer>().localBounds.extents.magnitude * 0.6f;
                float distance = offset.magnitude;
                if (distance >= needed || distance < 1e-4f)
                    continue;

                Vector3 moved = nearest + offset * (needed / distance);
                moved.y = Mathf.Max(moved.y, 0.02f);
                shard.transform.position = moved;
                shard.position = moved;
            }
        }

        private Vector4[] CreateEdges(List<List<Vector2>> polygons)
        {
            List<Vector4> edges = new();
            foreach (List<Vector2> polygon in polygons)
            {
                for (int i = 0; i < polygon.Count; i++)
                {
                    edges.Add(transform.TransformPoint(polygon[i]));
                    edges.Add(transform.TransformPoint(polygon[(i + 1) % polygon.Count]));
                }
            }

            return edges.ToArray();
        }

        private float Range(float minimum, float maximum) => Mathf.Lerp(minimum, maximum, (float)m_random.NextDouble());

        private Material CreateMaterial(float cracked)
        {
            Material material = new(m_shader) { hideFlags = HideFlags.HideAndDontSave };
            material.SetFloat(s_isMirrorId, m_isMirror ? 1f : 0f);
            material.SetFloat(s_thicknessId, m_thickness);
            material.SetFloat(s_crackedId, cracked);
            return material;
        }

        private GameObject CreatePiece(List<Vector2> polygon, Material material)
        {
            GameObject piece = new("Piece") { layer = k_shardLayer };
            piece.transform.SetParent(transform, false);
            piece.transform.localPosition = PaneFracture.GetCenter(polygon);
            Mesh mesh = PaneFracture.CreateMesh(polygon, m_thickness);
            m_meshes.Add(mesh);
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            piece.AddComponent<MeshRenderer>().sharedMaterials = new[] { material, material };
            return piece;
        }
    }
}
