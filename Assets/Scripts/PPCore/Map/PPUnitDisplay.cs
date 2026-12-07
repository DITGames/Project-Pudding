/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPUnitDisplay.cs
 * @author hqrse
 * @date 2026/11/21
 * @brief ステージマップの画面で使う、ユニットの表示用の文字と色
 * =====================================*/

using UnityEngine;

namespace PPCore
{
    // ユニットの属性・ステータスを、ステージマップの画面に出す文字と色へ変える
    public static class PPUnitDisplay
    {
        /* 定数 */

        public static readonly string[] StatNames =
        {
            PPUnitAbilityDefinition.NameHp, PPUnitAbilityDefinition.NameAttack, PPUnitAbilityDefinition.NameInterval,
            PPUnitAbilityDefinition.NameRange, PPUnitAbilityDefinition.NameArea, PPUnitAbilityDefinition.NameMove,
        };

        // 「攻撃距離」に出す文字
        private const string MeleeText = "近距離型";
        private const string RangedText = "遠距離型";
        // 「対象」に出す文字
        private const string SingleTargetText = "単体";
        private const string AreaTargetText = "範囲";

        /* 問い合わせ */

        public static string AttributeName(PPTypeAttribute aAttribute) => aAttribute switch
        {
            PPTypeAttribute.Fire => PPTypeAttributeDefinition.TypeFire,
            PPTypeAttribute.Water => PPTypeAttributeDefinition.TypeWater,
            PPTypeAttribute.Earth => PPTypeAttributeDefinition.TypeEarth,
            PPTypeAttribute.Shine => PPTypeAttributeDefinition.TypeShine,
            PPTypeAttribute.Dark => PPTypeAttributeDefinition.TypeDark,
            _ => PPTypeAttributeDefinition.TypeNormal,
        };

        // 属性ごとの文字の色。リッチテキストの color タグに入れる 16 進の形で返す
        public static string AttributeColorCode(PPTypeAttribute aAttribute) => aAttribute switch
        {
            PPTypeAttribute.Fire => "#F0675A",
            PPTypeAttribute.Water => "#5BC0EB",
            PPTypeAttribute.Earth => "#E8B04B",
            PPTypeAttribute.Shine => "#F5E27A",
            PPTypeAttribute.Dark => "#A78BFA",
            _ => "#C8CCD8",
        };

        // 属性名を属性の色で囲んだリッチテキスト
        public static string ColoredAttribute(PPUnitDefinition aUnit)
            => $"<color={AttributeColorCode(aUnit.TypeAttribute)}>{AttributeName(aUnit.TypeAttribute)}</color>";

        public static string NameAndLevel(PPUnitDefinition aUnit, int aLevel) => $"{aUnit.DisplayName}  Lv{aLevel}";

        // ユニットのアイコン。カタログが無いか、見た目定義が無ければ null
        public static Sprite ResolveIcon(PPUnitVisualCatalog aCatalog, PPUnitDefinition aUnit)
            => aCatalog != null && aUnit != null ? aCatalog.Resolve(aUnit.UnitId)?.UnitIcon : null;

        // 攻撃距離の型。プレイヤーにはこの 2 つだけを見せる
        public static string RangeTypeText(PPUnitDefinition aUnit) => aUnit.IsRanged ? RangedText : MeleeText;

        // 攻撃範囲の数字。作成ウィンドウで使う。始まりが 0 なら終わりだけ、0 より大きければ「始まり〜終わり」
        public static string RangeText(PPUnitDefinition aUnit)
            => aUnit.AttackRangeStart > 0f ? $"{aUnit.AttackRangeStart:0.##}〜{aUnit.AttackRangeEnd:0.##}" : $"{aUnit.AttackRangeEnd:0.##}";

        // レベルに応じた 6 つの能力の値。StatNames と同じ並び。攻撃間隔はキャスト時間を含む攻撃 1 周の秒数
        public static string[] StatValues(PPUnitDefinition aUnit, int aLevel)
        {
            var stats = PPUnitBuilder.EvaluateAllyStats(aUnit, aLevel, PPUnitBuildSource.Current);
            return new[]
            {
                $"{stats.MaxHP:0}", $"{stats.Attack:0}", $"{aUnit.AttackCycle:0.##}秒", RangeTypeText(aUnit),
                aUnit.IsAreaAttack ? AreaTargetText : SingleTargetText, $"{aUnit.MoveSpeed:0.##}",
            };
        }

        // 6 つの能力を「名前 値」で並べ、3 つごとに改行する
        public static string StatsLine(PPUnitDefinition aUnit, int aLevel)
        {
            var values = StatValues(aUnit, aLevel);
            var text = string.Empty;
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) text += i % 3 == 0 ? "\n" : "   ";
                text += $"{StatNames[i]} {values[i]}";
            }
            return text;
        }
    }
}
