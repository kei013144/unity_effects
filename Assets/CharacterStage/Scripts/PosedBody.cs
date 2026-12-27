using System.Collections.Generic;
using UnityEffects.SandDissolve;
using UnityEngine;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// キャラクターの体を今のポーズで固め、メッシュの取り出しとマテリアルの差し替えを受け持つ
    /// </summary>
    /// <remarks>体の見た目を変える表現が共通で使う。元の見た目には <see cref="Restore"/> で戻す</remarks>
    public sealed class PosedBody
    {
        #region 定数

        private static readonly int s_baseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int s_baseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int s_cutoffId = Shader.PropertyToID("_Cutoff");
        private static readonly int s_alphaCutoffId = Shader.PropertyToID("_AlphaCutoff");
        private static readonly int s_cutEnabledId = Shader.PropertyToID("_SandCutEnabled");
        private static readonly int s_cutApexYId = Shader.PropertyToID("_CutApexY");
        private static readonly int s_cutSlopeId = Shader.PropertyToID("_CutSlope");
        private static readonly int s_cutNoiseId = Shader.PropertyToID("_CutNoise");
        private static readonly int s_cutTiltId = Shader.PropertyToID("_CutTilt");

        #endregion

        #region メンバ変数

        private readonly Animator m_animator;
        private readonly List<Renderer> m_renderers = new();
        private readonly List<Material[]> m_originalMaterials = new();
        private readonly Dictionary<Material, Material> m_replacements = new();

        #endregion

        // 差し替えたマテリアル。表現の進み具合を渡すのに使う
        public IEnumerable<Material> Materials => m_replacements.Values;

        // 頂点、法線、UV はワールド座標で、全部の部位をつないだもの
        public List<Vector3> Vertices { get; } = new();
        public List<Vector3> Normals { get; } = new();
        public List<Vector2> Uvs { get; } = new();
        public List<int> Triangles { get; } = new();

        // 三角形ごとの、差し替え後のマテリアル
        public List<Material> TriangleMaterials { get; } = new();
        public Bounds Bounds { get; private set; }

        private readonly List<SandBodyTexture> m_triangleTextures = new();

        public PosedBody(GameObject root)
        {
            m_animator = root.GetComponentInChildren<Animator>();
            foreach (Renderer candidate in root.GetComponentsInChildren<Renderer>())
            {
                if (candidate.enabled && candidate is SkinnedMeshRenderer or MeshRenderer)
                    m_renderers.Add(candidate);
            }
        }

        /// <summary>
        /// 動きを止め、全部のマテリアルを shader のものに替えて、今のポーズのメッシュを取り出す
        /// </summary>
        public void Freeze(Shader shader)
        {
            if (m_animator != null)
                m_animator.enabled = false;

            Dictionary<Material, SandBodyTexture> textures = new();
            Mesh baked = new();
            foreach (Renderer source in m_renderers)
            {
                Material[] originals = source.sharedMaterials;
                Material[] swapped = new Material[originals.Length];
                for (int i = 0; i < originals.Length; i++)
                    swapped[i] = originals[i] != null ? GetReplacement(originals[i], shader) : null;

                AddMesh(source, originals, swapped, baked, textures);
                m_originalMaterials.Add(originals);
                source.sharedMaterials = swapped;
            }

            Object.Destroy(baked);
            Bounds bounds = new(Vertices.Count > 0 ? Vertices[0] : Vector3.zero, Vector3.zero);
            foreach (Vector3 vertex in Vertices)
                bounds.Encapsulate(vertex);

            Bounds = bounds;
        }

        /// <summary>
        /// 動きは止めずに、全部のマテリアルを shader のものに替える
        /// </summary>
        public void SwapMaterials(Shader shader)
        {
            foreach (Renderer source in m_renderers)
            {
                Material[] originals = source.sharedMaterials;
                Material[] swapped = new Material[originals.Length];
                for (int i = 0; i < originals.Length; i++)
                    swapped[i] = originals[i] != null ? GetReplacement(originals[i], shader) : null;

                m_originalMaterials.Add(originals);
                source.sharedMaterials = swapped;
            }
        }

        /// <summary>
        /// 元のマテリアルに戻し、アニメーションを再開する
        /// </summary>
        public void Restore()
        {
            for (int i = 0; i < m_originalMaterials.Count; i++)
            {
                if (m_renderers[i] != null)
                    m_renderers[i].sharedMaterials = m_originalMaterials[i];
            }

            foreach (Material material in m_replacements.Values)
                Object.Destroy(material);

            m_originalMaterials.Clear();
            m_replacements.Clear();
            Shader.SetGlobalFloat(s_cutEnabledId, 0f);
            if (m_animator != null)
                m_animator.enabled = true;
        }

        public SandBodyVoxels CreateVoxels(int resolution) => new(Vertices, Triangles, Uvs, m_triangleTextures, resolution);

        /// <summary>
        /// 高さ y より上の体を消す。見た目、影、床への映り込みのすべてに効く
        /// </summary>
        public static void HideAbove(float y)
        {
            Shader.SetGlobalFloat(s_cutEnabledId, 1f);
            Shader.SetGlobalFloat(s_cutApexYId, y);
            Shader.SetGlobalFloat(s_cutSlopeId, 0f);
            Shader.SetGlobalFloat(s_cutNoiseId, 0f);
            Shader.SetGlobalVector(s_cutTiltId, Vector4.zero);
        }

        private void AddMesh(Renderer source, Material[] originals, Material[] swapped, Mesh baked, Dictionary<Material, SandBodyTexture> textures)
        {
            Mesh mesh = baked;
            if (source is SkinnedMeshRenderer skinned)
                skinned.BakeMesh(baked, true);
            else
                mesh = source.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;

            if (mesh == null || !mesh.isReadable)
                return;

            int firstVertex = Vertices.Count;
            Matrix4x4 toWorld = source.transform.localToWorldMatrix;
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Vector2[] uvs = mesh.uv;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vertices.Add(toWorld.MultiplyPoint3x4(vertices[i]));
                Normals.Add(i < normals.Length ? toWorld.MultiplyVector(normals[i]).normalized : Vector3.up);
                Uvs.Add(i < uvs.Length ? uvs[i] : Vector2.zero);
            }

            for (int subMesh = 0; subMesh < Mathf.Min(mesh.subMeshCount, originals.Length); subMesh++)
            {
                Material original = originals[subMesh];
                if (original == null)
                    continue;

                if (!textures.TryGetValue(original, out SandBodyTexture texture))
                {
                    texture = new SandBodyTexture(original.GetTexture(s_baseMapId), original.GetTextureScale(s_baseMapId),
                        original.GetTextureOffset(s_baseMapId), original.GetColor(s_baseColorId), GetAlphaCutoff(original));
                    textures.Add(original, texture);
                }

                int[] indices = mesh.GetTriangles(subMesh);
                for (int i = 0; i < indices.Length; i++)
                {
                    Triangles.Add(firstVertex + indices[i]);
                    if (i % 3 != 0)
                        continue;

                    m_triangleTextures.Add(texture);
                    TriangleMaterials.Add(swapped[subMesh]);
                }
            }
        }

        private Material GetReplacement(Material original, Shader shader)
        {
            if (m_replacements.TryGetValue(original, out Material material))
                return material;

            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            material.SetTexture(s_baseMapId, original.GetTexture(s_baseMapId));
            material.SetTextureScale(s_baseMapId, original.GetTextureScale(s_baseMapId));
            material.SetTextureOffset(s_baseMapId, original.GetTextureOffset(s_baseMapId));
            material.SetColor(s_baseColorId, original.GetColor(s_baseColorId));
            material.SetFloat(s_alphaCutoffId, GetAlphaCutoff(original));
            m_replacements.Add(original, material);
            return material;
        }

        private static float GetAlphaCutoff(Material material) => material.IsKeywordEnabled("_ALPHATEST_ON") ? material.GetFloat(s_cutoffId) : 0f;
    }
}
