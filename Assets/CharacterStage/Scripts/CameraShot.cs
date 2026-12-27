using System;
using UnityEngine;

namespace UnityEffects.CharacterStage
{
    /// <summary>
    /// 映画の1カット。始まりと終わりのカメラを決めておくと、その間をなめらかにつなぐ
    /// </summary>
    /// <remarks>どの項目も x が始まり、y が終わり</remarks>
    [Serializable]
    public struct CameraShot
    {
        #region Inspector設定

        [Tooltip("このカットの長さ（秒）")]
        public float Seconds;

        [Tooltip("キャラクターの周りの角度（度）。0 で正面、プラスで画面の左へ回る")]
        public Vector2 Angle;

        [Tooltip("キャラクターからの距離（メートル）")]
        public Vector2 Distance;

        [Tooltip("カメラの高さ（メートル）。低くすると、見上げる迫力のある絵になる")]
        public Vector2 Height;

        [Tooltip("見る点の高さ（メートル）")]
        public Vector2 LookHeight;

        [Tooltip("画角（度）。小さいほど望遠になり、背景が大きく見える")]
        public Vector2 FieldOfView;

        [Tooltip("カメラの傾き（度）。少し傾けると、不安定な緊張感が出る")]
        public Vector2 Roll;

        #endregion
    }
}
