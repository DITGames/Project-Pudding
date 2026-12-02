/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPUnitCreationSettings.cs
 * @author hqrse
 * @date 2026/09/09
 * @brief ユニット作成時の表示設定（棒グラフの基準値）
 * =====================================*/

using System;
using AttributeUtility;
using UnityEngine;

namespace PPCore
{
    public sealed class PPUnitCreationSettings : ScriptableObject
    {
        /* 定数 */

        // 棒グラフの基準値の既定（HP・ちから・まもり・はやさ・きようさ）。表示専用で、超えても計算には影響しない
        public static readonly float[] DefaultScales = { 9999, 999, 999, 999, 999 };

        /* インスペクタ設定 */

        [Label("チャート基準値")][SerializeField] private float[] mScales;

        /* プロパティ */

        public float[] Scales => mScales == null ? null : Complete(mScales);

        /* static 関数 */

        // きようさの基準値を持たない旧データ（4要素）は、不足分を既定値で補ったコピーを返す
        public static float[] Complete(float[] aScales)
        {
            var scales = new float[Mathf.Max(aScales.Length, DefaultScales.Length)];
            Array.Copy(DefaultScales, scales, DefaultScales.Length);
            Array.Copy(aScales, scales, aScales.Length);
            return scales;
        }

        /* 初期化・接続 */

        // 作成設定を記録するだけで、ユニットの評価には使わない
        public void Initialize(float[] aScales)
        {
            mScales = (float[])aScales.Clone();
        }
    }
}
