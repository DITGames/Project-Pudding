/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPEncounterTuningWindow.cs
 * @author hqrse
 * @date 2026/11/30
 * @brief エンカウント調整のウィンドウ。マップ定義の段ごとの候補の重みと割り振るレベルを表で直し、何度も作ったマップの集計を並べる
 * =====================================*/

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // マップ定義 1 つ分のエンカウントを、段 × 候補の表で直して集計で確かめるウィンドウ
    public class PPEncounterTuningWindow : EditorWindow
    {
        /* 定数 */

        private const float FloorColumnWidth = 48f;
        private const float LevelColumnWidth = 64f;
        private const float BattleColumnWidth = 116f;
        private const float TypeColumnWidth = 56f;
        private const float DifficultyColumnWidth = 64f;
        private const float HeaderHeight = 20f;
        private const float RowHeight = 34f;
        private const float FieldHeight = 18f;
        private const float BottomHeight = 150f;
        private const int MaxMapCount = 100000;
        // 実測の「マスの種類」に並べる種類
        private static readonly PPMapNodeType[] TypeColumns = { PPMapNodeType.Battle, PPMapNodeType.Elite, PPMapNodeType.Upgrade, PPMapNodeType.Recruit };
        private static readonly string[] TypeColumnNames = { "通常戦", "エリート", "強化", "獲得" };
        private static readonly Color SelectionColor = new(1f, 0.75f, 0.25f, 0.9f);
        private static readonly Color HeatColor = new(0.25f, 0.5f, 0.85f, 1f);
        private static readonly Color DimColor = new(0f, 0f, 0f, 0.25f);
        private static readonly Color FixedColor = new(0.6f, 0.45f, 0.2f, 0.25f);
        private static readonly Color ErrorColor = new(0.8f, 0.2f, 0.2f, 0.35f);
        private static readonly Color GridColor = new(0f, 0f, 0f, 0.3f);

        /* 状態 */

        [SerializeField] private PPMapDefinition mDefinition;
        [SerializeField] private int mMapCount = 1000;
        [SerializeField] private float mFillValue = 1f;
        [SerializeField] private int mLevelStep = 1;
        private SerializedObject mSerialized;
        private PPEncounterReport mReport;
        // 集計した後に設定を変えたか
        private bool mIsReportStale;
        private List<string> mSettingProblems = new();
        private Vector2 mTableScroll;
        private Vector2 mProblemScroll;
        // 選んだセルの範囲の両端。x が段(段数の位置がボス)、y が列(0 が割り振るレベル、1 から候補)。x が -1 なら選んでいない
        private Vector2Int mSelectionAnchor = new(-1, -1);
        private Vector2Int mSelectionEnd = new(-1, -1);
        // 描いている途中で設定を変えると並びが食い違うため、変更は描き終えてからまとめて行う
        private readonly List<System.Action> mPendingActions = new();
        private GUIStyle mCenterLabel;
        private GUIStyle mSmallLabel;
        private GUIStyle mWrapLabel;

        /* プロパティ */

        private bool HasSelection => mSelectionAnchor.x >= 0 && mDefinition != null;
        private int SelectionMinFloor => Mathf.Min(mSelectionAnchor.x, mSelectionEnd.x);
        private int SelectionMaxFloor => Mathf.Max(mSelectionAnchor.x, mSelectionEnd.x);
        private int SelectionMinColumn => Mathf.Min(mSelectionAnchor.y, mSelectionEnd.y);
        private int SelectionMaxColumn => Mathf.Max(mSelectionAnchor.y, mSelectionEnd.y);
        private int NormalCount => mDefinition.NormalBattles.Count;
        private int ColumnCount => 1 + mDefinition.NormalBattles.Count + mDefinition.EliteBattles.Count;

        /* static 関数 */

        [MenuItem("Window/Project-Pudding/エンカウント調整")]
        public static void ShowWindow()
        {
            var window = GetWindow<PPEncounterTuningWindow>("エンカウント調整");
            if (Selection.activeObject is PPMapDefinition definition) window.SetDefinition(definition);
            window.Show();
        }

        // マップ定義を対象にしてウィンドウを開く
        public static void Open(PPMapDefinition aDefinition)
        {
            var window = GetWindow<PPEncounterTuningWindow>("エンカウント調整");
            window.SetDefinition(aDefinition);
            window.Show();
            window.Focus();
        }

        /* Unity イベント */

        private void OnEnable()
        {
            Undo.undoRedoPerformed += HandleUndoRedo;
            RefreshProblems();
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= HandleUndoRedo;
        }

        private void OnGUI()
        {
            PrepareStyles();
            DrawTopBar();
            if (mDefinition == null)
            {
                EditorGUILayout.HelpBox("マップ定義を選んでください", MessageType.Info);
            }
            else
            {
                if (mSerialized == null || mSerialized.targetObject != mDefinition) mSerialized = new SerializedObject(mDefinition);
                mSerialized.Update();
                DrawToolBar();
                DrawTable();
                DrawBottom();
            }
            RunPendingActions();
        }

        /* 操作 */

        private void Defer(System.Action aAction)
        {
            mPendingActions.Add(aAction);
            Repaint();
        }

        private void RunPendingActions()
        {
            if (mPendingActions.Count == 0) return;
            var actions = mPendingActions.ToArray();
            mPendingActions.Clear();
            foreach (var action in actions) action();
            Repaint();
        }

        private void SetDefinition(PPMapDefinition aDefinition)
        {
            if (mDefinition == aDefinition) return;
            mDefinition = aDefinition;
            mSerialized = null;
            mReport = null;
            mIsReportStale = false;
            mSelectionAnchor = mSelectionEnd = new Vector2Int(-1, -1);
            RefreshProblems();
        }

        private void RunSimulation()
        {
            mReport = PPEncounterSimulator.Run(mDefinition, Mathf.Clamp(mMapCount, 1, MaxMapCount));
            mIsReportStale = false;
            RefreshProblems();
        }

        // 設定を書き換えたあとに、アセットへ反映して実測を古いものとして扱う
        private void Commit()
        {
            mSerialized.ApplyModifiedProperties();
            mIsReportStale = mReport != null;
            RefreshProblems();
        }

        private void RefreshProblems()
        {
            mSettingProblems = mDefinition != null ? PPEncounterSimulator.FindSettingProblems(mDefinition) : new List<string>();
        }

        // 選んだセルすべてに同じ値を入れる。ボスの段は割り振るレベルだけ
        private void FillSelection(float aValue)
        {
            for (int floor = SelectionMinFloor; floor <= SelectionMaxFloor; floor++)
            {
                for (int column = SelectionMinColumn; column <= SelectionMaxColumn; column++) WriteCell(floor, column, aValue);
            }
            Commit();
        }

        // 選んだ段の値を、選んだ範囲のすぐ上(1 つ浅い段)の値にそろえる
        private void CopyFromPreviousFloor()
        {
            for (int column = SelectionMinColumn; column <= SelectionMaxColumn; column++)
            {
                float value = ReadCell(SelectionMinFloor - 1, column);
                for (int floor = SelectionMinFloor; floor <= SelectionMaxFloor; floor++) WriteCell(floor, column, value);
            }
            Commit();
        }

        // 選んだ段の割り振るレベルを、先頭の段の値から 1 段ごとに aStep ずつ増やして埋める
        private void FillLevelSteps(int aStep)
        {
            int start = Mathf.RoundToInt(ReadCell(SelectionMinFloor, 0));
            for (int floor = SelectionMinFloor; floor <= SelectionMaxFloor; floor++) WriteCell(floor, 0, start + (floor - SelectionMinFloor) * aStep);
            Commit();
        }

        // 候補を足す。重みは全段 0 で足し、その列を選んで重みを入れやすくする。足し済みなら列を選ぶだけ
        private void AddCandidate(PPBattleDefinition aBattle)
        {
            var entries = aBattle.IsElite ? mDefinition.EliteBattles : mDefinition.NormalBattles;
            int index = -1;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != null && entries[i].Battle == aBattle) index = i;
            }
            if (index < 0)
            {
                var list = mSerialized.FindProperty(aBattle.IsElite ? "mEliteBattles" : "mNormalBattles");
                index = list.arraySize;
                list.arraySize++;
                var element = list.GetArrayElementAtIndex(index);
                element.FindPropertyRelative("Battle").objectReferenceValue = aBattle;
                var weights = element.FindPropertyRelative("FloorWeights");
                weights.arraySize = mDefinition.Height;
                for (int i = 0; i < weights.arraySize; i++) weights.GetArrayElementAtIndex(i).floatValue = 0f;
                Commit();
            }
            int column = aBattle.IsElite ? 1 + NormalCount + index : 1 + index;
            mSelectionAnchor = new Vector2Int(1, column);
            mSelectionEnd = new Vector2Int(mDefinition.Height - 1, column);
        }

        private void RemoveCandidate(int aColumn)
        {
            mSerialized.Update();
            var (list, index) = GetCandidateProperty(aColumn);
            list.DeleteArrayElementAtIndex(index);
            mSelectionAnchor = mSelectionEnd = new Vector2Int(-1, -1);
            Commit();
        }

        private void HandleUndoRedo()
        {
            if (mDefinition == null) return;
            mIsReportStale = mReport != null;
            RefreshProblems();
            Repaint();
        }

        /* 表の値 */

        // 表のセルの値。列 0 はゲームで使う割り振るレベル、それ以外は候補のその段の重み
        private float ReadCell(int aFloor, int aColumn)
        {
            if (aColumn == 0) return mDefinition.GetLevelPoints(aFloor);
            var entry = GetEntry(aColumn);
            return entry != null ? entry.GetWeight(aFloor) : 0f;
        }

        private void EditCell(int aFloor, int aColumn, float aValue)
        {
            WriteCell(aFloor, aColumn, aValue);
            Commit();
        }

        // 表のセルへ書く。足りない段は、レベルは最後の値、重みは 0 で埋めてから書く。ボスの段には重みを書かない
        private void WriteCell(int aFloor, int aColumn, float aValue)
        {
            if (aFloor < 0) return;
            if (aColumn == 0)
            {
                var levels = mSerialized.FindProperty("mFloorLevels");
                int last = levels.arraySize > 0 ? levels.GetArrayElementAtIndex(levels.arraySize - 1).intValue : 0;
                EnsureSize(levels, aFloor + 1, element => element.intValue = last);
                levels.GetArrayElementAtIndex(aFloor).intValue = Mathf.Max(0, Mathf.RoundToInt(aValue));
                return;
            }
            if (aFloor >= mDefinition.Height) return;
            var (list, index) = GetCandidateProperty(aColumn);
            var weights = list.GetArrayElementAtIndex(index).FindPropertyRelative("FloorWeights");
            EnsureSize(weights, aFloor + 1, element => element.floatValue = 0f);
            weights.GetArrayElementAtIndex(aFloor).floatValue = Mathf.Max(0f, aValue);
        }

        private PPMapBattleEntry GetEntry(int aColumn)
        {
            int i = aColumn - 1;
            if (i < 0) return null;
            if (i < NormalCount) return mDefinition.NormalBattles[i];
            i -= NormalCount;
            return i < mDefinition.EliteBattles.Count ? mDefinition.EliteBattles[i] : null;
        }

        private bool IsEliteColumn(int aColumn) => aColumn - 1 >= NormalCount;

        private (SerializedProperty List, int Index) GetCandidateProperty(int aColumn)
        {
            int i = aColumn - 1;
            if (i < NormalCount) return (mSerialized.FindProperty("mNormalBattles"), i);
            return (mSerialized.FindProperty("mEliteBattles"), i - NormalCount);
        }

        /* 描画 */

        private void PrepareStyles()
        {
            mCenterLabel ??= new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter };
            mSmallLabel ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter };
            mWrapLabel ??= new GUIStyle(EditorStyles.label) { wordWrap = true };
        }

        private void DrawTopBar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                EditorGUILayout.LabelField("マップ定義", GUILayout.Width(64));
                var picked = (PPMapDefinition)EditorGUILayout.ObjectField(mDefinition, typeof(PPMapDefinition), false, GUILayout.Width(200));
                if (picked != mDefinition) Defer(() => SetDefinition(picked));
                if (mDefinition != null)
                {
                    GUILayout.Label($"{mDefinition.Height} 段 × {mDefinition.Width} 列", EditorStyles.miniLabel);
                    GUILayout.Label($"候補 通常 {mDefinition.NormalBattles.Count} / エリート {mDefinition.EliteBattles.Count}", EditorStyles.miniLabel);
                    int problemCount = mSettingProblems.Count + (mReport?.GenerateProblems.Count ?? 0);
                    GUILayout.Label(problemCount > 0 ? $"⚠ 気になる点 {problemCount}" : "気になる点 0", EditorStyles.miniLabel);
                }
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(mDefinition == null))
                {
                    GUILayout.Label("試す回数", EditorStyles.miniLabel);
                    mMapCount = Mathf.Clamp(EditorGUILayout.IntField(mMapCount, EditorStyles.toolbarTextField, GUILayout.Width(60)), 1, MaxMapCount);
                    if (GUILayout.Button("▶ マップを作って集計", EditorStyles.toolbarButton)) Defer(RunSimulation);
                }
                GUILayout.Label(mReport != null ? $"最後: {mReport.MapCount} マップ・{mReport.Seconds:0.0} 秒" : string.Empty, EditorStyles.miniLabel);
            }
        }

        private void DrawToolBar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using (new EditorGUI.DisabledScope(!HasSelection))
                {
                    GUILayout.Label(HasSelection ? $"選んだ段 {FloorName(SelectionMinFloor)}〜{FloorName(SelectionMaxFloor)} に" : "セルを選ぶ(Shift で範囲)", EditorStyles.miniLabel);
                    mFillValue = EditorGUILayout.FloatField(mFillValue, EditorStyles.toolbarTextField, GUILayout.Width(40));
                    float fillValue = mFillValue;
                    if (GUILayout.Button("を入れる", EditorStyles.toolbarButton)) Defer(() => FillSelection(fillValue));
                    if (GUILayout.Button("1 つ上の段と同じにする", EditorStyles.toolbarButton)) Defer(CopyFromPreviousFloor);
                    GUILayout.Label("レベルを 1 段ごとに +", EditorStyles.miniLabel);
                    mLevelStep = EditorGUILayout.IntField(mLevelStep, EditorStyles.toolbarTextField, GUILayout.Width(30));
                    int levelStep = mLevelStep;
                    if (GUILayout.Button("で埋める", EditorStyles.toolbarButton)) Defer(() => FillLevelSteps(levelStep));
                }
                GUILayout.FlexibleSpace();
                GUILayout.Label("候補を足す", EditorStyles.miniLabel);
                var added = (PPBattleDefinition)EditorGUILayout.ObjectField(null, typeof(PPBattleDefinition), false, GUILayout.Width(160));
                if (added != null) Defer(() => AddCandidate(added));
            }
            if (mIsReportStale) EditorGUILayout.HelpBox("集計した後に設定を変えました。実測(括弧の中・マスの種類・難易度)は古い値です。集計し直してください", MessageType.Warning);
        }

        private void DrawTable()
        {
            int columns = ColumnCount;
            float width = FloorColumnWidth + LevelColumnWidth + BattleColumnWidth * (columns - 1) + TypeColumnWidth * TypeColumns.Length + DifficultyColumnWidth;
            int height = mDefinition.Height;
            float tableHeight = HeaderHeight * 2f + RowHeight * height + 24f;

            mTableScroll = EditorGUILayout.BeginScrollView(mTableScroll, GUILayout.ExpandHeight(true));
            var area = GUILayoutUtility.GetRect(width, tableHeight);
            DrawHeader(area.x, area.y, columns);
            float y = area.y + HeaderHeight * 2f;
            for (int floor = 1; floor < height; floor++, y += RowHeight) DrawFloorRow(area.x, y, floor, columns);
            DrawBossRow(area.x, y, columns);
            var legend = new Rect(area.x, y + RowHeight + 2f, Mathf.Max(width, 900f), 20f);
            GUI.Label(legend, "重み 0 = その段には出ない。セルの下は、その種類のマスになったときに出る確率(設定)と、括弧の中の集計の実測(%)。赤 = 通常戦になる段に候補が無い。名前を押すとウェーブエディタ、右クリックで候補から外す", EditorStyles.miniLabel);
            EditorGUILayout.EndScrollView();
        }

        private void DrawHeader(float aX, float aY, int aColumns)
        {
            float x = aX;
            HeaderCell(new Rect(x, aY, FloorColumnWidth, HeaderHeight * 2f), "段");
            x += FloorColumnWidth;
            HeaderCell(new Rect(x, aY, LevelColumnWidth, HeaderHeight * 2f), "割り振る\nレベル");
            x += LevelColumnWidth;
            int eliteCount = aColumns - 1 - NormalCount;
            if (NormalCount > 0) HeaderCell(new Rect(x, aY, BattleColumnWidth * NormalCount, HeaderHeight), "通常戦の重み");
            if (eliteCount > 0) HeaderCell(new Rect(x + BattleColumnWidth * NormalCount, aY, BattleColumnWidth * eliteCount, HeaderHeight), "エリートの重み");
            for (int column = 1; column < aColumns; column++, x += BattleColumnWidth)
            {
                DrawCandidateHeader(new Rect(x, aY + HeaderHeight, BattleColumnWidth, HeaderHeight), column);
            }
            HeaderCell(new Rect(x, aY, TypeColumnWidth * TypeColumns.Length, HeaderHeight), "マスの種類(実測)");
            for (int i = 0; i < TypeColumns.Length; i++, x += TypeColumnWidth) HeaderCell(new Rect(x, aY + HeaderHeight, TypeColumnWidth, HeaderHeight), TypeColumnNames[i]);
            HeaderCell(new Rect(x, aY, DifficultyColumnWidth, HeaderHeight * 2f), "難易度\n平均");
        }

        // 候補の名前。押すとウェーブエディタで開き、右クリックで候補から外す
        private void DrawCandidateHeader(Rect aRect, int aColumn)
        {
            var battle = GetEntry(aColumn)?.Battle;
            var e = Event.current;
            if (e.type == EventType.ContextClick && aRect.Contains(e.mousePosition))
            {
                var menu = new GenericMenu();
                menu.AddItem(new GUIContent("候補から外す"), false, () => Defer(() => RemoveCandidate(aColumn)));
                menu.ShowAsContext();
                e.Use();
            }
            string label = battle != null ? battle.name : "(空)";
            string tooltip = battle != null ? $"{label}\n難易度 {battle.DifficultyPoints} pt" : label;
            if (GUI.Button(aRect, new GUIContent(label, tooltip), EditorStyles.miniButton) && battle != null)
            {
                Defer(() => PPBattleWaveEditorWindow.Open(battle));
            }
        }

        private void DrawFloorRow(float aX, float aY, int aFloor, int aColumns)
        {
            float x = aX;
            var floorRect = new Rect(x, aY, FloorColumnWidth, RowHeight);
            HandleRowClick(floorRect, aFloor, aColumns);
            GridCell(floorRect, aFloor.ToString());
            x += FloorColumnWidth;
            DrawLevelCell(new Rect(x, aY, LevelColumnWidth, RowHeight), aFloor);
            x += LevelColumnWidth;

            float battleWidth = BattleColumnWidth * (aColumns - 1);
            string fixedText = GetFixedFloorText(aFloor);
            if (fixedText != null && battleWidth > 0f)
            {
                var rect = new Rect(x, aY, battleWidth, RowHeight);
                EditorGUI.DrawRect(rect, FixedColor);
                GridCell(rect, fixedText);
            }
            else if (fixedText == null)
            {
                bool hasNormal = HasAvailableNormal(aFloor);
                for (int column = 1; column < aColumns; column++)
                {
                    DrawWeightCell(new Rect(x + BattleColumnWidth * (column - 1), aY, BattleColumnWidth, RowHeight), aFloor, column, hasNormal);
                }
            }
            x += battleWidth;

            for (int i = 0; i < TypeColumns.Length; i++, x += TypeColumnWidth)
            {
                float ratio = mReport != null ? mReport.GetTypeRatio(aFloor, TypeColumns[i]) : -1f;
                GridCell(new Rect(x, aY, TypeColumnWidth, RowHeight), ratio > 0f ? FormatPercent(ratio) : "—");
            }
            DrawDifficultyCell(new Rect(x, aY, DifficultyColumnWidth, RowHeight), aFloor);
        }

        private void DrawBossRow(float aX, float aY, int aColumns)
        {
            float x = aX;
            int floor = mDefinition.Height;
            var floorRect = new Rect(x, aY, FloorColumnWidth, RowHeight);
            HandleRowClick(floorRect, floor, 1);
            GridCell(floorRect, "ボス");
            x += FloorColumnWidth;
            DrawLevelCell(new Rect(x, aY, LevelColumnWidth, RowHeight), floor);
            x += LevelColumnWidth;

            float restWidth = BattleColumnWidth * (aColumns - 1) + TypeColumnWidth * TypeColumns.Length;
            var rect = new Rect(x, aY, restWidth, RowHeight);
            GridCell(rect, string.Empty);
            var fieldRect = new Rect(rect.x + 4f, rect.y + (RowHeight - FieldHeight) * 0.5f, Mathf.Min(200f, rect.width - 130f), FieldHeight);
            var current = mSerialized.FindProperty("mBoss").objectReferenceValue;
            var picked = EditorGUI.ObjectField(fieldRect, current, typeof(PPBattleDefinition), false);
            if (picked != current)
            {
                Defer(() =>
                {
                    mSerialized.FindProperty("mBoss").objectReferenceValue = picked;
                    Commit();
                });
            }
            var boss = mDefinition.Boss;
            if (boss != null && GUI.Button(new Rect(fieldRect.xMax + 4f, fieldRect.y, 120f, FieldHeight), "ウェーブエディタ", EditorStyles.miniButton))
            {
                Defer(() => PPBattleWaveEditorWindow.Open(boss));
            }
            x += restWidth;
            DrawDifficultyCell(new Rect(x, aY, DifficultyColumnWidth, RowHeight), floor);
        }

        private void DrawLevelCell(Rect aRect, int aFloor)
        {
            HandleCellClick(aRect, aFloor, 0);
            DrawCellBack(aRect, aFloor, 0, Color.clear);
            int value = Mathf.RoundToInt(ReadCell(aFloor, 0));
            var fieldRect = new Rect(aRect.x + 8f, aRect.y + (RowHeight - FieldHeight) * 0.5f, aRect.width - 16f, FieldHeight);
            int edited = EditorGUI.DelayedIntField(fieldRect, value);
            if (edited != value) Defer(() => EditCell(aFloor, 0, edited));
        }

        private void DrawWeightCell(Rect aRect, int aFloor, int aColumn, bool aHasNormal)
        {
            var entry = GetEntry(aColumn);
            bool isElite = IsEliteColumn(aColumn);
            var list = isElite ? mDefinition.EliteBattles : mDefinition.NormalBattles;
            // 特殊なマスが出始める段より浅い段にはエリートのマスが無いため、確率を出さない
            bool isEliteOff = isElite && aFloor < mDefinition.SpecialMinFloor;
            float chance = isEliteOff ? 0f : PPEncounterSimulator.GetPickChance(list, entry, aFloor);
            Color back = Color.clear;
            if (!isElite && !aHasNormal) back = ErrorColor;
            else if (isEliteOff) back = DimColor;
            else if (chance > 0f) back = new Color(HeatColor.r, HeatColor.g, HeatColor.b, 0.15f + 0.45f * chance);

            HandleCellClick(aRect, aFloor, aColumn);
            DrawCellBack(aRect, aFloor, aColumn, back);
            float value = ReadCell(aFloor, aColumn);
            var fieldRect = new Rect(aRect.x + 20f, aRect.y + 2f, aRect.width - 40f, FieldHeight);
            float edited = EditorGUI.DelayedFloatField(fieldRect, value);
            if (!Mathf.Approximately(edited, value)) Defer(() => EditCell(aFloor, aColumn, edited));
            if (chance <= 0f) return;

            string text = FormatPercent(chance);
            if (mReport != null && entry?.Battle != null)
            {
                float measured = mReport.GetBattleRatio(aFloor, isElite ? PPMapNodeType.Elite : PPMapNodeType.Battle, entry.Battle);
                if (measured >= 0f) text += $"({Mathf.RoundToInt(measured * 100f)})";
            }
            GUI.Label(new Rect(aRect.x, aRect.y + FieldHeight + 1f, aRect.width, RowHeight - FieldHeight - 2f), text, mSmallLabel);
        }

        private void DrawDifficultyCell(Rect aRect, int aFloor)
        {
            string text = "—";
            if (mReport != null && aFloor < mReport.Difficulty.Length && mReport.Difficulty[aFloor].Count > 0) text = mReport.Difficulty[aFloor].Average.ToString("0.#");
            GridCell(aRect, text);
        }

        private void DrawCellBack(Rect aRect, int aFloor, int aColumn, Color aBack)
        {
            if (aBack.a > 0f) EditorGUI.DrawRect(aRect, aBack);
            DrawGrid(aRect);
            if (IsSelected(aFloor, aColumn)) DrawOutline(aRect, SelectionColor);
        }

        private void DrawBottom()
        {
            using (new EditorGUILayout.HorizontalScope(GUILayout.Height(BottomHeight)))
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(position.width * 0.36f), GUILayout.ExpandHeight(true)))
                {
                    DrawMapStats();
                }
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(position.width * 0.24f), GUILayout.ExpandHeight(true)))
                {
                    DrawUnitStats();
                }
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.ExpandHeight(true)))
                {
                    DrawProblems();
                }
            }
        }

        private void DrawMapStats()
        {
            if (mReport == null)
            {
                EditorGUILayout.LabelField("「マップを作って集計」を押すと、ここに 1 マップあたりの数が出ます", mWrapLabel);
                return;
            }
            EditorGUILayout.LabelField($"1 マップあたり({mReport.MapCount} マップ・経路 {mReport.WalkCount} 本の集計)", EditorStyles.miniBoldLabel);
            EditorGUILayout.LabelField($"バトルのマス {FormatStat(mReport.BattlesPerMap)}");
            EditorGUILayout.LabelField($"エリート {FormatStat(mReport.ElitesPerMap)}");
            EditorGUILayout.LabelField($"1 本の経路で戦う回数 {FormatStat(mReport.BattlesPerWalk)}(ボスを含む)");
            EditorGUILayout.LabelField($"同じバトル定義が経路で続いた回数 平均 {mReport.RepeatsPerWalk.Average:0.0} 回 / 経路");
        }

        private void DrawUnitStats()
        {
            EditorGUILayout.LabelField("敵ユニット別(1 本の経路で出会うバトルの数)", EditorStyles.miniBoldLabel);
            if (mReport == null) return;
            foreach (var (unit, perWalk) in mReport.UnitEncounters)
            {
                EditorGUILayout.LabelField(unit != null ? unit.DisplayName : "(空)", perWalk.ToString("0.0"));
            }
        }

        private void DrawProblems()
        {
            EditorGUILayout.LabelField("気になる点", EditorStyles.miniBoldLabel);
            mProblemScroll = EditorGUILayout.BeginScrollView(mProblemScroll);
            if (mSettingProblems.Count == 0 && (mReport == null || mReport.GenerateProblems.Count == 0)) EditorGUILayout.LabelField("ありません");
            foreach (var problem in mSettingProblems) EditorGUILayout.LabelField($"⚠ {problem}", mWrapLabel);
            if (mReport != null)
            {
                foreach (var pair in mReport.GenerateProblems) EditorGUILayout.LabelField($"⚠ {pair.Key}({pair.Value} / {mReport.MapCount} マップ)", mWrapLabel);
            }
            EditorGUILayout.EndScrollView();
        }

        /* 選択 */

        // セルを押したら選ぶ。Shift を押しながらなら範囲を広げる。入力欄にも押した操作を渡すため、イベントは使い切らない
        private void HandleCellClick(Rect aRect, int aFloor, int aColumn)
        {
            var e = Event.current;
            if (e.type != EventType.MouseDown || e.button != 0 || !aRect.Contains(e.mousePosition)) return;
            if (e.shift && mSelectionAnchor.x >= 0) mSelectionEnd = new Vector2Int(aFloor, aColumn);
            else mSelectionAnchor = mSelectionEnd = new Vector2Int(aFloor, aColumn);
            Repaint();
        }

        // 段の番号を押したら、その段の全部の列を選ぶ。Shift を押しながらなら段の範囲を広げる
        private void HandleRowClick(Rect aRect, int aFloor, int aColumns)
        {
            var e = Event.current;
            if (e.type != EventType.MouseDown || e.button != 0 || !aRect.Contains(e.mousePosition)) return;
            int anchorFloor = e.shift && mSelectionAnchor.x >= 0 ? mSelectionAnchor.x : aFloor;
            mSelectionAnchor = new Vector2Int(anchorFloor, 0);
            mSelectionEnd = new Vector2Int(aFloor, Mathf.Max(0, aColumns - 1));
            GUI.FocusControl(null);
            e.Use();
            Repaint();
        }

        private bool IsSelected(int aFloor, int aColumn)
        {
            if (mSelectionAnchor.x < 0) return false;
            return aFloor >= SelectionMinFloor && aFloor <= SelectionMaxFloor && aColumn >= SelectionMinColumn && aColumn <= SelectionMaxColumn;
        }

        /* ヘルパー */

        // バトルにならない決め打ちの段なら、その説明を返す。バトルになり得る段なら null
        private string GetFixedFloorText(int aFloor)
        {
            if (PPEncounterSimulator.CanBeBattle(mDefinition, aFloor)) return null;
            if (aFloor == mDefinition.Height - 1) return $"最上段({GetTypeName(mDefinition.TopFloorType)})";
            return "ユニット獲得の段(バトルなし)";
        }

        private bool HasAvailableNormal(int aFloor)
        {
            foreach (var entry in mDefinition.NormalBattles)
            {
                if (entry != null && entry.IsAvailable(aFloor)) return true;
            }
            return false;
        }

        private string FloorName(int aFloor) => mDefinition != null && aFloor >= mDefinition.Height ? "ボス" : aFloor.ToString();

        private void HeaderCell(Rect aRect, string aText)
        {
            EditorGUI.DrawRect(aRect, DimColor);
            GridCell(aRect, aText);
        }

        private void GridCell(Rect aRect, string aText)
        {
            DrawGrid(aRect);
            if (!string.IsNullOrEmpty(aText)) GUI.Label(aRect, aText, mCenterLabel);
        }

        private static void DrawGrid(Rect aRect)
        {
            EditorGUI.DrawRect(new Rect(aRect.x, aRect.yMax - 1f, aRect.width, 1f), GridColor);
            EditorGUI.DrawRect(new Rect(aRect.xMax - 1f, aRect.y, 1f, aRect.height), GridColor);
        }

        private static void DrawOutline(Rect aRect, Color aColor)
        {
            EditorGUI.DrawRect(new Rect(aRect.x, aRect.y, aRect.width, 2f), aColor);
            EditorGUI.DrawRect(new Rect(aRect.x, aRect.yMax - 2f, aRect.width, 2f), aColor);
            EditorGUI.DrawRect(new Rect(aRect.x, aRect.y, 2f, aRect.height), aColor);
            EditorGUI.DrawRect(new Rect(aRect.xMax - 2f, aRect.y, 2f, aRect.height), aColor);
        }

        private static void EnsureSize(SerializedProperty aArray, int aSize, System.Action<SerializedProperty> aFill)
        {
            int old = aArray.arraySize;
            if (old >= aSize) return;
            aArray.arraySize = aSize;
            for (int i = old; i < aSize; i++) aFill(aArray.GetArrayElementAtIndex(i));
        }

        private static string GetTypeName(PPMapNodeType aType) => aType switch
        {
            PPMapNodeType.Battle => "通常戦",
            PPMapNodeType.Elite => "エリート",
            PPMapNodeType.Boss => "ボス",
            PPMapNodeType.Upgrade => "強化",
            PPMapNodeType.Recruit => "ユニット獲得",
            _ => "スタート",
        };

        private static string FormatPercent(float aRatio) => $"{Mathf.RoundToInt(aRatio * 100f)}%";

        private static string FormatStat(PPEncounterStat aStat) => $"平均 {aStat.Average:0.0}(最小 {aStat.Min:0} / 最大 {aStat.Max:0})";
    }
}
