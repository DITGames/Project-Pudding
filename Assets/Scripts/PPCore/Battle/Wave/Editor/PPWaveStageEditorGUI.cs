/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveStageEditorGUI.cs
 * @author hqrse
 * @date 2026/11/26
 * @brief バトルエディタの中央の欄(段階の名前・目安・Play 中の実行の様子・出す敵の表・この段階のあと。始まる条件は PPWaveConditionEditorGUI)と、画面の色と文字の形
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
    }

    // バトルエディタの中央の欄を描く。値はすべて SerializedProperty で読み書きし、変更は呼び出し元がまとめて確定させる
    // 数値の欄は打つたびに値を書く(確定待ちにしない)。プルダウンやピッカーで別のウィンドウに焦点が移ると、確定待ちの値は捨てられるため
    public static class PPWaveStageEditorGUI
    {
        /* 定数 */

        internal const float RemoveWidth = 22f;
        private const float RowHeight = 20f;
        private const float CountWidth = 90f;
        private const float IntervalWidth = 80f;
        private const float DelayWidth = 96f;
        // Play 中だけ出す「今の回」の列
        private const float RuntimeWidth = 116f;
        private const float ColumnGap = 6f;
        private static readonly string[] SideNames = { "味方", "敵" };
        private static readonly string[] TimingNames = { "出し始めたら", "出し終えたら", "全滅したら" };
        private static readonly string[] NextConditionNames = { "いつでも進む", "HP が x% 以下なら", "HP が x% より上なら" };

        /* 描画 */

        // 番号 aIndex の段階 aStage を描く。上から名前・目安・(Play 中は実行の様子)・出す敵の表・始まる条件・この段階のあと(どれも全幅)
        public static void Draw(PPBattleEditorWindow aWindow, PPWaveDefinition aWave, int aIndex, SerializedProperty aStage)
        {
            var stage = aWave.Stages[aIndex];
            DrawHeader(aWave, aIndex, stage, aStage);
            var runner = aWindow.LiveRunner;
            if (runner != null) PPWaveRuntimeGUI.DrawStageStatus(runner, aWave, stage);
            EditorGUILayout.Space(6f);
            DrawSpawnTable(aWindow, stage, aStage.FindPropertyRelative("mSpawns"));
            EditorGUILayout.Space(8f);
            PPWaveConditionEditorGUI.Draw(aWindow, aWave, stage, aStage);
            EditorGUILayout.Space(8f);
            DrawNexts(aWindow, aWave, aStage.FindPropertyRelative("mNexts"));
        }

        private static void DrawHeader(PPWaveDefinition aWave, int aIndex, PPWaveStage aStage, SerializedProperty aProperty)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"{aIndex + 1}", PPWaveEditorStyles.Heading, GUILayout.Width(24f));
                var name = aProperty.FindPropertyRelative("mName");
                EditorGUI.BeginChangeCheck();
                string value = EditorGUILayout.TextField(name.stringValue, PPWaveEditorStyles.HeadingField);
                if (EditorGUI.EndChangeCheck()) name.stringValue = value;
            }
            string amount = aStage.IsInfinite ? $"敵 {aStage.FiniteEnemyCount} 体 + 無限に出し続ける" : $"敵 {aStage.FiniteEnemyCount} 体・約 {FormatSeconds(aStage.SpawnDuration)} 秒で出し終える";
            GUILayout.Label(amount, PPWaveEditorStyles.SubLabel);
        }

        // 出す敵の表。行 = ユニット、列 = 数・間隔・最初の待ち(Play 中は今の回も)。マスを直接編集する
        private static void DrawSpawnTable(PPBattleEditorWindow aWindow, PPWaveStage aStage, SerializedProperty aSpawns)
        {
            GUILayout.Label("出す敵", PPWaveEditorStyles.Section);
            DrawTableRow(GUILayoutUtility.GetRect(0f, RowHeight, GUILayout.ExpandWidth(true)), null, -1, aWindow, aStage);
            for (int i = 0; i < aSpawns.arraySize; i++)
            {
                var rect = GUILayoutUtility.GetRect(0f, RowHeight + 2f, GUILayout.ExpandWidth(true));
                DrawTableRow(rect, aSpawns.GetArrayElementAtIndex(i), i, aWindow, aStage);
            }
            if (aSpawns.arraySize == 0) GUILayout.Label("出す敵がありません。この段階は敵を出さずに出し終えます", PPWaveEditorStyles.SubLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("+ 敵を足す", GUILayout.Width(90f))) aWindow.RunAfterCommit(() => aWindow.AddSpawnRow());
                GUILayout.FlexibleSpace();
            }
        }

        // 表の 1 行を描く。aSpawn が null なら見出し。Play 中は × の右に「今の回」の列を足す(文字だけで、欄の数は変えない)
        private static void DrawTableRow(Rect aRect, SerializedProperty aSpawn, int aRow, PPBattleEditorWindow aWindow, PPWaveStage aStage)
        {
            var runner = aWindow.LiveRunner;
            float runtimeWidth = runner != null ? RuntimeWidth + ColumnGap : 0f;
            float unitWidth = Mathf.Max(120f, aRect.width - CountWidth - IntervalWidth - DelayWidth - RemoveWidth - ColumnGap * 4f - runtimeWidth);
            var unitRect = new Rect(aRect.x, aRect.y + 1f, unitWidth, RowHeight - 2f);
            var countRect = new Rect(unitRect.xMax + ColumnGap, unitRect.y, CountWidth, unitRect.height);
            var intervalRect = new Rect(countRect.xMax + ColumnGap, unitRect.y, IntervalWidth, unitRect.height);
            var delayRect = new Rect(intervalRect.xMax + ColumnGap, unitRect.y, DelayWidth, unitRect.height);
            var removeRect = new Rect(delayRect.xMax + ColumnGap, unitRect.y, RemoveWidth, unitRect.height);
            var runtimeRect = new Rect(removeRect.xMax + ColumnGap, unitRect.y, RuntimeWidth, unitRect.height);
            if (aSpawn == null)
            {
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(aRect, PPWaveEditorStyles.ListRowColor);
                GUI.Label(unitRect, "ユニット", PPWaveEditorStyles.Section);
                GUI.Label(countRect, "数(0 で無限)", PPWaveEditorStyles.Section);
                GUI.Label(intervalRect, "間隔(秒)", PPWaveEditorStyles.Section);
                GUI.Label(delayRect, "最初の待ち(秒)", PPWaveEditorStyles.Section);
                if (runner != null) GUI.Label(runtimeRect, "今の回", PPWaveEditorStyles.Section);
                return;
            }
            if (runner != null) PPWaveRuntimeGUI.DrawSpawnRowProgress(runtimeRect, runner, aStage, aRow);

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

        // この段階のあと(行き先)。2 つ目からは別の流れとして札を付ける
        private static void DrawNexts(PPBattleEditorWindow aWindow, PPWaveDefinition aWave, SerializedProperty aNexts)
        {
            GUILayout.Label("この段階のあと", PPWaveEditorStyles.Section);
            if (aNexts.arraySize == 0) GUILayout.Label("行き先なし: この段階のあとは何も待ち始めない", PPWaveEditorStyles.SubLabel);
            for (int i = 0; i < aNexts.arraySize; i++)
            {
                DrawNext(aWindow, aWave, aNexts.GetArrayElementAtIndex(i), i);
            }
            using (new EditorGUI.DisabledScope(aWave.Stages.Count == 0))
            {
                if (GUILayout.Button("+ 行き先", GUILayout.Width(70f))) aWindow.RunAfterCommit(() => aWindow.AddNext());
            }
        }

        // 行き先 1 つ。1 行にいつ・行き先・進むときの条件・札・消すボタン
        private static void DrawNext(PPBattleEditorWindow aWindow, PPWaveDefinition aWave, SerializedProperty aNext, int aIndex)
        {
            using (new EditorGUILayout.HorizontalScope(PPWaveEditorStyles.RowBox))
            {
                DrawPopup(aNext.FindPropertyRelative("mTiming"), TimingNames, 92f);
                GUILayout.Label("→", GUILayout.ExpandWidth(false));
                DrawStagePopup(aWave, aNext.FindPropertyRelative("mTargetId"), 130f);
                GUILayout.Label("へ", GUILayout.ExpandWidth(false));
                var condition = aNext.FindPropertyRelative("mCondition");
                DrawPopup(condition, NextConditionNames, 140f);
                if (condition.enumValueIndex != (int)PPWaveNextCondition.None)
                {
                    DrawSidePopup(aNext.FindPropertyRelative("mSide"));
                    GUILayout.Label("拠点", GUILayout.ExpandWidth(false));
                    DrawFloatField(aNext.FindPropertyRelative("mPercent"), 0f, 40f);
                    GUILayout.Label("%", GUILayout.ExpandWidth(false));
                }
                if (aIndex > 0)
                {
                    var tagRect = GUILayoutUtility.GetRect(new GUIContent("別の流れ"), PPWaveEditorStyles.Tag, GUILayout.Width(56f));
                    if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(tagRect, PPWaveEditorStyles.SideFlowColor);
                    GUI.Label(tagRect, new GUIContent("別の流れ", "2 つ目からの行き先は、1 つ目と並んで別に進みます"), PPWaveEditorStyles.Tag);
                }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("×", "この行き先を消す"), EditorStyles.miniButton, GUILayout.Width(RemoveWidth))) aWindow.RunAfterCommit(() => aWindow.RemoveNext(aIndex));
            }
        }

        /* ヘルパー */

        // 段階を選ぶ欄。値は段階の識別子。見つからない識別子なら「(見つからない段階)」を出す。以下の欄の描画は始まる条件の欄と共有する
        internal static void DrawStagePopup(PPWaveDefinition aWave, SerializedProperty aId, float aWidth)
        {
            var labels = new List<string>();
            // "/" はドロップダウンの階層の区切りになるため、見た目の近い文字に置き換える
            for (int i = 0; i < aWave.Stages.Count; i++) labels.Add(aWave.GetStageLabel(aWave.Stages[i].Id).Replace('/', '／'));
            int current = aWave.IndexOf(aId.stringValue);
            if (current < 0)
            {
                labels.Add("(見つからない段階)");
                current = labels.Count - 1;
            }
            EditorGUI.BeginChangeCheck();
            int picked = EditorGUILayout.Popup(current, labels.ToArray(), GUILayout.Width(aWidth));
            if (EditorGUI.EndChangeCheck() && picked < aWave.Stages.Count) aId.stringValue = aWave.Stages[picked].Id;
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
