namespace UnityEffects.SandDissolve
{
    /// <summary>
    /// 崩れて積もる砂の学習ステップ。上から順に、新しい考え方が1つずつ増える
    /// </summary>
    public enum SandCollapseStep
    {
        // 粒が落ちて床で止まる。体積が無いので積もらない
        Fall,

        // 止まった粒の体積を床の高さに足す。崩れないので、とがったまま積み上がる
        Pile,

        // 急すぎる斜面が雪崩れ、砂らしいなだらかな山に落ち着く
        Avalanche,
    }
}
