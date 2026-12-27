using System.Collections.Generic;
using UnityEngine;

namespace UnityEffects.Grassland
{
    /// <summary>
    /// 髪と服の骨を、草と同じ風で揺らす。骨の先に重りがあるとみなし、元の形に戻るばねと風の力で動かす
    /// </summary>
    /// <remarks>SkirtFollow がスカートを太ももに合わせたあと、草を配置する前に動かす</remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(20)]
    public sealed class CharacterWind : MonoBehaviour
    {
        #region 定数

        // 1回の計算で進める時間の上限（秒）。長いとばねが暴れる
        private const float k_stepSeconds = 1f / 120f;

        // 最初の1コマから風になびいているように、先に進めておく時間（秒）
        private const float k_warmupSeconds = 3f;

        // 体の形とみなすカプセル。始まりの骨、終わりの骨、半径（m）
        private static readonly (HumanBodyBones From, HumanBodyBones To, float Radius)[] s_bodyShapes =
        {
            (HumanBodyBones.Hips, HumanBodyBones.Neck, 0.105f),
            (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.075f),
            (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.075f),
            (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 0.055f),
            (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 0.055f),
            (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.045f),
            (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.045f),
            (HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.045f),
            (HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.045f),
        };

        #endregion

        #region Inspector設定

        [Header("参照（必須）")]
        [Tooltip("風を決めている草原")]
        [SerializeField] private GrassField m_grass;

        [Tooltip("体の位置を調べる Animator")]
        [SerializeField] private Animator m_animator;

        [Header("揺れ")]
        [Tooltip("揺らす骨。髪、袖、スカート、裾、リボンの付け根を入れる")]
        [SerializeField] private WindChain[] m_chains = { };

        [Tooltip("揺れが収まる速さ。小さいほど長く揺れ続ける")]
        [SerializeField, Range(0.5f, 20f)] private float m_damping = 9f;

        [Tooltip("風の乱れ。0 で同じ向きに流れ、大きいほど毛束ごとにばらばらに揺れる")]
        [SerializeField, Range(0f, 2f)] private float m_turbulence = 0.45f;

        #endregion

        #region メンバ変数

        private Bone[] m_bones;
        private Transform[] m_shapeStarts;
        private Transform[] m_shapeEnds;
        private float m_seconds;
        private bool m_isWarm;

        #endregion

        private void Awake()
        {
            m_shapeStarts = new Transform[s_bodyShapes.Length];
            m_shapeEnds = new Transform[s_bodyShapes.Length];
            for (int i = 0; i < s_bodyShapes.Length; i++)
            {
                m_shapeStarts[i] = m_animator.GetBoneTransform(s_bodyShapes[i].From);
                m_shapeEnds[i] = m_animator.GetBoneTransform(s_bodyShapes[i].To);
            }

            List<Bone> bones = new();
            for (int chain = 0; chain < m_chains.Length; chain++)
            {
                Vector3 offset = Vector3.down * 0.05f;
                for (Transform bone = m_chains[chain].Root; bone != null; bone = bone.childCount > 0 ? bone.GetChild(0) : null)
                {
                    // 先端の骨には子がないので、手前の骨と同じ向きに少し伸ばした点を先とみなす
                    offset = bone.childCount > 0 ? bone.GetChild(0).position - bone.position : offset * 0.8f;
                    bones.Add(new Bone(bone, chain, offset, GetRestRadii(bone.position + offset)));
                }
            }

            m_bones = bones.ToArray();

            // 長くなびいた髪が、元の範囲の外に出ても消えないようにする
            foreach (SkinnedMeshRenderer skin in GetComponentsInChildren<SkinnedMeshRenderer>())
                skin.updateWhenOffscreen = true;
        }

        // Animator は人体の骨しか書き直さない。前のコマの揺れが積み重ならないように、毎回元へ戻す
        private void Update()
        {
            foreach (Bone bone in m_bones)
                bone.Transform.localRotation = bone.RestRotation;
        }

        private void LateUpdate()
        {
            foreach (Bone bone in m_bones)
                bone.PoseRotation = bone.Transform.localRotation;

            if (!m_isWarm)
            {
                m_isWarm = true;
                foreach (Bone bone in m_bones)
                    bone.Tip = bone.Transform.TransformPoint(bone.TipOffset);
                Simulate(k_warmupSeconds);
            }

            Simulate(Mathf.Min(Time.deltaTime, 0.05f));
        }

