using UnityEngine;
using UnityEngine.InputSystem;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 地面の高さに合わせて前へ進み続けるキャラクターと、後を追うカメラ。A と D で曲がれる。砂を指定すると足跡を残す
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EndlessWalker : MonoBehaviour
    {
        #region Inspector設定

        [Header("参照（必須）")]
        [Tooltip("歩く、走るなどのモーションを再生する Animator。足跡を残すには Humanoid のモデルが必要")]
        [SerializeField] private Animator m_animator;

        [Tooltip("一緒に進むカメラ")]
        [SerializeField] private Camera m_camera;

        [Tooltip("歩く地面")]
        [SerializeField] private EndlessGround m_ground;

        [Header("参照（空でもよい）")]
        [Tooltip("足跡を残す砂。空なら足跡を残さない")]
        [SerializeField] private EndlessSand m_sand;

        [Header("歩き")]
        [Tooltip("再生する Animator のステート名")]
        [SerializeField] private string m_state = "WALK00_F";

        [Tooltip("モーションの再生速度。1 より大きいと、足の運びが速くなる")]
        [SerializeField, Range(0.5f, 2f)] private float m_motionSpeed = 1f;

        [Tooltip("進む速さ（メートル毎秒）。モーションの歩幅と合わないと、足が滑って見える")]
        [SerializeField, Range(0f, 15f)] private float m_speed = 0.85f;

        [Tooltip("A と D のキーで、1秒に曲がれる角度")]
        [SerializeField, Range(0f, 180f)] private float m_turnSpeed = 80f;

        [Tooltip("キーを押していないときに、左右へ蛇行する角速度（度毎秒）。0 でまっすぐ進む")]
        [SerializeField, Range(0f, 60f)] private float m_sway = 6f;

        [Tooltip("体を地面に沈める深さ（メートル）。足跡の深さと合わせる")]
        [SerializeField, Range(0f, 0.2f)] private float m_sink;

        [Header("カメラ")]
        [Tooltip("キャラクターから見たカメラの位置（メートル）")]
        [SerializeField] private Vector3 m_cameraOffset = new(1.4f, 1.6f, 3.6f);

        [Tooltip("キャラクターから見た、カメラが見る点（メートル）")]
        [SerializeField] private Vector3 m_cameraTarget = new(0f, 0.8f, 0f);

        [Tooltip("カメラが追いつく速さ。小さいほど、ゆったり遅れてついてくる")]
        [SerializeField, Range(1f, 20f)] private float m_cameraFollow = 4f;

        [Header("足")]
        [Tooltip("足首の骨から、かかとの裏までの高さ（メートル）")]
        [SerializeField] private float m_ankleHeight = 0.079f;

        [Tooltip("つま先の骨から、靴の先までの長さ（メートル）")]
        [SerializeField] private float m_toeLength = 0.045f;

        [Tooltip("かかとが、沈んだ地面からこの高さより低いとき、足が着いたとみなす（メートル）")]
        [SerializeField] private float m_landHeight = 0.05f;

        [Tooltip("足がこの速さより遅いとき、足が止まったとみなす（メートル毎秒）")]
        [SerializeField] private float m_landSpeed = 0.8f;

        #endregion

        #region メンバ変数

        private readonly Vector3[] m_lastHeels = new Vector3[2];
        private Quaternion m_cameraTurn;
        private float m_cameraHeight;

        #endregion

        private void Start()
        {
            m_animator.speed = m_motionSpeed;
            m_animator.Play(m_state);
            StandOnGround();
            m_cameraTurn = transform.rotation;
            m_cameraHeight = transform.position.y;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            float key = keyboard == null ? 0f : keyboard.dKey.ReadValue() - keyboard.aKey.ReadValue();
            float turn = key != 0f ? key * m_turnSpeed : Mathf.Sin(Time.time * 0.5f) * m_sway;
            transform.Rotate(0f, turn * Time.deltaTime, 0f);

            transform.position += m_speed * Time.deltaTime * transform.forward;
            StandOnGround();
        }

        // Animator が足を動かし終わったあとに踏む
        private void LateUpdate()
        {
            MoveCamera();
            if (m_sand == null)
                return;

            PressFoot(0, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes);
            PressFoot(1, HumanBodyBones.RightFoot, HumanBodyBones.RightToes);
        }

        private void StandOnGround()
        {
            Vector3 position = transform.position;
            position.y = m_ground.GetHeight(position.x, position.z) - m_sink;
            transform.position = position;
        }

        // 向きと高さは、少し遅れて追いかける。段差を上った瞬間に画面が揺れない
        private void MoveCamera()
        {
            float follow = 1f - Mathf.Exp(-m_cameraFollow * Time.deltaTime);
            m_cameraTurn = Quaternion.Slerp(m_cameraTurn, transform.rotation, follow);
            m_cameraHeight = Mathf.Lerp(m_cameraHeight, transform.position.y, follow);

            Vector3 center = new(transform.position.x, m_cameraHeight, transform.position.z);
            Vector3 position = center + m_cameraTurn * m_cameraOffset;
            position.y = Mathf.Max(position.y, m_ground.GetHeight(position.x, position.z) + 1.6f);
            Vector3 target = center + m_cameraTurn * m_cameraTarget;
            m_camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
        }

        private void PressFoot(int foot, HumanBodyBones ankleBone, HumanBodyBones toeBone)
        {
            Vector3 heel = m_animator.GetBoneTransform(ankleBone).position;
            Vector3 toe = m_animator.GetBoneTransform(toeBone).position;
            heel.y -= m_ankleHeight;
            toe += Vector3.ProjectOnPlane(toe - heel, Vector3.up).normalized * m_toeLength;

            Vector3 move = heel - m_lastHeels[foot];
            move.y = 0f;
            m_lastHeels[foot] = heel;

            // 足を前へ運ぶ間も踏むと、足跡ではなく1本の溝になる。着いて止まっている間だけ踏む
            float ground = m_ground.GetHeight(heel.x, heel.z) - m_sink;
            if (heel.y - ground < m_landHeight && move.magnitude < m_landSpeed * Time.deltaTime)
                m_sand.Press(foot, heel, toe);
        }
    }
}
