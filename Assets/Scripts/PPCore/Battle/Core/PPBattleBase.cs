/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPBattleBase.cs
 * @author hqrse
 * @date 2026/11/24
 * @brief 拠点の設定・HP の倍率の範囲・道の上の拠点・拠点の破壊による勝敗判定
 * =====================================*/

using System;
using AttributeUtility;
using UnityEngine;

namespace PPCore
{
    // 拠点 1 つ分の設定。ステージの定義と、単体で Play するときのランナーが持つ
    [Serializable]
    public class PPBaseSettings
    {
        /* インスペクタ設定 */

        [Label("HP")]
        [Min(1f)]
        [SerializeField] private float mMaxHp = 20000f;

        /* プロパティ */

        public float MaxHp => mMaxHp;

        /* 生成 */

        public PPBaseSettings() { }

        public PPBaseSettings(float aMaxHp)
        {
            mMaxHp = aMaxHp;
        }

        /* 操作 */

        // 拠点をユニットとして作る。ユニットと同じダメージ計算を通すため、攻撃力は 0・無属性にする。表示名はログに使う
        public BattleUnit CreateRuntimeUnit(string aUnitId, string aDisplayName)
        {
            var parameters = new ParameterSet(Mathf.Max(1f, mMaxHp), 0f);
            return new PPBattleUnit(aUnitId, aDisplayName, parameters, PPTypeAttribute.Normal);
        }
    }

    // 拠点の HP に掛ける倍率の範囲(最小〜最大)。掛けた HP は 100 単位に四捨五入し、100 を下限にする
    public readonly struct PPBaseHpScaleRange
    {
        /* 定数 */

        public const float MinScale = 0.01f;
        public const float RoundUnit = 100f;
        public static readonly PPBaseHpScaleRange One = new(1f, 1f);
        // 両端が 1 とみなす差
        private const float OneTolerance = 1e-4f;
        // float の倍率を掛けた値が丸めの境目のすぐ下に落ちないよう、わずかに大きくして丸める
        private const double RoundTolerance = 1e-6;

        /* プロパティ */

        // 最小 > 最大は入れ替え、どちらも MinScale 以上にしてある
        public float Min { get; }
        public float Max { get; }
        // 1〜1 なら倍率を掛けず、丸めもしない
        public bool IsOne => Mathf.Abs(Min - 1f) <= OneTolerance && Mathf.Abs(Max - 1f) <= OneTolerance;

        /* 生成 */

        public PPBaseHpScaleRange(float aMin, float aMax)
        {
            float min = Mathf.Max(MinScale, aMin);
            float max = Mathf.Max(MinScale, aMax);
            Min = Mathf.Min(min, max);
            Max = Mathf.Max(min, max);
        }

        /* 問い合わせ */

        // aRoll(0〜1)の位置の倍率
        public float GetScale(float aRoll) => Mathf.Lerp(Min, Max, aRoll);

        // 基準の HP に aRoll の位置の倍率を掛けて丸めた HP。1〜1 なら基準の HP のまま
        public float Evaluate(float aBaseHp, float aRoll)
        {
            if (IsOne) return aBaseHp;
            double value = (double)aBaseHp * GetScale(aRoll) * (1d + RoundTolerance);
            return Mathf.Max(RoundUnit, (float)(System.Math.Floor(value / RoundUnit + 0.5d) * RoundUnit));
        }
    }

    // 道の端にある拠点。ユニットとして HP を持ち、相手のユニットの攻撃を受ける
    public class PPFieldBase
    {
        /* プロパティ */

        public BattleUnit Unit { get; }
        public BattleSide Side { get; }
        // 味方拠点は道の左端(0)、敵拠点は右端(道の長さ)
        public float Position { get; }
        // 直前に知らせた HP の割合。HP の割合が変わったことを知らせるときの「変わる前」に使う
        public float LastHpRatio { get; set; } = 1f;
        public bool IsAlive => Unit.IsAlive;

        /* static 関数 */

        // HP の割合が aBefore から aAfter へ変わる間に、aThreshold(0〜1)を下回ったか。ウェーブの「HP が x% になった」の判定に使う
        public static bool HasCrossed(float aBefore, float aAfter, float aThreshold) => aBefore > aThreshold && aAfter <= aThreshold;

        /* 生成 */

        public PPFieldBase(BattleUnit aUnit, BattleSide aSide, float aPosition)
        {
            Unit = aUnit;
            Side = aSide;
            Position = aPosition;
        }
    }

    // 拠点の破壊で勝敗を決める。敵拠点を壊せば勝ち、味方拠点が壊れたら負け。道に拠点が無いバトルは全滅で判定する
    public class PPBaseResultChecker : DefaultBattleResultChecker
    {
        /* 評価・判定 */

        public override BattleResult CheckResult(BattleContext aContext)
        {
            var allyBase = aContext.Field?.GetBase(BattleSide.Ally);
            var enemyBase = aContext.Field?.GetBase(BattleSide.Enemy);
            if (allyBase == null || enemyBase == null) return base.CheckResult(aContext);
            if (aContext.EscapeRequested) return new BattleResult(BattleResultType.Escaped);

            if (!allyBase.IsAlive && !enemyBase.IsAlive) return new BattleResult(BattleResultType.Draw);
            if (!enemyBase.IsAlive) return new BattleResult(BattleResultType.Victory);
            if (!allyBase.IsAlive) return new BattleResult(BattleResultType.Defeat);
            return BattleResult.InProgress;
        }
    }
}
