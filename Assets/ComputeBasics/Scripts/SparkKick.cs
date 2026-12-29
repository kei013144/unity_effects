using System.Threading;
using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 蹴りをくり返し、当たった瞬間に火花を出す
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SparkKick : MonoBehaviour
    {
        #region Inspector設定

        [Tooltip("蹴るキャラクター")]
        [SerializeField] private Animator m_animator;

        [Tooltip("蹴りのステート名")]
        [SerializeField] private string m_kickState = "WAIT04";

        [Tooltip("蹴りを始めてから当たるまでの秒数。モーションに合わせる")]
        [SerializeField] private float m_hitSeconds = 1.2f;

        [Tooltip("当たってから待機に戻るまでの秒数")]
        [SerializeField] private float m_afterSeconds = 1.2f;

        [Tooltip("待機に戻ってから次に蹴るまでの秒数")]
        [SerializeField] private float m_restSeconds = 0.8f;

        [Tooltip("火花を出す部品")]
        [SerializeField] private SparkEmitter m_sparks;

        [Tooltip("当たる場所。青い矢印（Z）の向きに火花が飛びやすい")]
        [SerializeField] private Transform m_impactPoint;

        [Tooltip("火花の色。1 より大きくすると、Bloom で光って見える")]
        [SerializeField, ColorUsage(false, true)] private Color m_color = new(9f, 4.2f, 1.2f);

        [Tooltip("1回に出す火花の数")]
        [SerializeField] private int m_count = 2000;

        [Tooltip("当たった瞬間だけ周りを照らすライト")]
        [SerializeField] private Light m_flash;

        [Tooltip("光った瞬間の明るさ")]
        [SerializeField] private float m_flashIntensity = 12f;

        #endregion

        private async Awaitable Start()
        {
            // シーンを切り替えたときなどに、待っている途中でも処理を終わらせるための合図
            CancellationToken token = destroyCancellationToken;

            m_flash.intensity = 0f;
            while (true)
            {
                // 少し間をおいてから、蹴り始める
                await Awaitable.WaitForSecondsAsync(m_restSeconds, token);
                m_animator.CrossFadeInFixedTime(m_kickState, 0.2f, 0, 0f);

                // 足が柱に届くまで待って、火花を飛ばし、ライトを光らせる
                await Awaitable.WaitForSecondsAsync(m_hitSeconds, token);
                m_sparks.Burst(m_impactPoint.position, m_impactPoint.forward, m_color, m_count);
                m_flash.intensity = m_flashIntensity;

                // 蹴り終わるまで待って、立ち姿に戻す
                await Awaitable.WaitForSecondsAsync(m_afterSeconds, token);
                m_animator.CrossFadeInFixedTime("Idle", 0.5f);
            }
        }

        private void Update()
        {
            // 0.1 秒ごとに約3分の1まで暗くなる
            m_flash.intensity *= Mathf.Exp(-10f * Time.deltaTime);
        }
    }
}
