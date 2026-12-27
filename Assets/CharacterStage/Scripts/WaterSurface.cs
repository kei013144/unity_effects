using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 足元に張った浅い水。落ちた水滴の波を計算し、水面と水底の光の模様をシェーダーに渡す
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshRenderer))]
    [DefaultExecutionOrder(20)]
    public sealed class WaterSurface : MonoBehaviour
    {
        #region 定数

        // WaterSimulation.compute の MAX_RIPPLES と合わせる
        private const int k_maxRipples = 32;

        // 水面のマス目の数（1辺）。コンピュートシェーダーが 64 マスずつ処理するカーネルがあるので 64 の倍数にする
        private const int k_gridSize = 1024;

        // 計算の刻み。長くすると、波が1マスより先へ進んで計算が壊れる
        private const float k_stepSeconds = 1f / 240f;
        private const int k_maxStepsPerFrame = 12;

        // うねりの元になる、ゆるやかなへこみを1秒に加える数
        private const float k_swellsPerSecond = 24f;

        private static readonly int s_waterId = Shader.PropertyToID("_Water");
        private static readonly int s_waterRwId = Shader.PropertyToID("_WaterRW");
        private static readonly int s_photonsId = Shader.PropertyToID("_Photons");
        private static readonly int s_impulsesId = Shader.PropertyToID("_Impulses");
        private static readonly int s_surfaceId = Shader.PropertyToID("_WaterSurface");
        private static readonly int s_surfaceRwId = Shader.PropertyToID("_WaterSurfaceRW");
        private static readonly int s_ripplesId = Shader.PropertyToID("_Ripples");
        private static readonly int s_rippleCountId = Shader.PropertyToID("_RippleCount");
        private static readonly int s_obstaclesId = Shader.PropertyToID("_Obstacles");
        private static readonly int s_obstacleCountId = Shader.PropertyToID("_ObstacleCount");
        private static readonly int s_originId = Shader.PropertyToID("_WaterOrigin");
        private static readonly int s_sizeId = Shader.PropertyToID("_WaterSize");
        private static readonly int s_cellSizeId = Shader.PropertyToID("_WaterCellSize");
        private static readonly int s_gridSizeId = Shader.PropertyToID("_WaterGridSize");
        private static readonly int s_depthId = Shader.PropertyToID("_WaterDepth");
        private static readonly int s_floorYId = Shader.PropertyToID("_FloorY");
        private static readonly int s_waveSpeedId = Shader.PropertyToID("_WaveSpeed");
        private static readonly int s_dampingId = Shader.PropertyToID("_Damping");
        private static readonly int s_stepSecondsId = Shader.PropertyToID("_StepSeconds");
        private static readonly int s_lightTravelId = Shader.PropertyToID("_LightTravel");

        private static readonly HumanBodyBones[] s_footBones = { HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightFoot, HumanBodyBones.RightToes };

        #endregion

        #region Inspector設定

        [Header("参照（必須）")]
        [Tooltip("波と光の模様を計算する WaterSimulation.compute")]
        [SerializeField] private ComputeShader m_computeShader;

        [Tooltip("水底を照らすライト。向きを変えると、光の模様のゆがみ方が変わる")]
        [SerializeField] private Light m_light;

        [Tooltip("水に立つキャラクター。足の周りで波が跳ね返る。空なら波は素通りする")]
        [SerializeField] private Animator m_character;

        [Header("水")]
        [Tooltip("床の高さ（ワールド座標の Y）。水の深さは、この物体の高さとの差で決まる")]
        [SerializeField] private float m_floorY;

        [Tooltip("波を計算する範囲の1辺（メートル）。広げると遠くまで波が立つが、細かい波は消える")]
        [SerializeField, Min(1f)] private float m_areaSize = 8f;

        [Tooltip("奥の端の Z 座標（メートル）。壁に合わせると、波が壁で跳ね返る")]
        [SerializeField] private float m_backZ = 3.9f;

        [Tooltip("波が広がる速さ（m/s）。浅い水ほど遅い。深さ 0.1 m で 1 くらい")]
        [SerializeField, Range(0.1f, 1.2f)] private float m_waveSpeed = 0.9f;

        [Tooltip("波の弱まりやすさ。上げるほど早く静かな水面に戻る")]
        [SerializeField, Range(0f, 5f)] private float m_damping = 0.5f;

        [Tooltip("いつも立っている小さなうねりの高さ（メートル）。0 で鏡のような水面になり、水底の光の網目も消える")]
        [SerializeField, Range(0f, 0.01f)] private float m_swellHeight = 0.0025f;

        [Tooltip("足の周りで波を跳ね返す円の半径（メートル）")]
        [SerializeField, Range(0f, 0.2f)] private float m_footRadius = 0.045f;

        #endregion

        #region メンバ変数

        private readonly Vector4[] m_ripples = new Vector4[k_maxRipples];
        private readonly Vector4[] m_obstacles = new Vector4[4];
        private RenderTexture m_current;
        private RenderTexture m_next;
        private RenderTexture m_surface;
        private GraphicsBuffer m_photons;
        private GraphicsBuffer m_impulses;
        private MaterialPropertyBlock m_properties;
        private int m_rippleCount;
        private float m_leftoverSeconds;
        private float m_pendingSwells;
        private System.Random m_random;
        private int m_addKernel;
        private int m_propagateKernel;
        private int m_clearKernel;
        private int m_causticsKernel;
        private int m_resolveKernel;

        #endregion

        /// <summary>
        /// 水面の高さ（ワールド座標の Y）
        /// </summary>
        public float SurfaceY => transform.position.y;

        private Vector2 Origin => new(transform.position.x - m_areaSize * 0.5f, m_backZ - m_areaSize);

        /// <summary>
        /// GPU で動く雨粒が水面に波を書き込めるように、書き込み先と範囲を渡す
        /// </summary>
        public void BindImpulses(ComputeShader shader, int kernel)
        {
            shader.SetBuffer(kernel, s_impulsesId, m_impulses);
            shader.SetVector(s_originId, Origin);
            shader.SetFloat(s_cellSizeId, m_areaSize / k_gridSize);
            shader.SetInt(s_gridSizeId, k_gridSize);
        }

        /// <summary>
        /// 水面をへこませて波を起こす。1フレームに受け付けるのは 32 個まで
        /// </summary>
        public void AddRipple(Vector2 xz, float depth, float radius)
        {
            if (m_rippleCount < k_maxRipples)
                m_ripples[m_rippleCount++] = new Vector4(xz.x, xz.y, depth, radius);
        }

        private void OnEnable()
        {
            m_addKernel = m_computeShader.FindKernel("AddRipples");
            m_propagateKernel = m_computeShader.FindKernel("Propagate");
            m_clearKernel = m_computeShader.FindKernel("ClearPhotons");
            m_causticsKernel = m_computeShader.FindKernel("CastCaustics");
            m_resolveKernel = m_computeShader.FindKernel("Resolve");
            m_current = CreateTexture(GraphicsFormat.R32G32_SFloat, false);
            m_next = CreateTexture(GraphicsFormat.R32G32_SFloat, false);
            m_surface = CreateTexture(GraphicsFormat.R16G16B16A16_SFloat, true);
            m_photons = new GraphicsBuffer(GraphicsBuffer.Target.Structured, k_gridSize * k_gridSize, sizeof(int));
            m_impulses = new GraphicsBuffer(GraphicsBuffer.Target.Structured, k_gridSize * k_gridSize, sizeof(int));
            m_impulses.SetData(new int[k_gridSize * k_gridSize]);
            m_properties = new MaterialPropertyBlock();
            m_rippleCount = 0;
            m_leftoverSeconds = 0f;
            m_pendingSwells = 0f;
            m_random = new System.Random(1);
        }

        private void OnDisable()
        {
            Release(ref m_current);
            Release(ref m_next);
            Release(ref m_surface);
            m_photons?.Dispose();
            m_photons = null;
            m_impulses?.Dispose();
            m_impulses = null;
        }

        // 足の位置は、IK が姿勢を決め終わったあとに読む
        private void LateUpdate()
        {
            Vector2 origin = Origin;
            SetParameters(origin);
            AddSwells(origin);

            m_computeShader.SetVectorArray(s_ripplesId, m_ripples);
            m_computeShader.SetInt(s_rippleCountId, m_rippleCount);
            m_computeShader.SetTexture(m_addKernel, s_waterRwId, m_current);
            m_computeShader.SetBuffer(m_addKernel, s_impulsesId, m_impulses);
            DispatchGrid(m_addKernel);
            m_rippleCount = 0;

            m_leftoverSeconds += Time.deltaTime;
            int steps = Mathf.Min((int)(m_leftoverSeconds / k_stepSeconds), k_maxStepsPerFrame);
            m_leftoverSeconds = steps == k_maxStepsPerFrame ? 0f : m_leftoverSeconds - steps * k_stepSeconds;
            for (int i = 0; i < steps; i++)
            {
                m_computeShader.SetTexture(m_propagateKernel, s_waterId, m_current);
                m_computeShader.SetTexture(m_propagateKernel, s_waterRwId, m_next);
                DispatchGrid(m_propagateKernel);
                (m_current, m_next) = (m_next, m_current);
            }

            m_computeShader.SetBuffer(m_clearKernel, s_photonsId, m_photons);
            m_computeShader.Dispatch(m_clearKernel, k_gridSize / 64, k_gridSize / 16, 1);
            m_computeShader.SetTexture(m_causticsKernel, s_waterId, m_current);
            m_computeShader.SetBuffer(m_causticsKernel, s_photonsId, m_photons);
            DispatchGrid(m_causticsKernel);
            m_computeShader.SetTexture(m_resolveKernel, s_waterId, m_current);
            m_computeShader.SetBuffer(m_resolveKernel, s_photonsId, m_photons);
            m_computeShader.SetTexture(m_resolveKernel, s_surfaceRwId, m_surface);
            DispatchGrid(m_resolveKernel);

            // 遠くの細かい波は1画素に何本も入る。縮めた絵を用意しておくと、ちらつかずに平均の傾きになる
            m_surface.GenerateMips();

            m_properties.SetTexture(s_surfaceId, m_surface);
            m_properties.SetVector(s_originId, origin);
            m_properties.SetFloat(s_sizeId, m_areaSize);
            m_properties.SetFloat(s_floorYId, m_floorY);
            GetComponent<MeshRenderer>().SetPropertyBlock(m_properties);
        }

        // 広い範囲のあちこちを、へこませたり盛り上げたりする。重なり合って、不規則なうねりになる
        private void AddSwells(Vector2 origin)
        {
            m_pendingSwells = Mathf.Min(m_pendingSwells + k_swellsPerSecond * Time.deltaTime, 4f);
            for (; m_pendingSwells >= 1f; m_pendingSwells -= 1f)
            {
                Vector2 position = origin + new Vector2((float)m_random.NextDouble(), (float)m_random.NextDouble()) * m_areaSize;
                float depth = ((float)m_random.NextDouble() * 2f - 1f) * m_swellHeight;
                AddRipple(position, depth, Mathf.Lerp(0.08f, 0.2f, (float)m_random.NextDouble()));
            }
        }

        private void SetParameters(Vector2 origin)
        {
            m_computeShader.SetVector(s_originId, origin);
            m_computeShader.SetFloat(s_cellSizeId, m_areaSize / k_gridSize);
            m_computeShader.SetInt(s_gridSizeId, k_gridSize);
            m_computeShader.SetFloat(s_depthId, Mathf.Max(SurfaceY - m_floorY, 0.01f));
            m_computeShader.SetFloat(s_waveSpeedId, m_waveSpeed);
            m_computeShader.SetFloat(s_dampingId, m_damping);
            m_computeShader.SetFloat(s_stepSecondsId, k_stepSeconds);
            m_computeShader.SetVector(s_lightTravelId, m_light.transform.forward);

            int obstacleCount = 0;
            foreach (HumanBodyBones bone in s_footBones)
            {
                Transform foot = m_character != null ? m_character.GetBoneTransform(bone) : null;
                if (foot != null)
                    m_obstacles[obstacleCount++] = new Vector4(foot.position.x, foot.position.z, m_footRadius);
            }

            m_computeShader.SetVectorArray(s_obstaclesId, m_obstacles);
            m_computeShader.SetInt(s_obstacleCountId, obstacleCount);
        }

        private void DispatchGrid(int kernel)
        {
            m_computeShader.Dispatch(kernel, k_gridSize / 8, k_gridSize / 8, 1);
        }

        private static RenderTexture CreateTexture(GraphicsFormat format, bool hasMips)
        {
            RenderTexture texture = new(k_gridSize, k_gridSize, 0, format)
            {
                enableRandomWrite = true,
                useMipMap = hasMips,
                autoGenerateMips = false,
                filterMode = hasMips ? FilterMode.Trilinear : FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = hasMips ? 8 : 0,
            };
            texture.Create();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = texture;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = previous;
            return texture;
        }

        private static void Release(ref RenderTexture texture)
        {
            if (texture == null)
                return;

            texture.Release();
            Destroy(texture);
            texture = null;
        }
    }
}
