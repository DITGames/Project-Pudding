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
    // 難易度ポイントの内訳。耐久は基準の敵の攻撃を何回受けると倒れるか、火力は基準の敵への秒間のダメージ
    public readonly struct PPDifficultyBreakdown
    {
        public readonly float Durability;
        public readonly float Firepower;
        public readonly float RangeFactor;
        public readonly float Value;

        public PPDifficultyBreakdown(float aDurability, float aFirepower, float aRangeFactor)
        {
            Durability = aDurability;
            Firepower = aFirepower;
            RangeFactor = aRangeFactor;
            Value = Mathf.Sqrt(Mathf.Max(0f, aDurability * aFirepower * aRangeFactor));
        }
    }

    // 難易度ポイントの計算。倒されにくさ(基準の敵の攻撃を何回受けると倒れるか)と、倒す力(基準の敵への秒間のダメージ)と、
    // 射程の分を掛け、平方根をとる。ダメージはゲームと同じく「ちから − まもり × 0.5(最低 1)」で数える
    [Serializable]
    public class PPDifficultySettings
    {
        /* インスペクタ設定 */

        // 倒されにくさを数えるときの、攻撃してくる敵のちから
        [Label("基準の敵のちから")]
        [Min(1f)]
        [SerializeField] private float mReferenceAttack = 30f;
        // 倒す力を数えるときの、攻撃を受ける敵のまもり
        [Label("基準の敵のまもり")]
        [Min(0f)]
        [SerializeField] private float mReferenceDefense = 20f;
        // 範囲攻撃は複数に当たる分の目安として秒間のダメージにこれを掛ける
        [Label("範囲攻撃の倍率")]
        [Min(1f)]
        [SerializeField] private float mAreaMultiplier = 1.5f;
        // 射程の分は「1 + 射程 ÷ この値」。小さいほど射程が効く
        [Label("射程の重み(距離)")]
        [Min(0.1f)]
        [SerializeField] private float mRangeWeight = 10f;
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
        // 基準の敵と比べるのは Lv1 だけで、それより上は Lv1 の耐久・火力に能力値の伸び(HP × まもり、ちから)を掛ける
        // 基準の敵は固定のため、上のレベルで直接比べると、まもりが高くなって受けるダメージが最低の 1 になり耐久が跳ね上がる
        public PPDifficultyBreakdown Explain(PPUnitDefinition aUnit, int aLevel)
        {
            if (aUnit == null) return default;
            var baseStats = aUnit.EvaluateStats(1);
            float durability = baseStats.MaxHP / Damage(mReferenceAttack, baseStats.Defense);
            float firepower = Damage(baseStats.Attack, mReferenceDefense) / Mathf.Max(0.05f, aUnit.AttackInterval);
            if (aUnit.IsAreaAttack) firepower *= mAreaMultiplier;
            if (aLevel > 1)
            {
                var stats = aUnit.EvaluateStats(aLevel);
                durability *= Growth(stats.MaxHP, baseStats.MaxHP) * Growth(stats.Defense, baseStats.Defense);
                firepower *= Growth(stats.Attack, baseStats.Attack);
            }
            float rangeFactor = 1f + aUnit.AttackRange / mRangeWeight;
            return new PPDifficultyBreakdown(durability, firepower, rangeFactor);
        }

        /* ヘルパー */

        // 攻撃 1 回のダメージ。ゲームのダメージ計算(PPDamageUtility.ResolveAttackDamage)と同じ式で、丸めはしない
        private static float Damage(float aAttack, float aDefense) => Mathf.Max(1f, aAttack - aDefense * 0.5f);

        // Lv1 から何倍に伸びたか。Lv1 の値が 0 なら伸びは無いものとする
        private static float Growth(float aValue, float aBase) => aBase > 0f ? Mathf.Max(0f, aValue / aBase) : 1f;
    }
}
