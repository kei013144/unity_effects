using UnityEngine;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// スカートの骨を太ももの動きに付いて行かせ、足が布を突き抜けるのを減らす
    /// </summary>
    /// <remarks>Humanoid のモーションは人体の骨しか動かさないので、スカートや髪の骨は自分で動かす必要がある</remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10)]
    public sealed class SkirtFollow : MonoBehaviour
    {
        #region Inspector設定

        [Tooltip("スカートの骨の親になっている腰の骨")]
        [SerializeField] private Transform m_hips;

        [Tooltip("左右の太ももの骨。下のスカートの骨と同じ順番に並べる")]
        [SerializeField] private Transform[] m_thighs;

        [Tooltip("太ももに付いて行くスカートの骨")]
        [SerializeField] private Transform[] m_skirts;

        [Tooltip("付いて行く割合。0 で動かず、1 で太ももと同じだけ回る。突き抜けるときは上げる")]
        [SerializeField, Range(0f, 1.5f)] private float m_followRatio = 1f;

        #endregion

        #region メンバ変数

        private Quaternion[] m_thighRests;
        private Quaternion[] m_skirtRests;

        #endregion

        // Animator が動き出す前の、足をまっすぐ伸ばした姿勢を覚えておく
        private void Awake()
        {
            m_thighRests = new Quaternion[m_skirts.Length];
            m_skirtRests = new Quaternion[m_skirts.Length];
            for (int i = 0; i < m_skirts.Length; i++)
            {
                m_thighRests[i] = Quaternion.Inverse(m_hips.rotation) * m_thighs[i].rotation;
                m_skirtRests[i] = Quaternion.Inverse(m_hips.rotation) * m_skirts[i].rotation;
            }
        }

        // IK が足を曲げ終わったあとに動かす
        private void LateUpdate()
        {
            for (int i = 0; i < m_skirts.Length; i++)
            {
                Quaternion thigh = Quaternion.Inverse(m_hips.rotation) * m_thighs[i].rotation;
                Quaternion turn = Quaternion.SlerpUnclamped(Quaternion.identity, thigh * Quaternion.Inverse(m_thighRests[i]), m_followRatio);
                m_skirts[i].rotation = m_hips.rotation * turn * m_skirtRests[i];
            }
        }
    }
}
