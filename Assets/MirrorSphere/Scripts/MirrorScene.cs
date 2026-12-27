using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace UnityEffects.MirrorSphere
{
    /// <summary>
    /// 並べた物体の形と色を GPU に渡し、シェーダーからレイを飛ばせるようにする
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class MirrorScene : MonoBehaviour
    {
        #region 定数

        private static readonly int s_accelStructId = Shader.PropertyToID("_SceneAccelStruct");
        private static readonly int s_surfacesId = Shader.PropertyToID("_Surfaces");
        private static readonly int s_colorId = Shader.PropertyToID("_Color");
        private static readonly int s_reflectanceId = Shader.PropertyToID("_Reflectance");
        private static readonly int s_isFloorId = Shader.PropertyToID("_IsFloor");

        #endregion

        #region Inspector設定

        [Tooltip("鏡に映す物体。MirrorSphere シェーダーのマテリアルを付けておく")]
        [SerializeField] private Renderer[] m_renderers;

        #endregion

        #region メンバ変数

        private RayTracingAccelerationStructure m_accelStruct;
        private GraphicsBuffer m_surfaces;

        #endregion

        // MirrorSphere.shader の Surface と並びを合わせる
        [StructLayout(LayoutKind.Sequential)]
        private struct Surface
        {
            public Vector3 Color;
            public float Reflectance;
            public Vector3 Center;
            public float IsFloor;
        }

        private void OnEnable()
        {
            if (!SystemInfo.supportsInlineRayTracing || m_renderers == null || m_renderers.Length == 0)
                return;

            m_accelStruct = new RayTracingAccelerationStructure();
            for (int i = 0; i < m_renderers.Length; i++)
                m_accelStruct.AddInstance(m_renderers[i], new[] { RayTracingSubMeshFlags.Enabled }, false, false, 0xFF, (uint)i);

            m_surfaces = new GraphicsBuffer(GraphicsBuffer.Target.Structured, m_renderers.Length, Marshal.SizeOf<Surface>());
        }

        private void OnDisable()
        {
            m_accelStruct?.Dispose();
            m_accelStruct = null;
            m_surfaces?.Dispose();
            m_surfaces = null;
        }

        private void LateUpdate()
        {
            if (m_accelStruct == null)
                return;

            Surface[] surfaces = new Surface[m_renderers.Length];
            for (int i = 0; i < m_renderers.Length; i++)
            {
                Material material = m_renderers[i].sharedMaterial;
                Color color = material.GetColor(s_colorId).linear;
                surfaces[i] = new Surface
                {
                    Color = new Vector3(color.r, color.g, color.b),
                    Reflectance = material.GetFloat(s_reflectanceId),
                    Center = m_renderers[i].transform.position,
                    IsFloor = material.GetFloat(s_isFloorId),
                };
                m_accelStruct.UpdateInstanceTransform(m_renderers[i]);
            }

            m_surfaces.SetData(surfaces);
            m_accelStruct.Build();
            Shader.SetGlobalBuffer(s_surfacesId, m_surfaces);
            Shader.SetGlobalRayTracingAccelerationStructure(s_accelStructId, m_accelStruct);
        }
    }
}
