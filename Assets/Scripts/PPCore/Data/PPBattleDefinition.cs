/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPBattleDefinition.cs
 * @author hqrse
 * @date 2026/11/23
 * @brief バトル定義(1 回のバトルの中身。ウェーブ・敵拠点・道の長さ)
 * =====================================*/

using System.Collections.Generic;
using UnityEngine;
using AttributeUtility;
using CustomConsole;

namespace PPCore
{
    // バトル定義。1 回のバトルで敵をどう出すか(ウェーブの段階)・敵拠点・道の長さを持ち、マップのマスに候補として割り当てる
    // 難易度ポイントは、ウェーブに出てくるユニットの種類ごとのポイント(レベル 1)を合計する
    [CreateAssetMenu(fileName = "PBD_New", menuName = "Project-Pudding/Definition/PPBattleDefinition")]
    public class PPBattleDefinition : ScriptableObject
    {
        /* 定数 */

        // 道の長さの下限
        public const float MinFieldLength = 10f;
        private const string LogTag = "StageMap";

        /* static 変数 */

#if UNITY_EDITOR
        // ウェーブの誤りの警告をコンソールに出さないバトル定義かを返す。バトルエディタが、開いている間の組みかけの警告を止めるために設定する
        public static System.Func<PPBattleDefinition, bool> IsWaveWarningSuppressed { get; set; }
#endif

        /* インスペクタ設定 */

        [Header("ウェーブ")]
        [Label("ウェーブ")]
        [SerializeField] private PPWaveDefinition mWave = new();

        [Header("敵拠点")]
        [Label("敵の拠点")]
        [SerializeField] private PPBaseSettings mEnemyBase = new("敵の拠点", 20000f);

        // 味方拠点から敵拠点までの距離。バトルの始まりに道の長さとして使う
        [Header("道")]
        [Label("道の長さ")]
        [Min(MinFieldLength)]
        [SerializeField] private float mFieldLength = 60f;

        /* プロパティ */

        public PPWaveDefinition Wave => mWave;
        public PPBaseSettings EnemyBase => mEnemyBase;
        public float FieldLength => Mathf.Max(MinFieldLength, mFieldLength);
        // ウェーブに敵を出す設定が 1 つでもあるか
        public bool HasEnemies => mWave.CollectUnits().Count > 0;
        // すべての段階に出てくるユニットの種類ごとの難易度ポイント(Lv1)の合計を、四捨五入した整数
        public int DifficultyPoints => Mathf.RoundToInt(SumDifficulty(mWave.CollectUnits()));

        /* Unity イベント */

#if UNITY_EDITOR
        // ウェーブの段階に誤りがあるときに警告する。値は書き換えない
        // バトルエディタで開いている間は、ウェーブの誤りはエディタの帯に出すため警告しない
        void OnValidate()
        {
            if (mWave == null || (IsWaveWarningSuppressed?.Invoke(this) ?? false)) return;
            var problems = new List<string>();
            mWave.Validate(problems);
            foreach (var problem in problems) CustomConsoleLog.Warning(LogTag, $"バトル定義 {name} のウェーブ: {problem}", this);
        }
#endif

        /* 問い合わせ */

        // aTraits のバトルで出てくるユニットの種類ごとの難易度ポイント(Lv1)の合計を、四捨五入した整数。層の深さ・エリート戦の条件で出ない段階は数えない
        public int GetDifficultyPoints(PPWaveBattleTraits aTraits) => Mathf.RoundToInt(SumDifficulty(mWave.CollectUnits(aTraits)));

        /* ヘルパー */

        private static float SumDifficulty(List<PPUnitDefinition> aUnits)
        {
            float total = 0f;
            foreach (var unit in aUnits) total += unit.EvaluateDifficultyPoint(1);
            return total;
        }
    }
}
