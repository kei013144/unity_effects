using UnityEngine;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 決まった秒数に、キャラクターのモーションを切り替える
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-15)]
    public sealed class MotionSequence : MonoBehaviour
    {
        #region Inspector設定

        [Tooltip("動かすキャラクター")]
        [SerializeField] private Animator m_animator;

        [Tooltip("再生するモーション。秒数の小さい順に並べる")]
        [SerializeField] private MotionCue[] m_cues = { };

        #endregion

        #region メンバ変数

        private float m_seconds;
        private int m_next;

        #endregion

        // スローにしても切り替えの時刻がずれないように、実際の経過時間で進める
        private void Update()
        {
            m_seconds += Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            while (m_next < m_cues.Length && m_cues[m_next].Seconds <= m_seconds)
            {
                MotionCue cue = m_cues[m_next++];
                m_animator.CrossFadeInFixedTime(cue.State, cue.FadeSeconds, 0, cue.StartSeconds);
            }
        }
    }
}
