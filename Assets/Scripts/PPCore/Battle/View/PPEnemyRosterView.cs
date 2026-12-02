/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPEnemyRosterView.cs
 * @author hqrse
 * @date 2026/12/02
 * @brief 画面の右に縦に並べる、そのバトルで出てくる敵の一覧
 * =====================================*/

using System.Collections.Generic;
using AttributeUtility;
using CustomConsole;
using UnityEngine;

namespace PPCore
{
    // そのバトルで出てくる敵の種類を、アイコンとレベルで上から並べる。閲覧済みが変わるたびにシルエットを出し直す
    public class PPEnemyRosterView : MonoBehaviour
    {
        /* インスペクタ設定 */

        [Label("行のプレハブ")]
        [SerializeField] private PPEnemyRosterItemView mItemPrefab;
        // 行を上から並べる場所。未設定ならこのオブジェクトに並べる
        [Label("並べる場所")]
        [SerializeField] private RectTransform mContainer;
        [Label("ユニットの見た目カタログ")]
        [SerializeField] private PPUnitVisualCatalog mUnitVisualCatalog;

        /* 状態 */

        // 添字は並べた行の順
        private readonly List<PPUnitDefinition> mUnits = new();
        private readonly List<PPEnemyRosterItemView> mItems = new();
        private bool mIsSubscribed;

        /* Unity イベント */

        // 閲覧済みの通知は、出している間だけ受ける。破棄された一覧を呼ばせないよう、消えるときに必ず外す
        private void OnEnable()
        {
            if (mItems.Count > 0) Subscribe();
            Refresh();
        }

        private void OnDisable() => Unsubscribe();

        private void OnDestroy() => Unsubscribe();

        /* 初期化・接続 */

        // 敵の種類を並び順のまま行にする。レベルが載っていない種類は Lv1。種類が無ければ一覧ごと隠す
        public void Bind(IReadOnlyList<PPUnitDefinition> aUnits, IReadOnlyDictionary<PPUnitDefinition, int> aLevels)
        {
            if (mItemPrefab == null)
            {
                CustomConsoleLog.Error("UI", "敵一覧の「行のプレハブ」が未設定のため、敵の一覧を出せません", this);
                return;
            }

            Build(aUnits, aLevels);
            gameObject.SetActive(mItems.Count > 0);
            if (mItems.Count == 0) return;
            if (isActiveAndEnabled) Subscribe();
            Refresh();
        }

        /* 表示 */

        private void Build(IReadOnlyList<PPUnitDefinition> aUnits, IReadOnlyDictionary<PPUnitDefinition, int> aLevels)
        {
            var container = mContainer != null ? mContainer : (RectTransform)transform;
            foreach (var item in mItems)
            {
                if (item != null) Destroy(item.gameObject);
            }
            mItems.Clear();
            mUnits.Clear();
            if (aUnits == null) return;

            foreach (var unit in aUnits)
            {
                if (unit == null) continue;
                var item = Instantiate(mItemPrefab, container);
                int level = aLevels != null && aLevels.TryGetValue(unit, out var found) ? found : 1;
                item.Setup(PPUnitDisplay.ResolveIcon(mUnitVisualCatalog, unit), level);
                mItems.Add(item);
                mUnits.Add(unit);
            }
        }

        private void Refresh()
        {
            for (int i = 0; i < mItems.Count; i++) mItems[i].SetSeen(PPUserDataStore.IsUnitSeen(mUnits[i]));
        }

        /* ヘルパー */

        private void Subscribe()
        {
            if (mIsSubscribed) return;
            PPUserDataStore.OnChanged += Refresh;
            mIsSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (!mIsSubscribed) return;
            PPUserDataStore.OnChanged -= Refresh;
            mIsSubscribed = false;
        }
    }
}
