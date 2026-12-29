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
            // 目標の枚数になるまで、1枚選んで2枚に切る
            while (pieces.Count < count)
            {
                int targetIndex = 0;
                float highestScore = 0f;
                for (int i = 0; i < pieces.Count; i++)
                {
                    // 面積が大きく、衝撃点に近い破片ほど、点数が高くなる
                    float area = GetArea(pieces[i]);
                    float distanceToImpact = (GetCenter(pieces[i]) - impact).magnitude;
                    float score = area / Mathf.Pow(0.25f + distanceToImpact, 1.6f);
                    if (score <= highestScore)
                        continue;

                    // 今までで最も高い点数なので、この破片を候補として覚えておく
                    highestScore = score;
                    targetIndex = i;
                }

                // 点数が最も高かった破片を、2枚に切る
                Cut(pieces, targetIndex, random);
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
                Vector2 currentCorner = polygon[i] - center;
                Vector2 nextCorner = polygon[(i + 1) % polygon.Count] - center;

                // 長さが 1 mm に満たない辺で normalized を使うと 0 になるので、先に割り算でそろえる
                Vector2 along = (nextCorner - currentCorner) / Mathf.Max((nextCorner - currentCorner).magnitude, 1e-7f);
                Vector2 outward = new(along.y, -along.x);
                Vector3 inner = new(Vector2.Dot(currentCorner, outward), outward.x, outward.y);
                Vector3 rim = new(0f, outward.x, outward.y);
                Vector3 up = Vector3.forward * half;
                AddTriangle(front, Vector3.forward, up, (Vector3)currentCorner + up, (Vector3)nextCorner + up, inner, rim);
                AddTriangle(others, Vector3.back, -up, (Vector3)nextCorner - up, (Vector3)currentCorner - up, inner, rim);

                Vector3 side = new(-1f, 0f, 0f);
                AddTriangle(others, outward, (Vector3)currentCorner - up, (Vector3)nextCorner - up, (Vector3)nextCorner + up, side, side);
                AddTriangle(others, outward, (Vector3)currentCorner - up, (Vector3)nextCorner + up, (Vector3)currentCorner + up, side, side);
            }

            Mesh mesh = new() { name = "GlassPiece", hideFlags = HideFlags.HideAndDontSave, subMeshCount = 2 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, edges);
            mesh.SetTriangles(front, 0);
            mesh.SetTriangles(others, 1);
            mesh.RecalculateBounds();
            return mesh;

            // Unity は時計回りを表とみなすので、呼ぶ側で角の順番をそろえておく
            void AddTriangle(List<int> target, Vector3 normal, Vector3 firstCorner, Vector3 secondCorner, Vector3 thirdCorner, Vector3 firstEdge, Vector3 otherEdge)
            {
                int first = vertices.Count;
                vertices.AddRange(new[] { firstCorner, secondCorner, thirdCorner });
                normals.AddRange(new[] { normal, normal, normal });
                edges.AddRange(new[] { firstEdge, otherEdge, otherEdge });
                target.AddRange(new[] { first, first + 1, first + 2 });
            }
        }

        private static void Cut(List<List<Vector2>> pieces, int targetIndex, System.Random random)
        {
            List<Vector2> polygon = pieces[targetIndex];

            // 最も離れた2つの角を結ぶ向きを、破片の長い方向とする
            Vector2 longest = Vector2.right;
            for (int i = 0; i < polygon.Count; i++)
            {
                for (int j = i + 1; j < polygon.Count; j++)
                {
                    if ((polygon[j] - polygon[i]).sqrMagnitude > longest.sqrMagnitude || (i == 0 && j == 1))
                        longest = polygon[j] - polygon[i];
                }
            }

            // 長い方向と直角に近い線で切る。角度と位置は、乱数で少しずらす
            float tilt = ((float)random.NextDouble() * 2f - 1f) * k_cutTilt;
            Vector2 lineNormal = Quaternion.Euler(0f, 0f, tilt) * (longest / longest.magnitude);
            Vector2 linePoint = GetCenter(polygon) + longest * (((float)random.NextDouble() - 0.5f) * 0.25f);
            List<Vector2> leftPiece = new();
            List<Vector2> rightPiece = new();
            for (int i = 0; i < polygon.Count; i++)
            {
                // 今の角と、次の角を取り出す。最後の角の次は、最初の角に戻る
                Vector2 currentCorner = polygon[i];
                Vector2 nextCorner = polygon[(i + 1) % polygon.Count];

                // 切る線からの距離。線の左側ならマイナス、右側ならプラスになる
                float currentDistance = Vector2.Dot(currentCorner - linePoint, lineNormal);
                float nextDistance = Vector2.Dot(nextCorner - linePoint, lineNormal);

                // 今の角を、左右どちらかの破片に入れる
                bool isCurrentLeft = currentDistance < 0f;
                if (isCurrentLeft)
                    leftPiece.Add(currentCorner);
                else
                    rightPiece.Add(currentCorner);

                // 次の角も同じ側にあれば、この辺は線をまたいでいない
                bool isNextLeft = nextDistance < 0f;
                if (isCurrentLeft == isNextLeft)
                    continue;

                // 線をまたぐ場所を求め、新しい角として両方の破片に足す
                float crossingRate = currentDistance / (currentDistance - nextDistance);
                Vector2 crossingPoint = Vector2.Lerp(currentCorner, nextCorner, crossingRate);
                leftPiece.Add(crossingPoint);
                rightPiece.Add(crossingPoint);
            }

            // 元の破片を左側と置き換え、右側を新しく加える
            pieces[targetIndex] = leftPiece;
            pieces.Add(rightPiece);
        }

        private static float GetArea(List<Vector2> polygon)
        {
            float sum = 0f;
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 currentCorner = polygon[i];
                Vector2 nextCorner = polygon[(i + 1) % polygon.Count];
                sum += currentCorner.x * nextCorner.y - currentCorner.y * nextCorner.x;
            }

            return Mathf.Abs(sum) * 0.5f;
        }
    }
}
