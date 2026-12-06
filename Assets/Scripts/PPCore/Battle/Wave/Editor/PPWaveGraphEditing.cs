/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveGraphEditing.cs
 * @author hqrse
 * @date 2026/12/07
 * @brief バトル定義のウェーブのノードと線を SerializedObject で書き換える処理(足す・消す・動かす・つなぐ・複製・条件の行)
 * =====================================*/

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // ノード形式のウェーブを SerializedObject で書き換える。書き込みの確定(ApplyModifiedProperties)と Undo のまとめは呼び出し側が行う
    // ノードは識別子で引く。識別子が重なっていれば、PPWaveGraph.AllNodes の順で最初のもの(ノード図に出ているもの)を扱う
    public static class PPWaveGraphEditing
    {
        /* 定数 */

        public const string GraphPath = "mWave.mGraph";
        private const float DefaultSeconds = 20f;
        private const float DefaultPercent = 50f;
        // 層の深さの条件の既定。マップの最初のバトルのマス
        private const int DefaultDepth = 1;
        private const int DefaultUnitCount = 10;
        private static readonly string[] NodeListNames = { "mBranches", "mWaits", "mSpawns" };

        /* 問い合わせ */

        // 識別子のノードの SerializedProperty。見つからなければ null
        public static SerializedProperty FindNode(SerializedObject aObject, string aId)
        {
            if (string.IsNullOrEmpty(aId)) return null;
            var start = aObject.FindProperty($"{GraphPath}.mStart");
            if (start != null && start.FindPropertyRelative("mId").stringValue == aId) return start;
            foreach (string listName in NodeListNames)
            {
                var list = aObject.FindProperty($"{GraphPath}.{listName}");
                int index = IndexOf(list, aId);
                if (index >= 0) return list.GetArrayElementAtIndex(index);
            }
            return null;
        }

        // 線の番号。無ければ -1
        public static int FindLinkIndex(SerializedObject aObject, string aFromId, PPWavePort aPort, string aToId)
        {
            var links = aObject.FindProperty($"{GraphPath}.mLinks");
            for (int i = 0; i < links.arraySize; i++)
            {
                var link = links.GetArrayElementAtIndex(i);
                if (link.FindPropertyRelative("mFromId").stringValue == aFromId && link.FindPropertyRelative("mPort").enumValueIndex == (int)aPort && link.FindPropertyRelative("mToId").stringValue == aToId) return i;
            }
            return -1;
        }

        /* ノード */

        // ノードを足し、識別子を返す。名前は「種類 番号」、中身は種類ごとの既定(スポーンは空の 1 行、待機は 20 秒、分岐は層の深さ 1 以上)
        public static string AddNode(SerializedObject aObject, PPWaveNodeKind aKind, Vector2 aPosition)
        {
            var list = aObject.FindProperty($"{GraphPath}.{GetListName(aKind)}");
            var node = AppendElement(list);
            string id = PPWaveNode.NewId();
            node.FindPropertyRelative("mId").stringValue = id;
            node.FindPropertyRelative("mName").stringValue = $"{PPWaveNode.GetKindName(aKind)} {list.arraySize}";
            node.FindPropertyRelative("mPosition").vector2Value = aPosition;
            switch (aKind)
            {
                case PPWaveNodeKind.Spawn:
                    var spawns = node.FindPropertyRelative("mSpawns");
                    spawns.ClearArray();
                    InitializeSpawn(AppendElement(spawns));
                    node.FindPropertyRelative("mIsOnce").boolValue = false;
                    break;
                case PPWaveNodeKind.Wait:
                    var waitRows = node.FindPropertyRelative("mConditions");
                    waitRows.ClearArray();
                    InitializeCondition(AppendElement(waitRows), PPWaveStartKind.Elapsed, null, PPWaveConditionJoin.Or);
                    break;
                case PPWaveNodeKind.Branch:
                    var branchRows = node.FindPropertyRelative("mConditions");
                    branchRows.ClearArray();
                    InitializeCondition(AppendElement(branchRows), PPWaveStartKind.Depth, null, PPWaveConditionJoin.Or);
                    break;
            }
            return id;
        }

        // ノードを消す。開始は消さない。そのノードの線と、スポーンなら他のノードのその全滅を見る条件も一緒に消す
        // 「全滅」の行は対象が無いと決して成り立たないため組ごと、「まだ全滅していない」の行は常に成り立つため行だけ消す
        public static bool RemoveNode(SerializedObject aObject, string aId)
        {
            if (string.IsNullOrEmpty(aId) || aId == PPWaveStartNode.StartId) return false;
            bool isRemoved = false;
            foreach (string listName in NodeListNames)
            {
                var list = aObject.FindProperty($"{GraphPath}.{listName}");
                int index = IndexOf(list, aId);
                if (index < 0) continue;
                list.DeleteArrayElementAtIndex(index);
                isRemoved = true;
                break;
            }
            if (!isRemoved) return false;

            // 同じ識別子のノードが残っていれば、線と条件はそのノードのものとして残す
            if (FindNode(aObject, aId) != null) return true;
            var links = aObject.FindProperty($"{GraphPath}.mLinks");
            for (int i = links.arraySize - 1; i >= 0; i--)
            {
                var link = links.GetArrayElementAtIndex(i);
                if (link.FindPropertyRelative("mFromId").stringValue == aId || link.FindPropertyRelative("mToId").stringValue == aId) links.DeleteArrayElementAtIndex(i);
            }
            foreach (var conditions in EnumerateConditionLists(aObject))
            {
                for (int c = conditions.arraySize - 1; c >= 0; c--)
                {
                    var condition = conditions.GetArrayElementAtIndex(c);
                    if (condition.FindPropertyRelative("mKind").enumValueIndex != (int)PPWaveStartKind.StageWiped || condition.FindPropertyRelative("mStageId").stringValue != aId) continue;
                    // 組ごと消したら、その組の先頭の前から調べ続ける
                    if (condition.FindPropertyRelative("mIsNegated").boolValue) RemoveConditionRow(conditions, c);
                    else c = RemoveConditionGroupAt(conditions, c);
                }
            }
            return true;
        }

        public static bool SetPosition(SerializedObject aObject, string aId, Vector2 aPosition)
        {
            var node = FindNode(aObject, aId);
            if (node == null) return false;
            node.FindPropertyRelative("mPosition").vector2Value = aPosition;
            return true;
        }

        // ノードを複製し、元の識別子 → 複製の識別子を返す。名前に「のコピー」を付け、aOffset だけずらす。開始は写さない
        // 写したノードどうしの線も写し、写した条件の全滅の対象が写したスポーンなら、写した側へ付け替える
        public static Dictionary<string, string> DuplicateNodes(SerializedObject aObject, IEnumerable<string> aIds, Vector2 aOffset)
        {
            var map = new Dictionary<string, string>();
            foreach (string id in aIds)
            {
                if (string.IsNullOrEmpty(id) || id == PPWaveStartNode.StartId || map.ContainsKey(id)) continue;
                foreach (string listName in NodeListNames)
                {
                    var list = aObject.FindProperty($"{GraphPath}.{listName}");
                    int index = IndexOf(list, id);
                    if (index < 0) continue;
                    // 番号 index に足すと、index + 1 が元の写しになる。後ろへ動かして並びを保つ
                    list.InsertArrayElementAtIndex(index);
                    list.MoveArrayElement(index + 1, list.arraySize - 1);
                    var copy = list.GetArrayElementAtIndex(list.arraySize - 1);
                    string copyId = PPWaveNode.NewId();
                    copy.FindPropertyRelative("mId").stringValue = copyId;
                    var name = copy.FindPropertyRelative("mName");
                    name.stringValue = $"{name.stringValue} のコピー";
                    var position = copy.FindPropertyRelative("mPosition");
                    position.vector2Value += aOffset;
                    map[id] = copyId;
                    break;
                }
            }
            if (map.Count == 0) return map;

            var links = aObject.FindProperty($"{GraphPath}.mLinks");
            int linkCount = links.arraySize;
            for (int i = 0; i < linkCount; i++)
            {
                var link = links.GetArrayElementAtIndex(i);
                if (!map.TryGetValue(link.FindPropertyRelative("mFromId").stringValue, out string from) || !map.TryGetValue(link.FindPropertyRelative("mToId").stringValue, out string to)) continue;
                AddLink(aObject, from, (PPWavePort)link.FindPropertyRelative("mPort").enumValueIndex, to);
            }
            foreach (string copyId in map.Values)
            {
                var conditions = FindNode(aObject, copyId)?.FindPropertyRelative("mConditions");
                if (conditions == null) continue;
                for (int c = 0; c < conditions.arraySize; c++)
                {
                    var target = conditions.GetArrayElementAtIndex(c).FindPropertyRelative("mStageId");
                    if (map.TryGetValue(target.stringValue ?? string.Empty, out string mapped)) target.stringValue = mapped;
                }
            }
            return map;
        }

        /* 線 */

        // 線を足す。同じ線があれば足さず false
        public static bool AddLink(SerializedObject aObject, string aFromId, PPWavePort aPort, string aToId)
        {
            if (FindLinkIndex(aObject, aFromId, aPort, aToId) >= 0) return false;
            var link = AppendElement(aObject.FindProperty($"{GraphPath}.mLinks"));
            link.FindPropertyRelative("mFromId").stringValue = aFromId;
            link.FindPropertyRelative("mPort").enumValueIndex = (int)aPort;
            link.FindPropertyRelative("mToId").stringValue = aToId;
            return true;
        }

        public static bool RemoveLink(SerializedObject aObject, string aFromId, PPWavePort aPort, string aToId)
        {
            int index = FindLinkIndex(aObject, aFromId, aPort, aToId);
            if (index < 0) return false;
            aObject.FindProperty($"{GraphPath}.mLinks").DeleteArrayElementAtIndex(index);
            return true;
        }

        /* 行 */

        // 出す敵の行の既定。行があれば呼ばず、最後の行の写しのままにする
        public static void InitializeSpawn(SerializedProperty aSpawn)
        {
            aSpawn.FindPropertyRelative("mUnit").objectReferenceValue = null;
            aSpawn.FindPropertyRelative("mCount").intValue = 5;
            aSpawn.FindPropertyRelative("mInterval").floatValue = 3f;
            aSpawn.FindPropertyRelative("mFirstDelay").floatValue = 0f;
        }

        public static void InitializeCondition(SerializedProperty aCondition, PPWaveStartKind aKind, string aTargetId, PPWaveConditionJoin aJoin)
        {
            aCondition.FindPropertyRelative("mJoin").enumValueIndex = (int)aJoin;
            aCondition.FindPropertyRelative("mIsNegated").boolValue = false;
            aCondition.FindPropertyRelative("mUnitScope").enumValueIndex = (int)PPWaveUnitScope.Enemy;
            aCondition.FindPropertyRelative("mUnitCount").intValue = DefaultUnitCount;
            aCondition.FindPropertyRelative("mCountOrigin").enumValueIndex = (int)PPWaveCountOrigin.BattleStart;
            aCondition.FindPropertyRelative("mKind").enumValueIndex = (int)aKind;
            aCondition.FindPropertyRelative("mSeconds").floatValue = DefaultSeconds;
            aCondition.FindPropertyRelative("mStageId").stringValue = aTargetId ?? string.Empty;
            aCondition.FindPropertyRelative("mSide").enumValueIndex = (int)BattleSide.Enemy;
            aCondition.FindPropertyRelative("mPercent").floatValue = DefaultPercent;
            aCondition.FindPropertyRelative("mDepthCompare").enumValueIndex = (int)PPWaveDepthCompare.AtLeast;
            aCondition.FindPropertyRelative("mDepth").intValue = DefaultDepth;
            aCondition.FindPropertyRelative("mIsOnce").boolValue = false;
        }

        // 条件の行を消す。消す行が組の先頭で、次の行が同じ組なら、次の行のつなぎを「または」にして組の先頭にする
        public static void RemoveConditionRow(SerializedProperty aConditions, int aIndex)
        {
            bool isHead = aIndex == 0 || aConditions.GetArrayElementAtIndex(aIndex).FindPropertyRelative("mJoin").enumValueIndex == (int)PPWaveConditionJoin.Or;
            if (isHead && aIndex + 1 < aConditions.arraySize) aConditions.GetArrayElementAtIndex(aIndex + 1).FindPropertyRelative("mJoin").enumValueIndex = (int)PPWaveConditionJoin.Or;
            aConditions.DeleteArrayElementAtIndex(aIndex);
        }

        // 行 aIndex を含む組の行をまとめて消し、組の先頭の番号を返す。次の組の先頭はもともと「または」のため直さなくてよい
        public static int RemoveConditionGroupAt(SerializedProperty aConditions, int aIndex)
        {
            int start = aIndex;
            while (start > 0 && IsJoinedWithAnd(aConditions, start)) start--;
            int end = aIndex + 1;
            while (end < aConditions.arraySize && IsJoinedWithAnd(aConditions, end)) end++;
            for (int i = end - 1; i >= start; i--) aConditions.DeleteArrayElementAtIndex(i);
            return start;
        }

        public static SerializedProperty AppendElement(SerializedProperty aList)
        {
            aList.InsertArrayElementAtIndex(aList.arraySize);
            return aList.GetArrayElementAtIndex(aList.arraySize - 1);
        }

        /* ヘルパー */

        private static string GetListName(PPWaveNodeKind aKind) => aKind switch
        {
            PPWaveNodeKind.Branch => "mBranches",
            PPWaveNodeKind.Wait => "mWaits",
            _ => "mSpawns",
        };

        private static int IndexOf(SerializedProperty aList, string aId)
        {
            if (aList == null) return -1;
            for (int i = 0; i < aList.arraySize; i++)
            {
                if (aList.GetArrayElementAtIndex(i).FindPropertyRelative("mId").stringValue == aId) return i;
            }
            return -1;
        }

        private static IEnumerable<SerializedProperty> EnumerateConditionLists(SerializedObject aObject)
        {
            foreach (string listName in new[] { "mBranches", "mWaits" })
            {
                var list = aObject.FindProperty($"{GraphPath}.{listName}");
                for (int i = 0; i < list.arraySize; i++) yield return list.GetArrayElementAtIndex(i).FindPropertyRelative("mConditions");
            }
        }

        private static bool IsJoinedWithAnd(SerializedProperty aConditions, int aIndex)
            => aConditions.GetArrayElementAtIndex(aIndex).FindPropertyRelative("mJoin").enumValueIndex == (int)PPWaveConditionJoin.And;
    }
}
