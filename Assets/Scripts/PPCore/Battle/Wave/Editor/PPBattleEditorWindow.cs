/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPBattleEditorWindow.cs
 * @author hqrse
 * @date 2026/11/25
 * @brief バトル定義(拠点・道の長さ・ウェーブ)と全バトル共通の味方拠点を編集するウィンドウ。ウェーブは段階の一覧・出す敵の表・見るだけの流れの図で編集し、テストの帯から S_Battle を始める。Play 中は表示だけで、ウェーブの実行中の様子を重ねる
 * =====================================*/

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace PPCore
{
    // バトルエディタ。上の帯(目安と誤り)・バトル設定の帯・左の段階の一覧・中央の段階の中身・下の流れの図を並べ、Play 中はバトルの帯と履歴を足す
    // 表示は毎回バトル定義から描き直すため、Undo やウィンドウの外での変更にそのまま追従する
    public class PPBattleEditorWindow : EditorWindow
    {
        /* 定数 */

        private const string LastTargetKey = "PPCore.BattleEditor.LastTargetGuid";
        // 改名前のキー。新しいキーが空のときだけ読む
        private const string LegacyLastTargetKey = "PPCore.WaveEditor.LastTargetGuid";
        private const string StagesPath = "mWave.mStages";
        private const float ListWidth = 230f;
        private const float StageRowHeight = 40f;
        private const float FlowHeight = 130f;
        // Play 中は下の段に履歴も並べるため高くする
        private const float FlowHeightPlaying = 170f;
        private const float DefaultSeconds = 20f;
        private const float DefaultPercent = 50f;
        // 層の深さの条件の既定。マップの最初のバトルのマス
        private const int DefaultDepth = 1;
        private const int DefaultUnitCount = 10;
        // バトル設定の帯の、行の見出しの幅
        private const float SettingsLabelWidth = 76f;
        private static readonly Vector2 MinWindowSize = new(820f, 560f);

        /* static 変数 */

        // 開いているウィンドウ。開いているバトル定義の警告を止めるのに使う
        private static readonly HashSet<PPBattleEditorWindow> sOpenWindows = new();

        /* 状態 */

        // 編集の対象。ドメインを読み直しても保つ
        [SerializeField] private PPBattleDefinition mTarget;
        // 選んでいる段階の識別子。並べ替えや Undo で番号が変わっても同じ段階を選び続ける
        [SerializeField] private string mSelectedStageId;
        [SerializeField] private bool mShowsProblems = true;
        // Play 中、段階が始まるたびにその段階を選ぶか
        [SerializeField] private bool mFollowsStarted;
        // 右にテストの設定の欄を出すか
        [SerializeField] private bool mShowsTestPanel;
        // Play 中の戦っているバトルへのつなぎ。ドメインを読み直したら探し直す
        private readonly PPWaveRuntimeLink mRuntime = new();
        // 最後に見た「始まり」の履歴の段階と回。始まった段階を追うときに、新しい始まりを見分ける
        private string mLastStartedStageId;
        private int mLastStartedRun;
        private SerializedObject mSerializedObject;
        // 全バトル共通の設定(PPRuntimeSettings)。アセットが見つからなければ null
        private SerializedObject mSettingsObject;
        private ReorderableList mStageList;
        private readonly List<PPWaveProblem> mProblems = new();
        private readonly HashSet<string> mProblemStageIds = new();
        private Vector2 mListScroll;
        private Vector2 mCenterScroll;
        private Vector2 mProblemScroll;
        private Vector2 mHistoryScroll;
        private int mLastDirtyCount = -1;
        // 文字の欄を打っている間の変更を 1 回の Undo にまとめるための、打っている欄のコントロールの ID と Undo のグループ。打っていなければ -1
        private int mTypingControl = -1;
        private int mTypingUndoGroup = -1;

        /* プロパティ */

        public PPBattleDefinition Target => mTarget;
        // Play 中(と Play に入る途中)は編集できない
        public bool IsEditable => mTarget != null && !EditorApplication.isPlayingOrWillChangePlaymode;
        // 選んでいる段階の番号(0 から)。選んでいなければ -1
        public int SelectedIndex => mTarget != null ? mTarget.Wave.IndexOf(mSelectedStageId) : -1;
        public string SelectedStageId => mSelectedStageId;
        // Play 中に対象のバトル定義を戦っているときの、ウェーブの進行。それ以外は null
        public PPWaveLegacyRunner LiveRunner => mRuntime.IsShowing(mTarget) ? mRuntime.Runner : null;
        // 最後に点検したときの誤り
        public IReadOnlyList<PPWaveProblem> Problems => mProblems;

        /* static 関数 */

        [MenuItem("Window/Project-Pudding/バトルエディタ")]
        public static void ShowWindow() => GetOrCreate().Show();

        // バトル定義を対象にしてウィンドウを開く
        public static PPBattleEditorWindow Open(PPBattleDefinition aTarget)
        {
            var window = GetOrCreate();
            window.SetTarget(aTarget);
            window.Show();
            window.Focus();
            return window;
        }

        /* Unity イベント */

        private void OnEnable()
        {
            sOpenWindows.Add(this);
            PPBattleDefinition.IsWaveWarningSuppressed = IsOpenInWindow;
            Undo.undoRedoPerformed += HandleUndoRedo;
            EditorApplication.playModeStateChanged += HandlePlayModeChanged;
            if (mTarget == null) mTarget = LoadLastTarget();
        }

        private void OnDisable()
        {
            sOpenWindows.Remove(this);
            Undo.undoRedoPerformed -= HandleUndoRedo;
            EditorApplication.playModeStateChanged -= HandlePlayModeChanged;
            SaveLastTarget();
        }

        // ウィンドウの外(インスペクタなど)での変更を、変更の回数で見つけて描き直す。Play 中は実行中の様子を追うため毎回描き直す
        private void OnInspectorUpdate()
        {
            if (EditorApplication.isPlaying)
            {
                UpdateRuntime();
                Repaint();
                return;
            }
            var settings = mSettingsObject?.targetObject;
            int dirtyCount = (mTarget != null ? EditorUtility.GetDirtyCount(mTarget) : -1) * 31 + (settings != null ? EditorUtility.GetDirtyCount(settings) : -1);
            if (dirtyCount == mLastDirtyCount) return;
            mLastDirtyCount = dirtyCount;
            Repaint();
        }

        private void OnGUI()
        {
            DrawToolbar();
            if (mTarget == null)
            {
                EditorGUILayout.HelpBox("「対象」でバトル定義を選ぶか、バトル定義のインスペクタの「バトルエディタで開く」で開いてください", MessageType.Info);
                return;
            }
            if (!PrepareSerializedObject()) return;
            mSerializedObject.Update();
            if (PrepareSettingsObject()) mSettingsObject.Update();
            if (Event.current.type == EventType.Layout) RefreshProblems();

            DrawBattleSettings();
            PPBattleTestGUI.DrawBar(mTarget, mShowsTestPanel, () => RunAfterCommit(() => mShowsTestPanel = !mShowsTestPanel));

            if (EditorApplication.isPlaying) PPWaveRuntimeGUI.DrawBattleBar(this, mRuntime);
            else if (!IsEditable) EditorGUILayout.HelpBox("Play 中は編集できません(表示だけです)。Play を止めると編集できます", MessageType.Info);

            var stages = mSerializedObject.FindProperty(StagesPath);
            EnsureSelection(stages);
            using (new EditorGUILayout.HorizontalScope(GUILayout.ExpandHeight(true)))
            {
                DrawStageList(stages);
                DrawCenter(stages);
                if (mShowsTestPanel) DrawTestPanel();
            }
            DrawProblems();
            DrawFlow();

            ApplyEdits();
        }

        /* 操作 */

        // 編集の対象を切り替え、先頭の段階を選ぶ
        public void SetTarget(PPBattleDefinition aTarget)
        {
            if (mTarget == aTarget) return;
            mTarget = aTarget;
            mSelectedStageId = aTarget != null && aTarget.Wave.Stages.Count > 0 ? aTarget.Wave.Stages[0].Id : null;
            mSerializedObject = null;
            mStageList = null;
            SaveLastTarget();
            Repaint();
        }

        // 番号(0 から)の段階をすぐに選ぶ。画面の操作からは RequestSelectStage を使う
        public void SelectStage(int aIndex)
        {
            if (mTarget == null || aIndex < 0 || aIndex >= mTarget.Wave.Stages.Count) return;
            mSelectedStageId = mTarget.Wave.Stages[aIndex].Id;
            Repaint();
        }

        // 入力中の欄を閉じてから、次の更新で aAction を行う。画面の操作で選択や並びを変えるときに使う
        // 欄は描く位置(コントロールの ID)で入力中の文字と結び付くため、閉じずに選択や並びを変えると、入力中の文字が別の段階の欄に出る
        public void RunAfterCommit(Action aAction)
        {
            GUI.FocusControl(null);
            var target = mTarget;
            EditorApplication.delayCall += () =>
            {
                // 次の更新までにウィンドウが閉じられたか、対象が替わっていたら何もしない
                if (this == null || mTarget != target) return;
                aAction();
                Repaint();
            };
        }

        // Play 中の戦っているバトルを探してつなぐ。新しいバトルにつないだら対象をそのバトル定義へ切り替え、始まった段階を追う
        private void UpdateRuntime()
        {
            if (mRuntime.Refresh())
            {
                var battle = mRuntime.BattleRunner.Battle;
                if (battle != null && battle != mTarget) SetTarget(battle);
                // つなぐ前の始まりは追わない
                FindLatestStarted(mRuntime.Runner, out mLastStartedStageId, out mLastStartedRun);
            }
            var runner = LiveRunner;
            if (runner == null || !FindLatestStarted(runner, out string stageId, out int run)) return;
            if (stageId == mLastStartedStageId && run == mLastStartedRun) return;
            mLastStartedStageId = stageId;
            mLastStartedRun = run;
            // Play 中は欄を編集できず入力中の値が無いため、閉じるのを待たずに選ぶ
            if (mFollowsStarted && mTarget.Wave.IndexOf(stageId) >= 0) mSelectedStageId = stageId;
        }

        // 履歴の最新の「始まり」の段階と回。無ければ false
        private static bool FindLatestStarted(PPWaveLegacyRunner aRunner, out string aStageId, out int aRun)
        {
            var history = aRunner.History;
            for (int i = history.Count - 1; i >= 0; i--)
            {
                if (history[i].Kind != PPWaveHistoryKind.Started) continue;
                aStageId = history[i].NodeId;
                aRun = history[i].RunNumber;
                return true;
            }
            aStageId = null;
            aRun = 0;
            return false;
        }

        // 画面の操作で段階を選ぶ。入力中の欄を閉じてから選ぶ(選んでいる段階なら閉じるだけ)
        private void RequestSelectStage(string aStageId)
        {
            if (string.IsNullOrEmpty(aStageId)) return;
            RunAfterCommit(() =>
            {
                if (mTarget != null && mTarget.Wave.IndexOf(aStageId) >= 0) mSelectedStageId = aStageId;
            });
        }

        // 選んでいる段階の後ろに段階を足して選ぶ。選んでいる段階に行き先が無ければ、新しい段階への行き先も足す
        public bool AddStage()
        {
            if (!BeginEdit(out var stages)) return false;
            int selected = SelectedIndex;
            int index = selected >= 0 ? selected + 1 : stages.arraySize;
            string id = PPWaveStage.NewId();
            stages.InsertArrayElementAtIndex(index);
            var stage = stages.GetArrayElementAtIndex(index);
            stage.FindPropertyRelative("mId").stringValue = id;
            stage.FindPropertyRelative("mName").stringValue = $"段階 {stages.arraySize}";
            stage.FindPropertyRelative("mWaitsFromBattleStart").boolValue = stages.arraySize == 1;
            stage.FindPropertyRelative("mSpawns").ClearArray();
            stage.FindPropertyRelative("mNexts").ClearArray();
            var conditions = stage.FindPropertyRelative("mStartConditions");
            conditions.ClearArray();
            if (stages.arraySize > 1) InitializeCondition(AppendElement(conditions), PPWaveStartKind.Elapsed, null, PPWaveConditionJoin.Or);
            if (selected >= 0)
            {
                var nexts = stages.GetArrayElementAtIndex(selected).FindPropertyRelative("mNexts");
                if (nexts.arraySize == 0) InitializeNext(AppendElement(nexts), id);
            }
            mSelectedStageId = id;
            EndEdit("段階を追加");
            return true;
        }

        // 選んでいる段階を、名前に「のコピー」を付けて後ろへ複製して選ぶ
        public bool DuplicateStage()
        {
            int selected = SelectedIndex;
            if (selected < 0 || !BeginEdit(out var stages)) return false;
            stages.InsertArrayElementAtIndex(selected);
            var copy = stages.GetArrayElementAtIndex(selected + 1);
            string id = PPWaveStage.NewId();
            copy.FindPropertyRelative("mId").stringValue = id;
            var name = copy.FindPropertyRelative("mName");
            name.stringValue = $"{name.stringValue} のコピー";
            mSelectedStageId = id;
            EndEdit("段階を複製");
            return true;
        }

        // 選んでいる段階を消す。その段階への行き先と、その段階の全滅を見る条件も一緒に消す
        // 「全滅」の行は対象が無いと決して成り立たないため組ごと、「まだ全滅していない」の行は常に成り立つため行だけ消す
        public bool DeleteStage()
        {
            int selected = SelectedIndex;
            if (selected < 0 || !BeginEdit(out var stages)) return false;
            string id = mSelectedStageId;
            stages.DeleteArrayElementAtIndex(selected);
            for (int i = 0; i < stages.arraySize; i++)
            {
                var stage = stages.GetArrayElementAtIndex(i);
                RemoveWhere(stage.FindPropertyRelative("mNexts"), aNext => aNext.FindPropertyRelative("mTargetId").stringValue == id);
                var conditions = stage.FindPropertyRelative("mStartConditions");
                for (int c = conditions.arraySize - 1; c >= 0; c--)
                {
                    var condition = conditions.GetArrayElementAtIndex(c);
                    if (condition.FindPropertyRelative("mKind").enumValueIndex != (int)PPWaveStartKind.StageWiped || condition.FindPropertyRelative("mStageId").stringValue != id) continue;
                    // 組ごと消したら、その組の先頭の前から調べ続ける
                    if (condition.FindPropertyRelative("mIsNegated").boolValue) RemoveConditionRow(conditions, c);
                    else c = RemoveConditionGroupAt(conditions, c);
                }
            }
            int next = Mathf.Min(selected, stages.arraySize - 1);
            mSelectedStageId = next >= 0 ? stages.GetArrayElementAtIndex(next).FindPropertyRelative("mId").stringValue : null;
            EndEdit("段階を削除");
            return true;
        }

        // 段階の並びを変える(一覧のドラッグと同じ)
        public bool MoveStage(int aFrom, int aTo)
        {
            if (!BeginEdit(out var stages) || aFrom < 0 || aFrom >= stages.arraySize || aTo < 0 || aTo >= stages.arraySize) return false;
            stages.MoveArrayElement(aFrom, aTo);
            EndEdit("段階を並べ替え");
            return true;
        }

        // 選んでいる段階の出す敵に行を足す。行があれば最後の行を写す
        public bool AddSpawnRow()
        {
            if (!BeginEditSelected(out var stage)) return false;
            var spawns = stage.FindPropertyRelative("mSpawns");
            var row = AppendElement(spawns);
            if (spawns.arraySize == 1)
            {
                row.FindPropertyRelative("mUnit").objectReferenceValue = null;
                row.FindPropertyRelative("mCount").intValue = 5;
                row.FindPropertyRelative("mInterval").floatValue = 3f;
                row.FindPropertyRelative("mFirstDelay").floatValue = 0f;
            }
            EndEdit("敵を足す");
            return true;
        }

        public bool RemoveSpawnRow(int aRow) => RemoveSelectedElement("mSpawns", aRow, "敵を消す");

        // 選んでいる段階に始まる条件を足す。aGroupIndex の組があればその組の最後に「かつ」で、無ければ(-1 など)新しい組として最後に足す
        // 全滅の対象は 1 つ前の段階にする
        public bool AddCondition(PPWaveStartKind aKind, int aGroupIndex = -1)
        {
            int selected = SelectedIndex;
            if (!BeginEditSelected(out var stage)) return false;
            var rows = mTarget.Wave.Stages[selected].StartConditions;
            int groupStart = aGroupIndex >= 0 ? PPWaveConditionGroups.GetGroupStart(rows, aGroupIndex) : -1;
            var conditions = stage.FindPropertyRelative("mStartConditions");
            int index = groupStart >= 0 ? PPWaveConditionGroups.GetGroupEnd(rows, groupStart) : conditions.arraySize;
            conditions.InsertArrayElementAtIndex(index);
            string previousId = selected > 0 ? mTarget.Wave.Stages[selected - 1].Id : null;
            InitializeCondition(conditions.GetArrayElementAtIndex(index), aKind, previousId, groupStart >= 0 ? PPWaveConditionJoin.And : PPWaveConditionJoin.Or);
            EndEdit("条件を足す");
            return true;
        }

        // 選んでいる段階の条件の行を消す。組の先頭を消したら、同じ組の次の行を組の先頭にする
        public bool RemoveCondition(int aIndex)
        {
            if (!BeginEditSelected(out var stage)) return false;
            var conditions = stage.FindPropertyRelative("mStartConditions");
            if (aIndex < 0 || aIndex >= conditions.arraySize) return false;
            RemoveConditionRow(conditions, aIndex);
            EndEdit("条件を消す");
            return true;
        }

        // 選んでいる段階の条件の組(番号は 0 から)の行をまとめて消す
        public bool RemoveConditionGroup(int aGroupIndex)
        {
            int selected = SelectedIndex;
            if (!BeginEditSelected(out var stage)) return false;
            var rows = mTarget.Wave.Stages[selected].StartConditions;
            int start = PPWaveConditionGroups.GetGroupStart(rows, aGroupIndex);
            if (start < 0) return false;
            RemoveConditionGroupAt(stage.FindPropertyRelative("mStartConditions"), start);
            EndEdit("条件の組を消す");
            return true;
        }

        // 選んでいる段階に行き先を足す。行き先は 1 つ後の段階(最後なら自分)にする
        public bool AddNext()
        {
            int selected = SelectedIndex;
            if (!BeginEditSelected(out var stage)) return false;
            var wave = mTarget.Wave;
            string targetId = wave.Stages[Mathf.Min(selected + 1, wave.Stages.Count - 1)].Id;
            InitializeNext(AppendElement(stage.FindPropertyRelative("mNexts")), targetId);
            EndEdit("行き先を足す");
            return true;
        }

        public bool RemoveNext(int aIndex) => RemoveSelectedElement("mNexts", aIndex, "行き先を消す");

        private bool RemoveSelectedElement(string aListName, int aIndex, string aUndoName)
        {
            if (!BeginEditSelected(out var stage)) return false;
            var list = stage.FindPropertyRelative(aListName);
            if (aIndex < 0 || aIndex >= list.arraySize) return false;
            list.DeleteArrayElementAtIndex(aIndex);
            EndEdit(aUndoName);
            return true;
        }

        // 編集を始める。前の入力を確定させてから最新の値を読み、この操作を Undo 1 回にまとめる
        private bool BeginEdit(out SerializedProperty aStages)
        {
            aStages = null;
            if (!IsEditable || !PrepareSerializedObject()) return false;
            mSerializedObject.ApplyModifiedProperties();
            mSerializedObject.Update();
            Undo.IncrementCurrentGroup();
            aStages = mSerializedObject.FindProperty(StagesPath);
            return true;
        }

        private bool BeginEditSelected(out SerializedProperty aStage)
        {
            aStage = null;
            int selected = SelectedIndex;
            if (selected < 0 || !BeginEdit(out var stages) || selected >= stages.arraySize) return false;
            aStage = stages.GetArrayElementAtIndex(selected);
            return true;
        }

        private void EndEdit(string aUndoName)
        {
            mSerializedObject.ApplyModifiedProperties();
            Undo.SetCurrentGroupName(aUndoName);
            Repaint();
        }

        // 欄の変更を書き込む。文字の欄を打っている間の変更は、打ち始めからまとめて 1 回の Undo にする
        private void ApplyEdits()
        {
            bool isTyping = EditorGUIUtility.editingTextField;
            int control = GUIUtility.keyboardControl;
            if (!isTyping || control != mTypingControl)
            {
                mTypingControl = -1;
                mTypingUndoGroup = -1;
            }
            if (!mSerializedObject.hasModifiedProperties && (mSettingsObject == null || !mSettingsObject.hasModifiedProperties)) return;
            if (!isTyping)
            {
                ApplyAll();
                return;
            }
            if (mTypingUndoGroup < 0)
            {
                Undo.IncrementCurrentGroup();
                mTypingControl = control;
                mTypingUndoGroup = Undo.GetCurrentGroup();
                ApplyAll();
                Undo.SetCurrentGroupName("値を打つ");
                return;
            }
            ApplyAll();
            Undo.CollapseUndoOperations(mTypingUndoGroup);
        }

        // バトル定義と全バトル共通の設定の変更を書き込む
        private void ApplyAll()
        {
            mSerializedObject.ApplyModifiedProperties();
            mSettingsObject?.ApplyModifiedProperties();
        }

        /* 描画 */

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("対象", GUILayout.Width(30f));
                var target = (PPBattleDefinition)EditorGUILayout.ObjectField(mTarget, typeof(PPBattleDefinition), false, GUILayout.Width(260f));
                if (target != mTarget) SetTarget(target);
                // Play していないときも描いて、帯のコントロールの数を変えない
                using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
                {
                    mFollowsStarted = GUILayout.Toggle(mFollowsStarted, new GUIContent("始まった段階を追う", "Play 中、段階が始まるたびにその段階を選びます"), GUILayout.Width(130f));
                }
                GUILayout.FlexibleSpace();
                if (mTarget == null) return;

                var wave = mTarget.Wave;
                DrawPill($"敵 {wave.CountFiniteEnemies()} 体", "各段階を 1 回ずつ出したときの敵の数(数が無限の行は数えない)", PPWaveEditorStyles.TextColor);
                DrawPill($"所要 約 {Mathf.RoundToInt(wave.EstimateLength())} 秒", "時間の条件だけでできた組で進んだとして、各段階を最初に 1 度出し終えるまでの秒数(ほかの条件の組でしか始まらない段階は数えない)", PPWaveEditorStyles.TextColor);
                DrawPill(wave.HasInfinite() ? "無限 あり" : "無限 なし", "数が 0(無限)の敵を出す段階があるか", PPWaveEditorStyles.TextColor);
                DrawPill(PPBattleDefinitionEditor.DescribeDifficultyRange(mTarget), PPBattleDefinitionEditor.DescribeDifficultyTable(mTarget), PPWaveEditorStyles.TextColor);
                bool hasProblem = mProblems.Count > 0;
                if (DrawPill(hasProblem ? $"! 誤り {mProblems.Count}" : "✓ 誤り 0", "押すと誤りの一覧を出し入れします", hasProblem ? PPWaveEditorStyles.ErrorColor : PPWaveEditorStyles.OkColor)) RunAfterCommit(() => mShowsProblems = !mShowsProblems);
            }
        }

        // ツールバーの下に常に出す帯。1 行目はこのバトル定義の敵拠点と道の長さ、2 行目は全バトル共通の味方拠点(PPRuntimeSettings)。Play 中は表示だけ
        // 欄の数を状態で変えない(設定のアセットが見つからないときだけ、2 行目を説明の文にする)
        private void DrawBattleSettings()
        {
            using (new EditorGUI.DisabledScope(!IsEditable))
            using (new EditorGUILayout.VerticalScope(PPWaveEditorStyles.SettingsBar))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent("このバトル", "このバトル定義だけの値です"), PPWaveEditorStyles.SettingsHead, GUILayout.Width(SettingsLabelWidth));
                    DrawBaseFields(mSerializedObject.FindProperty("mEnemyBase"), "敵拠点");
                    GUILayout.Space(12f);
                    GUILayout.Label(new GUIContent("道の長さ", "味方拠点から敵拠点までの距離"), GUILayout.ExpandWidth(false));
                    PPWaveStageEditorGUI.DrawFloatField(mSerializedObject.FindProperty("mFieldLength"), PPBattleDefinition.MinFieldLength, 52f);
                    GUILayout.FlexibleSpace();
                }
                using (var row = new EditorGUILayout.HorizontalScope())
                {
                    if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(row.rect, PPWaveEditorStyles.SharedSettingsColor);
                    GUILayout.Label(new GUIContent("全バトル共通", "すべてのバトルの味方拠点に使う値です(PPRuntimeSettings)"), PPWaveEditorStyles.SettingsHead, GUILayout.Width(SettingsLabelWidth));
                    if (mSettingsObject != null)
                    {
                        DrawBaseFields(mSettingsObject.FindProperty("mAllyBase"), "味方拠点");
                        GUILayout.Label("(PPRuntimeSettings)", PPWaveEditorStyles.SubLabel, GUILayout.ExpandWidth(false));
                    }
                    else
                    {
                        GUILayout.Label($"PPRuntimeSettings が {PPRuntimeSettings.AssetPath} に見つからないため、味方拠点を編集できません", PPWaveEditorStyles.SubLabel);
                    }
                    GUILayout.FlexibleSpace();
                }
            }
        }

        // 拠点 1 つ分の HP の欄
        private static void DrawBaseFields(SerializedProperty aBase, string aName)
        {
            GUILayout.Label($"{aName} HP", GUILayout.ExpandWidth(false));
            PPWaveStageEditorGUI.DrawFloatField(aBase.FindPropertyRelative("mMaxHp"), 1f, 64f);
        }

        // 帯の札を 1 つ描く。押されたら true
        private static bool DrawPill(string aText, string aTooltip, Color aColor)
        {
            var content = new GUIContent(aText, aTooltip);
            var style = PPWaveEditorStyles.Pill;
            style.normal.textColor = aColor;
            style.hover.textColor = aColor;
            return GUILayout.Button(content, style, GUILayout.Width(style.CalcSize(content).x + 4f));
        }

        // 誤りの一覧。中央の欄より後に描き、出し入れや件数の変化で中央の欄のコントロールの ID がずれて、入力中の値が別の欄に入らないようにする
        private void DrawProblems()
        {
            if (!mShowsProblems || mProblems.Count == 0) return;
            mProblemScroll = EditorGUILayout.BeginScrollView(mProblemScroll, GUILayout.MaxHeight(80f));
            foreach (var problem in mProblems)
            {
                if (GUILayout.Button(problem.Message, PPWaveEditorStyles.ProblemRow)) RequestSelectStage(problem.StageId);
            }
            EditorGUILayout.EndScrollView();
        }

        // 左の段階の一覧。ドラッグで並べ替え、下に追加・複製・削除
        private void DrawStageList(SerializedProperty aStages)
        {
            using (new EditorGUILayout.VerticalScope(PPWaveEditorStyles.ListPane, GUILayout.Width(ListWidth), GUILayout.ExpandHeight(true)))
            {
                if (mStageList == null || mStageList.serializedProperty.propertyPath != aStages.propertyPath) mStageList = CreateStageList(aStages);
                mStageList.serializedProperty = aStages;
                mStageList.draggable = IsEditable;
                mStageList.index = SelectedIndex;
                mListScroll = EditorGUILayout.BeginScrollView(mListScroll);
                mStageList.DoLayoutList();
                EditorGUILayout.EndScrollView();

                using (new EditorGUI.DisabledScope(!IsEditable))
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("+ 追加")) RunAfterCommit(() => AddStage());
                    using (new EditorGUI.DisabledScope(SelectedIndex < 0))
                    {
                        if (GUILayout.Button("複製")) RunAfterCommit(() => DuplicateStage());
                        if (GUILayout.Button("削除")) RunAfterCommit(() => DeleteStage());
                    }
                }
                GUILayout.Label("ドラッグで並べ替え", EditorStyles.miniLabel);
                if (LiveRunner != null) PPWaveRuntimeGUI.DrawLegend();
            }
        }

        private ReorderableList CreateStageList(SerializedProperty aStages)
        {
            var list = new ReorderableList(mSerializedObject, aStages, true, false, false, false)
            {
                elementHeight = StageRowHeight,
                headerHeight = 0f,
                footerHeight = 0f,
                showDefaultBackground = false,
            };
            list.drawElementBackgroundCallback = (aRect, aIndex, aIsActive, aIsFocused) =>
            {
                if (Event.current.type != EventType.Repaint) return;
                var color = aIndex == SelectedIndex ? PPWaveEditorStyles.SelectedColor : PPWaveEditorStyles.ListRowColor;
                EditorGUI.DrawRect(aRect, color);
                EditorGUI.DrawRect(new Rect(aRect.x, aRect.yMax - 1f, aRect.width, 1f), PPWaveEditorStyles.BorderColor);
            };
            list.drawElementCallback = (aRect, aIndex, aIsActive, aIsFocused) => DrawStageRow(aRect, aIndex);
            // 一覧が持つ番号は次の描画で選択に合わせて戻すため、ここでは選択の予約だけをする
            list.onSelectCallback = aList =>
            {
                if (aList.index >= 0 && aList.index < mTarget.Wave.Stages.Count) RequestSelectStage(mTarget.Wave.Stages[aList.index].Id);
            };
            return list;
        }

        private void DrawStageRow(Rect aRect, int aIndex)
        {
            var wave = mTarget.Wave;
            if (aIndex >= wave.Stages.Count) return;
            var stage = wave.Stages[aIndex];
            var titleRect = new Rect(aRect.x + 2f, aRect.y + 3f, aRect.width - 20f, 18f);
            GUI.Label(titleRect, $"{aIndex + 1}   {wave.GetStageName(stage.Id)}", PPWaveEditorStyles.StageTitle);
            GUI.Label(new Rect(aRect.x + 2f, aRect.y + 20f, aRect.width - 4f, 16f), new GUIContent(wave.DescribeStart(stage), wave.DescribeStart(stage)), PPWaveEditorStyles.StageSummary);
            if (mProblemStageIds.Contains(stage.Id)) GUI.Label(new Rect(aRect.xMax - 16f, aRect.y + 3f, 16f, 18f), new GUIContent("!", "この段階に誤りがあります"), PPWaveEditorStyles.ErrorMark);
            var runner = LiveRunner;
            if (runner != null) PPWaveRuntimeGUI.DrawStageRowOverlay(aRect, runner, stage);
        }

        // 中央の欄。選んでいる段階の名前・目安・出す敵の表・始まる条件・行き先
        private void DrawCenter(SerializedProperty aStages)
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)))
            {
                mCenterScroll = EditorGUILayout.BeginScrollView(mCenterScroll);
                int selected = SelectedIndex;
                if (selected < 0 || selected >= aStages.arraySize)
                {
                    EditorGUILayout.HelpBox(aStages.arraySize == 0 ? "段階がありません。左の「+ 追加」で段階を足してください" : "左の一覧で段階を選んでください", MessageType.Info);
                }
                else
                {
                    using (new EditorGUI.DisabledScope(!IsEditable))
                    {
                        PPWaveStageEditorGUI.Draw(this, mTarget.Wave, selected, aStages.GetArrayElementAtIndex(selected));
                    }
                }
                EditorGUILayout.EndScrollView();
            }
        }

        // 右のテストの設定の欄(味方・シーン・道の目盛り)
        private void DrawTestPanel()
        {
            using (new EditorGUILayout.VerticalScope(PPWaveEditorStyles.ListPane, GUILayout.Width(PPBattleTestGUI.PanelWidth), GUILayout.ExpandHeight(true)))
            {
                PPBattleTestGUI.DrawPanel(RunAfterCommit);
            }
        }

        // 下の段。Play 中は流れの図を段階の状態の色で塗り、右に履歴を並べる
        private void DrawFlow()
        {
            var runner = LiveRunner;
            var wave = mTarget.Wave;
            var rect = GUILayoutUtility.GetRect(0f, runner != null ? FlowHeightPlaying : FlowHeight, GUILayout.ExpandWidth(true));
            if (runner == null)
            {
                int clicked = PPWaveFlowDiagram.Draw(rect, wave, SelectedIndex);
                if (clicked >= 0) RequestSelectStage(wave.Stages[clicked].Id);
                return;
            }

            var states = new PPWaveStageRunState[wave.Stages.Count];
            var captions = new string[wave.Stages.Count];
            for (int i = 0; i < states.Length; i++)
            {
                states[i] = PPWaveRuntimeGUI.GetRunState(runner, wave.Stages[i].Id);
                captions[i] = PPWaveRuntimeGUI.GetShortStatus(runner, wave.Stages[i]);
            }
            float historyWidth = Mathf.Min(PPWaveRuntimeGUI.HistoryWidth, rect.width * 0.5f);
            var flowRect = new Rect(rect.x, rect.y, rect.width - historyWidth, rect.height);
            int clickedRuntime = PPWaveFlowDiagram.Draw(flowRect, wave, SelectedIndex, states, captions);
            if (clickedRuntime >= 0) RequestSelectStage(wave.Stages[clickedRuntime].Id);
            string historyStageId = PPWaveRuntimeGUI.DrawHistory(new Rect(flowRect.xMax, rect.y, historyWidth, rect.height), runner, wave, ref mHistoryScroll);
            if (historyStageId != null) RequestSelectStage(historyStageId);
        }

        /* イベントハンドラ */

        private void HandleUndoRedo()
        {
            mSerializedObject?.Update();
            mSettingsObject?.Update();
            Repaint();
        }

        // Play を止めたら、戦っていたバトルへのつなぎを外す(止めてもドメインは読み直さないため)
        private void HandlePlayModeChanged(PlayModeStateChange aState)
        {
            if (aState == PlayModeStateChange.ExitingPlayMode || aState == PlayModeStateChange.EnteredEditMode) mRuntime.Clear();
            Repaint();
        }

        /* ヘルパー */

        private static PPBattleEditorWindow GetOrCreate()
        {
            var window = GetWindow<PPBattleEditorWindow>();
            window.titleContent = new GUIContent("バトル");
            window.minSize = MinWindowSize;
            return window;
        }

        // バトルエディタで開いているバトル定義か
        private static bool IsOpenInWindow(PPBattleDefinition aDefinition)
        {
            foreach (var window in sOpenWindows)
            {
                if (window != null && window.mTarget == aDefinition) return true;
            }
            return false;
        }

        private bool PrepareSerializedObject()
        {
            if (mTarget == null) return false;
            if (mSerializedObject == null || mSerializedObject.targetObject != mTarget)
            {
                mSerializedObject = new SerializedObject(mTarget);
                mStageList = null;
            }
            return true;
        }

        // 全バトル共通の設定のアセットを開く。見つからなければ false
        private bool PrepareSettingsObject()
        {
            if (mSettingsObject != null && mSettingsObject.targetObject != null) return true;
            var settings = AssetDatabase.LoadAssetAtPath<PPRuntimeSettings>(PPRuntimeSettings.AssetPath);
            mSettingsObject = settings != null ? new SerializedObject(settings) : null;
            return mSettingsObject != null;
        }

        private void RefreshProblems()
        {
            mProblems.Clear();
            mProblemStageIds.Clear();
            mTarget.Wave.Validate(mProblems);
            foreach (var problem in mProblems)
            {
                if (problem.StageId != null) mProblemStageIds.Add(problem.StageId);
            }
        }

        // 選んでいる段階が無くなっていたら、近い段階を選び直す
        private void EnsureSelection(SerializedProperty aStages)
        {
            if (SelectedIndex >= 0 || aStages.arraySize == 0 || mTarget.Wave.Stages.Count == 0) return;
            mSelectedStageId = mTarget.Wave.Stages[0].Id;
        }

        private static SerializedProperty AppendElement(SerializedProperty aList)
        {
            aList.InsertArrayElementAtIndex(aList.arraySize);
            return aList.GetArrayElementAtIndex(aList.arraySize - 1);
        }

        private static void RemoveWhere(SerializedProperty aList, System.Func<SerializedProperty, bool> aPredicate)
        {
            for (int i = aList.arraySize - 1; i >= 0; i--)
            {
                if (aPredicate(aList.GetArrayElementAtIndex(i))) aList.DeleteArrayElementAtIndex(i);
            }
        }

        // 条件の行を消す。消す行が組の先頭で、次の行が同じ組なら、次の行のつなぎを「または」にして組の先頭にする
        private static void RemoveConditionRow(SerializedProperty aConditions, int aIndex)
        {
            bool isHead = aIndex == 0 || aConditions.GetArrayElementAtIndex(aIndex).FindPropertyRelative("mJoin").enumValueIndex == (int)PPWaveConditionJoin.Or;
            if (isHead && aIndex + 1 < aConditions.arraySize) aConditions.GetArrayElementAtIndex(aIndex + 1).FindPropertyRelative("mJoin").enumValueIndex = (int)PPWaveConditionJoin.Or;
            aConditions.DeleteArrayElementAtIndex(aIndex);
        }

        // 行 aIndex を含む組の行をまとめて消し、組の先頭の番号を返す。次の組の先頭はもともと「または」のため直さなくてよい
        private static int RemoveConditionGroupAt(SerializedProperty aConditions, int aIndex)
        {
            int start = aIndex;
            while (start > 0 && IsJoinedWithAnd(aConditions, start)) start--;
            int end = aIndex + 1;
            while (end < aConditions.arraySize && IsJoinedWithAnd(aConditions, end)) end++;
            for (int i = end - 1; i >= start; i--) aConditions.DeleteArrayElementAtIndex(i);
            return start;
        }

        private static bool IsJoinedWithAnd(SerializedProperty aConditions, int aIndex)
            => aConditions.GetArrayElementAtIndex(aIndex).FindPropertyRelative("mJoin").enumValueIndex == (int)PPWaveConditionJoin.And;

        private static void InitializeCondition(SerializedProperty aCondition, PPWaveStartKind aKind, string aStageId, PPWaveConditionJoin aJoin)
        {
            aCondition.FindPropertyRelative("mJoin").enumValueIndex = (int)aJoin;
            aCondition.FindPropertyRelative("mIsNegated").boolValue = false;
            aCondition.FindPropertyRelative("mUnitScope").enumValueIndex = (int)PPWaveUnitScope.Enemy;
            aCondition.FindPropertyRelative("mUnitCount").intValue = DefaultUnitCount;
            aCondition.FindPropertyRelative("mCountOrigin").enumValueIndex = (int)PPWaveCountOrigin.BattleStart;
            aCondition.FindPropertyRelative("mKind").enumValueIndex = (int)aKind;
            aCondition.FindPropertyRelative("mSeconds").floatValue = DefaultSeconds;
            aCondition.FindPropertyRelative("mStageId").stringValue = aStageId ?? string.Empty;
            aCondition.FindPropertyRelative("mSide").enumValueIndex = (int)BattleSide.Enemy;
            aCondition.FindPropertyRelative("mPercent").floatValue = DefaultPercent;
            aCondition.FindPropertyRelative("mDepthCompare").enumValueIndex = (int)PPWaveDepthCompare.AtLeast;
            aCondition.FindPropertyRelative("mDepth").intValue = DefaultDepth;
            aCondition.FindPropertyRelative("mIsOnce").boolValue = false;
        }

        private static void InitializeNext(SerializedProperty aNext, string aTargetId)
        {
            aNext.FindPropertyRelative("mTargetId").stringValue = aTargetId;
            aNext.FindPropertyRelative("mTiming").enumValueIndex = (int)PPWaveNextTiming.Started;
            aNext.FindPropertyRelative("mCondition").enumValueIndex = (int)PPWaveNextCondition.None;
            aNext.FindPropertyRelative("mSide").enumValueIndex = (int)BattleSide.Enemy;
            aNext.FindPropertyRelative("mPercent").floatValue = DefaultPercent;
        }

        private void SaveLastTarget()
        {
            string path = mTarget != null ? AssetDatabase.GetAssetPath(mTarget) : string.Empty;
            EditorPrefs.SetString(LastTargetKey, string.IsNullOrEmpty(path) ? string.Empty : AssetDatabase.AssetPathToGUID(path));
        }

        // 最後に開いていたバトル定義。記録が無いか、消されていれば null
        private static PPBattleDefinition LoadLastTarget()
        {
            string guid = EditorPrefs.GetString(LastTargetKey, string.Empty);
            if (string.IsNullOrEmpty(guid)) guid = EditorPrefs.GetString(LegacyLastTargetKey, string.Empty);
            if (string.IsNullOrEmpty(guid)) return null;
            string path = AssetDatabase.GUIDToAssetPath(guid);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<PPBattleDefinition>(path);
        }
    }
}
