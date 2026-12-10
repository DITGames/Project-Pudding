/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPBuffListView.cs
 * @author hqrse
 * @date 2026/12/10
 * @brief 効果中のバフの一覧の表示
 * =====================================*/

using System.Collections.Generic;
using AttributeUtility;
using UnityEngine;

namespace PPCore
{
    // 効果中のバフを、効果の始まった順に 1 行ずつ並べる。効果が無い間は一覧ごと隠す
    public class PPBuffListView : MonoBehaviour
    {
        /* インスペクタ設定 */

        [Label("行のプレハブ")]
        [SerializeField] private PPBuffItemView mRowPrefab;
        // 行を並べる親。縦の並びは親のレイアウトに任せる
        [Label("行を並べる場所")]
        [SerializeField] private Transform mContainer;
        // 効果が無い間に隠す物(背景や見出しを含む一覧の外枠)。未設定ならこのオブジェクトの子だけを出し入れする
        [Label("空のときに隠す物")]
        [SerializeField] private GameObject mRoot;

        /* 状態 */

        private PPBuffEffects mBuffs;
        // 使い回す行。効果の数より多い分は隠す
        private readonly List<PPBuffItemView> mRows = new();

        /* Unity イベント */

        // 残り秒数を毎フレーム書き換える。行の数は効果が変わったときだけ変える
        private void Update()
        {
            if (mBuffs == null) return;

            var entries = mBuffs.Entries;
            for (int i = 0; i < entries.Count && i < mRows.Count; i++) mRows[i].SetRemaining(entries[i].Remaining);
        }

        private void OnDestroy()
        {
            if (mBuffs != null) mBuffs.OnChanged -= Refresh;
        }

        /* 初期化・接続 */

        // 効果中のバフを出し始める
        public void Bind(PPBuffEffects aBuffs)
        {
            if (mBuffs != null) mBuffs.OnChanged -= Refresh;
            mBuffs = aBuffs;
            if (mBuffs != null) mBuffs.OnChanged += Refresh;
            Refresh();
        }

        /* 表示 */

        // 効果の数だけ行を出して中身を入れ直し、効果が無ければ一覧を隠す
        private void Refresh()
        {
            var entries = mBuffs?.Entries;
            int count = entries?.Count ?? 0;
            if (mRoot != null) mRoot.SetActive(count > 0);
            if (mRowPrefab == null || mContainer == null) return;

            while (mRows.Count < count) mRows.Add(Instantiate(mRowPrefab, mContainer));
            for (int i = 0; i < mRows.Count; i++)
            {
                bool isUsed = i < count;
                mRows[i].gameObject.SetActive(isUsed);
                if (isUsed) mRows[i].Setup(entries[i]);
            }
        }
    }
}
