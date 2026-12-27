using System;
using UnityEngine;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 決まった秒数に再生するモーション
    /// </summary>
    [Serializable]
    public struct MotionCue
    {
        [Tooltip("再生を始める秒数。スロー中も進む実際の秒数")]
        public float Seconds;

        [Tooltip("再生する Animator のステート名")]
        public string State;

        [Tooltip("前のモーションから混ぜて移る秒数。0 でその瞬間に切り替わる")]
        public float FadeSeconds;
    }
}
