/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPCoinDistributionView.cs
 * @author hqrse
 * @date 2026/12/01
 * @brief 画面の左の帯に 1 列か 2 列で出す、落ちたコインの分配先とユニットごとのゲージ
 * =====================================*/

using System.Collections.Generic;
using AttributeUtility;
using CustomConsole;
using UnityEngine;
using UnityEngine.Serialization;

namespace PPCore
{
    // 分配の表示。バランスの枠とパーティの順のユニットの枠を左の列から並べ、選択中・次の分配先・溜まった枚数を出す
    public class PPCoinDistributionView : MonoBehaviour
    {
        /* インスペクタ設定 */

        [Label("枠のプレハブ")]
        [SerializeField] private PPCoinDistributionSlotView mSlotPrefab;
        // 上から順に並べる。PPCoinDistribution.LeftColumnCount 個を並べ、所持コインの欄を一番下に残す
        [Label("左の列")]
        [FormerlySerializedAs("mContainer")]
        [SerializeField] private RectTransform mLeftColumn;
        // 左の列に入りきらない枠を上から並べる。枠が無ければ隠し、帯の幅を左の列だけにする
        [Label("右の列")]
        [SerializeField] private RectTransform mRightColumn;
        // 左の列の中に置き、枠を並べた後も一番下に保つ。未設定なら何もしない
        [Label("所持コインの欄")]
        [SerializeField] private RectTransform mStockRow;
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
            if (mSlotPrefab == null || mLeftColumn == null || mRightColumn == null)
            {
                CustomConsoleLog.Error("UI", "分配の表示の「枠のプレハブ」か「左の列」「右の列」が未設定のため、分配先を出せません", this);
                return;
            }

            Build();
            mDistribution.OnChanged += Refresh;
            Refresh();
        }

        /* 表示 */

        // バランスの枠とユニットの枠を作り直す。所持コインの欄など、枠でない子は残す
        private void Build()
        {
            ClearSlots(mLeftColumn);
            ClearSlots(mRightColumn);
            mUnitSlots.Clear();

            int leftCount = mDistribution.LeftColumnCount;
            mBalanceSlot = Instantiate(mSlotPrefab, mLeftColumn);
            mBalanceSlot.SetupBalance();
            for (int i = 0; i < mDistribution.Slots.Count; i++)
            {
                // 選べる枠の番号はバランスが 0 のため、ユニットは i + 1
                var view = Instantiate(mSlotPrefab, i + 1 < leftCount ? mLeftColumn : mRightColumn);
                view.SetupUnit(PPUnitDisplay.ResolveIcon(mUnitVisualCatalog, mDistribution.Slots[i].Unit));
                mUnitSlots.Add(view);
            }
            mRightColumn.gameObject.SetActive(mDistribution.SelectableCount > leftCount);
            if (mStockRow != null) mStockRow.SetAsLastSibling();
        }

        private static void ClearSlots(RectTransform aColumn)
        {
            foreach (Transform child in aColumn)
            {
                if (child.TryGetComponent<PPCoinDistributionSlotView>(out _)) Destroy(child.gameObject);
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
