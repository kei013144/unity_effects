namespace UnityEffects.SandDissolve
{
    /// <summary>
    /// 砂状ディゾルブの学習ステップ。上から順に、新しい考え方が1つずつ増える
    /// </summary>
    public enum SandDissolveStep
    {
        // 高さだけで切る。境目はまっすぐ
        Clip,

        // 切る高さをノイズでずらす。境目が砂のようにざらつく
        Noise,

        // 境目の近くを光らせる
        Glow,
    }
}
