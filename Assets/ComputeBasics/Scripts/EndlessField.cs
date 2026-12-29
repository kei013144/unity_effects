using UnityEngine;

namespace UnityEffects.ComputeBasics
{
    /// <summary>
    /// 無限に続くフィールド。プレイヤーの周りの区画だけを持ち、離れた区画を進む先へ回して使い回す。
    /// 遠くの木や岩は、近づくにつれてフェードで現れる
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EndlessField : MonoBehaviour
    {
        #region 定数

        // 木の枝が、区画の線からはみ出す長さ（メートル）
        private const float k_overhang = 4f;

        private static readonly int s_fieldFadeId = Shader.PropertyToID("_FieldFade");

        #endregion

        #region Inspector設定

        [Tooltip("この Transform の周りに区画を並べる")]
        [SerializeField] private Transform m_player;

        [Tooltip("1区画分のプレハブ。子に置いた木や岩が、区画ごとに違う場所へ並ぶ")]
        [SerializeField] private Transform m_chunkPrefab;

        [Tooltip("木や岩を立たせる地面。空なら高さ 0 に置く")]
        [SerializeField] private EndlessGround m_ground;

        [Tooltip("1区画の1辺（メートル）")]
        [SerializeField] private float m_chunkSize = 24f;

        [Tooltip("1辺に並べる区画の数。奇数にすると、プレイヤーのいる区画が真ん中になる")]
        [SerializeField, Range(3, 15)] private int m_count = 5;

        [Tooltip("世界の番号。変えると、別の配置の世界になる")]
        [SerializeField] private int m_seed = 1;

        [Tooltip("うっすら見え始めてから、はっきり見えるまでの距離（メートル）。0 に近いほど急に現れる")]
        [SerializeField, Range(0.1f, 40f)] private float m_fadeLength = 18f;

        #endregion

        #region メンバ変数

        private Transform[] m_chunks;
        private Vector2Int[] m_cells;

        #endregion

        private void Start()
        {
            UpdateFade();
            m_chunks = new Transform[m_count * m_count];
            m_cells = new Vector2Int[m_chunks.Length];
            for (int i = 0; i < m_chunks.Length; i++)
            {
                m_chunks[i] = Instantiate(m_chunkPrefab, transform);
                m_cells[i] = GetCell(i);
                Fill(m_chunks[i], m_cells[i]);
            }
        }

        // 値を残すと、このコンポーネントのないシーンでも木や岩が消える
        private void OnDisable()
        {
            Shader.SetGlobalVector(s_fieldFadeId, Vector4.zero);
        }

        private void Update()
        {
            UpdateFade();
            for (int i = 0; i < m_chunks.Length; i++)
            {
                Vector2Int cell = GetCell(i);
                if (cell == m_cells[i])
                    continue;

                m_cells[i] = cell;
                Fill(m_chunks[i], cell);
            }
        }

        // 区画が必ず並んでいる距離の内側で、木や岩を消し終える。EndlessItem.shader が使う
        private void UpdateFade()
        {
            float end = (m_count - 1) * 0.5f * m_chunkSize - k_overhang;
            float start = Mathf.Max(end - m_fadeLength, 0f);
            Shader.SetGlobalVector(s_fieldFadeId, new Vector4(m_player.position.x, m_player.position.z, start, end));
        }

        // i 番の区画が、今どのマスを受け持つか。m_count マスおきの候補から、プレイヤーに一番近いものを選ぶ
        private Vector2Int GetCell(int i)
        {
            return new Vector2Int(GetNearest(i % m_count, m_player.position.x), GetNearest(i / m_count, m_player.position.z));
        }

        private int GetNearest(int slot, float position)
        {
            return slot + Mathf.RoundToInt((position / m_chunkSize - slot) / m_count) * m_count;
        }

        // マスの番号を乱数の種にする。同じマスなら、いつ来ても同じ配置になる
        private void Fill(Transform chunk, Vector2Int cell)
        {
            chunk.position = new Vector3(cell.x, 0f, cell.y) * m_chunkSize;

            Random.State previous = Random.state;
            Random.InitState((cell.x * 73856093) ^ (cell.y * 19349663) ^ m_seed);
            foreach (Transform item in chunk)
            {
                item.localPosition = new Vector3(Random.value - 0.5f, 0f, Random.value - 0.5f) * m_chunkSize;
                item.localRotation = Quaternion.Euler(0f, Random.value * 360f, 0f);
                item.localScale = Vector3.one * Random.Range(0.7f, 1.4f);
                if (m_ground != null)
                    item.position += Vector3.up * m_ground.GetHeight(item.position.x, item.position.z);
            }
            Random.state = previous;
        }

        // Scene ビューに区画の枠を出す。後ろの枠が前へ移るのがわかる
        private void OnDrawGizmos()
        {
            if (m_chunks == null)
                return;

            for (int i = 0; i < m_chunks.Length; i++)
            {
                Gizmos.color = Color.HSVToRGB((float)i / m_chunks.Length, 0.7f, 1f);
                Gizmos.DrawWireCube(m_chunks[i].position + Vector3.up * 6f, new Vector3(m_chunkSize - 0.5f, 0f, m_chunkSize - 0.5f));
            }
        }
    }
}
