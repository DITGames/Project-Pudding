/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPUnitBuilder.cs
 * @author hqrse
 * @date 2026/12/07
 * @brief ユニットを作る入口。恒久強化と一時強化はここで能力値へ反映する
 * =====================================*/

namespace PPCore
{
    // ユニットに強化を載せる元になるデータ。恒久強化はユーザーデータ、一時強化はラン進行から集める
    public readonly struct PPUnitBuildSource
    {
        /* プロパティ */

        // プレイをまたぐ強化の元。null なら恒久強化なし
        public PPUserData UserData { get; }
        // 今のランの強化の元。null ならランの外で、一時強化なし
        public PPMapProgress Progress { get; }

        // 強化を載せない
        public static PPUnitBuildSource None => default;
        // 今使っているセーブと、進行中のマップのランから集める
        public static PPUnitBuildSource Current => new(PPUserDataStore.Current, PPMapProgress.Current);

        /* 生成 */

        public PPUnitBuildSource(PPUserData aUserData, PPMapProgress aProgress)
        {
            UserData = aUserData;
            Progress = aProgress;
        }
    }

    // バトルでの生成とマップでの能力値の表示が、同じ強化込みの値を使えるようにする入口
    // バトル中の状態異常はここへ含めず、バトルが始まる前に決まる強化だけを扱う。今は強化を載せず、定義どおりの値を返す
    public static class PPUnitBuilder
    {
        /* 生成 */

        // 味方のユニットを作る。強化は aSource から集める
        public static PPBattleUnit CreateAllyUnit(PPUnitDefinition aDefinition, int aLevel, PPUnitBuildSource aSource)
            => (PPBattleUnit)aDefinition.CreateRuntimeUnit(aLevel);

        // 敵のユニットを作る。味方の強化は載せない
        public static PPBattleUnit CreateEnemyUnit(PPUnitDefinition aDefinition, int aLevel)
            => (PPBattleUnit)aDefinition.CreateRuntimeUnit(aLevel);

        /* 問い合わせ */

        // 味方のユニットの強化込みの基礎ステータス。マップの表示で、生成と同じ値を見せるために使う
        public static StatBlock EvaluateAllyStats(PPUnitDefinition aDefinition, int aLevel, PPUnitBuildSource aSource)
            => aDefinition.EvaluateStats(aLevel);
    }
}
