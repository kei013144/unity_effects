using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 鏡とガラスの場面の進行役。板を割り、時間を遅らせ、1本の長回しで破片の間を飛び回る
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-20)]
    public sealed class GlassDirector : MonoBehaviour
    {
        #region 定数

        private const float k_shakeDamping = 5f;
        private const float k_flashDamping = 3.5f;
        private static readonly int s_roomLightId = Shader.PropertyToID("_RoomLight");

        #endregion

        #region Inspector設定

        [Header("参照（必須）")]
        [Tooltip("撮影するカメラ")]
        [SerializeField] private Camera m_camera;

        [Tooltip("キャラクターを囲む板")]
        [SerializeField] private GlassPane[] m_panes;

        [Tooltip("割れ目から飛ぶ火花とガラスの粉。空なら出ない")]
        [SerializeField] private ImpactParticles m_particles;

        [Tooltip("蹴る足。当たった瞬間の火花をこの位置から出す。空なら蹴りの演出は起きない")]
        [SerializeField] private Transform m_kickFoot;

        [Header("進行（秒。時間を遅くしても進む実際の秒数）")]
        [Tooltip("板が割れる秒数。上の板と同じ順番に並べる")]
        [SerializeField] private float[] m_breakSeconds = { 15.9f, 15.95f, 16.0f, 7.08f, 7f, 7.08f, 16.0f, 15.95f };

        [Tooltip("時間の進む速さ。1 で普通、0 に近づけるほど止まって見える")]
        [SerializeField] private AnimationCurve m_timeScale = new(new Keyframe(0f, 1f), new Keyframe(7.1f, 1f), new Keyframe(7.3f, 0.02f),
            new Keyframe(15.7f, 0.02f), new Keyframe(15.9f, 0.7f), new Keyframe(16.05f, 0.7f), new Keyframe(16.3f, 0.02f), new Keyframe(24.3f, 0.02f), new Keyframe(25.2f, 1f));

        [Tooltip("蹴りが当たる秒数。ここで足元から火花が広がり、カメラが揺れる")]
        [SerializeField] private float m_kickSeconds = 15.92f;

        [Tooltip("板1枚の割れ目から出す火花の数")]
        [SerializeField, Range(0, 3000)] private int m_sparksPerPane = 900;

        [Tooltip("全体の長さ。過ぎるとシーンを読み直して最初に戻る")]
        [SerializeField] private float m_loopSeconds = 30f;

        [Header("カメラ")]
        [Tooltip("ピントを合わせる画面効果の入った Volume。空ならピントは動かさない")]
        [SerializeField] private Volume m_postProcess;

        [Tooltip("ピントを合わせ続ける骨。空なら、カメラが見る点に合わせる")]
        [SerializeField] private Transform m_focusTarget;

        [Tooltip("カメラが通る点。1本の滑らかな曲線でつなぐ")]
        [SerializeField] private CameraKey[] m_path =
        {
            new(0f, -26f, 1.2f, 1.42f, 1.34f, 0f, 30f),
            new(3.5f, 4f, 1.6f, 1.2f, 1.12f, 0f, 42f),
            new(7f, 16f, 1.95f, 0.8f, 0.98f, -2f, 48f),
            new(8.2f, 32f, 1.75f, 0.65f, 0.98f, -8f, 50f),
            new(10f, 140f, 2.5f, 0.45f, 1f, -20f, 52f),
            new(11.6f, 225f, 1.6f, 1.6f, 1.05f, 16f, 48f),
            new(13.6f, 325f, 1.35f, 1.6f, 1.2f, -8f, 42f),
            new(15.7f, 368f, 1.4f, 1.2f, 1.2f, 0f, 42f),
            new(17f, 480f, 2.9f, 0.3f, 1f, -30f, 56f),
            new(18.5f, 612f, 2.1f, 2f, 1f, 24f, 52f),
            new(20f, 745f, 3.1f, 0.9f, 1f, -26f, 48f),
            new(21.6f, 865f, 1.7f, 0.45f, 1.05f, 18f, 54f),
            new(23.6f, 1010f, 1.35f, 1.5f, 1.25f, -8f, 42f),
            new(25.6f, 1066f, 1.9f, 1.6f, 0.9f, -4f, 50f),
            new(30f, 1100f, 2.6f, 2.3f, 0.55f, 0f, 46f),
        };

        [Tooltip("カメラの目の前から破片をよける太さ（メートル）。小さいほど近くを破片がかすめる")]
        [SerializeField, Range(0f, 1f)] private float m_clearRadius = 0.26f;

        [Tooltip("割れる瞬間にカメラが揺れる大きさ（度）。0 で揺れない")]
        [SerializeField, Range(0f, 3f)] private float m_shakeDegrees = 1f;

        [Tooltip("割れる瞬間に照明を何倍まで強めるか。1 で変えない")]
        [SerializeField, Range(1f, 5f)] private float m_flash = 2.2f;

        #endregion

        #region メンバ変数

        private float m_seconds;
        private float m_shake;
        private float m_flashLevel;
        private float m_originalFixedDeltaTime;
        private DepthOfField m_depthOfField;

        #endregion

        private void OnEnable()
        {
            m_originalFixedDeltaTime = Time.fixedDeltaTime;

            // profile は複製なので、再生中に変えても元のアセットは変わらない
            if (m_postProcess != null)
                m_postProcess.profile.TryGet(out m_depthOfField);

            Shader.SetGlobalFloat(s_roomLightId, 1f);
        }

        // 遅くしたまま終わると、ほかのシーンまで遅くなってしまう
        private void OnDisable()
        {
            Time.timeScale = 1f;
            Time.fixedDeltaTime = m_originalFixedDeltaTime;
        }

        private void Update()
        {
            float deltaSeconds = Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            // 前のフレームの秒数を覚えてから、時間を進める
            float previousSeconds = m_seconds;
            m_seconds += deltaSeconds;
            m_shake *= Mathf.Exp(-k_shakeDamping * deltaSeconds);
            m_flashLevel *= Mathf.Exp(-k_flashDamping * deltaSeconds);
            for (int i = 0; i < m_panes.Length; i++)
            {
                // もう割れた板と、まだ割る時刻になっていない板は飛ばす
                if (previousSeconds >= m_breakSeconds[i] || m_seconds < m_breakSeconds[i])
                    continue;

                // このフレームで割る時刻になった
                m_panes[i].Shatter();
                EmitFromPane(m_panes[i]);
                m_shake = 1f;
                m_flashLevel = 1f;
            }

            if (previousSeconds < m_kickSeconds && m_seconds >= m_kickSeconds)
                EmitKick();

            Shader.SetGlobalFloat(s_roomLightId, 1f + m_flashLevel * (m_flash - 1f));
            Time.timeScale = Mathf.Clamp(m_timeScale.Evaluate(m_seconds), 0.0005f, 1f);

            // 物理の1回の刻みも一緒に縮める。そのままだと、遅くしたときに破片がかくかく動く
            float frameSeconds = Time.captureDeltaTime > 0f ? Time.captureDeltaTime : 1f / 60f;
            Time.fixedDeltaTime = Mathf.Max(Time.timeScale * frameSeconds, 0.0001f);
            MoveCamera();
            if (m_seconds >= m_loopSeconds && Time.captureDeltaTime <= 0f)
                SceneManager.LoadScene(gameObject.scene.buildIndex);
        }

        private void EmitFromPane(GlassPane pane)
        {
            if (m_particles == null)
                return;

            m_particles.BurstFromEdges(ImpactKind.Spark, pane.Edges, pane.ImpactPosition, pane.transform.forward, m_sparksPerPane);
            m_particles.BurstFromEdges(ImpactKind.Glint, pane.Edges, pane.ImpactPosition, pane.transform.forward, m_sparksPerPane);
        }

        private void EmitKick()
        {
            if (m_particles == null || m_kickFoot == null)
                return;

            m_shake = 1.6f;
            Vector3 toCamera = (m_camera.transform.position - m_kickFoot.position).normalized;
            m_particles.Burst(ImpactKind.Spark, m_kickFoot.position, toCamera, 5000);
        }

        private void MoveCamera()
        {
            CameraKey view = CameraKey.Evaluate(m_path, m_seconds);
            Vector3 back = Quaternion.Euler(0f, view.Angle, 0f) * Vector3.back;
            m_camera.transform.position = back * view.Distance + Vector3.up * view.Height;
            m_camera.transform.LookAt(Vector3.up * view.LookHeight);
            m_camera.fieldOfView = view.FieldOfView;
            if (m_depthOfField != null)
            {
                Vector3 focus = m_focusTarget != null ? m_focusTarget.position : Vector3.up * view.LookHeight;
                m_depthOfField.focusDistance.value = Vector3.Distance(m_camera.transform.position, focus) - 0.12f;
            }

            foreach (GlassPane pane in m_panes)
                pane.ClearView(m_camera.transform.position, m_camera.transform.forward, view.Distance * 0.75f, m_clearRadius);

            float shake = m_shake * m_shakeDegrees;
            float time = m_seconds * 22f;
            Vector3 shakeAngles = new((Mathf.PerlinNoise(time, 0f) - 0.5f) * 2f, (Mathf.PerlinNoise(0f, time) - 0.5f) * 2f, Mathf.PerlinNoise(time, time) - 0.5f);
            m_camera.transform.Rotate(shakeAngles * shake + new Vector3(0f, 0f, view.Roll), Space.Self);
        }
    }
}
