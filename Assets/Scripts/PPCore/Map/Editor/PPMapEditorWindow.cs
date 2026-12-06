/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPMapEditorWindow.cs
 * @author hqrse
 * @date 2026/11/30
 * @brief マップエディタのウィンドウ。左にマップ定義の階層の一覧と集計、右に選んだ階層の目標難易度・拠点HP倍率・決め方・イベントを直す欄を出し、マップをプレイできる
 * =====================================*/

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // マップ定義 1 つ分の階層とイベントを一覧で見て、選んだ階層を直し、何度も作ったマップの集計で確かめるウィンドウ
    public class PPMapEditorWindow : EditorWindow
    {
        /* 定数 */

        private const float RightWidth = 480f;
        private const float FloorColumnWidth = 64f;
        private const float LevelColumnWidth = 96f;
        private const float BaseScaleColumnWidth = 96f;
        private const float EventColumnMinWidth = 300f;
        private const float TypeColumnWidth = 58f;
        private const float DifficultyColumnWidth = 64f;
        private const float HeaderHeight = 22f;
        private const float RowMinHeight = 34f;
        private const float ChipHeight = 18f;
        private const float LineHeight = 20f;
        private const float BottomHeight = 150f;
        private const float PartyListMaxHeight = 160f;
        private const string MapScenePath = "Assets/Scenes/Main/S_Map.unity";
        private const string WindowTitle = "マップエディタ";
        private const string PlaySettingsPrefKey = "PPCore.MapEditor.PlaySettings";
        // 改名前のキー。新しいキーが空のときだけ読む
        private const string LegacyPlaySettingsPrefKey = "PPCore.EncounterTuning.PlaySettings";
        private const int MaxMapCount = 100000;
        private const float NewEventWeight = 10f;
        // 正規化したときの重みの合計
        private const float NormalizedWeightTotal = 100f;
        // 一覧の「マスの種類」に並べる種類
        private static readonly PPMapNodeType[] TypeColumns = { PPMapNodeType.Battle, PPMapNodeType.Elite, PPMapNodeType.Upgrade, PPMapNodeType.Recruit };
        private static readonly string[] TypeColumnNames = { "通常戦", "エリート", "強化", "獲得" };
        private static readonly int[] EventTypeValues = { (int)PPMapNodeType.Battle, (int)PPMapNodeType.Elite, (int)PPMapNodeType.Upgrade, (int)PPMapNodeType.Recruit };
        private static readonly string[] EventTypeNames = { "通常戦", "エリート", "強化", "ユニット獲得" };
        // 階層の拠点HP倍率の欄(通常戦の最小・最大、エリートの最小・最大)
        private static readonly string[] BaseScaleProperties = { "NormalBaseScaleMin", "NormalBaseScaleMax", "EliteBaseScaleMin", "EliteBaseScaleMax" };
        private static readonly string[] PickModeNames = { "重みで引く(並びの制限あり)", "全マス固定(制限なし)", "全マス固定(1 マスに集める)" };
        private static readonly Color BattleColor = new(0.42f, 0.65f, 0.88f);
        private static readonly Color EliteColor = new(0.88f, 0.48f, 0.42f);
        private static readonly Color UpgradeColor = new(0.56f, 0.82f, 0.56f);
        private static readonly Color RecruitColor = new(0.91f, 0.76f, 0.48f);
        private static readonly Color OtherColor = new(0.7f, 0.56f, 0.88f);
        private static readonly Color ChipBackColor = new(0f, 0f, 0f, 0.25f);
        private static readonly Color HeaderColor = new(0f, 0f, 0f, 0.25f);
        private static readonly Color SelectedRowColor = new(0.3f, 0.5f, 0.75f, 0.3f);
        private static readonly Color GridColor = new(0f, 0f, 0f, 0.3f);
        private static readonly Color PaneColor = new(0f, 0f, 0f, 0.1f);

        /* 状態 */

        [SerializeField] private PPMapDefinition mDefinition;
        [SerializeField] private int mMapCount = 1000;
        // 選んでいる段。1 からが階層、段数の位置がボス、0 は選んでいない
        [SerializeField] private int mSelectedFloor = 1;
        [SerializeField] private int mLevelFrom = 1;
        [SerializeField] private int mLevelTo = 1;
        [SerializeField] private float mLevelStep = 5f;
        [SerializeField] private bool mIsPartyOpen;
        private SerializedObject mSerialized;
        private PPEncounterReport mReport;
        // 集計した後に設定を変えたか
        private bool mIsReportStale;
        private List<string> mSettingProblems = new();
        private Vector2 mListScroll;
        private Vector2 mPaneScroll;
        private Vector2 mProblemScroll;
        private Vector2 mPartyScroll;
        // マップをプレイするときのパーティ。この PC だけ(EditorPrefs)に残す
        private PPMapPlaySettings mPlaySettings;
        // 描いている途中で並びの変わる変更をすると食い違うため、そうした変更は描き終えてからまとめて行う
        private readonly List<System.Action> mPendingActions = new();
        private readonly List<(string Text, Color Color)> mChips = new();
        private readonly List<Rect> mChipRects = new();
        private GUIStyle mCenterLabel;
        private GUIStyle mSmallLabel;
        private GUIStyle mChipLabel;
        private GUIStyle mWrapLabel;

        /* プロパティ */

        private int FloorCount => mDefinition.Floors.Count;
        private bool IsBossSelected => mSelectedFloor == mDefinition.Height;

        /* static 関数 */

        [MenuItem("Window/Project-Pudding/マップエディタ")]
        public static void ShowWindow()
        {
            var window = GetWindow<PPMapEditorWindow>(WindowTitle);
            if (Selection.activeObject is PPMapDefinition definition) window.SetDefinition(definition);
            window.Show();
        }

        // マップ定義を対象にしてウィンドウを開く
        public static void Open(PPMapDefinition aDefinition)
        {
            var window = GetWindow<PPMapEditorWindow>(WindowTitle);
            window.SetDefinition(aDefinition);
            window.Show();
            window.Focus();
        }

        /* Unity イベント */

        // レイアウトに保存された窓は開くときにタイトルを渡さないため、ここでも付け直す
        private void OnEnable()
        {
            titleContent = new GUIContent(WindowTitle);
            Undo.undoRedoPerformed += HandleUndoRedo;
            mPlaySettings = LoadPlaySettings();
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
                mSelectedFloor = Mathf.Clamp(mSelectedFloor, FloorCount > 0 ? 1 : mDefinition.Height, mDefinition.Height);
                DrawLevelBar();
                if (mIsPartyOpen) DrawPartyBand();
                using (new EditorGUILayout.HorizontalScope(GUILayout.ExpandHeight(true)))
                {
                    DrawList();
                    var paneRect = GUILayoutUtility.GetRect(RightWidth, RightWidth, 0f, 100000f, GUILayout.ExpandHeight(true));
                    DrawPane(paneRect);
                }
                DrawBottom();
                if (mSerialized.ApplyModifiedProperties()) MarkChanged();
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
            mSelectedFloor = 1;
            RefreshProblems();
        }

        private void RunSimulation()
        {
            mReport = PPEncounterSimulator.Run(mDefinition, Mathf.Clamp(mMapCount, 1, MaxMapCount));
            mIsReportStale = false;
            RefreshProblems();
        }

        // 並びの変わる変更をアセットへ反映する
        private void Commit()
        {
            mSerialized.ApplyModifiedProperties();
            MarkChanged();
        }

        // 設定が変わったときに、実測を古いものとして扱い、気になる点を調べ直す
        private void MarkChanged()
        {
            mIsReportStale = mReport != null;
            RefreshProblems();
        }

        private void RefreshProblems()
        {
            mSettingProblems = mDefinition != null ? PPEncounterSimulator.FindSettingProblems(mDefinition) : new List<string>();
        }

        private void HandleUndoRedo()
        {
            if (mDefinition == null) return;
            MarkChanged();
            Repaint();
        }

        // 階層 aFrom〜aTo の目標難易度(通常戦・エリートそれぞれ)を、aFrom の値から 1 階層ごとに aStep ずつ増やして埋める
        private void FillLevels(int aFrom, int aTo, float aStep)
        {
            var floors = mSerialized.FindProperty("mFloors");
            int from = Mathf.Clamp(Mathf.Min(aFrom, aTo), 1, floors.arraySize);
            int to = Mathf.Clamp(Mathf.Max(aFrom, aTo), 1, floors.arraySize);
            if (floors.arraySize == 0) return;
            foreach (var name in new[] { "NormalDifficulty", "EliteDifficulty" })
            {
                float start = floors.GetArrayElementAtIndex(from - 1).FindPropertyRelative(name).floatValue;
                for (int floor = from; floor <= to; floor++)
                {
                    floors.GetArrayElementAtIndex(floor - 1).FindPropertyRelative(name).floatValue = Mathf.Max(0f, start + (floor - from) * aStep);
                }
            }
            Commit();
        }

        // 階層 aSource の決め方とイベントを、階層 aTarget へ写す。目標難易度は写さない
        private void CopyFloor(int aSource, int aTarget)
        {
            var floors = mSerialized.FindProperty("mFloors");
            if (aSource < 1 || aSource > floors.arraySize || aTarget < 1 || aTarget > floors.arraySize || aSource == aTarget) return;
            var source = floors.GetArrayElementAtIndex(aSource - 1);
            var sourceEvents = source.FindPropertyRelative("Events");
            var target = floors.GetArrayElementAtIndex(aTarget - 1);
            target.FindPropertyRelative("PickMode").enumValueIndex = source.FindPropertyRelative("PickMode").enumValueIndex;
            var events = target.FindPropertyRelative("Events");
            events.arraySize = sourceEvents.arraySize;
            for (int i = 0; i < sourceEvents.arraySize; i++)
            {
                var sourceEvent = sourceEvents.GetArrayElementAtIndex(i);
                var targetEvent = events.GetArrayElementAtIndex(i);
                targetEvent.FindPropertyRelative("Type").intValue = sourceEvent.FindPropertyRelative("Type").intValue;
                targetEvent.FindPropertyRelative("Battle").objectReferenceValue = sourceEvent.FindPropertyRelative("Battle").objectReferenceValue;
                targetEvent.FindPropertyRelative("Weight").floatValue = sourceEvent.FindPropertyRelative("Weight").floatValue;
            }
            Commit();
        }

        // 階層のイベントの重みを、比を保ったまま合計 100 にそろえる。合計が 0 なら何もしない
        private void NormalizeWeights(int aFloor)
        {
            var events = GetFloorProperty(aFloor).FindPropertyRelative("Events");
            float total = 0f;
            for (int i = 0; i < events.arraySize; i++) total += Mathf.Max(0f, events.GetArrayElementAtIndex(i).FindPropertyRelative("Weight").floatValue);
            if (total <= 0f) return;
            for (int i = 0; i < events.arraySize; i++)
            {
                var weight = events.GetArrayElementAtIndex(i).FindPropertyRelative("Weight");
                weight.floatValue = Mathf.Round(Mathf.Max(0f, weight.floatValue) / total * NormalizedWeightTotal * 100f) / 100f;
            }
            Commit();
        }

        private void AddEvent(int aFloor)
        {
            var events = GetFloorProperty(aFloor).FindPropertyRelative("Events");
            int index = events.arraySize;
            events.arraySize++;
            var added = events.GetArrayElementAtIndex(index);
            added.FindPropertyRelative("Type").intValue = (int)PPMapNodeType.Battle;
            added.FindPropertyRelative("Battle").objectReferenceValue = null;
            added.FindPropertyRelative("Weight").floatValue = NewEventWeight;
            Commit();
        }

        private void RemoveEvent(int aFloor, int aIndex)
        {
            GetFloorProperty(aFloor).FindPropertyRelative("Events").DeleteArrayElementAtIndex(aIndex);
            Commit();
        }

        // 階層を aFloor のすぐ後ろに足す。aFloor の中身を写し、無ければ空の階層を足す
        private void InsertFloor(int aFloor)
        {
            var floors = mSerialized.FindProperty("mFloors");
            if (floors.arraySize == 0)
            {
                floors.arraySize = 1;
                var first = floors.GetArrayElementAtIndex(0);
                first.FindPropertyRelative("Events").arraySize = 0;
                // 配列を伸ばした要素は 0 で入り得るため、倍率の既定 1 を書く
                foreach (var name in BaseScaleProperties) first.FindPropertyRelative(name).floatValue = 1f;
                mSelectedFloor = 1;
            }
            else
            {
                int index = Mathf.Clamp(aFloor, 1, floors.arraySize) - 1;
                floors.InsertArrayElementAtIndex(index);
                mSelectedFloor = index + 2;
            }
            Commit();
        }

        private void DeleteFloor(int aFloor)
        {
            var floors = mSerialized.FindProperty("mFloors");
            if (aFloor < 1 || aFloor > floors.arraySize) return;
            floors.DeleteArrayElementAtIndex(aFloor - 1);
            mSelectedFloor = Mathf.Max(1, aFloor - 1);
            Commit();
        }

        private void MoveFloor(int aFloor, int aDelta)
        {
            var floors = mSerialized.FindProperty("mFloors");
            int to = aFloor + aDelta;
            if (aFloor < 1 || aFloor > floors.arraySize || to < 1 || to > floors.arraySize) return;
            floors.MoveArrayElement(aFloor - 1, to - 1);
            mSelectedFloor = to;
            Commit();
        }

        // 選んだパーティで、このマップ定義の S_Map を Play する
        private void PlayMap()
        {
            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MapScenePath);
            if (scene == null)
            {
                EditorUtility.DisplayDialog("マップをプレイ", $"マップのシーン {MapScenePath} が見つかりません", "閉じる");
                return;
            }
            mPlaySettings.MapGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(mDefinition));
            SavePlaySettings();
            SessionState.SetString(PPMapPlayLauncher.RequestKey, JsonUtility.ToJson(mPlaySettings));
            PPDebugBattleSession.EnterPlay(scene);
        }

        private void AddPartyMember()
        {
            mPlaySettings.Members.Add(new PPDebugBattleMember());
            SavePlaySettings();
        }

        private void RemovePartyMember(int aIndex)
        {
            if (aIndex < 0 || aIndex >= mPlaySettings.Members.Count) return;
            mPlaySettings.Members.RemoveAt(aIndex);
            SavePlaySettings();
        }

        // マップ定義の初期パーティを、プレイするときのパーティへ写す
        private void CopyInitialParty()
        {
            mPlaySettings.Members.Clear();
            foreach (var entry in mDefinition.InitialParty)
            {
                if (entry == null || entry.Unit == null) continue;
                mPlaySettings.Members.Add(new PPDebugBattleMember { UnitGuid = GetGuid(entry.Unit), Level = Mathf.Max(1, entry.Level) });
            }
            SavePlaySettings();
        }

        private void ClearParty()
        {
            mPlaySettings.Members.Clear();
            SavePlaySettings();
        }

        private SerializedProperty GetFloorProperty(int aFloor) => mSerialized.FindProperty("mFloors").GetArrayElementAtIndex(aFloor - 1);

        /* 描画: 帯 */

        private void PrepareStyles()
        {
            mCenterLabel ??= new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter };
            mSmallLabel ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter };
            mChipLabel ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(7, 4, 0, 0) };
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
                    GUILayout.Label($"{FloorCount} 階層 + ボス × {mDefinition.Width} 列", EditorStyles.miniLabel);
                    int problemCount = mSettingProblems.Count + (mReport?.GenerateProblems.Count ?? 0);
                    GUILayout.Label(problemCount > 0 ? $"⚠ 気になる点 {problemCount}" : "気になる点 0", EditorStyles.miniLabel);
                    int last = FloorCount;
                    if (GUILayout.Button("＋ 階層を末尾に足す", EditorStyles.toolbarButton)) Defer(() => InsertFloor(last));
                }
                GUILayout.Space(12f);
                string partyText = mPlaySettings.Members.Count > 0 ? $"パーティ {mPlaySettings.Members.Count} 体" : "パーティ: 初期パーティ";
                mIsPartyOpen = GUILayout.Toggle(mIsPartyOpen, new GUIContent(partyText + (mIsPartyOpen ? " ▲" : " ▼"), "マップをプレイするときのパーティを出し入れする"), EditorStyles.toolbarButton);
                if (EditorApplication.isPlaying)
                {
                    if (GUILayout.Button("■ 停止", EditorStyles.toolbarButton)) Defer(EditorApplication.ExitPlaymode);
                }
                else
                {
                    using (new EditorGUI.DisabledScope(mDefinition == null || EditorApplication.isCompiling))
                    {
                        if (GUILayout.Button(new GUIContent("▶ マップをプレイ", "このマップ定義とパーティで S_Map を Play する"), EditorStyles.toolbarButton)) Defer(PlayMap);
                    }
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

        private void DrawLevelBar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("目標難易度(通常戦・エリート)を", EditorStyles.miniLabel);
                mLevelFrom = EditorGUILayout.IntField(mLevelFrom, EditorStyles.toolbarTextField, GUILayout.Width(30));
                GUILayout.Label("〜", EditorStyles.miniLabel);
                mLevelTo = EditorGUILayout.IntField(mLevelTo, EditorStyles.toolbarTextField, GUILayout.Width(30));
                GUILayout.Label("階層、始めの階層の値から 1 階層ごとに +", EditorStyles.miniLabel);
                mLevelStep = EditorGUILayout.FloatField(mLevelStep, EditorStyles.toolbarTextField, GUILayout.Width(40));
                int from = mLevelFrom;
                int to = mLevelTo;
                float step = mLevelStep;
                using (new EditorGUI.DisabledScope(FloorCount == 0))
                {
                    if (GUILayout.Button("で埋める", EditorStyles.toolbarButton)) Defer(() => FillLevels(from, to, step));
                }
                GUILayout.FlexibleSpace();
            }
            if (mIsReportStale) EditorGUILayout.HelpBox("集計した後に設定を変えました。実測(括弧の中)は古い値です。集計し直してください", MessageType.Warning);
        }

        // マップをプレイするときのパーティを 1 行ずつ、ユニット・レベル・生成コストで並べる
        private void DrawPartyBand()
        {
            var members = mPlaySettings.Members;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label($"マップをプレイするときのパーティ。空ならマップ定義の初期パーティで始める。編成へは上から順に {PPMapProgress.MaxPartySize} 枠まで入り、残りは控えになる", EditorStyles.wordWrappedMiniLabel);

                EditorGUI.BeginChangeCheck();
                // 中身の高さに合わせ、上限を越える分だけスクロールさせる
                float listHeight = Mathf.Min(members.Count * (EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing) + 4f, PartyListMaxHeight);
                mPartyScroll = EditorGUILayout.BeginScrollView(mPartyScroll, GUILayout.Height(listHeight));
                for (int i = 0; i < members.Count; i++)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label($"{i + 1}", GUILayout.Width(24f));
                        var unit = LoadByGuid<PPUnitDefinition>(members[i].UnitGuid);
                        unit = (PPUnitDefinition)EditorGUILayout.ObjectField(unit, typeof(PPUnitDefinition), false, GUILayout.Width(260f));
                        members[i].UnitGuid = GetGuid(unit);
                        GUILayout.Label("Lv", GUILayout.Width(20f));
                        members[i].Level = Mathf.Max(1, EditorGUILayout.IntField(members[i].Level, GUILayout.Width(40f)));
                        GUILayout.Label(unit != null ? $"生成コスト {unit.SpawnCost}" : string.Empty, EditorStyles.miniLabel, GUILayout.Width(80f));
                        int index = i;
                        if (GUILayout.Button("外す", EditorStyles.miniButton, GUILayout.Width(44f))) Defer(() => RemovePartyMember(index));
                        GUILayout.FlexibleSpace();
                    }
                }
                EditorGUILayout.EndScrollView();
                if (EditorGUI.EndChangeCheck()) SavePlaySettings();

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("＋ ユニットを追加", EditorStyles.miniButtonLeft, GUILayout.Width(120f))) Defer(AddPartyMember);
                    using (new EditorGUI.DisabledScope(mDefinition == null))
                    {
                        if (GUILayout.Button("マップ定義の初期パーティを写す", EditorStyles.miniButtonMid, GUILayout.Width(190f))) Defer(CopyInitialParty);
                    }
                    using (new EditorGUI.DisabledScope(members.Count == 0))
                    {
                        if (GUILayout.Button("全部外す", EditorStyles.miniButtonRight, GUILayout.Width(80f))) Defer(ClearParty);
                    }
                    GUILayout.FlexibleSpace();
                }
            }
        }

        /* 描画: 階層の一覧 */

        private void DrawList()
        {
            float listWidth = Mathf.Max(200f, position.width - RightWidth - 8f);
            float fixedWidth = FloorColumnWidth + LevelColumnWidth + BaseScaleColumnWidth + TypeColumnWidth * TypeColumns.Length + DifficultyColumnWidth;
            float eventWidth = Mathf.Max(EventColumnMinWidth, listWidth - fixedWidth - 20f);
            var heights = new float[FloorCount];
            float tableHeight = HeaderHeight * 2f + RowMinHeight + 24f;
            for (int i = 0; i < FloorCount; i++)
            {
                heights[i] = GetRowHeight(i + 1, eventWidth);
                tableHeight += heights[i];
            }

            mListScroll = EditorGUILayout.BeginScrollView(mListScroll, GUILayout.Width(listWidth), GUILayout.ExpandHeight(true));
            var area = GUILayoutUtility.GetRect(fixedWidth + eventWidth, tableHeight);
            DrawListHeader(area.x, area.y, eventWidth);
            float y = area.y + HeaderHeight * 2f;
            for (int i = 0; i < FloorCount; i++)
            {
                DrawFloorRow(new Rect(area.x, y, fixedWidth + eventWidth, heights[i]), i + 1, eventWidth);
                y += heights[i];
            }
            DrawBossRow(new Rect(area.x, y, fixedWidth + eventWidth, RowMinHeight), eventWidth);
            GUI.Label(new Rect(area.x, y + RowMinHeight + 2f, fixedWidth + eventWidth, 20f), "行を押すと右の欄でその階層を直す。% は設定の確率、括弧の中は集計の実測。色の線 = 種類(青 通常戦・赤 エリート・緑 強化・黄 獲得)", EditorStyles.miniLabel);
            EditorGUILayout.EndScrollView();
        }

        private void DrawListHeader(float aX, float aY, float aEventWidth)
        {
            float x = aX;
            HeaderCell(new Rect(x, aY, FloorColumnWidth, HeaderHeight * 2f), "階層");
            x += FloorColumnWidth;
            HeaderCell(new Rect(x, aY, LevelColumnWidth, HeaderHeight * 2f), "目標難易度\n通常 / エリート");
            x += LevelColumnWidth;
            HeaderCell(new Rect(x, aY, BaseScaleColumnWidth, HeaderHeight * 2f), "拠点HP倍率\n上 通常 / 下 エリート");
            x += BaseScaleColumnWidth;
            HeaderCell(new Rect(x, aY, aEventWidth, HeaderHeight * 2f), "イベント(設定の確率)");
            x += aEventWidth;
            HeaderCell(new Rect(x, aY, TypeColumnWidth * TypeColumns.Length, HeaderHeight), "マスの種類");
            for (int i = 0; i < TypeColumns.Length; i++, x += TypeColumnWidth) HeaderCell(new Rect(x, aY + HeaderHeight, TypeColumnWidth, HeaderHeight), TypeColumnNames[i]);
            HeaderCell(new Rect(x, aY, DifficultyColumnWidth, HeaderHeight * 2f), "難易度\n平均");
        }

        private void DrawFloorRow(Rect aRect, int aFloor, float aEventWidth)
        {
            HandleRowClick(aRect, aFloor);
            if (mSelectedFloor == aFloor) EditorGUI.DrawRect(aRect, SelectedRowColor);
            var floor = mDefinition.GetFloor(aFloor);
            float x = aRect.x;
            GridCell(new Rect(x, aRect.y, FloorColumnWidth, aRect.height), aFloor.ToString());
            x += FloorColumnWidth;
            GridCell(new Rect(x, aRect.y, LevelColumnWidth, aRect.height), floor != null ? $"{floor.NormalDifficulty:0.#} / {floor.EliteDifficulty:0.#}" : "—");
            x += LevelColumnWidth;
            GridCell(new Rect(x, aRect.y, BaseScaleColumnWidth, aRect.height), floor != null ? $"{FormatScale(floor.GetBaseScale(PPMapNodeType.Battle))}\n{FormatScale(floor.GetBaseScale(PPMapNodeType.Elite))}" : "—");
            x += BaseScaleColumnWidth;

            var eventRect = new Rect(x, aRect.y, aEventWidth, aRect.height);
            DrawGrid(eventRect);
            BuildChips(floor);
            LayoutChips(eventRect.width - 8f);
            for (int i = 0; i < mChips.Count; i++)
            {
                var chip = mChipRects[i];
                DrawChip(new Rect(eventRect.x + 4f + chip.x, eventRect.y + 4f + chip.y, chip.width, chip.height), mChips[i].Text, mChips[i].Color);
            }
            if (mChips.Count == 0) GUI.Label(eventRect, "(イベントなし)", mCenterLabel);
            x += aEventWidth;

            for (int i = 0; i < TypeColumns.Length; i++, x += TypeColumnWidth)
            {
                float chance = PPEncounterSimulator.GetTypeChance(floor, TypeColumns[i]);
                float measured = mReport != null ? mReport.GetTypeRatio(aFloor, aFloor, TypeColumns[i]) : -1f;
                DrawValueCell(new Rect(x, aRect.y, TypeColumnWidth, aRect.height), chance > 0f ? FormatPercent(chance) : "—", measured > 0f ? $"({Mathf.RoundToInt(measured * 100f)})" : null);
            }
            float difficulty = mReport != null ? mReport.GetDifficultyAverage(aFloor, aFloor) : -1f;
            GridCell(new Rect(x, aRect.y, DifficultyColumnWidth, aRect.height), difficulty >= 0f ? difficulty.ToString("0.#") : "—");
        }

        private void DrawBossRow(Rect aRect, float aEventWidth)
        {
            int floor = mDefinition.Height;
            HandleRowClick(aRect, floor);
            if (IsBossSelected) EditorGUI.DrawRect(aRect, SelectedRowColor);
            float x = aRect.x;
            GridCell(new Rect(x, aRect.y, FloorColumnWidth, aRect.height), "ボス");
            x += FloorColumnWidth;
            GridCell(new Rect(x, aRect.y, LevelColumnWidth, aRect.height), "手で決める");
            x += LevelColumnWidth;
            GridCell(new Rect(x, aRect.y, BaseScaleColumnWidth, aRect.height), "なし");
            x += BaseScaleColumnWidth;
            float restWidth = aEventWidth + TypeColumnWidth * TypeColumns.Length;
            var bossRect = new Rect(x, aRect.y, restWidth, aRect.height);
            DrawGrid(bossRect);
            GUI.Label(new Rect(bossRect.x + 8f, bossRect.y, bossRect.width - 8f, bossRect.height), mDefinition.Boss != null ? mDefinition.Boss.name : "(未設定)", EditorStyles.label);
            x += restWidth;
            float difficulty = mReport != null ? mReport.GetDifficultyAverage(floor, floor) : -1f;
            GridCell(new Rect(x, aRect.y, DifficultyColumnWidth, aRect.height), difficulty >= 0f ? difficulty.ToString("0.#") : "—");
        }

        private float GetRowHeight(int aFloor, float aEventWidth)
        {
            BuildChips(mDefinition.GetFloor(aFloor));
            float height = LayoutChips(aEventWidth - 8f);
            return Mathf.Max(RowMinHeight, height + 8f);
        }

        // 一覧の 1 行に並べる札(決め方とイベント)を作る
        private void BuildChips(PPMapFloor aFloor)
        {
            mChips.Clear();
            if (aFloor == null) return;
            if (aFloor.IsFixed) mChips.Add((aFloor.IsMerged ? "1 マスに集める" : "全マス固定", Color.clear));
            foreach (var floorEvent in aFloor.Events)
            {
                if (floorEvent == null) continue;
                string name = PPEncounterSimulator.GetTypeName(floorEvent.Type);
                if (floorEvent.IsBattle) name += " " + ShortName(floorEvent.Battle);
                float chance = PPEncounterSimulator.GetEventChance(aFloor, floorEvent);
                mChips.Add(($"{name} {(floorEvent.IsAvailable ? FormatPercent(chance) : "(引かれない)")}", GetTypeColor(floorEvent.Type)));
            }
        }

        // 札を幅 aWidth で折り返して並べ、全体の高さを返す
        private float LayoutChips(float aWidth)
        {
            mChipRects.Clear();
            float x = 0f;
            float y = 0f;
            foreach (var chip in mChips)
            {
                float width = mChipLabel.CalcSize(new GUIContent(chip.Text)).x + 4f;
                if (x > 0f && x + width > aWidth)
                {
                    x = 0f;
                    y += ChipHeight + 2f;
                }
                mChipRects.Add(new Rect(x, y, width, ChipHeight));
                x += width + 4f;
            }
            return mChips.Count > 0 ? y + ChipHeight : 0f;
        }

        private void DrawChip(Rect aRect, string aText, Color aColor)
        {
            EditorGUI.DrawRect(aRect, ChipBackColor);
            if (aColor.a > 0f) EditorGUI.DrawRect(new Rect(aRect.x, aRect.y, 3f, aRect.height), aColor);
            var previous = GUI.contentColor;
            if (aColor.a <= 0f) GUI.contentColor = RecruitColor;
            GUI.Label(aRect, aText, mChipLabel);
            GUI.contentColor = previous;
        }

        /* 描画: 選んだ階層の欄 */

        private void DrawPane(Rect aRect)
        {
            EditorGUI.DrawRect(aRect, PaneColor);
            var inner = new Rect(aRect.x + 8f, aRect.y + 6f, aRect.width - 16f, aRect.height - 12f);
            if (IsBossSelected)
            {
                DrawBossPane(inner);
                return;
            }
            if (FloorCount == 0)
            {
                GUI.Label(new Rect(inner.x, inner.y, inner.width, LineHeight), "階層がありません。上の帯の「＋ 階層を末尾に足す」で足してください", mWrapLabel);
                return;
            }
            DrawFloorPane(inner, mSelectedFloor);
        }

        private void DrawFloorPane(Rect aRect, int aFloor)
        {
            var floor = mDefinition.GetFloor(aFloor);
            var floorProperty = GetFloorProperty(aFloor);
            var events = floorProperty.FindPropertyRelative("Events");
            float contentHeight = LineHeight * (13 + events.arraySize) + 120f;
            mPaneScroll = GUI.BeginScrollView(aRect, mPaneScroll, new Rect(0f, 0f, aRect.width - 16f, contentHeight));
            float width = aRect.width - 16f;
            float y = 0f;

            // 見出しと前後の階層への移動
            GUI.Label(new Rect(0f, y, 200f, LineHeight), $"{aFloor} 階層目", EditorStyles.boldLabel);
            if (GUI.Button(new Rect(width - 190f, y, 92f, LineHeight - 2f), "◀ 前の階層", EditorStyles.miniButtonLeft) && aFloor > 1) Defer(() => mSelectedFloor = aFloor - 1);
            if (GUI.Button(new Rect(width - 98f, y, 92f, LineHeight - 2f), "次の階層 ▶", EditorStyles.miniButtonRight)) Defer(() => mSelectedFloor = aFloor + 1);
            y += LineHeight + 4f;

            // 敵の種類へレベルを割り振って近づける難易度。括弧の中は、この階層のバトル定義の Lv1 の難易度
            var normal = floorProperty.FindPropertyRelative("NormalDifficulty");
            GUI.Label(new Rect(0f, y, 110f, LineHeight), "難易度(通常戦)");
            normal.floatValue = Mathf.Max(0f, EditorGUI.FloatField(new Rect(110f, y + 1f, 60f, LineHeight - 2f), normal.floatValue));
            GUI.Label(new Rect(176f, y, width - 176f, LineHeight), BaseDifficultyText(floor, aFloor, PPMapNodeType.Battle), mSmallLabel);
            y += LineHeight;
            var elite = floorProperty.FindPropertyRelative("EliteDifficulty");
            GUI.Label(new Rect(0f, y, 110f, LineHeight), "難易度(エリート)");
            elite.floatValue = Mathf.Max(0f, EditorGUI.FloatField(new Rect(110f, y + 1f, 60f, LineHeight - 2f), elite.floatValue));
            GUI.Label(new Rect(176f, y, width - 176f, LineHeight), BaseDifficultyText(floor, aFloor, PPMapNodeType.Elite), mSmallLabel);
            y += LineHeight;
            // 敵拠点の HP(バトル定義の値)に掛ける倍率の範囲。横に、この階層・種類のバトル定義ごとの実際の HP の範囲を出す
            DrawBaseScaleRow(new Rect(0f, y, width, LineHeight), floor, floorProperty, PPMapNodeType.Battle, "拠点HP倍率(通常戦)", "NormalBaseScaleMin", "NormalBaseScaleMax");
            y += LineHeight;
            DrawBaseScaleRow(new Rect(0f, y, width, LineHeight), floor, floorProperty, PPMapNodeType.Elite, "拠点HP倍率(エリート)", "EliteBaseScaleMin", "EliteBaseScaleMax");
            y += LineHeight;
            var pickMode = floorProperty.FindPropertyRelative("PickMode");
            GUI.Label(new Rect(0f, y, 110f, LineHeight), "決め方");
            pickMode.enumValueIndex = EditorGUI.Popup(new Rect(110f, y + 1f, 220f, LineHeight - 2f), pickMode.enumValueIndex, PickModeNames);
            y += LineHeight + 6f;

            // イベントの表
            GUI.Label(new Rect(0f, y, width, LineHeight), "イベント", EditorStyles.boldLabel);
            y += LineHeight;
            float typeWidth = 92f;
            float battleWidth = width - typeWidth - 22f - 52f - 72f - 22f - 20f;
            GUI.Label(new Rect(0f, y, typeWidth, LineHeight), "種類", EditorStyles.miniLabel);
            GUI.Label(new Rect(typeWidth + 4f, y, battleWidth, LineHeight), "バトル定義", EditorStyles.miniLabel);
            GUI.Label(new Rect(width - 22f - 72f - 52f - 2f, y, 52f, LineHeight), "重み", EditorStyles.miniLabel);
            GUI.Label(new Rect(width - 22f - 72f, y, 72f, LineHeight), "確率(実測)", mSmallLabel);
            y += LineHeight;
            for (int i = 0; i < events.arraySize; i++, y += LineHeight)
            {
                DrawEventRow(new Rect(0f, y, width, LineHeight - 2f), aFloor, floor, events.GetArrayElementAtIndex(i), i, typeWidth, battleWidth);
            }
            if (GUI.Button(new Rect(0f, y + 2f, 140f, LineHeight - 2f), "＋ イベントを追加", EditorStyles.miniButton)) Defer(() => AddEvent(aFloor));
            using (new EditorGUI.DisabledScope(events.arraySize == 0))
            {
                if (GUI.Button(new Rect(144f, y + 2f, 160f, LineHeight - 2f), new GUIContent("重みを正規化(合計 100)", "比を保ったまま、重みの合計を 100 にそろえる"), EditorStyles.miniButton)) Defer(() => NormalizeWeights(aFloor));
            }
            y += LineHeight + 10f;

            // 隣の階層の決め方とイベントを写す操作。目標難易度は写さない
            using (new EditorGUI.DisabledScope(aFloor <= 1))
            {
                if (GUI.Button(new Rect(0f, y, 140f, LineHeight - 2f), "上の階層をコピー", EditorStyles.miniButtonLeft)) Defer(() => CopyFloor(aFloor - 1, aFloor));
            }
            using (new EditorGUI.DisabledScope(aFloor >= FloorCount))
            {
                if (GUI.Button(new Rect(140f, y, 140f, LineHeight - 2f), "下の階層をコピー", EditorStyles.miniButtonRight)) Defer(() => CopyFloor(aFloor + 1, aFloor));
            }
            y += LineHeight + 6f;

            // 階層そのものの操作
            float buttonWidth = (width - 12f) / 4f;
            if (GUI.Button(new Rect(0f, y, buttonWidth, LineHeight - 2f), "下にコピーを作成", EditorStyles.miniButtonLeft)) Defer(() => InsertFloor(aFloor));
            if (GUI.Button(new Rect(buttonWidth, y, buttonWidth, LineHeight - 2f), "上と入れ替え", EditorStyles.miniButtonMid)) Defer(() => MoveFloor(aFloor, -1));
            if (GUI.Button(new Rect(buttonWidth * 2f, y, buttonWidth, LineHeight - 2f), "下と入れ替え", EditorStyles.miniButtonMid)) Defer(() => MoveFloor(aFloor, 1));
            if (GUI.Button(new Rect(buttonWidth * 3f, y, buttonWidth, LineHeight - 2f), "この階層を消す", EditorStyles.miniButtonRight)) Defer(() => DeleteFloor(aFloor));
            GUI.EndScrollView();
        }

        // 拠点HP倍率の最小・最大の欄と、実際の HP の範囲。値は変えたときだけ下限へ直して書く(表示しただけではアセットを書き換えない)
        private void DrawBaseScaleRow(Rect aRect, PPMapFloor aFloor, SerializedProperty aFloorProperty, PPMapNodeType aType, string aLabel, string aMinName, string aMaxName)
        {
            GUI.Label(new Rect(aRect.x, aRect.y, 130f, aRect.height), aLabel);
            float x = aRect.x + 130f;
            DrawScaleField(new Rect(x, aRect.y + 1f, 48f, aRect.height - 2f), aFloorProperty.FindPropertyRelative(aMinName));
            GUI.Label(new Rect(x + 48f, aRect.y, 16f, aRect.height), "〜", mCenterLabel);
            DrawScaleField(new Rect(x + 64f, aRect.y + 1f, 48f, aRect.height - 2f), aFloorProperty.FindPropertyRelative(aMaxName));
            x += 118f;
            string text = BaseHpRangeText(aFloor, aType);
            GUI.Label(new Rect(x, aRect.y, aRect.xMax - x, aRect.height), new GUIContent(text, text), mSmallLabel);
        }

        private static void DrawScaleField(Rect aRect, SerializedProperty aProperty)
        {
            EditorGUI.BeginChangeCheck();
            float value = EditorGUI.FloatField(aRect, aProperty.floatValue);
            if (EditorGUI.EndChangeCheck()) aProperty.floatValue = Mathf.Max(PPBaseHpScaleRange.MinScale, value);
        }

        private void DrawEventRow(Rect aRect, int aFloor, PPMapFloor aFloorData, SerializedProperty aEvent, int aIndex, float aTypeWidth, float aBattleWidth)
        {
            var type = aEvent.FindPropertyRelative("Type");
            var battle = aEvent.FindPropertyRelative("Battle");
            var weight = aEvent.FindPropertyRelative("Weight");
            float x = aRect.x;
            EditorGUI.DrawRect(new Rect(x, aRect.y + 2f, 3f, aRect.height - 4f), GetTypeColor((PPMapNodeType)type.intValue));
            type.intValue = EditorGUI.IntPopup(new Rect(x + 5f, aRect.y + 1f, aTypeWidth - 5f, aRect.height), type.intValue, EventTypeNames, EventTypeValues);
            x += aTypeWidth + 4f;

            bool isBattle = type.intValue is (int)PPMapNodeType.Battle or (int)PPMapNodeType.Elite;
            if (isBattle)
            {
                battle.objectReferenceValue = EditorGUI.ObjectField(new Rect(x, aRect.y + 1f, aBattleWidth, aRect.height), battle.objectReferenceValue, typeof(PPBattleDefinition), false);
                var current = battle.objectReferenceValue as PPBattleDefinition;
                using (new EditorGUI.DisabledScope(current == null))
                {
                    if (GUI.Button(new Rect(x + aBattleWidth + 2f, aRect.y + 1f, 20f, aRect.height), new GUIContent("B", "バトルエディタで開く"), EditorStyles.miniButton)) Defer(() => PPBattleEditorWindow.Open(current));
                }
            }
            else
            {
                GUI.Label(new Rect(x, aRect.y, aBattleWidth, aRect.height), "(なし)", EditorStyles.miniLabel);
            }
            x += aBattleWidth + 24f;

            weight.floatValue = Mathf.Max(0f, EditorGUI.FloatField(new Rect(x, aRect.y + 1f, 50f, aRect.height), weight.floatValue));
            x += 54f;

            var data = aIndex < aFloorData.Events.Count ? aFloorData.Events[aIndex] : null;
            string text = data != null && data.IsAvailable ? FormatPercent(PPEncounterSimulator.GetEventChance(aFloorData, data)) : "—";
            if (mReport != null && data != null && data.IsAvailable)
            {
                float measured = mReport.GetEventRatio(aFloor, aFloor, data);
                if (measured >= 0f) text += $"({Mathf.RoundToInt(measured * 100f)})";
            }
            GUI.Label(new Rect(x, aRect.y, 72f, aRect.height), text, mSmallLabel);
            x += 72f;
            if (GUI.Button(new Rect(x, aRect.y + 1f, 20f, aRect.height), new GUIContent("×", "このイベントを消す"), EditorStyles.miniButton)) Defer(() => RemoveEvent(aFloor, aIndex));
        }

        private void DrawBossPane(Rect aRect)
        {
            float y = aRect.y;
            GUI.Label(new Rect(aRect.x, y, aRect.width, LineHeight), "ボス", EditorStyles.boldLabel);
            y += LineHeight + 4f;
            var boss = mSerialized.FindProperty("mBoss");
            GUI.Label(new Rect(aRect.x, y, 110f, LineHeight), "バトル定義");
            boss.objectReferenceValue = EditorGUI.ObjectField(new Rect(aRect.x + 110f, y + 1f, 220f, LineHeight - 2f), boss.objectReferenceValue, typeof(PPBattleDefinition), false);
            var current = boss.objectReferenceValue as PPBattleDefinition;
            using (new EditorGUI.DisabledScope(current == null))
            {
                if (GUI.Button(new Rect(aRect.x + 334f, y + 1f, 110f, LineHeight - 2f), "バトルエディタ", EditorStyles.miniButton)) Defer(() => PPBattleEditorWindow.Open(current));
            }
            y += LineHeight;
            y += 4f;
            y = DrawBossLevels(new Rect(aRect.x, y, aRect.width, aRect.yMax - y), current);
            y += 6f;
            if (GUI.Button(new Rect(aRect.x, y, 120f, LineHeight - 2f), "◀ 最後の階層", EditorStyles.miniButton) && FloorCount > 0) Defer(() => mSelectedFloor = FloorCount);
        }

        // ボスのウェーブに出てくる敵の種類(ボスの段の深さ・エリートでないで出るもの)ごとに、レベルを手で決める表。表に無い種類は Lv1。描いた後の y を返す
        private float DrawBossLevels(Rect aRect, PPBattleDefinition aBoss)
        {
            float y = aRect.y;
            GUI.Label(new Rect(aRect.x, y, aRect.width, LineHeight), "敵のレベル(ボスは割り振らず、ここで決める)", EditorStyles.boldLabel);
            y += LineHeight;
            if (aBoss == null)
            {
                GUI.Label(new Rect(aRect.x, y, aRect.width, LineHeight), "バトル定義を選ぶと、ウェーブに出てくる敵が並ぶ", mSmallLabel);
                return y + LineHeight;
            }
            var levels = mSerialized.FindProperty("mBossLevels");
            float total = 0f;
            foreach (var unit in aBoss.Wave.CollectUnits(PPEncounterSimulator.GetTraits(mDefinition.Height, PPMapNodeType.Boss)))
            {
                if (unit == null) continue;
                var entry = FindBossLevel(levels, unit);
                int level = entry != null ? Mathf.Max(1, entry.FindPropertyRelative("Level").intValue) : 1;
                GUI.Label(new Rect(aRect.x, y, 160f, LineHeight), unit.DisplayName);
                int next = Mathf.Clamp(EditorGUI.IntField(new Rect(aRect.x + 160f, y + 1f, 60f, LineHeight - 2f), level), 1, PPWaveLevelAllocator.MaxLevel);
                float point = unit.EvaluateDifficultyPoint(next);
                GUI.Label(new Rect(aRect.x + 226f, y, aRect.width - 226f, LineHeight), $"難易度 {point:0.#}", mSmallLabel);
                total += point;
                if (next != level)
                {
                    if (entry == null)
                    {
                        levels.InsertArrayElementAtIndex(levels.arraySize);
                        entry = levels.GetArrayElementAtIndex(levels.arraySize - 1);
                        entry.FindPropertyRelative("Unit").objectReferenceValue = unit;
                    }
                    entry.FindPropertyRelative("Level").intValue = next;
                }
                y += LineHeight;
            }
            GUI.Label(new Rect(aRect.x, y, aRect.width, LineHeight), $"ボスの難易度 {total:0.#}(種類ごとの合計)", EditorStyles.miniBoldLabel);
            return y + LineHeight;
        }

        // ボスの敵のレベルの表から、そのユニットの行を探す。無ければ null
        private static SerializedProperty FindBossLevel(SerializedProperty aLevels, PPUnitDefinition aUnit)
        {
            for (int i = 0; i < aLevels.arraySize; i++)
            {
                var entry = aLevels.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("Unit").objectReferenceValue == aUnit) return entry;
            }
            return null;
        }

        // 階層のその種類のバトル定義の、その階層・種類で出る敵の Lv1 の難易度を並べる。目標の目安に使う
        private static string BaseDifficultyText(PPMapFloor aFloor, int aFloorNumber, PPMapNodeType aType)
        {
            if (aFloor == null) return string.Empty;
            var parts = new List<string>();
            foreach (var floorEvent in aFloor.Events)
            {
                if (floorEvent == null || floorEvent.Type != aType || !floorEvent.IsAvailable) continue;
                parts.Add($"{ShortName(floorEvent.Battle)} {PPEncounterSimulator.BaseDifficulty(floorEvent.Battle, aFloorNumber, aType):0.#}");
            }
            return parts.Count > 0 ? "(Lv1: " + string.Join("・", parts) + ")" : "(この種類のバトルなし)";
        }

        // 階層のその種類のバトル定義ごとに、倍率を掛けて丸めた敵拠点の HP の範囲を並べる。1〜1 なら定義の HP
        private static string BaseHpRangeText(PPMapFloor aFloor, PPMapNodeType aType)
        {
            if (aFloor == null) return string.Empty;
            var range = aFloor.GetBaseScale(aType);
            var parts = new List<string>();
            foreach (var floorEvent in aFloor.Events)
            {
                if (floorEvent == null || floorEvent.Type != aType || !floorEvent.IsAvailable) continue;
                float baseHp = floorEvent.Battle.EnemyBase.MaxHp;
                float min = range.Evaluate(baseHp, 0f);
                float max = range.Evaluate(baseHp, 1f);
                parts.Add(Mathf.Approximately(min, max) ? $"{ShortName(floorEvent.Battle)} {min:0}" : $"{ShortName(floorEvent.Battle)} {min:0}〜{max:0}");
            }
            return parts.Count > 0 ? "(HP: " + string.Join("・", parts) + ")" : "(この種類のバトルなし)";
        }

        /* 描画: 下の段 */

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

        // 一覧の行を押したら、その階層を右の欄で直す
        private void HandleRowClick(Rect aRect, int aFloor)
        {
            var e = Event.current;
            if (e.type != EventType.MouseDown || e.button != 0 || !aRect.Contains(e.mousePosition)) return;
            mSelectedFloor = aFloor;
            mPaneScroll = Vector2.zero;
            GUI.FocusControl(null);
            e.Use();
            Repaint();
        }

        /* ヘルパー */

        private void HeaderCell(Rect aRect, string aText)
        {
            EditorGUI.DrawRect(aRect, HeaderColor);
            GridCell(aRect, aText);
        }

        private void GridCell(Rect aRect, string aText)
        {
            DrawGrid(aRect);
            if (!string.IsNullOrEmpty(aText)) GUI.Label(aRect, aText, mCenterLabel);
        }

        // 上に設定の値、下に小さく実測を出すセル
        private void DrawValueCell(Rect aRect, string aValue, string aSub)
        {
            DrawGrid(aRect);
            if (aSub == null)
            {
                GUI.Label(aRect, aValue, mCenterLabel);
                return;
            }
            GUI.Label(new Rect(aRect.x, aRect.y + aRect.height * 0.5f - 16f, aRect.width, 16f), aValue, mCenterLabel);
            GUI.Label(new Rect(aRect.x, aRect.y + aRect.height * 0.5f, aRect.width, 14f), aSub, mSmallLabel);
        }

        private static void DrawGrid(Rect aRect)
        {
            EditorGUI.DrawRect(new Rect(aRect.x, aRect.yMax - 1f, aRect.width, 1f), GridColor);
            EditorGUI.DrawRect(new Rect(aRect.xMax - 1f, aRect.y, 1f, aRect.height), GridColor);
        }

        private static Color GetTypeColor(PPMapNodeType aType) => aType switch
        {
            PPMapNodeType.Battle => BattleColor,
            PPMapNodeType.Elite => EliteColor,
            PPMapNodeType.Upgrade => UpgradeColor,
            PPMapNodeType.Recruit => RecruitColor,
            _ => OtherColor,
        };

        // 別のプロジェクトの設定と混ざらないよう、キーにプロジェクトの GUID を付ける
        private static string GetPrefKey(string aKey) => aKey + "." + PlayerSettings.productGUID;

        private static PPMapPlaySettings LoadPlaySettings()
        {
            string json = EditorPrefs.GetString(GetPrefKey(PlaySettingsPrefKey), string.Empty);
            if (string.IsNullOrEmpty(json)) json = EditorPrefs.GetString(GetPrefKey(LegacyPlaySettingsPrefKey), string.Empty);
            var settings = string.IsNullOrEmpty(json) ? new PPMapPlaySettings() : JsonUtility.FromJson<PPMapPlaySettings>(json);
            settings.Normalize();
            return settings;
        }

        private void SavePlaySettings() => EditorPrefs.SetString(GetPrefKey(PlaySettingsPrefKey), JsonUtility.ToJson(mPlaySettings));

        private static T LoadByGuid<T>(string aGuid) where T : Object
        {
            if (string.IsNullOrEmpty(aGuid)) return null;
            var asset = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(aGuid));
            return asset == null ? null : asset;
        }

        private static string GetGuid(Object aAsset) => aAsset == null ? string.Empty : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(aAsset));

        // 札に出すバトル定義の名前。共通の接頭辞「PBD_」は省く
        private static string ShortName(PPBattleDefinition aBattle)
        {
            if (aBattle == null) return "(未設定)";
            return aBattle.name.StartsWith("PBD_") ? aBattle.name.Substring(4) : aBattle.name;
        }

        private static string FormatPercent(float aRatio) => $"{Mathf.RoundToInt(aRatio * 100f)}%";

        // 倍率の範囲を「0.8〜1.2」の形で書く。最小と最大が同じなら 1 つだけ
        private static string FormatScale(PPBaseHpScaleRange aRange) => Mathf.Approximately(aRange.Min, aRange.Max) ? $"{aRange.Min:0.##}" : $"{aRange.Min:0.##}〜{aRange.Max:0.##}";

        private static string FormatStat(PPEncounterStat aStat) => $"平均 {aStat.Average:0.0}(最小 {aStat.Min:0} / 最大 {aStat.Max:0})";
    }
}
