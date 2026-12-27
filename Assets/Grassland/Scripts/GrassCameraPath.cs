using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace UnityEffects.Grassland
{
    /// <summary>
    /// 草原を1カットで飛ぶカメラ。点と点の間をなめらかな曲線でつなぐ
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-20)]
    public sealed class GrassCameraPath : MonoBehaviour
    {
        #region Inspector設定

        [Header("参照（必須）")]
        [Tooltip("動かすカメラ")]
        [SerializeField] private Camera m_camera;

        [Tooltip("地面の高さを調べる丘")]
        [SerializeField] private HillShape m_hills;

        [Tooltip("ピントを動かす Volume。空ならピントは動かない")]
        [SerializeField] private Volume m_volume;

        [Header("進行")]
        [Tooltip("カメラが通る点。秒数の小さい順に並べる。最後まで進むと最初に戻る")]
        [SerializeField] private GrassCameraKey[] m_path =
        {
            // 草をかすめて、逆光の背中へ近づく
            new() { Seconds = 0f, Position = new(3.2f, 1.25f, 17f), Target = new(0f, 1.1f, 0f), FieldOfView = 30f, Roll = -2f, FocusDistance = 16f },
            new() { Seconds = 3f, Position = new(2.4f, 0.95f, 9.5f), Target = new(0f, 1.05f, 0f), FieldOfView = 32f, Roll = -1f, FocusDistance = 9.6f },

            // 回り込み、日の当たる顔を見る
            new() { Seconds = 5.5f, Position = new(3.1f, 0.95f, 3.4f), Target = new(0f, 1.05f, 0f), FieldOfView = 36f, Roll = 0f, FocusDistance = 4.5f },
            new() { Seconds = 7.5f, Position = new(3f, 1.2f, -0.8f), Target = new(0f, 1.15f, 0f), FieldOfView = 34f, Roll = 1f, FocusDistance = 3.1f },
            new() { Seconds = 9.5f, Position = new(0.7f, 1.3f, -2.7f), Target = new(0f, 1.2f, 0f), FieldOfView = 32f, Roll = 1f, FocusDistance = 2.7f },
            new() { Seconds = 11.5f, Position = new(-2.5f, 1.4f, -1.6f), Target = new(0f, 1.15f, 0f), FieldOfView = 35f, Roll = 0f, FocusDistance = 2.9f },
            new() { Seconds = 13.2f, Position = new(-3.6f, 1.6f, 2.2f), Target = new(0f, 1.2f, -1f), FieldOfView = 40f, Roll = -2f, FocusDistance = 4.6f },

            // 横を抜けて、太陽へ向かって飛ぶ
            new() { Seconds = 14.8f, Position = new(-0.9f, 2f, 5.4f), Target = new(0.6f, 1.2f, -8f), FieldOfView = 46f, Roll = -5f, FocusDistance = 6.5f },
            new() { Seconds = 16.2f, Position = new(2.3f, 2.2f, 0.4f), Target = new(4f, 1.6f, -24f), FieldOfView = 50f, Roll = -3f, FocusDistance = 14f },
            new() { Seconds = 18f, Position = new(3.8f, 4f, -20f), Target = new(8f, 2f, -75f), FieldOfView = 52f, Roll = 0f, FocusDistance = 40f },
            new() { Seconds = 20f, Position = new(9f, 9f, -62f), Target = new(20f, 0f, -150f), FieldOfView = 52f, Roll = 2f, FocusDistance = 80f },
            new() { Seconds = 22f, Position = new(18f, 15f, -112f), Target = new(34f, 0f, -230f), FieldOfView = 50f, Roll = 0f, FocusDistance = 100f },
        };

        #endregion

        #region メンバ変数

        private DepthOfField m_depthOfField;
        private float m_seconds;

        #endregion

        // Volume の profile は複製なので、書き換えても元の設定は変わらない
        private void OnEnable()
        {
            m_seconds = 0f;
            if (m_volume != null)
                m_volume.profile.TryGet(out m_depthOfField);
        }

        private void Update()
        {
            MoveCamera();
            m_seconds += Time.deltaTime;
            if (m_seconds > m_path[^1].Seconds)
                m_seconds = 0f;
        }

        private void MoveCamera()
        {
            int next = 1;
            while (next < m_path.Length - 1 && m_path[next].Seconds < m_seconds)
                next++;

            GrassCameraKey before = m_path[Mathf.Max(next - 2, 0)];
            GrassCameraKey from = m_path[next - 1];
            GrassCameraKey to = m_path[next];
            GrassCameraKey after = m_path[Mathf.Min(next + 1, m_path.Length - 1)];
            float span = to.Seconds - from.Seconds;
            float t = Mathf.Clamp01((m_seconds - from.Seconds) / span);
            float startWeight = span / Mathf.Max(to.Seconds - before.Seconds, 1e-3f);
            float endWeight = span / Mathf.Max(after.Seconds - from.Seconds, 1e-3f);

            // 前後の点から通り抜ける速さを決める（エルミート曲線）。点の上で止まらない
            float Mix(float a, float b, float c, float d)
            {
                float start = (c - a) * startWeight;
                float end = (d - b) * endWeight;
                float t2 = t * t;
                float t3 = t2 * t;
                return (2f * t3 - 3f * t2 + 1f) * b + (t3 - 2f * t2 + t) * start + (3f * t2 - 2f * t3) * c + (t3 - t2) * end;
            }

            Vector3 MixVector(Vector3 a, Vector3 b, Vector3 c, Vector3 d) => new(Mix(a.x, b.x, c.x, d.x), Mix(a.y, b.y, c.y, d.y), Mix(a.z, b.z, c.z, d.z));

            Vector3 position = MixVector(before.Position, from.Position, to.Position, after.Position);
            Vector3 target = MixVector(before.Target, from.Target, to.Target, after.Target);
            position.y += m_hills.GetHeight(position.x, position.z);
            target.y += m_hills.GetHeight(target.x, target.z);

            Quaternion roll = Quaternion.Euler(0f, 0f, Mix(before.Roll, from.Roll, to.Roll, after.Roll));
            m_camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position) * roll);
            m_camera.fieldOfView = Mix(before.FieldOfView, from.FieldOfView, to.FieldOfView, after.FieldOfView);
            if (m_depthOfField != null)
                m_depthOfField.focusDistance.value = Mathf.Max(Mix(before.FocusDistance, from.FocusDistance, to.FocusDistance, after.FocusDistance), 0.3f);
        }
    }
}
