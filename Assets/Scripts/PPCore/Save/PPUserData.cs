/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPUserData.cs
 * @author hqrse
 * @date 2026/12/02
 * @brief ランの進行とは別に、プレイをまたいで残すユーザーデータの保存する形
 * =====================================*/

using System;
using System.Collections.Generic;

namespace PPCore
{
    // ユーザーデータに残すユニット 1 種類分。図鑑で使う項目(倒した数など)は、ここへ足す
    [Serializable]
    public class PPUnitRecord
    {
        public string UnitId;
        // バトルで見たことがあるか(編成に入れた味方と、道に出た敵)
        public bool IsSeen;
    }

    // プレイをまたいで残すユーザーデータ(閲覧済みのユニットなど)。JsonUtility で保存する
    [Serializable]
    public class PPUserData
    {
        /* 定数 */

        // 保存する形の版。項目の意味を変えたときに上げ、Normalize で古い版を直す
        public const int CurrentVersion = 1;

        /* 状態 */

        public int Version = CurrentVersion;
        public List<PPUnitRecord> Units = new();

        /* 問い合わせ */

        // このビルドより新しい版で書かれたか。新しい版のファイルは書き戻さない
        public bool IsNewerThanSupported => Version > CurrentVersion;

        // ユニットの記録を引く。無ければ null
        public PPUnitRecord FindUnit(string aUnitId)
        {
            foreach (var unit in Units)
            {
                if (unit != null && unit.UnitId == aUnitId) return unit;
            }
            return null;
        }

        public int CountSeen()
        {
            int count = 0;
            foreach (var unit in Units)
            {
                if (unit != null && unit.IsSeen) count++;
            }
            return count;
        }

        /* 操作 */

        // ユニットの記録を引き、無ければ足して返す
        public PPUnitRecord GetOrAddUnit(string aUnitId)
        {
            var unit = FindUnit(aUnitId);
            if (unit != null) return unit;

            unit = new PPUnitRecord { UnitId = aUnitId };
            Units.Add(unit);
            return unit;
        }

        // 読み込んだ値を直し、古い版なら今の版の形へ直してから版を上げる。新しい版は版を変えない
        public void Normalize()
        {
            Units ??= new List<PPUnitRecord>();
            Units.RemoveAll(u => u == null || string.IsNullOrEmpty(u.UnitId));
            if (IsNewerThanSupported) return;

            // 版 1 より前の形は無い。版を上げたときは、ここに「if (Version < 2) { 版 1 → 2 の直し }」のように足す
            Version = CurrentVersion;
        }
    }
}
