using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// レイが体に当たった所の、テクスチャの色と法線をシェーダーから引けるようにする
    /// </summary>
    /// <remarks>
    /// レイの当たり判定で分かるのは「どの部位の何番目の三角形か」だけ。その番号から UV と法線を引く表を用意しておく
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(10)]
    public sealed class BodySurface : MonoBehaviour
    {
        #region 定数

        // MirrorTrace.hlsl の MAX_SUB_MESHES と合わせる
        private const int k_maxSubMeshes = 8;
        private const int k_textureSize = 1024;

        private static readonly int s_partsId = Shader.PropertyToID("_BodyPartTable");
        private static readonly int s_cornersId = Shader.PropertyToID("_BodyCorners");
        private static readonly int s_normalsId = Shader.PropertyToID("_BodyNormals");
        private static readonly int s_texturesId = Shader.PropertyToID("_BodyTextures");
        private static readonly int s_normalsRwId = Shader.PropertyToID("_BodyNormalsRW");
        private static readonly int s_skinnedVerticesId = Shader.PropertyToID("_SkinnedVertices");
        private static readonly int s_vertexCountId = Shader.PropertyToID("_VertexCount");
        private static readonly int s_firstVertexId = Shader.PropertyToID("_FirstVertex");
        private static readonly int s_vertexStrideId = Shader.PropertyToID("_VertexStride");
        private static readonly int s_normalOffsetId = Shader.PropertyToID("_NormalOffset");
        private static readonly int s_baseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int s_baseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int s_cutoffId = Shader.PropertyToID("_Cutoff");

        #endregion

        #region Inspector設定

        [Tooltip("体の形を登録している部品")]
        [SerializeField] private StageRayTracing m_stageRayTracing;

        [Tooltip("変形後の法線を集める計算（BodyNormals）")]
        [SerializeField] private ComputeShader m_normalsShader;

        #endregion

        #region メンバ変数

        private readonly List<(SkinnedMeshRenderer renderer, int firstVertex)> m_skinnedParts = new();
        private GraphicsBuffer m_parts;
        private GraphicsBuffer m_corners;
        private GraphicsBuffer m_normals;
        private RenderTexture m_textures;

        #endregion

        // MirrorTrace.hlsl の BodyPart と並びを合わせる
        [StructLayout(LayoutKind.Sequential)]
        private struct Part
        {
            public Vector4 Color;
            public Vector4 TextureTransform;
            public uint FirstCorner;
            public uint Slice;
            public float Cutoff;
            public float Padding;
        }

        // 三角形の角ごとの UV と、法線を引くための頂点番号
        [StructLayout(LayoutKind.Sequential)]
        private struct Corner
        {
            public Vector2 Uv;
            public uint Vertex;
        }

        // StageRayTracing が OnEnable で登録したあとに、その並び順で表を作る
        private void Start()
        {
            IReadOnlyList<Renderer> renderers = m_stageRayTracing.BodyParts;
            Part[] parts = new Part[Mathf.Max(renderers.Count, 1) * k_maxSubMeshes];
            List<Corner> corners = new();
            List<Vector3> normals = new();
            List<Texture> textures = new();
            for (int i = 0; i < renderers.Count; i++)
                AddPart(renderers[i], i, parts, corners, normals, textures);

            m_parts = CreateBuffer(parts);
            m_corners = CreateBuffer(corners.Count > 0 ? corners.ToArray() : new Corner[1]);
            m_normals = CreateBuffer(normals.Count > 0 ? normals.ToArray() : new Vector3[1]);
            m_textures = CreateTextureArray(textures);
            Shader.SetGlobalBuffer(s_partsId, m_parts);
            Shader.SetGlobalBuffer(s_cornersId, m_corners);
            Shader.SetGlobalBuffer(s_normalsId, m_normals);
            Shader.SetGlobalTexture(s_texturesId, m_textures);
        }

        private void OnDestroy()
        {
            m_parts?.Dispose();
            m_corners?.Dispose();
            m_normals?.Dispose();
            if (m_textures != null)
                m_textures.Release();

            Destroy(m_textures);
        }

        private void LateUpdate()
        {
            foreach ((SkinnedMeshRenderer skinned, int firstVertex) in m_skinnedParts)
            {
                // 最初のフレームは、まだ変形の結果が無い
                using GraphicsBuffer vertices = skinned.GetVertexBuffer();
                if (vertices == null)
                    continue;

                int vertexCount = skinned.sharedMesh.vertexCount;
                m_normalsShader.SetBuffer(0, s_skinnedVerticesId, vertices);
                m_normalsShader.SetBuffer(0, s_normalsRwId, m_normals);
                m_normalsShader.SetInt(s_vertexCountId, vertexCount);
                m_normalsShader.SetInt(s_firstVertexId, firstVertex);
                m_normalsShader.SetInt(s_vertexStrideId, vertices.stride);
                m_normalsShader.SetInt(s_normalOffsetId, skinned.sharedMesh.GetVertexAttributeOffset(VertexAttribute.Normal));
                m_normalsShader.Dispatch(0, (vertexCount + 63) / 64, 1, 1);
            }
        }

        private void AddPart(Renderer source, int partIndex, Part[] parts, List<Corner> corners, List<Vector3> normals, List<Texture> textures)
        {
            Mesh mesh = source is SkinnedMeshRenderer skinned ? skinned.sharedMesh : source.GetComponent<MeshFilter>().sharedMesh;
            int firstVertex = normals.Count;
            normals.AddRange(mesh.normals);
            if (source is SkinnedMeshRenderer skinnedPart)
            {
                skinnedPart.vertexBufferTarget |= GraphicsBuffer.Target.Raw;
                m_skinnedParts.Add((skinnedPart, firstVertex));
            }

            Vector2[] uvs = mesh.uv;
            Material[] materials = source.sharedMaterials;
            for (int subMesh = 0; subMesh < Mathf.Min(mesh.subMeshCount, materials.Length, k_maxSubMeshes); subMesh++)
            {
                Material material = materials[subMesh];
                Texture texture = material.GetTexture(s_baseMapId);
                texture = texture != null ? texture : Texture2D.whiteTexture;
                if (!textures.Contains(texture))
                    textures.Add(texture);

                Vector2 scale = material.GetTextureScale(s_baseMapId);
                Vector2 offset = material.GetTextureOffset(s_baseMapId);
                parts[partIndex * k_maxSubMeshes + subMesh] = new Part
                {
                    Color = material.GetColor(s_baseColorId).linear,
                    TextureTransform = new Vector4(scale.x, scale.y, offset.x, offset.y),
                    FirstCorner = (uint)corners.Count,
                    Slice = (uint)textures.IndexOf(texture),
                    Cutoff = material.IsKeywordEnabled("_ALPHATEST_ON") ? material.GetFloat(s_cutoffId) : 0f,
                };

                foreach (int index in mesh.GetTriangles(subMesh))
                    corners.Add(new Corner { Uv = uvs[index], Vertex = (uint)(firstVertex + index) });
            }
        }

        private static GraphicsBuffer CreateBuffer<T>(T[] data) where T : struct
        {
            GraphicsBuffer buffer = new(GraphicsBuffer.Target.Structured, data.Length, Marshal.SizeOf<T>());
            buffer.SetData(data);
            return buffer;
        }

        // 大きさの違うテクスチャを、同じ大きさにそろえて1つに束ねる。シェーダーが番号で選べるようになる
        private static RenderTexture CreateTextureArray(List<Texture> textures)
        {
            RenderTexture array = new(k_textureSize, k_textureSize, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                dimension = TextureDimension.Tex2DArray,
                volumeDepth = Mathf.Max(textures.Count, 1),
                useMipMap = true,
                autoGenerateMips = false,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Repeat,
            };
            array.Create();
            for (int i = 0; i < textures.Count; i++)
                Graphics.Blit(textures[i], array, 0, i);

            array.GenerateMips();
            return array;
        }
    }
}
