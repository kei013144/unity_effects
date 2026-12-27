namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 飛び散る粒の種類。ImpactParticle.hlsl の KIND_ と番号を合わせる
    /// </summary>
    public enum ImpactKind
    {
        /// <summary>尾を引いて跳ねる火花</summary>
        Spark = 0,

        /// <summary>きらめくガラスの粉</summary>
        Glint = 1,
    }
}
