/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveNodeEditorGUI.cs
 * @author hqrse
 * @date 2026/11/26
 * @brief バトルエディタの右の欄(選んだノードの名前・説明・出す敵の表・出口からの線。条件は PPWaveConditionEditorGUI)と、画面の色と文字の形
 * =====================================*/

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // バトルエディタの色と文字の形。暗い画面と明るい画面で色を変える
    public static class PPWaveEditorStyles
    {
        /* 状態 */

        private static GUIStyle sPill;
        private static GUIStyle sProblemRow;
        private static GUIStyle sListPane;
        private static GUIStyle sStageTitle;
        private static GUIStyle sStageSummary;
        private static GUIStyle sErrorMark;
        private static GUIStyle sHeading;
        private static GUIStyle sSubLabel;
        private static GUIStyle sSection;
        private static GUIStyle sTag;
        private static GUIStyle sRowBox;
        private static GUIStyle sHeadingField;
        private static GUIStyle sGroupBox;
        private static GUIStyle sOrLabel;
        private static GUIStyle sAndLabel;
        private static GUIStyle sConditionSummary;
        private static GUIStyle sRuntimeBar;
        private static GUIStyle sRuntimeCell;
        private static GUIStyle sRuntimeMark;
        private static GUIStyle sSettingsBar;
        private static GUIStyle sSettingsHead;
        private static GUIStyle sKindTag;
        private static GUIStyle sDescription;

        /* プロパティ */

        public static Color TextColor => EditorGUIUtility.isProSkin ? new Color(0.82f, 0.82f, 0.82f) : new Color(0.1f, 0.1f, 0.1f);
        public static Color SubTextColor => EditorGUIUtility.isProSkin ? new Color(0.6f, 0.6f, 0.6f) : new Color(0.35f, 0.35f, 0.35f);
        public static Color OkColor => EditorGUIUtility.isProSkin ? new Color(0.56f, 0.82f, 0.56f) : new Color(0.1f, 0.5f, 0.1f);
        public static Color ErrorColor => EditorGUIUtility.isProSkin ? new Color(1f, 0.45f, 0.4f) : new Color(0.75f, 0.1f, 0.1f);
        public static Color SelectedColor => EditorGUIUtility.isProSkin ? new Color(0.17f, 0.36f, 0.53f) : new Color(0.55f, 0.72f, 0.9f);
        public static Color ListRowColor => EditorGUIUtility.isProSkin ? new Color(0.18f, 0.18f, 0.18f) : new Color(0.84f, 0.84f, 0.84f);
        public static Color BorderColor => EditorGUIUtility.isProSkin ? new Color(0.12f, 0.12f, 0.12f) : new Color(0.6f, 0.6f, 0.6f);
        public static Color SideFlowColor => EditorGUIUtility.isProSkin ? new Color(0.42f, 0.29f, 0.12f) : new Color(0.98f, 0.8f, 0.55f);
        public static Color SideFlowLineColor => new(0.82f, 0.54f, 0.25f);
        public static Color BoxColor => EditorGUIUtility.isProSkin ? new Color(0.25f, 0.25f, 0.25f) : new Color(0.9f, 0.9f, 0.9f);
        public static Color LineColor => EditorGUIUtility.isProSkin ? new Color(0.6f, 0.6f, 0.6f) : new Color(0.35f, 0.35f, 0.35f);
        public static Color FlowBackColor => EditorGUIUtility.isProSkin ? new Color(0.17f, 0.17f, 0.17f) : new Color(0.8f, 0.8f, 0.8f);
        // 否定のボタンを押しているときの色。ボタンの地の色に掛けるため明るめにする
        public static Color NegatedColor => new(1f, 0.55f, 0.25f);
        public static Color OrColor => EditorGUIUtility.isProSkin ? new Color(0.95f, 0.75f, 0.35f) : new Color(0.65f, 0.4f, 0.05f);
        public static Color SummaryColor => EditorGUIUtility.isProSkin ? new Color(0.55f, 0.75f, 1f) : new Color(0.1f, 0.3f, 0.6f);
        // Play 中の段階の状態の色(まだ・待機中・実行中・完了済み)。帯と文字に使い、流れの図の箱は Fill の色で塗る
        public static Color NotArmedColor => EditorGUIUtility.isProSkin ? new Color(0.5f, 0.5f, 0.5f) : new Color(0.55f, 0.55f, 0.55f);
        public static Color WaitingColor => EditorGUIUtility.isProSkin ? new Color(0.95f, 0.78f, 0.35f) : new Color(0.7f, 0.45f, 0f);
        public static Color RunningColor => EditorGUIUtility.isProSkin ? new Color(0.45f, 0.85f, 0.45f) : new Color(0.1f, 0.5f, 0.1f);
        public static Color DoneColor => EditorGUIUtility.isProSkin ? new Color(0.45f, 0.65f, 0.95f) : new Color(0.15f, 0.35f, 0.7f);
        public static Color WaitingFillColor => EditorGUIUtility.isProSkin ? new Color(0.35f, 0.29f, 0.12f) : new Color(1f, 0.9f, 0.6f);
        public static Color RunningFillColor => EditorGUIUtility.isProSkin ? new Color(0.16f, 0.3f, 0.16f) : new Color(0.75f, 0.92f, 0.75f);
        public static Color DoneFillColor => EditorGUIUtility.isProSkin ? new Color(0.17f, 0.24f, 0.33f) : new Color(0.78f, 0.85f, 0.97f);
        public static Color RuntimeBarColor => EditorGUIUtility.isProSkin ? new Color(0.13f, 0.22f, 0.3f) : new Color(0.8f, 0.88f, 0.96f);
        // バトル設定の帯の、全バトル共通の行の地の色
        public static Color SharedSettingsColor => EditorGUIUtility.isProSkin ? new Color(0.3f, 0.24f, 0.14f) : new Color(0.96f, 0.9f, 0.78f);
        public static Color HistoryStripeColor => EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.03f) : new Color(0f, 0f, 0f, 0.04f);

        public static GUIStyle Pill => sPill ??= new GUIStyle(EditorStyles.toolbarButton) { fontSize = 11, alignment = TextAnchor.MiddleCenter };
        public static GUIStyle ProblemRow => sProblemRow ??= new GUIStyle(EditorStyles.helpBox) { fontSize = 11, wordWrap = true, normal = { textColor = ErrorColor } };
        public static GUIStyle ListPane => sListPane ??= new GUIStyle { padding = new RectOffset(0, 0, 0, 4) };
        public static GUIStyle StageTitle => sStageTitle ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 12, normal = { textColor = TextColor } };
        public static GUIStyle StageSummary => sStageSummary ??= new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip, normal = { textColor = SubTextColor } };
        public static GUIStyle ErrorMark => sErrorMark ??= new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = ErrorColor } };
        public static GUIStyle Heading => sHeading ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 15 };
        public static GUIStyle SubLabel => sSubLabel ??= new GUIStyle(EditorStyles.label) { normal = { textColor = SubTextColor } };
        public static GUIStyle Section => sSection ??= new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = SubTextColor } };
        public static GUIStyle Tag => sTag ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.95f, 0.83f, 0.65f) } };
        public static GUIStyle HeadingField => sHeadingField ??= new GUIStyle(EditorStyles.textField) { fontSize = 14, fontStyle = FontStyle.Bold, fixedHeight = 22f };
        public static GUIStyle RowBox => sRowBox ??= new GUIStyle(EditorStyles.helpBox) { padding = new RectOffset(6, 6, 4, 4), margin = new RectOffset(0, 0, 2, 2) };
        public static GUIStyle GroupBox => sGroupBox ??= new GUIStyle(EditorStyles.helpBox) { padding = new RectOffset(8, 8, 4, 6), margin = new RectOffset(0, 0, 2, 2) };
        public static GUIStyle OrLabel => sOrLabel ??= new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = OrColor } };
        public static GUIStyle AndLabel => sAndLabel ??= new GUIStyle(EditorStyles.miniBoldLabel) { padding = new RectOffset(28, 0, 0, 0), normal = { textColor = SubTextColor } };
        public static GUIStyle ConditionSummary => sConditionSummary ??= new GUIStyle(EditorStyles.helpBox) { fontSize = 12, wordWrap = true, padding = new RectOffset(8, 8, 5, 5), normal = { textColor = SummaryColor } };
        // 地の色は描く側が RuntimeBarColor で塗る
        public static GUIStyle RuntimeBar => sRuntimeBar ??= new GUIStyle { padding = new RectOffset(8, 8, 3, 3) };
        public static GUIStyle RuntimeCell => sRuntimeCell ??= new GUIStyle(EditorStyles.label) { fontSize = 11, clipping = TextClipping.Clip };
        public static GUIStyle RuntimeMark => sRuntimeMark ??= new GUIStyle(EditorStyles.miniBoldLabel);
        public static GUIStyle SettingsHead => sSettingsHead ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 11, alignment = TextAnchor.MiddleLeft };
        public static GUIStyle SettingsBar => sSettingsBar ??= new GUIStyle(EditorStyles.helpBox) { padding = new RectOffset(6, 6, 3, 3), margin = new RectOffset(2, 2, 2, 2) };
        public static GUIStyle KindTag => sKindTag ??= new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
        public static GUIStyle Description => sDescription ??= new GUIStyle(EditorStyles.miniLabel) { wordWrap = true, normal = { textColor = SubTextColor } };
    }


    // バトルエディタの右の欄で、選んだノードを描く。値はすべて SerializedProperty で読み書きし、変更は呼び出し元がまとめて確定させる
    // 数値の欄は打つたびに値を書く(確定待ちにしない)。プルダウンやピッカーで別のウィンドウに焦点が移ると、確定待ちの値は捨てられるため
    // 線(出口から先)の付け外しはウィンドウ経由でノード図に任せ、ノード図と Undo を揃える
    public static class PPWaveNodeEditorGUI
    {
        /* 定数 */

        internal const float RemoveWidth = 22f;
        private const float RowHeight = 20f;
        private const float CountWidth = 64f;
        private const float IntervalWidth = 56f;
        private const float DelayWidth = 64f;
        private const float ColumnGap = 4f;
        private const float PortLabelWidth = 64f;
        private static readonly string[] SideNames = { "味方", "敵" };

        /* 描画 */

        // ノード aNode(aProperty はその SerializedProperty)を描く。上から見出し・中身(種類ごと)・出口からの線
        public static void Draw(PPBattleEditorWindow aWindow, PPWaveGraph aGraph, PPWaveNode aNode, SerializedProperty aProperty)
        {
            DrawHeader(aGraph, aNode, aProperty);
            EditorGUILayout.Space(6f);
            switch (aNode)
            {
                case PPWaveSpawnNode spawn:
                    DrawSpawnSummary(spawn, aProperty);
                    EditorGUILayout.Space(4f);
                    DrawSpawnTable(aWindow, aProperty.FindPropertyRelative("mSpawns"));
                    break;
                case PPWaveWaitNode wait:
                    PPWaveConditionEditorGUI.Draw(aWindow, aGraph, aNode, wait.Conditions, aProperty.FindPropertyRelative("mConditions"));
                    break;
                case PPWaveBranchNode branch:
                    PPWaveConditionEditorGUI.Draw(aWindow, aGraph, aNode, branch.Conditions, aProperty.FindPropertyRelative("mConditions"));
                    break;
            }
            EditorGUILayout.Space(8f);
            DrawOutputs(aWindow, aGraph, aNode);
        }

        // 種類の帯・名前・種類の説明。開始の名前は変えられない
        private static void DrawHeader(PPWaveGraph aGraph, PPWaveNode aNode, SerializedProperty aProperty)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var kindContent = new GUIContent(PPWaveNode.GetKindName(aNode.Kind));
                var kindRect = GUILayoutUtility.GetRect(kindContent, PPWaveEditorStyles.KindTag, GUILayout.Width(64f), GUILayout.Height(22f));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(kindRect, PPWaveNodeView.GetKindColor(aNode.Kind));
                GUI.Label(kindRect, kindContent, PPWaveEditorStyles.KindTag);
                if (aNode.Kind == PPWaveNodeKind.Start)
                {
                    GUILayout.Label(aGraph.GetNodeName(aNode.Id), PPWaveEditorStyles.Heading);
                }
                else
                {
                    var name = aProperty.FindPropertyRelative("mName");
                    EditorGUI.BeginChangeCheck();
                    string value = EditorGUILayout.TextField(name.stringValue, PPWaveEditorStyles.HeadingField);
                    if (EditorGUI.EndChangeCheck()) name.stringValue = value;
                }
            }
            GUILayout.Label(GetKindDescription(aNode.Kind), PPWaveEditorStyles.Description);
        }

        public static string GetKindDescription(PPWaveNodeKind aKind) => aKind switch
        {
            PPWaveNodeKind.Start => "バトル開始で 1 回だけ「次へ」の線の先へ進みます",
            PPWaveNodeKind.Branch => "たどり着いたその場で条件を調べ、成り立てば「はい」、でなければ「いいえ」の線の先へ進みます。層の深さ・エリート戦で流れを分けるときに使います",
            PPWaveNodeKind.Wait => "たどり着いたら待ち始め、条件が成り立ったら「次へ」の線の先へ進みます。待っている間にまたたどり着いたら、待ち直します",
            _ => "たどり着いたら下の敵を出し始めます。出し始め・出し終え・全滅のそれぞれで、その出口の線の先へ進みます。出している間にまたたどり着いたら、もう 1 回分を並べて出します",
        };

        // 出す敵の量と一度きりの切り替え
        private static void DrawSpawnSummary(PPWaveSpawnNode aSpawn, SerializedProperty aProperty)
        {
            string amount = aSpawn.IsInfinite ? $"敵 {aSpawn.FiniteEnemyCount} 体 + 無限に出し続ける" : $"敵 {aSpawn.FiniteEnemyCount} 体・約 {FormatSeconds(aSpawn.SpawnDuration)} 秒で出し終える";
            GUILayout.Label(amount, PPWaveEditorStyles.SubLabel);
            var once = aProperty.FindPropertyRelative("mIsOnce");
            EditorGUI.BeginChangeCheck();
            bool onceValue = EditorGUILayout.ToggleLeft(new GUIContent("一度きり", "入れると、2 回目にたどり着いても敵を出さず、出口の線の先へも進みません"), once.boolValue);
            if (EditorGUI.EndChangeCheck()) once.boolValue = onceValue;
        }

        // 出す敵の表。行 = ユニット、列 = 数・間隔・最初の待ち。マスを直接編集する
        private static void DrawSpawnTable(PPBattleEditorWindow aWindow, SerializedProperty aSpawns)
        {
            GUILayout.Label("出す敵", PPWaveEditorStyles.Section);
            DrawTableRow(GUILayoutUtility.GetRect(0f, RowHeight, GUILayout.ExpandWidth(true)), null, -1, aWindow);
            for (int i = 0; i < aSpawns.arraySize; i++)
            {
                var rect = GUILayoutUtility.GetRect(0f, RowHeight + 2f, GUILayout.ExpandWidth(true));
                DrawTableRow(rect, aSpawns.GetArrayElementAtIndex(i), i, aWindow);
            }
            if (aSpawns.arraySize == 0) GUILayout.Label("出す敵がありません。このスポーンは敵を出さずに出し終えます", PPWaveEditorStyles.SubLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("+ 敵を足す", GUILayout.Width(90f))) aWindow.RunAfterCommit(() => aWindow.AddSpawnRow());
                GUILayout.FlexibleSpace();
            }
        }

        // 表の 1 行を描く。aSpawn が null なら見出し
        private static void DrawTableRow(Rect aRect, SerializedProperty aSpawn, int aRow, PPBattleEditorWindow aWindow)
        {
            float unitWidth = Mathf.Max(100f, aRect.width - CountWidth - IntervalWidth - DelayWidth - RemoveWidth - ColumnGap * 4f);
            var unitRect = new Rect(aRect.x, aRect.y + 1f, unitWidth, RowHeight - 2f);
            var countRect = new Rect(unitRect.xMax + ColumnGap, unitRect.y, CountWidth, unitRect.height);
            var intervalRect = new Rect(countRect.xMax + ColumnGap, unitRect.y, IntervalWidth, unitRect.height);
            var delayRect = new Rect(intervalRect.xMax + ColumnGap, unitRect.y, DelayWidth, unitRect.height);
            var removeRect = new Rect(delayRect.xMax + ColumnGap, unitRect.y, RemoveWidth, unitRect.height);
            if (aSpawn == null)
            {
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(aRect, PPWaveEditorStyles.ListRowColor);
                GUI.Label(unitRect, "ユニット", PPWaveEditorStyles.Section);
                GUI.Label(countRect, new GUIContent("数", "0 で無限に出し続けます"), PPWaveEditorStyles.Section);
                GUI.Label(intervalRect, new GUIContent("間隔", "1 体ごとの間の秒数"), PPWaveEditorStyles.Section);
                GUI.Label(delayRect, new GUIContent("最初の待ち", "出し始めてから 1 体目までの秒数"), PPWaveEditorStyles.Section);
                return;
            }

            var unit = aSpawn.FindPropertyRelative("mUnit");
            var definition = unit.objectReferenceValue as PPUnitDefinition;
            var markRect = new Rect(unitRect.x + 2f, unitRect.y + 4f, 10f, 10f);
            if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(markRect, GetAttributeColor(definition));
            var fieldRect = new Rect(unitRect.x + 16f, unitRect.y, unitRect.width - 16f, unitRect.height);
            EditorGUI.BeginChangeCheck();
            var picked = EditorGUI.ObjectField(fieldRect, definition, typeof(PPUnitDefinition), false);
            if (EditorGUI.EndChangeCheck()) unit.objectReferenceValue = picked;

            var count = aSpawn.FindPropertyRelative("mCount");
            EditorGUI.BeginChangeCheck();
            int countValue = EditorGUI.IntField(countRect, count.intValue);
            if (EditorGUI.EndChangeCheck()) count.intValue = Mathf.Max(0, countValue);
            DrawFloatCell(intervalRect, aSpawn.FindPropertyRelative("mInterval"), 0.1f);
            DrawFloatCell(delayRect, aSpawn.FindPropertyRelative("mFirstDelay"), 0f);
            if (GUI.Button(removeRect, new GUIContent("×", "この行を消す"), EditorStyles.miniButton)) aWindow.RunAfterCommit(() => aWindow.RemoveSpawnRow(aRow));
        }

        // 出口ごとの線の一覧。行き先の付け替え・外す・足す
        private static void DrawOutputs(PPBattleEditorWindow aWindow, PPWaveGraph aGraph, PPWaveNode aNode)
        {
            GUILayout.Label("このあと(出口からの線)", PPWaveEditorStyles.Section);
            foreach (var port in PPWaveNode.GetPorts(aNode.Kind))
            {
                var targets = new List<string>();
                foreach (var link in aGraph.GetLinks(aNode.Id, port)) targets.Add(link.ToId);
                using (new EditorGUILayout.VerticalScope(PPWaveEditorStyles.RowBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label(PPWaveNode.GetPortName(port), EditorStyles.boldLabel, GUILayout.Width(PortLabelWidth));
                        if (targets.Count == 0) GUILayout.Label("線なし(ここで止まる)", PPWaveEditorStyles.SubLabel);
                        else if (targets.Count > 1) GUILayout.Label(new GUIContent($"{targets.Count} 本(同時に進む)", "1 つの出口から複数の線があれば、どの線の先へも同時に進みます"), PPWaveEditorStyles.SubLabel);
                        GUILayout.FlexibleSpace();
                        if (EditorGUILayout.DropdownButton(new GUIContent("+ つなぐ"), FocusType.Passive, GUILayout.Width(70f))) ShowConnectMenu(aWindow, aGraph, aNode, port, targets);
                    }
                    foreach (string target in targets) DrawLinkRow(aWindow, aGraph, aNode.Id, port, target);
                }
            }
        }

        // 線 1 本。行き先のノードを選び直すと付け替える
        private static void DrawLinkRow(PPBattleEditorWindow aWindow, PPWaveGraph aGraph, string aFromId, PPWavePort aPort, string aToId)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(PortLabelWidth);
                GUILayout.Label("→", GUILayout.ExpandWidth(false));
                var ids = new List<string>();
                var labels = new List<string>();
                foreach (var node in aGraph.AllNodes)
                {
                    if (node.Kind == PPWaveNodeKind.Start || ids.Contains(node.Id)) continue;
                    ids.Add(node.Id);
                    labels.Add(GetNodeLabel(aGraph, node));
                }
                int current = ids.IndexOf(aToId);
                if (current < 0)
                {
                    labels.Add("(見つからないノード)");
                    current = labels.Count - 1;
                }
                EditorGUI.BeginChangeCheck();
                int picked = EditorGUILayout.Popup(current, labels.ToArray());
                if (EditorGUI.EndChangeCheck() && picked < ids.Count && ids[picked] != aToId)
                {
                    string newId = ids[picked];
                    aWindow.RunAfterCommit(() => aWindow.Reconnect(aFromId, aPort, aToId, newId));
                }
                if (GUILayout.Button(new GUIContent("×", "この線を外す"), EditorStyles.miniButton, GUILayout.Width(RemoveWidth))) aWindow.RunAfterCommit(() => aWindow.Disconnect(aFromId, aPort, aToId));
            }
        }

        // 線をつなぐ先を選ぶメニュー。開始と、もうつないでいるノードは出さない
        private static void ShowConnectMenu(PPBattleEditorWindow aWindow, PPWaveGraph aGraph, PPWaveNode aNode, PPWavePort aPort, List<string> aTargets)
        {
            // 線が増えると後ろの欄の位置がずれるため、メニューを出す前に入力中の欄を閉じる
            GUI.FocusControl(null);
            var menu = new GenericMenu();
            var seen = new HashSet<string>();
            foreach (var node in aGraph.AllNodes)
            {
                if (node.Kind == PPWaveNodeKind.Start || !seen.Add(node.Id)) continue;
                string id = node.Id;
                var content = new GUIContent(GetNodeLabel(aGraph, node));
                if (aTargets.Contains(id)) menu.AddDisabledItem(content, true);
                else menu.AddItem(content, false, () => aWindow.Connect(aNode.Id, aPort, id));
            }
            if (menu.GetItemCount() == 0) menu.AddDisabledItem(new GUIContent("つなげるノードがありません"));
            menu.ShowAsContext();
        }

        /* ヘルパー */

        // ノードを選ぶ欄に出す名前。"/" はドロップダウンの階層の区切りになるため、見た目の近い文字に置き換える
        private static string GetNodeLabel(PPWaveGraph aGraph, PPWaveNode aNode) => $"{PPWaveNode.GetKindName(aNode.Kind)}: {aGraph.GetNodeName(aNode.Id)}".Replace('/', '／');

        // スポーンを選ぶ欄。値はスポーンの識別子。見つからない識別子なら「(見つからないスポーン)」を出す。以下の欄の描画は条件の欄と共有する
        internal static void DrawSpawnPopup(PPWaveGraph aGraph, SerializedProperty aId, float aWidth)
        {
            var ids = new List<string>();
            var labels = new List<string>();
            foreach (var spawn in aGraph.Spawns)
            {
                if (spawn == null || ids.Contains(spawn.Id)) continue;
                ids.Add(spawn.Id);
                labels.Add(aGraph.GetNodeName(spawn.Id).Replace('/', '／'));
            }
            int current = ids.IndexOf(aId.stringValue);
            if (current < 0)
            {
                labels.Add("(見つからないスポーン)");
                current = labels.Count - 1;
            }
            EditorGUI.BeginChangeCheck();
            int picked = EditorGUILayout.Popup(current, labels.ToArray(), GUILayout.Width(aWidth));
            if (EditorGUI.EndChangeCheck() && picked < ids.Count) aId.stringValue = ids[picked];
        }

        internal static void DrawSidePopup(SerializedProperty aSide) => DrawPopup(aSide, SideNames, 48f);

        internal static void DrawPopup(SerializedProperty aEnum, string[] aNames, float aWidth)
        {
            EditorGUI.BeginChangeCheck();
            int value = EditorGUILayout.Popup(aEnum.enumValueIndex, aNames, GUILayout.Width(aWidth));
            if (EditorGUI.EndChangeCheck()) aEnum.enumValueIndex = value;
        }

        internal static void DrawIntField(SerializedProperty aValue, int aMin, float aWidth)
        {
            EditorGUI.BeginChangeCheck();
            int value = EditorGUILayout.IntField(aValue.intValue, GUILayout.Width(aWidth));
            if (EditorGUI.EndChangeCheck()) aValue.intValue = Mathf.Max(aMin, value);
        }

        internal static void DrawFloatField(SerializedProperty aValue, float aMin, float aWidth)
        {
            EditorGUI.BeginChangeCheck();
            float value = EditorGUILayout.FloatField(aValue.floatValue, GUILayout.Width(aWidth));
            if (EditorGUI.EndChangeCheck()) aValue.floatValue = Mathf.Max(aMin, value);
        }

        private static void DrawFloatCell(Rect aRect, SerializedProperty aValue, float aMin)
        {
            EditorGUI.BeginChangeCheck();
            float value = EditorGUI.FloatField(aRect, aValue.floatValue);
            if (EditorGUI.EndChangeCheck()) aValue.floatValue = Mathf.Max(aMin, value);
        }

        // ユニットの属性の色。ユニットが無ければ灰色
        private static Color GetAttributeColor(PPUnitDefinition aUnit)
        {
            if (aUnit == null) return PPWaveEditorStyles.SubTextColor;
            return ColorUtility.TryParseHtmlString(PPUnitDisplay.AttributeColorCode(aUnit.TypeAttribute), out var color) ? color : PPWaveEditorStyles.SubTextColor;
        }

        private static string FormatSeconds(float aSeconds) => Mathf.RoundToInt(aSeconds).ToString();
    }
}
