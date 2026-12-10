/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPBuffEffects.cs
 * @author hqrse
 * @date 2026/12/10
 * @brief 効果中のバフアイテム(種類ごとの強さと残り時間)
 * =====================================*/

using System;
using System.Collections.Generic;

namespace PPCore
{
    // 効果中のバフアイテムを種類ごとに 1 つずつ持ち、残り時間を減らして切れたものを外す
    public sealed class PPBuffEffects
    {
        /* 内部型 */

        // 効果中のバフ 1 種類分。Item は今の強さを決めたアイテム
        public sealed class Entry
        {
            public PPBuffKind Kind;
            public PPDropItemDefinition Item;
            public int Percent;
            public float Remaining;
        }

        /* 定数 */

        // 残り時間が尽きたかの判定に使う許容誤差(秒)
        private const float CompareEpsilon = 0.0001f;

        /* 状態 */

        private readonly List<Entry> mEntries = new();

        /* プロパティ */

        // 効果の始まった順
        public IReadOnlyList<Entry> Entries => mEntries;

        /* イベント */

        // 効果が始まった・重なった・切れた・消えたとき。残り時間が減るだけでは呼ばない
        public event Action OnChanged;

        /* 操作 */

        // バフアイテムの効果を始める。同じ種類が効果中なら残り時間に秒数を足し、強さは強いほうにする
        public void Add(PPDropItemDefinition aItem)
        {
            if (aItem == null || !aItem.IsBuffItem) return;

            var entry = Find(aItem.BuffKind);
            if (entry == null)
            {
                mEntries.Add(new Entry { Kind = aItem.BuffKind, Item = aItem, Percent = aItem.BuffPercent, Remaining = aItem.BuffDuration });
            }
            else
            {
                entry.Remaining += aItem.BuffDuration;
                if (aItem.BuffPercent > entry.Percent)
                {
                    entry.Percent = aItem.BuffPercent;
                    entry.Item = aItem;
                }
            }
            OnChanged?.Invoke();
        }

        // 残り時間を減らし、切れた効果を外す
        public void Tick(float aDeltaTime)
        {
            if (mEntries.Count == 0 || aDeltaTime <= 0f) return;

            bool isRemoved = false;
            for (int i = mEntries.Count - 1; i >= 0; i--)
            {
                mEntries[i].Remaining -= aDeltaTime;
                if (mEntries[i].Remaining > CompareEpsilon) continue;
                mEntries.RemoveAt(i);
                isRemoved = true;
            }
            if (isRemoved) OnChanged?.Invoke();
        }

        // すべての効果を消す
        public void Clear()
        {
            if (mEntries.Count == 0) return;

            mEntries.Clear();
            OnChanged?.Invoke();
        }

        /* 問い合わせ */

        // 種類の今の倍率。効果中でなければ 1
        public float GetRatio(PPBuffKind aKind)
        {
            var entry = Find(aKind);
            return entry != null ? entry.Percent / 100f : 1f;
        }

        // 効果中の種類。無ければ null
        public Entry Find(PPBuffKind aKind)
        {
            foreach (var entry in mEntries)
            {
                if (entry.Kind == aKind) return entry;
            }
            return null;
        }
    }
}
