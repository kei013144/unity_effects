using UnityEngine;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 嵐の進行役。カットをつなぎ、雷を落とし、落雷の瞬間に時間を止める
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-20)]
    public sealed class StormDirector : MonoBehaviour
    {
        #region 定数

        // 落雷の揺れが収まる速さ。大きいほど早く止まる
        private const float k_shakeDamping = 5f;

        #endregion

        #region Inspector設定

        [Header("参照（必須）")]
        [Tooltip("強さを動かす雨")]
        [SerializeField] private Rainfall m_rain;

        [Tooltip("落とす雷")]
        [SerializeField] private Lightning m_lightning;

        [Tooltip("撮影するカメラ")]
        [SerializeField] private Camera m_camera;

        [Header("カメラ")]
        [Tooltip("上から順に再生するカット。最後まで進むと最初に戻る")]
        [SerializeField] private CameraShot[] m_shots =
        {
            // 水面すれすれを前へ進む
            new() { Seconds = 3f, Angle = new(-16f, -9f), Distance = new(3.6f, 2.7f), Height = new(0.2f, 0.26f), LookHeight = new(0.72f, 0.82f), FieldOfView = new(38f, 36f), Roll = new(-2.5f, -1f) },

            // 顔に寄る
            new() { Seconds = 2.2f, Angle = new(20f, 13f), Distance = new(1.75f, 1.45f), Height = new(1.28f, 1.34f), LookHeight = new(1.32f, 1.36f), FieldOfView = new(24f, 22f), Roll = new(1.5f, 0f) },

            // 時間が止まり、上りながら大きく回り込む
            new() { Seconds = 5.6f, Angle = new(-40f, 38f), Distance = new(3.3f, 2.3f), Height = new(0.45f, 1.75f), LookHeight = new(0.85f, 0.95f), FieldOfView = new(38f, 40f), Roll = new(-3f, 3f) },

            // 低い所から見上げる
            new() { Seconds = 3.2f, Angle = new(9f, 5f), Distance = new(1.9f, 3.1f), Height = new(0.18f, 0.24f), LookHeight = new(1.05f, 0.9f), FieldOfView = new(44f, 38f), Roll = new(2f, 0f) },
        };

        [Tooltip("落雷でカメラが揺れる大きさ（度）。0 で揺れない")]
        [SerializeField, Range(0f, 3f)] private float m_shakeDegrees = 0.9f;

        [Header("進行（秒。時間を止めても進む実際の秒数）")]
        [Tooltip("雨の強さの移り変わり")]
        [SerializeField] private AnimationCurve m_rainIntensity = new(new Keyframe(0f, 0.55f), new Keyframe(2f, 1f), new Keyframe(14f, 1f));

        [Tooltip("時間の進む速さ。1 で普通、0 に近づけるほど止まって見える")]
        [SerializeField] private AnimationCurve m_timeScale = new(new Keyframe(0f, 1f), new Keyframe(5.65f, 1f), new Keyframe(5.75f, 0.015f), new Keyframe(10.3f, 0.015f), new Keyframe(10.7f, 1f));

        [Tooltip("雷が落ちる秒数")]
        [SerializeField] private float[] m_strikeSeconds = { 1.7f, 5.6f, 11.9f };

        [Tooltip("雷が落ちる場所。上の秒数と同じ順番に並べる")]
        [SerializeField] private Vector3[] m_strikeTargets = { new(-1.1f, 0.1f, 2.6f), new(0.35f, 0.1f, 2f), new(0.9f, 0.1f, 2.4f) };

        #endregion

        #region メンバ変数

        private float m_seconds;
        private float m_shake;

        #endregion

        private void OnEnable()
        {
            m_seconds = 0f;
            m_shake = 0f;
        }

        // 止めたまま終わると、ほかのシーンまで遅くなってしまう
        private void OnDisable() => Time.timeScale = 1f;

        private void Update()
        {
            // 録画中は1フレームの長さが固定なので、それに合わせる
            float deltaSeconds = Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float previousSeconds = m_seconds;
            m_seconds += deltaSeconds;
            m_shake *= Mathf.Exp(-k_shakeDamping * deltaSeconds);

            for (int i = 0; i < m_strikeSeconds.Length; i++)
            {
                if (previousSeconds >= m_strikeSeconds[i] || m_seconds < m_strikeSeconds[i])
                    continue;

                m_lightning.Strike(m_strikeTargets[i], i + 11);
                m_shake = 1f;
            }

            Time.timeScale = Mathf.Clamp01(m_timeScale.Evaluate(m_seconds));
            m_rain.Intensity = m_rainIntensity.Evaluate(m_seconds);
            MoveCamera();
        }

        private void MoveCamera()
        {
            float shotSeconds = m_seconds;
            int index = 0;
            while (index < m_shots.Length - 1 && shotSeconds >= m_shots[index].Seconds)
                shotSeconds -= m_shots[index++].Seconds;

            CameraShot shot = m_shots[index];
            if (shotSeconds >= shot.Seconds)
            {
                m_seconds = 0f;
                shotSeconds = 0f;
                shot = m_shots[0];
            }

            // 動き出しと止まり際をゆるめる。両端を少し急にして、カットの間も止まって見えないようにする
            float linear = Mathf.Clamp01(shotSeconds / shot.Seconds);
            float progress = Mathf.Lerp(linear, Mathf.SmoothStep(0f, 1f, linear), 0.7f);
            float Mix(Vector2 range) => Mathf.Lerp(range.x, range.y, progress);

            Vector3 back = Quaternion.Euler(0f, Mix(shot.Angle), 0f) * Vector3.back;
            m_camera.transform.position = back * Mix(shot.Distance) + Vector3.up * Mix(shot.Height);
            m_camera.transform.LookAt(Vector3.up * Mix(shot.LookHeight));
            m_camera.fieldOfView = Mix(shot.FieldOfView);

            float shake = m_shake * m_shakeDegrees;
            float time = m_seconds * 22f;
            Vector3 shakeAngles = new((Mathf.PerlinNoise(time, 0f) - 0.5f) * 2f, (Mathf.PerlinNoise(0f, time) - 0.5f) * 2f, Mathf.PerlinNoise(time, time) - 0.5f);
            m_camera.transform.Rotate(shakeAngles * shake + new Vector3(0f, 0f, Mix(shot.Roll)), Space.Self);
        }
    }
}
