using System.Collections.Generic;
using UnityEngine;

namespace UnityEffects.SandDissolve
{
    /// <summary>
    /// 体のメッシュを小さな箱（ボクセル）で区切り、どこに中身が詰まっているかを調べた結果
    /// </summary>
    /// <remarks>メッシュは表面の皮しか持たない。砂の体積と置き場所を決めるには、中身が必要になる</remarks>
    public sealed class SandBodyVoxels
    {
        #region 定数

        // 外側をたどれるよう、体の周りに空けておく箱の数
        private const int k_padding = 2;

        private const byte k_unknown = 0;
        private const byte k_surface = 1;
        private const byte k_outside = 2;

        // 体が無い列に入れる高さ。シェーダー側は 1e4 以上を「体が無い」とみなす
        private const float k_noBody = 1e5f;

        #endregion

        #region メンバ変数

        private readonly byte[] m_states;
        private readonly Color32[] m_colors;

        #endregion

        public Vector3 Origin { get; }
        public Vector3Int Count { get; }
        public float VoxelSize { get; }

        // 中身が詰まったボクセルの番号
        public uint[] SolidIndices { get; }

        // 角を丸めた詰まり具合（0 〜 1）。粒がぶつかる面の向きを求めるのに使う
        public float[] Density { get; }

        // ボクセルごとの色。体の中は、一番近い表面の色になる
        public Color32[] Colors => m_colors;

        // 縦の列ごとの、一番低い体の底（ワールド座標の Y）
        public float[] ColumnBottoms { get; }

        public float Volume => SolidIndices.Length * VoxelSize * VoxelSize * VoxelSize;

        /// <summary>
        /// 三角形の集まりから中身を求める
        /// </summary>
        /// <param name="vertices">ワールド座標の頂点</param>
        /// <param name="triangles">3つで1枚の頂点番号</param>
        /// <param name="uvs">頂点ごとの UV</param>
        /// <param name="textures">三角形ごとの絵</param>
        /// <param name="resolution">一番長い辺を何個の箱に分けるか</param>
        public SandBodyVoxels(List<Vector3> vertices, List<int> triangles, List<Vector2> uvs, List<SandBodyTexture> textures, int resolution)
        {
            Bounds bounds = new(vertices[0], Vector3.zero);
            foreach (Vector3 vertex in vertices)
                bounds.Encapsulate(vertex);

            Vector3 size = bounds.size;
            VoxelSize = Mathf.Max(size.x, size.y, size.z) / resolution;
            Origin = bounds.min - Vector3.one * (k_padding * VoxelSize);
            Count = Vector3Int.CeilToInt(size / VoxelSize) + Vector3Int.one * (k_padding * 2);
            m_states = new byte[Count.x * Count.y * Count.z];
            m_colors = new Color32[m_states.Length];

            MarkSurface(vertices, triangles, uvs, textures);
            MarkOutside();
            SpreadColors();
            SolidIndices = CollectSolid();
            Density = BlurSolid();
            ColumnBottoms = FindColumnBottoms();
        }

        private int GetIndex(int x, int y, int z) => (y * Count.z + z) * Count.x + x;

        // 三角形の上に箱の半分の間隔で点を打ち、点が入った箱を「表面」にする
        private void MarkSurface(List<Vector3> vertices, List<int> triangles, List<Vector2> uvs, List<SandBodyTexture> textures)
        {
            for (int i = 0; i < triangles.Count; i += 3)
            {
                Vector3 a = (vertices[triangles[i]] - Origin) / VoxelSize;
                Vector3 ab = (vertices[triangles[i + 1]] - Origin) / VoxelSize - a;
                Vector3 ac = (vertices[triangles[i + 2]] - Origin) / VoxelSize - a;
                Vector2 uv = uvs[triangles[i]];
                Vector2 uvB = uvs[triangles[i + 1]] - uv;
                Vector2 uvC = uvs[triangles[i + 2]] - uv;
                SandBodyTexture texture = textures[i / 3];
                float longest = Mathf.Max(ab.magnitude, ac.magnitude, (ac - ab).magnitude);
                int divisions = Mathf.Max(1, Mathf.CeilToInt(longest * 2f));

                for (int u = 0; u <= divisions; u++)
                {
                    for (int v = 0; v <= divisions - u; v++)
                    {
                        float s = (float)u / divisions;
                        float t = (float)v / divisions;
                        if (!texture.TrySample(uv + uvB * s + uvC * t, out Color32 color))
                            continue;

                        Vector3 p = a + ab * s + ac * t;
                        int index = GetIndex((int)p.x, (int)p.y, (int)p.z);
                        m_states[index] = k_surface;
                        m_colors[index] = color;
                    }
                }
            }
        }

