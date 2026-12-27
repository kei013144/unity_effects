using UnityEffects.SandDissolve;
using UnityEngine;
using UnityEngine.InputSystem;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// レーザーが上から通り過ぎた所から体が光る立方体に分かれ、足元から元の姿へ組み上がる
    /// </summary>
    /// <remarks>立方体の位置は経過時間だけから計算する。何度再生しても同じ動きになる</remarks>
    [DisallowMultipleComponent]
    public sealed class LaserRebuild : MonoBehaviour
    {
        #region 定数

        private static readonly int s_solidVoxelsId = Shader.PropertyToID("_SolidVoxels");
        private static readonly int s_voxelColorsId = Shader.PropertyToID("_VoxelColors");
        private static readonly int s_voxelOriginId = Shader.PropertyToID("_VoxelOrigin");
        private static readonly int s_voxelCountId = Shader.PropertyToID("_VoxelCount");
        private static readonly int s_voxelSizeId = Shader.PropertyToID("_VoxelSize");
        private static readonly int s_bodyCenterId = Shader.PropertyToID("_BodyCenter");
        private static readonly int s_scanColorId = Shader.PropertyToID("_ScanColor");
        private static readonly int s_scanWidthId = Shader.PropertyToID("_ScanWidth");
        private static readonly int s_scanTimesId = Shader.PropertyToID("_ScanTimes");
        private static readonly int s_flySecondsId = Shader.PropertyToID("_FlySeconds");
        private static readonly int s_flyDistanceId = Shader.PropertyToID("_FlyDistance");

        #endregion

        #region Inspector設定

        [Header("参照（必須）")]
        [Tooltip("分解されていく体のシェーダー（ScanBody）")]
        [SerializeField] private Shader m_bodyShader;

        [Tooltip("立方体のシェーダー（ScanVoxels）")]
        [SerializeField] private Shader m_voxelShader;

        [Tooltip("体を横切るレーザー。空なら光の筋を描かない")]
        [SerializeField] private LineRenderer m_scanLine;

        [Header("時間")]
        [Tooltip("始まるまでの秒数")]
        [SerializeField, Min(0f)] private float m_delaySeconds = 1.2f;

        [Tooltip("頭から足まで分解する秒数")]
        [SerializeField, Min(0.1f)] private float m_scanSeconds = 2.2f;

        [Tooltip("全部が立方体になってから、組み立てを始めるまでの秒数")]
        [SerializeField, Min(0f)] private float m_holdSeconds = 1f;

        [Tooltip("足から頭まで組み立てる秒数")]
        [SerializeField, Min(0.1f)] private float m_rebuildSeconds = 2.2f;

        [Tooltip("元の姿に戻ってから、もう一度始めるまでの秒数。0 で1回だけ")]
        [SerializeField, Min(0f)] private float m_restartSeconds = 1.5f;

        [Header("立方体")]
        [Tooltip("身長を何個の立方体に分けるか。上げると細かく、数は3乗で増える")]
        [SerializeField, Range(24, 128)] private int m_voxelResolution = 72;

        [Tooltip("1個の立方体が離れきるまでの秒数")]
        [SerializeField, Range(0.1f, 2f)] private float m_flySeconds = 0.9f;

        [Tooltip("外へ広がる距離（メートル）")]
        [SerializeField, Range(0f, 1.5f)] private float m_flyDistance = 0.45f;

        [Tooltip("光の色")]
        [SerializeField, ColorUsage(false, true)] private Color m_scanColor = new(0.05f, 1.1f, 3f);

        #endregion

        #region メンバ変数

        private PosedBody m_body;
        private Material m_voxelMaterial;
        private GraphicsBuffer m_solidBuffer;
        private GraphicsBuffer m_colorBuffer;
        private float m_seconds;
        private float m_bottomY;
        private float m_topY;
        private Bounds m_drawBounds;

        #endregion

        private float RebuildStart => m_scanSeconds + m_holdSeconds;

        private float EndSeconds => RebuildStart + m_rebuildSeconds;

        private void OnEnable()
        {
            m_seconds = -m_delaySeconds;
            m_voxelMaterial = new Material(m_voxelShader) { hideFlags = HideFlags.HideAndDontSave };
            SetScanLine(false, 0f);
        }

        private void OnDisable()
        {
            EndEffect();
            Destroy(m_voxelMaterial);
        }

        private void LateUpdate()
        {
            m_seconds += Time.deltaTime;
            bool isSpacePressed = Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
            bool isLoopEnd = m_restartSeconds > 0f && m_seconds > EndSeconds + m_restartSeconds;
            if (isSpacePressed || isLoopEnd)
            {
                EndEffect();
                m_seconds = 0f;
            }

            if (m_seconds < 0f)
                return;

            if (m_seconds >= EndSeconds)
            {
                EndEffect();
                return;
            }

            if (m_body == null)
                BeginEffect();

            bool isScanning = m_seconds < RebuildStart;
            float progress = isScanning ? 1f - m_seconds / m_scanSeconds : (m_seconds - RebuildStart) / m_rebuildSeconds;
            float planeY = Mathf.LerpUnclamped(m_bottomY, m_topY, Mathf.Max(progress, -0.05f));
            PosedBody.HideAbove(planeY);
            SetScanLine(progress >= 0f, planeY);

            m_voxelMaterial.SetVector(s_scanTimesId, new Vector4(m_seconds, m_scanSeconds, RebuildStart, m_rebuildSeconds));
            RenderParams renderParams = new(m_voxelMaterial)
            {
                worldBounds = m_drawBounds,
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On,
                receiveShadows = true,
            };
            Graphics.RenderPrimitives(renderParams, MeshTopology.Triangles, m_solidBuffer.count * 36);
        }

        private void BeginEffect()
        {
            m_body = new PosedBody(gameObject);
            m_body.Freeze(m_bodyShader);
            foreach (Material material in m_body.Materials)
            {
                material.SetColor(s_scanColorId, m_scanColor);
                material.SetFloat(s_scanWidthId, 0.03f);
            }

            SandBodyVoxels voxels = m_body.CreateVoxels(m_voxelResolution);
            m_solidBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, voxels.SolidIndices.Length, sizeof(uint));
            m_solidBuffer.SetData(voxels.SolidIndices);
            m_colorBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, voxels.Colors.Length, sizeof(uint));
            m_colorBuffer.SetData(voxels.Colors);

            m_bottomY = voxels.Origin.y;
            m_topY = m_bottomY + voxels.Count.y * voxels.VoxelSize;
            m_drawBounds = m_body.Bounds;
            m_drawBounds.Expand(m_flyDistance * 4f + 1f);

            m_voxelMaterial.SetBuffer(s_solidVoxelsId, m_solidBuffer);
            m_voxelMaterial.SetBuffer(s_voxelColorsId, m_colorBuffer);
            m_voxelMaterial.SetVector(s_voxelOriginId, voxels.Origin);
            m_voxelMaterial.SetVector(s_voxelCountId, (Vector3)voxels.Count);
            m_voxelMaterial.SetFloat(s_voxelSizeId, voxels.VoxelSize);
            m_voxelMaterial.SetVector(s_bodyCenterId, m_body.Bounds.center);
            m_voxelMaterial.SetColor(s_scanColorId, m_scanColor);
            m_voxelMaterial.SetFloat(s_flySecondsId, m_flySeconds);
            m_voxelMaterial.SetFloat(s_flyDistanceId, m_flyDistance);
        }

        private void EndEffect()
        {
            m_body?.Restore();
            m_body = null;
            m_solidBuffer?.Release();
            m_solidBuffer = null;
            m_colorBuffer?.Release();
            m_colorBuffer = null;
            SetScanLine(false, 0f);
        }

        private void SetScanLine(bool isVisible, float y)
        {
            if (m_scanLine == null)
                return;

            m_scanLine.enabled = isVisible;
            if (!isVisible)
            {
                StageRayTracing.ClearLaser();
                return;
            }

            m_scanLine.useWorldSpace = true;
            m_scanLine.positionCount = 2;
            Vector3 center = transform.position;
            Vector3 start = new(center.x - 1.1f, y, center.z - 0.25f);
            Vector3 end = new(center.x + 1.1f, y, center.z - 0.25f);
            m_scanLine.SetPosition(0, start);
            m_scanLine.SetPosition(1, end);
            StageRayTracing.SetLaser(start, end, m_scanColor * 0.35f, 0.008f);
        }
    }
}
