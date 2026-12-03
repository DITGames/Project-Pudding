/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPDifficultySettings.cs
 * @author hqrse
 * @date 2026/12/02
 * @brief ユニットの能力値と戦闘の設定から難易度ポイントを計算する式と、その基準の値・レベルの割り振り方
 * =====================================*/

using System;
using AttributeUtility;
using UnityEngine;

namespace PPCore
{
    // 難易度ポイントの内訳。耐久は基準の敵の攻撃を何回受けると倒れるか、火力は 1 体への秒間のダメージ
    public readonly struct PPDifficultyBreakdown
    {
        public readonly float Durability;
        public readonly float Firepower;
        public readonly float AreaFactor;
        public readonly float RangeFactor;
        public readonly float MoveFactor;
        public readonly float Value;

        public PPDifficultyBreakdown(float aDurability, float aFirepower, float aAreaFactor, float aRangeFactor, float aMoveFactor)
        {
            Durability = aDurability;
            Firepower = aFirepower;
            AreaFactor = aAreaFactor;
            RangeFactor = aRangeFactor;
            MoveFactor = aMoveFactor;
            Value = Mathf.Sqrt(Mathf.Max(0f, aDurability * aFirepower * aAreaFactor * aRangeFactor * aMoveFactor));
        }
    }

    // 難易度ポイントの計算。倒されにくさ(基準の敵の攻撃を何回受けると倒れるか)と、倒す力(秒間のダメージ)と、
    // 範囲・距離・移動の分を掛け、平方根をとる
    [Serializable]
    public class PPDifficultySettings
    {
        /* インスペクタ設定 */

        // 倒されにくさを数えるときの、攻撃してくる敵の攻撃力
        [Label("基準の敵の攻撃力")]
        [Min(1f)]
        [SerializeField] private float mReferenceAttack = 50f;
        // 範囲攻撃の分は「1 + 攻撃範囲の長さ ÷ この値」。小さいほど長さが効く。単体攻撃は 1
        [Label("範囲の重み(距離)")]
        [Min(0.1f)]
        [SerializeField] private float mAreaWeight = 1.5f;
        // 広い範囲でも同時に当たる数は限られるため、範囲の分はこの値で止める
        [Label("範囲の分の上限")]
        [Min(1f)]
        [SerializeField] private float mAreaLimit = 3f;
        // 距離の分は「1 + 攻撃範囲の長さ(終わり − 始まり)÷ この値」。小さいほど長さが効く
        [Label("距離の重み(距離)")]
        [Min(0.1f)]
        [SerializeField] private float mRangeWeight = 10f;
        // 移動の分は「1 + 移動速度 ÷ この値」。小さいほど移動速度が効く
        [Label("移動の重み(距離/秒)")]
        [Min(0.1f)]
        [SerializeField] private float mMoveWeight = 20f;
        // 目標の難易度へレベルを割り振るとき、選ばれた種類の次からの当たりやすさに掛ける値(0〜1)。小さいほど種類ごとに散らばる
        [Label("割り振りで選ばれた種類の重みに掛ける値")]
        [Range(0f, 1f)]
        [SerializeField] private float mAllocationDecay = 0.7f;

        /* プロパティ */

        public float AllocationDecay => mAllocationDecay;

        /* 評価・判定 */

        // そのレベルの能力値で難易度ポイントを計算する。ユニット定義の補正(倍率)は掛けない
        public float Evaluate(PPUnitDefinition aUnit, int aLevel) => Explain(aUnit, aLevel).Value;

        // 計算の内訳を返す。表示や調整の確認に使う
        public PPDifficultyBreakdown Explain(PPUnitDefinition aUnit, int aLevel)
        {
            if (aUnit == null) return default;
            var stats = aUnit.EvaluateStats(aLevel);
            float durability = stats.MaxHP / mReferenceAttack;
            // 攻撃力が 0 でもダメージは最低 1 入るため、ゲームのダメージ計算と同じ下限にする
            float firepower = Mathf.Max(1f, stats.Attack) / aUnit.AttackCycle;
            float areaFactor = aUnit.IsAreaAttack ? Mathf.Min(mAreaLimit, 1f + aUnit.AttackRangeLength / mAreaWeight) : 1f;
            float rangeFactor = 1f + aUnit.AttackRangeLength / mRangeWeight;
            float moveFactor = 1f + aUnit.MoveSpeed / mMoveWeight;
            return new PPDifficultyBreakdown(durability, firepower, areaFactor, rangeFactor, moveFactor);
        }
    }
}
