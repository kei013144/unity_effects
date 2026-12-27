using System.Collections.Generic;
using UnityEngine;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 長方形の板を、直線で何度も切り分けて、とがった破片の形を作る
    /// </summary>
    public static class PaneFracture
    {
        #region 定数

        // 切る向きを、破片の長い方向に対する直角からどれだけ傾けるか（度）。大きいほど細くとがる
        private const float k_cutTilt = 48f;

        #endregion

        /// <summary>
        /// 板を count 枚に分ける。impact に近いほど細かく割れる
        /// </summary>
        public static List<List<Vector2>> Split(Vector2 size, Vector2 impact, int count, System.Random random)
        {
            Vector2 half = size * 0.5f;
            List<List<Vector2>> pieces = new() { new() { new(-half.x, -half.y), new(half.x, -half.y), new(half.x, half.y), new(-half.x, half.y) } };
            while (pieces.Count < count)
            {
                int target = 0;
                float largest = 0f;
                for (int i = 0; i < pieces.Count; i++)
                {
                    float weight = GetArea(pieces[i]) / Mathf.Pow(0.25f + (GetCenter(pieces[i]) - impact).magnitude, 1.6f);
                    if (weight <= largest)
                        continue;

                    largest = weight;
                    target = i;
                }

                Cut(pieces, target, random);
            }

            return pieces;
        }

        public static Vector2 GetCenter(List<Vector2> polygon)
        {
            Vector2 sum = Vector2.zero;
            foreach (Vector2 point in polygon)
                sum += point;

            return sum / polygon.Count;
        }

        /// <summary>
        /// 多角形に厚みを付けたメッシュ。サブメッシュ 0 が表の面、1 が裏と側面
        /// </summary>
        /// <remarks>TEXCOORD0 に縁までの距離と縁へ向かう向きを入れる。シェーダーが縁を斜めに削って見せるのに使う</remarks>
        public static Mesh CreateMesh(List<Vector2> polygon, float thickness)
        {
            Vector2 center = GetCenter(polygon);
            float half = thickness * 0.5f;
            List<Vector3> vertices = new();
            List<Vector3> normals = new();
            List<Vector3> edges = new();
            List<int> front = new();
            List<int> others = new();
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 a = polygon[i] - center;
                Vector2 b = polygon[(i + 1) % polygon.Count] - center;

                // 長さが 1 mm に満たない辺で normalized を使うと 0 になるので、先に割り算でそろえる
                Vector2 along = (b - a) / Mathf.Max((b - a).magnitude, 1e-7f);
                Vector2 outward = new(along.y, -along.x);
                Vector3 inner = new(Vector2.Dot(a, outward), outward.x, outward.y);
                Vector3 rim = new(0f, outward.x, outward.y);
                Vector3 up = Vector3.forward * half;
                AddTriangle(front, Vector3.forward, up, (Vector3)a + up, (Vector3)b + up, inner, rim);
                AddTriangle(others, Vector3.back, -up, (Vector3)b - up, (Vector3)a - up, inner, rim);

                Vector3 side = new(-1f, 0f, 0f);
                AddTriangle(others, outward, (Vector3)a - up, (Vector3)b - up, (Vector3)b + up, side, side);
                AddTriangle(others, outward, (Vector3)a - up, (Vector3)b + up, (Vector3)a + up, side, side);
            }

            Mesh mesh = new() { name = "GlassPiece", hideFlags = HideFlags.HideAndDontSave, subMeshCount = 2 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, edges);
            mesh.SetTriangles(front, 0);
            mesh.SetTriangles(others, 1);
            mesh.RecalculateBounds();
            return mesh;

            // Unity は時計回りを表とみなすので、b と c を入れ替えて登録する
            void AddTriangle(List<int> target, Vector3 normal, Vector3 a, Vector3 b, Vector3 c, Vector3 edgeA, Vector3 edgeBc)
            {
                int first = vertices.Count;
                vertices.AddRange(new[] { a, b, c });
                normals.AddRange(new[] { normal, normal, normal });
                edges.AddRange(new[] { edgeA, edgeBc, edgeBc });
                target.AddRange(new[] { first, first + 1, first + 2 });
            }
        }

        private static void Cut(List<List<Vector2>> pieces, int target, System.Random random)
        {
            List<Vector2> polygon = pieces[target];
            Vector2 longest = Vector2.right;
            for (int i = 0; i < polygon.Count; i++)
            {
                for (int j = i + 1; j < polygon.Count; j++)
                {
                    if ((polygon[j] - polygon[i]).sqrMagnitude > longest.sqrMagnitude || (i == 0 && j == 1))
                        longest = polygon[j] - polygon[i];
                }
            }

            float tilt = ((float)random.NextDouble() * 2f - 1f) * k_cutTilt;
            Vector2 normal = Quaternion.Euler(0f, 0f, tilt) * (longest / longest.magnitude);
            Vector2 point = GetCenter(polygon) + longest * (((float)random.NextDouble() - 0.5f) * 0.25f);
            List<Vector2> left = new();
            List<Vector2> right = new();
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[(i + 1) % polygon.Count];
                float sideA = Vector2.Dot(a - point, normal);
                float sideB = Vector2.Dot(b - point, normal);
                (sideA < 0f ? left : right).Add(a);
                if (sideA < 0f == sideB < 0f)
                    continue;

                Vector2 crossing = Vector2.Lerp(a, b, sideA / (sideA - sideB));
                left.Add(crossing);
                right.Add(crossing);
            }

            pieces[target] = left;
            pieces.Add(right);
        }

        private static float GetArea(List<Vector2> polygon)
        {
            float sum = 0f;
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[(i + 1) % polygon.Count];
                sum += a.x * b.y - a.y * b.x;
            }

            return Mathf.Abs(sum) * 0.5f;
        }
    }
}
