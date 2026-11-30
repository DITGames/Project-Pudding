/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPCoinDistributionView.cs
 * @author hqrse
 * @date 2026/12/01
 * @brief 画面の下に出す、落ちたコインの分配先とユニットごとのゲージの帯
 * =====================================*/

using System.Collections.Generic;
using AttributeUtility;
using CustomConsole;
using UnityEngine;

namespace PPCore
{
    // 分配の帯。左端にバランスの枠、続けてパーティの順にユニットの枠を並べ、選択中・次の分配先・溜まった枚数を出す
    public class PPCoinDistributionView : MonoBehaviour
    {
        /* インスペクタ設定 */

        [Label("枠のプレハブ")]
        [SerializeField] private PPCoinDistributionSlotView mSlotPrefab;
        // 左から順に並べる
        [Label("並べる場所")]
        [SerializeField] private RectTransform mContainer;
        [Label("ユニットの見た目カタログ")]
        [SerializeField] private PPUnitVisualCatalog mUnitVisualCatalog;

        /* 状態 */

        private PPCoinDistribution mDistribution;
        private PPCoinDistributionSlotView mBalanceSlot;
        // 添字は分配の枠の番号
        private readonly List<PPCoinDistributionSlotView> mUnitSlots = new();

        /* Unity イベント */

        private void OnDestroy()
        {
            if (mDistribution != null) mDistribution.OnChanged -= Refresh;
        }

        /* 初期化・接続 */

        // 分配の枠を並べ、選択・枚数が変わるたびに出し直す
        public void Bind(PPCoinDistribution aDistribution)
        {
            if (mDistribution != null) mDistribution.OnChanged -= Refresh;
            mDistribution = aDistribution;
            if (mSlotPrefab == null || mContainer == null)
            {
                CustomConsoleLog.Error("UI", "分配の表示の「枠のプレハブ」か「並べる場所」が未設定のため、分配の帯を出せません", this);
                return;
            }

            Build();
            mDistribution.OnChanged += Refresh;
            Refresh();
        }

        /* 表示 */

        // バランスの枠とユニットの枠を作り直す
        private void Build()
        {
            foreach (Transform child in mContainer) Destroy(child.gameObject);
            mUnitSlots.Clear();

            mBalanceSlot = Instantiate(mSlotPrefab, mContainer);
            mBalanceSlot.SetupBalance();
            foreach (var slot in mDistribution.Slots)
            {
                var view = Instantiate(mSlotPrefab, mContainer);
                view.SetupUnit(PPUnitDisplay.ResolveIcon(mUnitVisualCatalog, slot.Unit));
                mUnitSlots.Add(view);
            }
        }

        private void Refresh()
        {
            mBalanceSlot.SetMarks(mDistribution.IsBalance, false);
            int next = mDistribution.IsBalance ? mDistribution.NextTarget : -1;
            for (int i = 0; i < mUnitSlots.Count; i++)
            {
                var slot = mDistribution.Slots[i];
                mUnitSlots[i].SetCount(slot.Count, slot.Cost);
                mUnitSlots[i].SetMarks(mDistribution.Selected == i, next == i);
            }
        }
    }
}
