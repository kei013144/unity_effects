using UnityEngine;

namespace UnityEffects.Grassland
{
    /// <summary>
    /// 突風の強さを CPU で求める。Grassland.hlsl の GustStrength と同じ式なので、草の波が届いた瞬間に髪も揺れる
    /// </summary>
    public static class WindGust
    {
        /// <summary>
        /// 突風の強さ（0 〜 1）。direction は風の向き、travel は風が進んだ距離（m）
        /// </summary>
        public static float GetStrength(Vector2 position, Vector2 direction, float travel)
        {
            float along = Vector2.Dot(position, direction);
            float across = Vector2.Dot(position, new Vector2(-direction.y, direction.x));
            float wide = SmoothNoise((along - travel) / 15f, across / 34f, 11);
            float narrow = SmoothNoise((along - travel * 1.25f) / 5f, across / 9f, 12);
            float t = Mathf.InverseLerp(0.28f, 0.82f, wide * 0.7f + narrow * 0.3f);
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// 格子の角の乱数をなめらかにつないだノイズ（0 〜 1）
        /// </summary>
        public static float SmoothNoise(float x, float y, uint seed)
        {
            int cellX = Mathf.FloorToInt(x);
            int cellY = Mathf.FloorToInt(y);
            float tx = x - cellX;
            float ty = y - cellY;
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            float bottom = Mathf.Lerp(Random(cellX, cellY, seed), Random(cellX + 1, cellY, seed), tx);
            float top = Mathf.Lerp(Random(cellX, cellY + 1, seed), Random(cellX + 1, cellY + 1, seed), tx);
            return Mathf.Lerp(bottom, top, ty);
        }

        private static float Random(int cellX, int cellY, uint seed)
        {
            // 桁あふれを利用して数をかき混ぜる。GPU と同じ結果にするため unchecked にする
            unchecked
            {
                uint x = (uint)cellX * 1664525u + 1013904223u + seed * 747796405u;
                uint y = (uint)cellY * 1664525u + 1013904223u + seed * 747796405u;
                x += y * 1664525u;
                y += x * 1664525u;
                x ^= x >> 16;
                y ^= y >> 16;
                x += y * 1664525u;
                x ^= x >> 16;
                return (x >> 8) / 16777216f;
            }
        }
    }
}
