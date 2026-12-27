using System.IO;
using UnityEngine;

namespace UnityEffects.Capture
{
    /// <summary>
    /// メインカメラの絵を連番の絵に書き出す。1フレームの長さを固定するので、PC の速さに関係なく同じ映像になる
    /// </summary>
    /// <remarks>Editor の CaptureCommand が Play の直前に付ける。シーンには置かない</remarks>
    [DefaultExecutionOrder(30000)]
    public sealed class FrameRecorder : MonoBehaviour
    {
        #region Inspector設定

        [Tooltip("絵を書き出すフォルダ")]
        public string Folder;

        [Tooltip("録画する秒数")]
        public float Seconds = 10f;

        [Tooltip("絵の大きさ（ピクセル）")]
        public Vector2Int Size = new(960, 540);

        [Tooltip("1秒あたりの計算のコマ数")]
        public int FramesPerSecond = 30;

        [Tooltip("何コマに1枚を書き出すか。1 で全部")]
        public int SavedEvery = 2;

        [Tooltip("何倍の大きさで描いてから縮めるか。2 にすると、細い線や雨のぎざぎざが消える")]
        public int Supersampling = 1;

        [Tooltip("オンで JPG、オフで PNG。枚数の多い動画用では JPG にして容量を抑える")]
        public bool IsJpg;

        #endregion

        #region メンバ変数

        private RenderTexture m_target;
        private RenderTexture m_shrunk;
        private Texture2D m_image;
        private Camera m_camera;
        private int m_frame;

        #endregion

        private void Start()
        {
            m_target = new RenderTexture(Size.x * Supersampling, Size.y * Supersampling, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            m_shrunk = new RenderTexture(Size.x, Size.y, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            m_image = new Texture2D(Size.x, Size.y, TextureFormat.RGB24, false);
            m_camera = Camera.main;
            m_camera.enabled = false;
            m_camera.targetTexture = m_target;
            Time.captureDeltaTime = 1f / FramesPerSecond;
            Directory.CreateDirectory(Folder);
        }

        private void LateUpdate()
        {
            m_camera.Render();
            if (m_frame % SavedEvery == 0)
                Save(m_frame / SavedEvery);

            // 時間を止める演出があるので、Time.time ではなくコマ数で終わりを決める
            m_frame++;
            if (m_frame < Seconds * FramesPerSecond)
                return;

            Debug.Log($"[Capture] {m_frame / SavedEvery} frames -> {Folder}");
            enabled = false;
            Time.captureDeltaTime = 0f;
#if UNITY_EDITOR
            if (Application.isBatchMode)
                UnityEditor.EditorApplication.Exit(0);
            else
                UnityEditor.EditorApplication.ExitPlaymode();
#endif
        }

        private void OnDestroy()
        {
            Time.captureDeltaTime = 0f;
            Destroy(m_target);
            Destroy(m_shrunk);
            Destroy(m_image);
        }

        private void Save(int index)
        {
            // ちょうど半分に縮めると、4画素の平均が1画素になる
            Graphics.Blit(m_target, m_shrunk);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = m_shrunk;
            m_image.ReadPixels(new Rect(0f, 0f, Size.x, Size.y), 0, 0);
            RenderTexture.active = previous;
            File.WriteAllBytes(Path.Combine(Folder, $"{index:D4}.{(IsJpg ? "jpg" : "png")}"), IsJpg ? m_image.EncodeToJPG(97) : m_image.EncodeToPNG());
        }
    }
}
