/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPDropItemDefinition.cs
 * @author hqrse
 * @date 2026/12/02
 * @brief 敵を倒したときにプッシャーの台へ落ちてくるアイテムの定義
 * =====================================*/

using System;
using AttributeUtility;
using UnityEngine;

namespace PPCore
{
    // ドロップするアイテムの種類。バフアイテムなどは後から足す
    public enum PPDropItemKind
    {
        // ユニットの絵が描かれたコイン。落とすと絵のユニットが生まれる。絵のユニットは出るときに編成から選ぶ
        [InspectorName("ユニットアイテム")]
        UnitItem = 0,
    }

    // ユニット定義のドロップの一覧の 1 行。行ごとに別々に確率で判定する
    [Serializable]
    public struct PPDropEntry
    {
        [Label("ドロップ定義")]
        public PPDropItemDefinition Item;
        // 0〜1。1 なら必ず出る
        [Label("確率")]
        [Range(0f, 1f)]
        public float Chance;
    }

    // 敵を倒したときに台へ落ちてくるアイテムの定義。種類ごとの中身は種類を足すときに持たせる
    [CreateAssetMenu(fileName = "PDI_DropItem", menuName = "Project-Pudding/Definition/PPDropItemDefinition")]
    public class PPDropItemDefinition : ScriptableObject
    {
        /* インスペクタ設定 */

        [Label("種類")]
        [SerializeField] private PPDropItemKind mKind = PPDropItemKind.UnitItem;

        /* プロパティ */

        public PPDropItemKind Kind => mKind;
    }
}
