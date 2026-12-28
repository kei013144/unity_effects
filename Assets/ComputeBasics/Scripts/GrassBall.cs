using UnityEngine;
using UnityEngine.InputSystem;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 草原を転がり続けるボールと、後ろを追うカメラ。A と D で曲がれる
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GrassBall : MonoBehaviour
    {
        #region Inspector設定

        [Tooltip("転がる見た目。この Transform を回す")]
        [SerializeField] private Transform m_ball;

        [Tooltip("後ろを追うカメラ")]
        [SerializeField] private Camera m_camera;

        [Tooltip("転がる地面。空なら高さ 0 の平らな地面とみなす")]
        [SerializeField] private EndlessGround m_ground;

        [Tooltip("進む速さ（メートル毎秒）")]
        [SerializeField, Range(0f, 40f)] private float m_speed = 7f;

        [Tooltip("ボールの半径（メートル）")]
        [SerializeField, Range(0.1f, 2f)] private float m_radius = 0.5f;

        [Tooltip("1秒に曲がれる角度")]
        [SerializeField, Range(0f, 180f)] private float m_turnSpeed = 80f;

        [Tooltip("キーを押していないときに、左右へ蛇行する角速度（度毎秒）。0 でまっすぐ進む")]
        [SerializeField, Range(0f, 60f)] private float m_sway = 14f;

        [Tooltip("ボールから見たカメラの位置（メートル）")]
        [SerializeField] private Vector3 m_cameraOffset = new(0f, 2.2f, -5f);

        [Tooltip("カメラが追いつく速さ。小さいほど、ゆったり遅れてついてくる")]
        [SerializeField, Range(1f, 20f)] private float m_cameraFollow = 4f;

        #endregion

        #region メンバ変数

        private Quaternion m_cameraTurn;
        private float m_cameraHeight;

        #endregion

        private void Start()
        {
            m_cameraTurn = transform.rotation;
            StandOnGround();
            m_cameraHeight = transform.position.y;
            MoveCamera();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            float key = keyboard == null ? 0f : keyboard.dKey.ReadValue() - keyboard.aKey.ReadValue();
            float turn = key != 0f ? key * m_turnSpeed : Mathf.Sin(Time.time * 0.6f) * m_sway;
            transform.Rotate(0f, turn * Time.deltaTime, 0f);

            float distance = m_speed * Time.deltaTime;
            transform.position += transform.forward * distance;
            StandOnGround();

            // 進んだ距離を半径で割ると、転がった角度（ラジアン）になる
            m_ball.Rotate(transform.right, distance / m_radius * Mathf.Rad2Deg, Space.World);
        }

        private void LateUpdate()
        {
            float follow = 1f - Mathf.Exp(-m_cameraFollow * Time.deltaTime);
            m_cameraTurn = Quaternion.Slerp(m_cameraTurn, transform.rotation, follow);
            m_cameraHeight = Mathf.Lerp(m_cameraHeight, transform.position.y, follow);
            MoveCamera();
        }

        private void StandOnGround()
        {
            Vector3 position = transform.position;
            position.y = GetGroundHeight(position) + m_radius;
            transform.position = position;
        }

        private void MoveCamera()
        {
            Vector3 center = new(transform.position.x, m_cameraHeight, transform.position.z);
            Vector3 position = center + m_cameraTurn * m_cameraOffset;

            // 丘の中へもぐらないようにする
            position.y = Mathf.Max(position.y, GetGroundHeight(position) + 1f);
            Vector3 target = center + m_cameraTurn * new Vector3(0f, 0.6f, 4f);
            m_camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
        }

        private float GetGroundHeight(Vector3 position) => m_ground != null ? m_ground.GetHeight(position.x, position.z) : 0f;
    }
}
