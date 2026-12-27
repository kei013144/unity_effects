using UnityEngine;

namespace UnityEffects.SandDissolve
{
    /// <summary>
    /// マテリアルの絵を CPU で読めるように写し取ったもの。粒に渡す色を調べるのに使う
    /// </summary>
    /// <remarks>一度 GPU で縮小コピーしてから読むので、テクスチャの Read/Write 設定は要らない</remarks>
    public sealed class SandBodyTexture
    {
        #region 定数

        // 写し取る大きさ。粒の色を決めるだけなので、元の細かさは要らない
        private const int k_size = 512;

        #endregion

        #region メンバ変数

        private readonly Color32[] m_pixels;
        private readonly Color m_tint;
        private readonly Vector2 m_scale;
        private readonly Vector2 m_offset;
        private readonly float m_alphaCutoff;

        #endregion

        public SandBodyTexture(Texture texture, Vector2 scale, Vector2 offset, Color tint, float alphaCutoff)
        {
            m_scale = scale;
            m_offset = offset;
            m_tint = tint;
            m_alphaCutoff = alphaCutoff;
            if (texture == null)
                return;

            RenderTexture previous = RenderTexture.active;
            RenderTexture target = RenderTexture.GetTemporary(k_size, k_size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(texture, target);
            RenderTexture.active = target;
            Texture2D copy = new(k_size, k_size, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, k_size, k_size), 0, 0);
            m_pixels = copy.GetPixels32();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(copy);
        }

        /// <summary>
        /// UV の位置の色を返す。透明で描かれない場所なら false
        /// </summary>
        public bool TrySample(Vector2 uv, out Color32 color)
        {
            Color result = m_tint;
            if (m_pixels != null)
            {
                int x = (int)(Mathf.Repeat(uv.x * m_scale.x + m_offset.x, 1f) * (k_size - 1));
                int y = (int)(Mathf.Repeat(uv.y * m_scale.y + m_offset.y, 1f) * (k_size - 1));
                result *= m_pixels[y * k_size + x];
            }

            bool isVisible = result.a >= m_alphaCutoff;

            // 色 0 は「まだ色が無い」の印に使うので、アルファを必ず 255 にする
            result.a = 1f;
            color = result;
            return isVisible;
        }
    }
}
