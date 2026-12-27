using System;
using UnityEngine;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 長回しのカメラが通る点。キャラクターを中心に、角度、距離、高さで置く
    /// </summary>
    [Serializable]
    public struct CameraKey
    {
        [Tooltip("この点を通る秒数")]
        public float Seconds;

        [Tooltip("正面を 0 とした角度（度）。360 を超えて増やすと、何周も回り続ける")]
        public float Angle;

        [Tooltip("中心からの距離（メートル）")]
        public float Distance;

        [Tooltip("カメラの高さ（メートル）")]
        public float Height;

        [Tooltip("見る点の高さ（メートル）")]
        public float LookHeight;

        [Tooltip("カメラの傾き（度）。旋回する戦闘機のように、曲がる内側へ倒すと速く見える")]
        public float Roll;

        [Tooltip("画角（度）。広いほど近くの破片が速く流れる")]
        public float FieldOfView;

        public CameraKey(float seconds, float angle, float distance, float height, float lookHeight, float roll, float fieldOfView)
        {
            Seconds = seconds;
            Angle = angle;
            Distance = distance;
            Height = height;
            LookHeight = lookHeight;
            Roll = roll;
            FieldOfView = fieldOfView;
        }

        /// <summary>
        /// keys を滑らかにつないだ曲線の、seconds での値
        /// </summary>
        public static CameraKey Evaluate(CameraKey[] keys, float seconds)
        {
            int next = 1;
            while (next < keys.Length - 1 && keys[next].Seconds <= seconds)
                next++;

            CameraKey b = keys[next - 1];
            CameraKey c = keys[next];
            CameraKey a = keys[Mathf.Max(next - 2, 0)];
            CameraKey d = keys[Mathf.Min(next + 1, keys.Length - 1)];
            float length = c.Seconds - b.Seconds;
            float t = Mathf.Clamp01((seconds - b.Seconds) / length);

            // 前後の点から通過の速さを決める。点の間隔がばらばらでも、点の前後で速さが急に変わらない
            float Mix(float va, float vb, float vc, float vd)
            {
                float speedB = next - 2 < 0 ? 0f : (vc - va) / (c.Seconds - a.Seconds) * length;
                float speedC = next + 1 > keys.Length - 1 ? 0f : (vd - vb) / (d.Seconds - b.Seconds) * length;
                float t2 = t * t;
                float t3 = t2 * t;
                return (2f * t3 - 3f * t2 + 1f) * vb + (t3 - 2f * t2 + t) * speedB + (3f * t2 - 2f * t3) * vc + (t3 - t2) * speedC;
            }

            return new CameraKey(seconds, Mix(a.Angle, b.Angle, c.Angle, d.Angle), Mix(a.Distance, b.Distance, c.Distance, d.Distance),
                Mix(a.Height, b.Height, c.Height, d.Height), Mix(a.LookHeight, b.LookHeight, c.LookHeight, d.LookHeight),
                Mix(a.Roll, b.Roll, c.Roll, d.Roll), Mix(a.FieldOfView, b.FieldOfView, c.FieldOfView, d.FieldOfView));
        }
    }
}
