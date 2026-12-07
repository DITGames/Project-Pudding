/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveConditionEditorGUI.cs
 * @author hqrse
 * @date 2026/11/29
 * @brief バトルエディタの、待機・分岐ノードの条件の欄(全体の文・かつ でつないだ組の枠・または の区切り・条件の行。Play 中は組の成り立ちと行の今の値)
 * =====================================*/

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // 待機・分岐の条件の欄を描く。値は SerializedProperty で読み書きし、行や組を足す・消す操作はウィンドウの RunAfterCommit に任せる
    // 否定とつなぎの切り替えは値を書くだけにして、描くコントロールの数を変えない(入力中の値が別の欄に入らないようにするため)
    // 選べる種類はノードの種類で決まる(待機は層の深さ・エリート戦を除く、分岐は時間・被弾を除く)
    public static class PPWaveConditionEditorGUI
    {
        /* 定数 */

        private const float NegateWidth = 40f;
        // 並びは PPWaveStartKind の順
        private static readonly string[] KindNames = { "時間", "全滅", "被弾", "HP", "深さ", "出現", "エリート" };
        private static readonly string[] KindMenuNames = { "時間が経ったら", "スポーンの敵が全滅したら", "拠点がダメージを受けたら", "拠点の HP が x% 以下になったら", "層の深さが x のとき", "ユニットが x 体出たら", "エリート戦のとき" };
        private static readonly string[] DepthCompareNames = { "以上", "以下", "ちょうど" };
        private static readonly string[] ScopeNames = { "味方", "敵", "全体" };
        private static readonly string[] OriginNames = { "バトル開始から", "待ち始めから" };

        /* 描画 */

        // 待機・分岐 aNode の条件を描く。aRows は確定した値、aProperty はその SerializedProperty
        public static void Draw(PPBattleEditorWindow aWindow, PPWaveGraph aGraph, PPWaveNode aNode, IReadOnlyList<PPWaveStartCondition> aRows, SerializedProperty aProperty)
        {
            bool isBranch = aNode.Kind == PPWaveNodeKind.Branch;
            GUILayout.Label(isBranch ? "「はい」へ進む条件" : "進む条件", PPWaveEditorStyles.Section);
            if (aProperty.arraySize == 0)
            {
                GUILayout.Label(isBranch ? "条件なし: いつも「はい」へ進む" : "条件なし: たどり着いたらすぐ進む", PPWaveEditorStyles.SubLabel);
            }
            else
            {
                // 全体の文は、確定した値(定義)から作る。打っている途中の値は次の描画で反映される
                GUILayout.Label(PPWaveConditionGroups.DescribeAll(aRows, aGraph, false), PPWaveEditorStyles.ConditionSummary);
            }

            int group = 0;
            for (int start = 0; start < aProperty.arraySize; group++)
            {
                int end = GetGroupEnd(aProperty, start);
                if (group > 0) GUILayout.Label("または", PPWaveEditorStyles.OrLabel);
                DrawGroup(aWindow, aGraph, aNode, aRows, aProperty, start, end, group);
                start = end;
            }
            DrawAddMenu(aWindow, isBranch, new GUIContent(aProperty.arraySize == 0 ? "+ 条件" : "+ または(組を足す)", "新しい組を足します。組どうしは、どれか 1 つを満たせば成り立ちます"), -1, 150f);
        }

        // 組 1 つ。見出し(組の番号・組を消す)・行・「+ かつ」
        private static void DrawGroup(PPBattleEditorWindow aWindow, PPWaveGraph aGraph, PPWaveNode aNode, IReadOnlyList<PPWaveStartCondition> aRowValues, SerializedProperty aRows, int aStart, int aEnd, int aGroup)
        {
            bool isBranch = aNode.Kind == PPWaveNodeKind.Branch;
            var runner = aWindow.LiveRunner;
            using (new EditorGUILayout.VerticalScope(PPWaveEditorStyles.GroupBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label($"組 {aGroup + 1}", PPWaveEditorStyles.SubLabel, GUILayout.ExpandWidth(false));
                    if (runner != null) PPWaveRuntimeGUI.DrawGroupStatus(runner, aNode, aStart, aEnd, aGroup);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(new GUIContent("組を消す ×", "この組の条件をまとめて消す"), EditorStyles.miniButton, GUILayout.Width(72f))) aWindow.RunAfterCommit(() => aWindow.RemoveConditionGroup(aGroup));
                }
                for (int i = aStart; i < aEnd; i++)
                {
                    if (i > aStart) GUILayout.Label("かつ", PPWaveEditorStyles.AndLabel);
                    DrawCondition(aWindow, aGraph, aNode, aRowValues, aRows.GetArrayElementAtIndex(i), i);
                }
                DrawAddMenu(aWindow, isBranch, new GUIContent("+ かつ", "この組に条件を足します。組の中の条件は、すべて満たしたときに成り立ちます"), aGroup, 64f);
            }
        }

        // 条件 1 行。否定・種類・種類ごとの欄・(待機なら)1 度だけ・消すボタン。否定のときは、行の言葉を否定の言い方にする
        // Play 中は、枠の中の 2 行目に今の値を出す(文字だけで、欄の数は変えない)
        private static void DrawCondition(PPBattleEditorWindow aWindow, PPWaveGraph aGraph, PPWaveNode aNode, IReadOnlyList<PPWaveStartCondition> aRowValues, SerializedProperty aCondition, int aIndex)
        {
            using (new EditorGUILayout.VerticalScope(PPWaveEditorStyles.RowBox))
            {
                DrawConditionFields(aWindow, aGraph, aNode.Kind == PPWaveNodeKind.Branch, aCondition, aIndex);
                var runner = aWindow.LiveRunner;
                if (runner != null) PPWaveRuntimeGUI.DrawConditionProgress(runner, aGraph, aNode, aRowValues, aIndex);
            }
        }

        private static void DrawConditionFields(PPBattleEditorWindow aWindow, PPWaveGraph aGraph, bool aIsBranch, SerializedProperty aCondition, int aIndex)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var negated = aCondition.FindPropertyRelative("mIsNegated");
                bool no = negated.boolValue;
                var backColor = GUI.backgroundColor;
                if (no) GUI.backgroundColor = PPWaveEditorStyles.NegatedColor;
                EditorGUI.BeginChangeCheck();
                bool negatedValue = GUILayout.Toggle(no, new GUIContent("否定", "押すと、この条件が成り立っていないときに成り立ちます"), EditorStyles.miniButton, GUILayout.Width(NegateWidth));
                if (EditorGUI.EndChangeCheck()) negated.boolValue = negatedValue;
                GUI.backgroundColor = backColor;

                var kind = aCondition.FindPropertyRelative("mKind");
                // 種類を選び直したイベントの途中で欄の数が変わらないよう、選ぶ前の種類で描く
                var current = (PPWaveStartKind)kind.enumValueIndex;
                DrawKindPopup(kind, aIsBranch);
                switch (current)
                {
                    case PPWaveStartKind.Elapsed:
                        GUILayout.Label("待ち始めから", GUILayout.ExpandWidth(false));
                        PPWaveNodeEditorGUI.DrawFloatField(aCondition.FindPropertyRelative("mSeconds"), 0f, 48f);
                        GUILayout.Label(no ? "秒以内" : "秒", GUILayout.ExpandWidth(false));
                        break;
                    case PPWaveStartKind.StageWiped:
                        PPWaveNodeEditorGUI.DrawSpawnPopup(aGraph, aCondition.FindPropertyRelative("mStageId"), 120f);
                        GUILayout.Label(no ? "がまだ全滅していない" : "が全滅", GUILayout.ExpandWidth(false));
                        break;
                    case PPWaveStartKind.BaseDamaged:
                        PPWaveNodeEditorGUI.DrawSidePopup(aCondition.FindPropertyRelative("mSide"));
                        GUILayout.Label(no ? "拠点が被弾していない" : "拠点が被弾", GUILayout.ExpandWidth(false));
                        break;
                    case PPWaveStartKind.BaseHp:
                        PPWaveNodeEditorGUI.DrawSidePopup(aCondition.FindPropertyRelative("mSide"));
                        GUILayout.Label("拠点の HP", GUILayout.ExpandWidth(false));
                        PPWaveNodeEditorGUI.DrawFloatField(aCondition.FindPropertyRelative("mPercent"), 0f, 40f);
                        GUILayout.Label(no ? "% より上" : "% 以下", GUILayout.ExpandWidth(false));
                        break;
                    case PPWaveStartKind.Depth:
                        var depth = aCondition.FindPropertyRelative("mDepth");
                        var compare = aCondition.FindPropertyRelative("mDepthCompare");
                        GUILayout.Label(new GUIContent("層の深さ", "マップの開始のマスが 0 で、1 層進むごとに +1 です"), GUILayout.ExpandWidth(false));
                        PPWaveNodeEditorGUI.DrawIntField(depth, 0, 40f);
                        PPWaveNodeEditorGUI.DrawPopup(compare, DepthCompareNames, 72f);
                        // 否定かどうかで欄の数を変えないよう、文字は常に描く(否定でなければ空)
                        GUILayout.Label(no ? $"でない(= {depth.intValue} {PPWaveStartCondition.GetNegatedDepthCompareText((PPWaveDepthCompare)compare.enumValueIndex)})" : string.Empty, GUILayout.ExpandWidth(false));
                        break;
                    case PPWaveStartKind.SpawnedCount:
                        // 分岐はその場で判定するため、待ち始めからは数えられない(バトル開始からだけ)
                        if (aIsBranch) GUILayout.Label("バトル開始から", GUILayout.ExpandWidth(false));
                        else PPWaveNodeEditorGUI.DrawPopup(aCondition.FindPropertyRelative("mCountOrigin"), OriginNames, 104f);
                        PPWaveNodeEditorGUI.DrawPopup(aCondition.FindPropertyRelative("mUnitScope"), ScopeNames, 48f);
                        GUILayout.Label("が", GUILayout.ExpandWidth(false));
                        PPWaveNodeEditorGUI.DrawIntField(aCondition.FindPropertyRelative("mUnitCount"), 1, 40f);
                        GUILayout.Label(no ? "体出ていない" : "体出た", GUILayout.ExpandWidth(false));
                        break;
                    case PPWaveStartKind.Elite:
                        GUILayout.Label(new GUIContent(no ? "エリート戦でない(通常戦・ボス)" : "エリート戦", "マップのエリートのマスのバトルか。バトルエディタのテストでは帯の「エリート戦」、単体の Play では「エリート戦として遊ぶ」の値"), GUILayout.ExpandWidth(false));
                        break;
                }
                GUILayout.FlexibleSpace();
                if (!aIsBranch)
                {
                    var once = aCondition.FindPropertyRelative("mIsOnce");
                    EditorGUI.BeginChangeCheck();
                    bool onceValue = GUILayout.Toggle(once.boolValue, new GUIContent("1 度だけ", "この条件を含む組で 1 度進んだら、以降は待ち直してもその組では進みません"), GUILayout.ExpandWidth(false));
                    if (EditorGUI.EndChangeCheck()) once.boolValue = onceValue;
                }
                if (GUILayout.Button(new GUIContent("×", "この条件を消す"), EditorStyles.miniButton, GUILayout.Width(PPWaveNodeEditorGUI.RemoveWidth))) aWindow.RunAfterCommit(() => aWindow.RemoveCondition(aIndex));
            }
        }

        // 種類の欄。ノードで使える種類だけを出す。使えない種類が入っていれば、末尾に「(使えない)」を付けて出す
        private static void DrawKindPopup(SerializedProperty aKind, bool aIsBranch)
        {
            var kinds = new List<PPWaveStartKind>();
            var labels = new List<string>();
            for (int k = 0; k < KindNames.Length; k++)
            {
                if (!IsAllowed((PPWaveStartKind)k, aIsBranch)) continue;
                kinds.Add((PPWaveStartKind)k);
                labels.Add(KindNames[k]);
            }
            var current = (PPWaveStartKind)aKind.enumValueIndex;
            int index = kinds.IndexOf(current);
            if (index < 0)
            {
                kinds.Add(current);
                labels.Add($"{KindNames[(int)current]}(使えない)");
                index = kinds.Count - 1;
            }
            EditorGUI.BeginChangeCheck();
            int picked = EditorGUILayout.Popup(index, labels.ToArray(), GUILayout.Width(64f));
            if (EditorGUI.EndChangeCheck()) aKind.enumValueIndex = (int)kinds[picked];
        }

        // 条件の種類を選ぶメニューのボタン。aGroup の組の最後に足す(-1 なら新しい組)
        private static void DrawAddMenu(PPBattleEditorWindow aWindow, bool aIsBranch, GUIContent aContent, int aGroup, float aWidth)
        {
            if (!EditorGUILayout.DropdownButton(aContent, FocusType.Passive, GUILayout.Width(aWidth))) return;
            // 行が増えると後ろの欄の位置がずれるため、メニューを出す前に入力中の欄を閉じる
            GUI.FocusControl(null);
            var menu = new GenericMenu();
            for (int k = 0; k < KindMenuNames.Length; k++)
            {
                var kind = (PPWaveStartKind)k;
                if (!IsAllowed(kind, aIsBranch)) continue;
                menu.AddItem(new GUIContent(KindMenuNames[k]), false, () => aWindow.AddCondition(kind, aGroup));
            }
            menu.ShowAsContext();
        }

        /* ヘルパー */

        // ノードに置ける種類か。分岐の「ユニットが x 体出たら」は、数え始めをバトル開始にすれば置ける
        private static bool IsAllowed(PPWaveStartKind aKind, bool aIsBranch)
            => aIsBranch ? aKind is not (PPWaveStartKind.Elapsed or PPWaveStartKind.BaseDamaged) : PPWaveStartCondition.IsAllowedInWait(aKind);

        // 先頭 aStart の組の末尾。描く間は SerializedProperty の値(つなぎ)で組を分ける
        private static int GetGroupEnd(SerializedProperty aRows, int aStart)
        {
            int end = aStart + 1;
            while (end < aRows.arraySize && aRows.GetArrayElementAtIndex(end).FindPropertyRelative("mJoin").enumValueIndex == (int)PPWaveConditionJoin.And) end++;
            return end;
        }
    }
}
