using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 足元から凍り、固まった体が割れて、破片が物理演算で床に散らばる
    /// </summary>
    /// <remarks>体の表面に置いた点の、どれに一番近いかで三角形を分ける（ボロノイ分割）。1つの組が1つの破片になる</remarks>
    [DisallowMultipleComponent]
    public sealed class FreezeShatter : MonoBehaviour
    {
        #region 定数

        private static readonly int s_iceFrontYId = Shader.PropertyToID("_IceFrontY");

        // 氷の先端はノイズで上下するので、体の上下に余白を取る
        private const float k_frontMargin = 0.25f;

        #endregion

        #region Inspector設定

        [Header("参照（必須）")]
        [Tooltip("凍った体と破片のシェーダー（IceBody）")]
        [SerializeField] private Shader m_iceShader;

        [Tooltip("破片を床の映り込みに加える部品。空なら破片は床に映らない")]
        [SerializeField] private StageRayTracing m_stageRayTracing;

        [Header("時間")]
        [Tooltip("凍り始めるまでの秒数")]
        [SerializeField, Min(0f)] private float m_delaySeconds = 1f;

        [Tooltip("足元から頭まで凍る秒数")]
        [SerializeField, Min(0.1f)] private float m_freezeSeconds = 2f;

        [Tooltip("凍りきってから割れるまでの秒数")]
        [SerializeField, Min(0f)] private float m_holdSeconds = 0.6f;

        [Tooltip("割れてから、元の姿でもう一度始めるまでの秒数。0 で破片を残したままにする")]
        [SerializeField, Min(0f)] private float m_restartSeconds;

        [Header("割れ方")]
        [Tooltip("破片の数。増やすと細かく割れ、物理演算が重くなる")]
        [SerializeField, Range(10, 400)] private int m_pieceCount = 160;

        [Tooltip("氷の厚み（メートル）")]
        [SerializeField, Range(0.002f, 0.05f)] private float m_thickness = 0.014f;

        [Tooltip("破片が外へ飛ぶ速さ（m/s）。0 でその場に崩れ落ちる")]
        [SerializeField, Range(0f, 5f)] private float m_burstSpeed = 1.1f;

        [Tooltip("割れ方を決める番号。同じ番号なら同じ形に割れる")]
        [SerializeField] private int m_seed = 7;

        #endregion

        #region メンバ変数

        private readonly List<GameObject> m_pieces = new();
        private readonly List<Mesh> m_meshes = new();
        private readonly List<Material> m_pieceMaterials = new();
        private PhysicsMaterial m_iceSurface;
        private PosedBody m_body;
        private float m_seconds;

        #endregion

        private void OnEnable()
        {
            m_seconds = -m_delaySeconds;
            m_iceSurface = new PhysicsMaterial { dynamicFriction = 0.25f, staticFriction = 0.3f, bounciness = 0.15f };
        }

        private void OnDisable()
        {
            EndEffect();
            Destroy(m_iceSurface);
        }

        private void LateUpdate()
        {
            m_seconds += Time.deltaTime;
            float shatterSeconds = m_freezeSeconds + m_holdSeconds;
            bool isSpacePressed = Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
            if (isSpacePressed || (m_restartSeconds > 0f && m_seconds > shatterSeconds + m_restartSeconds))
            {
                EndEffect();
                m_seconds = -m_delaySeconds;
            }

            if (m_seconds < 0f)
                return;

            if (m_body == null)
            {
                m_body = new PosedBody(gameObject);
                m_body.Freeze(m_iceShader);
            }

            Bounds bounds = m_body.Bounds;
            float frontY = Mathf.Lerp(bounds.min.y - k_frontMargin, bounds.max.y + k_frontMargin, m_seconds / m_freezeSeconds);
            foreach (Material material in m_body.Materials)
                material.SetFloat(s_iceFrontYId, frontY);

            if (m_seconds >= shatterSeconds && m_pieces.Count == 0)
                Shatter(frontY);
        }

        private void Shatter(float frontY)
        {
            Random.State previousState = Random.state;
            Random.InitState(m_seed);

            // 体の三角形から点を選ぶ。三角形ごとの重心に一番近い点が、その三角形の入る破片になる
            int triangleCount = m_body.Triangles.Count / 3;
            Vector3[] seeds = new Vector3[Mathf.Min(m_pieceCount, triangleCount)];
            for (int i = 0; i < seeds.Length; i++)
                seeds[i] = GetCenter(Random.Range(0, triangleCount));

            List<int>[] groups = new List<int>[seeds.Length];
            for (int triangle = 0; triangle < triangleCount; triangle++)
            {
                int nearest = FindNearest(seeds, GetCenter(triangle));
                (groups[nearest] ??= new List<int>()).Add(triangle);
            }

            Dictionary<Material, Material> pieceMaterials = new();
            foreach (List<int> group in groups)
            {
                if (group != null)
                    CreatePiece(group, frontY, pieceMaterials);
            }

            Random.state = previousState;
            PosedBody.HideAbove(-100f);
        }

        private Vector3 GetCenter(int triangle)
        {
            List<int> triangles = m_body.Triangles;
            List<Vector3> vertices = m_body.Vertices;
            return (vertices[triangles[triangle * 3]] + vertices[triangles[triangle * 3 + 1]] + vertices[triangles[triangle * 3 + 2]]) / 3f;
        }

        private static int FindNearest(Vector3[] seeds, Vector3 position)
        {
            int nearest = 0;
            float nearestDistance = float.MaxValue;
            for (int i = 0; i < seeds.Length; i++)
            {
                float distance = (seeds[i] - position).sqrMagnitude;
                if (distance >= nearestDistance)
                    continue;

                nearest = i;
                nearestDistance = distance;
            }

            return nearest;
        }

        // 表面の三角形に内側の面と側面を足して、厚みのある氷の板にする
        private void CreatePiece(List<int> group, float frontY, Dictionary<Material, Material> pieceMaterials)
        {
            Vector3 center = Vector3.zero;
            foreach (int triangle in group)
                center += GetCenter(triangle) / group.Count;

            List<Vector3> vertices = new();
            List<Vector3> normals = new();
            List<Vector2> uvs = new();
            List<Vector4> rests = new();
            Dictionary<Material, List<int>> subMeshes = new();
            Dictionary<(Vector3, Vector3), int> edgeCounts = new();
            foreach (int triangle in group)
            {
                for (int i = 0; i < 3; i++)
                {
                    var edge = GetEdge(triangle, i);
                    edgeCounts[edge] = edgeCounts.GetValueOrDefault(edge) + 1;
                }
            }

            void AddFace(List<int> indices, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector2 ua, Vector2 ub, Vector2 uc, float inside)
            {
                int first = vertices.Count;
                vertices.Add(a - center);
                vertices.Add(b - center);
                vertices.Add(c - center);
                normals.Add(na);
                normals.Add(nb);
                normals.Add(nc);
                uvs.Add(ua);
                uvs.Add(ub);
                uvs.Add(uc);
                rests.Add(new Vector4(a.x, a.y, a.z, inside));
                rests.Add(new Vector4(b.x, b.y, b.z, inside));
                rests.Add(new Vector4(c.x, c.y, c.z, inside));
                indices.Add(first);
                indices.Add(first + 1);
                indices.Add(first + 2);
            }

            foreach (int triangle in group)
            {
                Material material = m_body.TriangleMaterials[triangle];
                if (!subMeshes.TryGetValue(material, out List<int> indices))
                    subMeshes.Add(material, indices = new List<int>());

                int ia = m_body.Triangles[triangle * 3];
                int ib = m_body.Triangles[triangle * 3 + 1];
                int ic = m_body.Triangles[triangle * 3 + 2];
                Vector3 a = m_body.Vertices[ia], b = m_body.Vertices[ib], c = m_body.Vertices[ic];
                Vector3 na = m_body.Normals[ia], nb = m_body.Normals[ib], nc = m_body.Normals[ic];
                Vector2 ua = m_body.Uvs[ia], ub = m_body.Uvs[ib], uc = m_body.Uvs[ic];
                Vector3 innerA = a - na * m_thickness, innerB = b - nb * m_thickness, innerC = c - nc * m_thickness;
                AddFace(indices, a, b, c, na, nb, nc, ua, ub, uc, 0f);
                AddFace(indices, innerC, innerB, innerA, -nc, -nb, -na, uc, ub, ua, 1f);

                // 隣の三角形が別の破片なら、そこが割れ目になる
                Vector3[] outer = { a, b, c };
                Vector3[] inner = { innerA, innerB, innerC };
                Vector2[] uv = { ua, ub, uc };
                for (int i = 0; i < 3; i++)
                {
                    if (edgeCounts[GetEdge(triangle, i)] > 1)
                        continue;

                    int j = (i + 1) % 3;

                    // 1mm に満たない辺だと外積が小さくなりすぎ、normalized が 0 を返す。先に長さをそろえておく
                    Vector3 sideNormal = Vector3.Cross((inner[i] - outer[i]).normalized, (outer[j] - outer[i]) * 1000f).normalized;
                    if (sideNormal == Vector3.zero)
                        sideNormal = na;

                    AddFace(indices, outer[i], inner[i], outer[j], sideNormal, sideNormal, sideNormal, uv[i], uv[i], uv[j], 1f);
                    AddFace(indices, outer[j], inner[i], inner[j], sideNormal, sideNormal, sideNormal, uv[j], uv[i], uv[j], 1f);
                }
            }

            Mesh mesh = new() { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetUVs(1, rests);
            mesh.subMeshCount = subMeshes.Count;
            Material[] materials = new Material[subMeshes.Count];
            int subMeshIndex = 0;
            foreach ((Material material, List<int> indices) in subMeshes)
            {
                mesh.SetTriangles(indices, subMeshIndex);
                materials[subMeshIndex++] = GetPieceMaterial(material, frontY, pieceMaterials);
            }

            mesh.RecalculateBounds();
            m_meshes.Add(mesh);
            SpawnPiece(mesh, materials, center);
        }

        // 頂点は UV の切れ目で分かれているので、番号ではなく位置で同じ辺かどうかを見る
        private (Vector3, Vector3) GetEdge(int triangle, int side)
        {
            Vector3 a = m_body.Vertices[m_body.Triangles[triangle * 3 + side]];
            Vector3 b = m_body.Vertices[m_body.Triangles[triangle * 3 + (side + 1) % 3]];
            bool isOrdered = a.x != b.x ? a.x < b.x : a.y != b.y ? a.y < b.y : a.z < b.z;
            return isOrdered ? (a, b) : (b, a);
        }

        private Material GetPieceMaterial(Material source, float frontY, Dictionary<Material, Material> pieceMaterials)
        {
            if (pieceMaterials.TryGetValue(source, out Material material))
                return material;

            material = new Material(source) { hideFlags = HideFlags.HideAndDontSave };
            material.EnableKeyword("_DEBRIS");
            material.SetFloat(s_iceFrontYId, frontY);
            pieceMaterials.Add(source, material);
            m_pieceMaterials.Add(material);
            return material;
        }

        private void SpawnPiece(Mesh mesh, Material[] materials, Vector3 center)
        {
            GameObject piece = new("IcePiece");
            piece.transform.position = center;
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer pieceRenderer = piece.AddComponent<MeshRenderer>();
            pieceRenderer.sharedMaterials = materials;

            // へこんだ形どうしの衝突は計算できないので、外側を包む凸の形で代用する
            MeshCollider pieceCollider = piece.AddComponent<MeshCollider>();
            pieceCollider.convex = true;
            pieceCollider.sharedMesh = mesh;
            pieceCollider.sharedMaterial = m_iceSurface;

            Rigidbody pieceBody = piece.AddComponent<Rigidbody>();
            Vector3 size = mesh.bounds.size;
            pieceBody.mass = Mathf.Clamp(size.x * size.y * size.z * 900f, 0.02f, 3f);
            pieceBody.maxDepenetrationVelocity = 0.6f;
            Vector3 outward = Vector3.ProjectOnPlane(center - m_body.Bounds.center, Vector3.up).normalized;
            pieceBody.linearVelocity = (outward * Random.Range(0.3f, 1f) + Vector3.up * Random.Range(0f, 0.5f) + Random.insideUnitSphere * 0.3f) * m_burstSpeed;
            pieceBody.angularVelocity = Random.insideUnitSphere * (m_burstSpeed * 4f);

            m_pieces.Add(piece);
            if (m_stageRayTracing != null)
                m_stageRayTracing.AddDebris(pieceRenderer, new Color(0.6f, 0.82f, 0.95f));
        }

        private void EndEffect()
        {
            if (m_stageRayTracing != null)
                m_stageRayTracing.ClearDebris();

            foreach (GameObject piece in m_pieces)
                Destroy(piece);

            foreach (Mesh mesh in m_meshes)
                Destroy(mesh);

            foreach (Material material in m_pieceMaterials)
                Destroy(material);

            m_pieces.Clear();
            m_meshes.Clear();
            m_pieceMaterials.Clear();
            m_body?.Restore();
            m_body = null;
        }
    }
}