        // 角の箱から水を流し込むように広げる。水が届かず残った箱が体の中。髪やスカートのような薄い板は表面だけが残る
        private void MarkOutside()
        {
            Stack<Vector3Int> open = new();
            m_states[0] = k_outside;
            open.Push(Vector3Int.zero);

            while (open.Count > 0)
            {
                Vector3Int p = open.Pop();
                Visit(open, p.x - 1, p.y, p.z);
                Visit(open, p.x + 1, p.y, p.z);
                Visit(open, p.x, p.y - 1, p.z);
                Visit(open, p.x, p.y + 1, p.z);
                Visit(open, p.x, p.y, p.z - 1);
                Visit(open, p.x, p.y, p.z + 1);
            }
        }

        private void Visit(Stack<Vector3Int> open, int x, int y, int z)
        {
            if (x < 0 || y < 0 || z < 0 || x >= Count.x || y >= Count.y || z >= Count.z)
                return;

            int index = GetIndex(x, y, z);
            if (m_states[index] != k_unknown)
                return;

            m_states[index] = k_outside;
            open.Push(new Vector3Int(x, y, z));
        }

        // 表面の色を、体の中へ1箱ずつ広げる。先に届いた色が一番近い表面の色になる
        private void SpreadColors()
        {
            int[] steps = { 1, -1, Count.x, -Count.x, Count.x * Count.z, -Count.x * Count.z };
            Queue<int> open = new();
            for (int i = 0; i < m_states.Length; i++)
            {
                if (m_states[i] == k_surface)
                    open.Enqueue(i);
            }

            while (open.Count > 0)
            {
                int index = open.Dequeue();
                foreach (int step in steps)
                {
                    // 周りに必ず空きの箱があるので、体の中から配列の外へは出ない
                    int next = index + step;
                    if (m_states[next] != k_unknown || m_colors[next].a != 0)
                        continue;

                    m_colors[next] = m_colors[index];
                    open.Enqueue(next);
                }
            }
        }

        private uint[] CollectSolid()
        {
            List<uint> solid = new();
            for (int i = 0; i < m_states.Length; i++)
            {
                if (m_states[i] != k_outside)
                    solid.Add((uint)i);
            }

            return solid.ToArray();
        }

        // 周り 3x3x3 の平均を取る。0 か 1 のままだと階段状で、面の向きが求められない
        private float[] BlurSolid()
        {
            float[] values = new float[m_states.Length];
            foreach (uint index in SolidIndices)
                values[index] = 1f;

            // 縦・横・奥行きを1方向ずつ平均すると、27個を足すより速く同じ結果になる
            foreach (int stride in new[] { 1, Count.x, Count.x * Count.z })
            {
                float[] blurred = new float[values.Length];
                for (int i = stride; i < values.Length - stride; i++)
                    blurred[i] = (values[i - stride] + values[i] + values[i + stride]) / 3f;

                values = blurred;
            }

            return values;
        }

        private float[] FindColumnBottoms()
        {
            float[] bottoms = new float[Count.x * Count.z];
            System.Array.Fill(bottoms, k_noBody);

            // 下から順に並んでいるので、最初に見つかったものが一番低い
            foreach (uint index in SolidIndices)
            {
                int column = (int)index % bottoms.Length;
                if (bottoms[column] >= k_noBody)
                    bottoms[column] = Origin.y + (int)index / bottoms.Length * VoxelSize;
            }

            return bottoms;
        }
    }
}