        private void Simulate(float seconds)
        {
            int steps = Mathf.CeilToInt(seconds / k_stepSeconds - 1e-3f);
            for (int step = 0; step < steps; step++)
            {
                float stepSeconds = seconds / steps;
                m_seconds += stepSeconds;
                foreach (Bone bone in m_bones)
                    MoveBone(bone, stepSeconds);
            }
        }

        private void MoveBone(Bone bone, float stepSeconds)
        {
            WindChain chain = m_chains[bone.Chain];
            bone.Transform.localRotation = bone.PoseRotation;
            Vector3 root = bone.Transform.position;
            Vector3 rest = bone.Transform.TransformPoint(bone.TipOffset) - root;
            float length = rest.magnitude;

            Vector3 force = (root + rest - bone.Tip) * chain.Stiffness + GetWind(bone) * chain.WindScale;
            Vector3 velocity = (bone.Velocity + force * stepSeconds) * Mathf.Exp(-m_damping * stepSeconds);
            Vector3 tip = PushOutOfBody(bone.Tip + velocity * stepSeconds, bone.RestRadii);

            // 骨は伸びないので、長さをそろえて向きだけを使う
            Vector3 direction = Vector3.RotateTowards(rest / length, (tip - root).normalized, chain.MaxAngle * Mathf.Deg2Rad, 0f);
            tip = root + direction * length;
            bone.Velocity = (tip - bone.Tip) / stepSeconds;
            bone.Tip = tip;
            bone.Transform.rotation = Quaternion.FromToRotation(rest, direction) * bone.Transform.rotation;
        }

        private Vector3 GetWind(Bone bone)
        {
            Vector3 wind = m_grass.GetWind(bone.Tip);
            float strength = wind.magnitude;
            Vector3 across = Vector3.Cross(Vector3.up, wind);

            // 乱れは時間とともに骨の先へ流れる。波打って見えるのはこのため
            float phase = m_seconds * 1.8f + bone.Tip.y * 3.5f;
            float sway = WindGust.SmoothNoise(phase, bone.Chain * 7.3f, 41) * 2f - 1f;
            float lift = WindGust.SmoothNoise(phase * 1.3f, bone.Chain * 5.1f, 42) * 2f - 1f;
            return wind * (1f + 0.5f * lift * m_turbulence) + across * (0.6f * sway * m_turbulence) + Vector3.up * (strength * (0.15f + 0.3f * lift * m_turbulence));
        }

        private Vector3 PushOutOfBody(Vector3 point, float[] radii)
        {
            for (int i = 0; i < s_bodyShapes.Length; i++)
            {
                Vector3 away = point - GetClosestPoint(i, point);
                float distance = away.magnitude;
                if (distance < radii[i] && distance > 1e-5f)
                    point += away * (radii[i] / distance - 1f);
            }

            return point;
        }

        // もともと体に近い布は、その距離までは近づいてよいことにする。そうしないと、風がなくても膨らんでしまう
        private float[] GetRestRadii(Vector3 tip)
        {
            float[] radii = new float[s_bodyShapes.Length];
            for (int i = 0; i < radii.Length; i++)
                radii[i] = Mathf.Min(s_bodyShapes[i].Radius, Vector3.Distance(tip, GetClosestPoint(i, tip)) * 0.95f);
            return radii;
        }

        private Vector3 GetClosestPoint(int shape, Vector3 point)
        {
            Vector3 start = m_shapeStarts[shape].position;
            Vector3 line = m_shapeEnds[shape].position - start;
            return start + line * Mathf.Clamp01(Vector3.Dot(point - start, line) / Mathf.Max(line.sqrMagnitude, 1e-6f));
        }

        /// <summary>
        /// 揺らす骨1本の状態
        /// </summary>
        private sealed class Bone
        {
            public readonly Transform Transform;
            public readonly int Chain;
            public readonly Vector3 TipOffset;
            public readonly Quaternion RestRotation;
            public readonly float[] RestRadii;
            public Quaternion PoseRotation;
            public Vector3 Tip;
            public Vector3 Velocity;

            public Bone(Transform transform, int chain, Vector3 offset, float[] restRadii)
            {
                Transform = transform;
                Chain = chain;
                TipOffset = transform.InverseTransformPoint(transform.position + offset);
                RestRotation = transform.localRotation;
                RestRadii = restRadii;
            }
        }
    }
}
