/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPBattleEditorWindow.cs
 * @author hqrse
 * @date 2026/11/25
 * @brief バトル定義(拠点・道の長さ・ウェーブ)と全バトル共通の味方拠点を編集するウィンドウ。ウェーブはノード図(開始・分岐・待機・スポーンと線)と右の欄で編集し、テストの帯から S_Battle を始める。テストの深さ・エリートで使わない流れは薄く出す。Play 中は表示だけで、ウェーブの実行中の様子を重ねる
 * =====================================*/

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace PPCore
{
    // バトルエディタ。上の帯(目安と誤り・バトル設定・テスト)・中央のノード図・右の欄(選んだノードの中身/テストの設定)・下の誤りの一覧を並べ、Play 中はバトルの帯と履歴を足す
    // 帯と欄は毎回バトル定義から描き直し、ノード図はバトル定義の変更(Undo やウィンドウの外での変更)を見つけたら合わせ直す
    public class PPBattleEditorWindow : EditorWindow
    {
        /* 内部型 */

        // 右の欄に出すもの
        private enum RightTab
        {
            Node,
            Test,
        }

        /* 定数 */

        private const string LastTargetKey = "PPCore.BattleEditor.LastTargetGuid";
        // 改名前のキー。新しいキーが空のときだけ読む
        private const string LegacyLastTargetKey = "PPCore.WaveEditor.LastTargetGuid";
        private const float RightPanelWidth = 420f;
        private const float ProblemListHeight = 80f;
        // Play 中は下の段に履歴も並べるため高くする
        private const float BottomHeightPlaying = 150f;
        // バトル設定の帯の、行の見出しの幅
        private const float SettingsLabelWidth = 76f;
        private static readonly Vector2 MinWindowSize = new(900f, 560f);
        private static readonly string[] RightTabNames = { "ノード", "テストの設定" };

        /* static 変数 */

        // 開いているウィンドウ。開いているバトル定義の警告を止めるのに使う
        private static readonly HashSet<PPBattleEditorWindow> sOpenWindows = new();

        /* 状態 */

        // 編集の対象。ドメインを読み直しても保つ
        [SerializeField] private PPBattleDefinition mTarget;
        // 右の欄に出しているノードの識別子。ノード図で選び直すまで、選びを外しても出し続ける
        [SerializeField] private string mSelectedNodeId;
        [SerializeField] private bool mShowsProblems = true;
        [SerializeField] private RightTab mRightTab;
        // Play 中、スポーンが出し始めるたびにそのスポーンを選ぶか
        [SerializeField] private bool mFollowsStarted;
        // Play 中の戦っているバトルへのつなぎ。ドメインを読み直したら探し直す
        private readonly PPWaveRuntimeLink mRuntime = new();
        // 最後に見た「出し始め」の履歴のスポーンと回。出し始めたスポーンを追うときに、新しい出し始めを見分ける
        private string mLastStartedNodeId;
        private int mLastStartedRun;
        // 最後に薄さを決めたときの深さとエリート戦。テストの設定が変わったら決め直す
        private int mDimmedDepth = -1;
        private bool mDimmedIsElite;
        // Play 中の様子をノード図に重ねているか
        private bool mIsShowingRuntime;
        private SerializedObject mSerializedObject;
        // 全バトル共通の設定(PPRuntimeSettings)。アセットが見つからなければ null
        private SerializedObject mSettingsObject;
        private PPWaveGraphView mGraphView;
        private VisualElement mGraphHost;
        private IMGUIContainer mTopView;
        private IMGUIContainer mPanelView;
        private IMGUIContainer mProblemView;
        private readonly List<PPWaveProblem> mProblems = new();
        private Vector2 mPanelScroll;
        private Vector2 mProblemScroll;
        private Vector2 mHistoryScroll;
        private int mLastDirtyCount = -1;
        // ノード図を合わせ直す予約があるか
        private bool mIsSyncScheduled;
        // 文字の欄を打っている間の変更を 1 回の Undo にまとめるための、打っている欄のコントロールの ID と Undo のグループ。打っていなければ -1
        private int mTypingControl = -1;
        private int mTypingUndoGroup = -1;

        /* プロパティ */

        public PPBattleDefinition Target => mTarget;
        // Play 中(と Play に入る途中)は編集できない
        public bool IsEditable => mTarget != null && !EditorApplication.isPlayingOrWillChangePlaymode;
        // ノードを編集できるか。段階の形のまま(変換前)のウェーブは、ノードを書くと段階が使われなくなるため編集させない
        public bool IsGraphEditable => IsEditable && mTarget.Wave.UsesGraph;
        public string SelectedNodeId => mSelectedNodeId;
        public PPWaveGraphView GraphView => mGraphView;
        // Play 中に対象のバトル定義を戦っているときの、ウェーブの進行。それ以外は null
        public PPWaveRunner LiveRunner => mRuntime.IsShowing(mTarget) ? mRuntime.Runner : null;
        // 目安と薄さに使う深さとエリート戦。Play 中に対象を戦っていればその値、それ以外はテストの設定
        public PPWaveBattleTraits CurrentTraits => LiveRunner?.Traits ?? PPBattleTestGUI.Traits;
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

        // 上の帯・中央のノード図と右の欄・下の誤りの一覧を組む
        private void CreateGUI()
        {
            var root = rootVisualElement;
            root.style.flexDirection = FlexDirection.Column;
            mTopView = new IMGUIContainer(DrawTop) { style = { flexShrink = 0 } };
            root.Add(mTopView);

            var split = new TwoPaneSplitView(1, RightPanelWidth, TwoPaneSplitViewOrientation.Horizontal) { style = { flexGrow = 1 } };
            mGraphHost = new VisualElement { style = { flexGrow = 1 } };
            split.Add(mGraphHost);
            mPanelView = new IMGUIContainer(DrawPanel) { style = { flexGrow = 1 } };
            split.Add(mPanelView);
            root.Add(split);

            mProblemView = new IMGUIContainer(DrawProblems) { style = { flexShrink = 0 } };
            root.Add(mProblemView);
            RebuildGraphView();
        }

        // ウィンドウの外(インスペクタなど)での変更を、変更の回数で見つけて描き直す。Play 中は実行中の様子を追うため毎回描き直す
        private void OnInspectorUpdate()
        {
            if (mGraphView != null && mGraphView.IsEditable != IsGraphEditable) mGraphView.SetEditable(IsGraphEditable);
            if (EditorApplication.isPlaying)
            {
                UpdateRuntime();
                UpdateGraphRuntime();
                RepaintAll();
                return;
            }
            if (mIsShowingRuntime) UpdateGraphRuntime();
            var traits = CurrentTraits;
            if (traits.Depth != mDimmedDepth || traits.IsElite != mDimmedIsElite) UpdateDimming();
            var settings = mSettingsObject?.targetObject;
            int dirtyCount = (mTarget != null ? EditorUtility.GetDirtyCount(mTarget) : -1) * 31 + (settings != null ? EditorUtility.GetDirtyCount(settings) : -1);
            if (dirtyCount == mLastDirtyCount) return;
            mLastDirtyCount = dirtyCount;
            SyncGraph();
            RepaintAll();
        }

        /* 操作 */

        // 編集の対象を切り替え、ノード図を組み直す
        public void SetTarget(PPBattleDefinition aTarget)
        {
            if (mTarget == aTarget) return;
            mTarget = aTarget;
            mSelectedNodeId = null;
            mSerializedObject = null;
            SaveLastTarget();
            RebuildGraphView();
            RepaintAll();
        }

        // 入力中の欄を閉じてから、次の更新で aAction を行う。画面の操作で選択や並びを変えるときに使う
        // 欄は描く位置(コントロールの ID)で入力中の文字と結び付くため、閉じずに選択や並びを変えると、入力中の文字が別のノードの欄に出る
        public void RunAfterCommit(Action aAction)
        {
            GUIUtility.keyboardControl = 0;
            EditorGUIUtility.editingTextField = false;
            var target = mTarget;
            EditorApplication.delayCall += () =>
            {
                // 次の更新までにウィンドウが閉じられたか、対象が替わっていたら何もしない
                if (this == null || mTarget != target) return;
                aAction();
                RepaintAll();
            };
        }

        // Play 中の戦っているバトルを探してつなぐ。新しいバトルにつないだら対象をそのバトル定義へ切り替え、出し始めたスポーンを追う
        private void UpdateRuntime()
        {
            if (mRuntime.Refresh())
            {
                var battle = mRuntime.BattleRunner.Battle;
                if (battle != null && battle != mTarget) SetTarget(battle);
                // つなぐ前の出し始めは追わない
                FindLatestStarted(mRuntime.Runner, out mLastStartedNodeId, out mLastStartedRun);
            }
            var runner = LiveRunner;
            if (runner == null || !FindLatestStarted(runner, out string nodeId, out int run)) return;
            if (nodeId == mLastStartedNodeId && run == mLastStartedRun) return;
            mLastStartedNodeId = nodeId;
            mLastStartedRun = run;
            // Play 中は欄を編集できず入力中の値が無いため、閉じるのを待たずに選ぶ
            if (mFollowsStarted) SelectNode(nodeId);
        }

        // 履歴の最新の「出し始め」のスポーンと回。無ければ false
        private static bool FindLatestStarted(PPWaveRunner aRunner, out string aNodeId, out int aRun)
        {
            var history = aRunner.History;
            for (int i = history.Count - 1; i >= 0; i--)
            {
                if (history[i].Kind != PPWaveHistoryKind.Started) continue;
                aNodeId = history[i].NodeId;
                aRun = history[i].RunNumber;
                return true;
            }
            aNodeId = null;
            aRun = 0;
            return false;
        }

        // ノード図の各ノードに、Play 中の状態の色と短い言葉を重ねる。対象を戦っていなければ外す
        private void UpdateGraphRuntime()
        {
            if (mGraphView == null || mTarget == null) return;
            var runner = LiveRunner;
            var graph = mTarget.Wave.Graph;
            var used = new List<string>();
            foreach (var pair in mGraphView.NodeViews)
            {
                var node = graph.FindNode(pair.Key);
                if (runner == null || node == null)
                {
                    pair.Value.SetRuntime(null, Color.clear, null);
                    continue;
                }
                var state = PPWaveRuntimeGUI.GetRunState(runner, pair.Key);
                if (state == PPWaveNodeRunState.Used) used.Add(pair.Key);
                pair.Value.SetRuntime(PPWaveRuntimeGUI.GetShortStatus(runner, node), PPWaveRuntimeGUI.GetStateColor(state), PPWaveRuntimeGUI.GetFillColor(state));
            }
            mIsShowingRuntime = runner != null;
            UpdateDimming(used);
        }

        // 今の深さ・エリート戦で開始からたどり着かないノードと線を薄くする。段階の形のままなら薄くしない
        private void UpdateDimming(IEnumerable<string> aUsedNodes = null)
        {
            if (mGraphView == null || mTarget == null) return;
            var traits = CurrentTraits;
            mDimmedDepth = traits.Depth;
            mDimmedIsElite = traits.IsElite;
            mGraphView.SetReachable(mTarget.Wave.UsesGraph ? mTarget.Wave.Graph.CollectReachable(traits) : null, aUsedNodes);
        }

        // 識別子のノードを選び、右の欄に出す。aIsFramed ならノード図の中央へ寄せる
        public void SelectNode(string aId, bool aIsFramed = false)
        {
            if (mTarget == null || mTarget.Wave.Graph.FindNode(aId) == null) return;
            mSelectedNodeId = aId;
            mRightTab = RightTab.Node;
            mGraphView?.SelectNode(aId, aIsFramed);
            RepaintAll();
        }

        // ノードを足して選ぶ。位置を指定しなければノード図の表示の中央に置く。足せなければ null
        public string AddNode(PPWaveNodeKind aKind, Vector2? aPosition = null)
        {
            if (mGraphView == null || !IsGraphEditable) return null;
            CommitTyping();
            string id = mGraphView.AddNode(aKind, aPosition ?? GetViewCenter());
            if (id != null) SelectNode(id);
            return id;
        }

        // ノードを消す(開始は消さない)。つながった線と、そのスポーンの全滅を見る条件も一緒に消す
        public bool DeleteNodes(IEnumerable<string> aIds)
        {
            if (mGraphView == null || !IsGraphEditable) return false;
            CommitTyping();
            return mGraphView.RemoveNodes(aIds);
        }

        public bool Connect(string aFromId, PPWavePort aPort, string aToId)
        {
            if (mGraphView == null || !IsGraphEditable) return false;
            CommitTyping();
            return mGraphView.Connect(aFromId, aPort, aToId);
        }

        public bool Disconnect(string aFromId, PPWavePort aPort, string aToId)
        {
            if (mGraphView == null || !IsGraphEditable) return false;
            CommitTyping();
            return mGraphView.Disconnect(aFromId, aPort, aToId);
        }

        // 線の行き先を付け替える(1 回の Undo)
        public bool Reconnect(string aFromId, PPWavePort aPort, string aOldToId, string aNewToId)
        {
            if (mGraphView == null || !IsGraphEditable) return false;
            CommitTyping();
            return mGraphView.Reconnect(aFromId, aPort, aOldToId, aNewToId);
        }

        // 選んでいるスポーンの出す敵に行を足す。行があれば最後の行を写す
        public bool AddSpawnRow()
        {
            if (!BeginEditSelected(out var node) || node.FindPropertyRelative("mSpawns") is not { } spawns) return false;
            var row = PPWaveGraphEditing.AppendElement(spawns);
            if (spawns.arraySize == 1) PPWaveGraphEditing.InitializeSpawn(row);
            EndEdit("敵を足す");
            return true;
        }

        public bool RemoveSpawnRow(int aRow)
        {
            if (!BeginEditSelected(out var node) || node.FindPropertyRelative("mSpawns") is not { } spawns || aRow < 0 || aRow >= spawns.arraySize) return false;
            spawns.DeleteArrayElementAtIndex(aRow);
            EndEdit("敵を消す");
            return true;
        }

        // 選んでいる待機・分岐に条件を足す。aGroupIndex の組があればその組の最後に「かつ」で、無ければ(-1 など)新しい組として最後に足す
        // 全滅の対象は、このノードへ線をつないでいるスポーン(無ければ最初のスポーン)にする
        public bool AddCondition(PPWaveStartKind aKind, int aGroupIndex = -1)
        {
            if (!BeginEditSelected(out var node) || node.FindPropertyRelative("mConditions") is not { } conditions) return false;
            var graph = mTarget.Wave.Graph;
            var rows = GetConditions(graph.FindNode(mSelectedNodeId));
            int groupStart = aGroupIndex >= 0 ? PPWaveConditionGroups.GetGroupStart(rows, aGroupIndex) : -1;
            int index = groupStart >= 0 ? PPWaveConditionGroups.GetGroupEnd(rows, groupStart) : conditions.arraySize;
            conditions.InsertArrayElementAtIndex(index);
            PPWaveGraphEditing.InitializeCondition(conditions.GetArrayElementAtIndex(index), aKind, FindDefaultWipeTarget(graph, mSelectedNodeId), groupStart >= 0 ? PPWaveConditionJoin.And : PPWaveConditionJoin.Or);
            EndEdit("条件を足す");
            return true;
        }

        // 選んでいる待機・分岐の条件の行を消す。組の先頭を消したら、同じ組の次の行を組の先頭にする
        public bool RemoveCondition(int aIndex)
        {
            if (!BeginEditSelected(out var node) || node.FindPropertyRelative("mConditions") is not { } conditions || aIndex < 0 || aIndex >= conditions.arraySize) return false;
            PPWaveGraphEditing.RemoveConditionRow(conditions, aIndex);
            EndEdit("条件を消す");
            return true;
        }

        // 選んでいる待機・分岐の条件の組(番号は 0 から)の行をまとめて消す
        public bool RemoveConditionGroup(int aGroupIndex)
        {
            if (!BeginEditSelected(out var node) || node.FindPropertyRelative("mConditions") is not { } conditions) return false;
            int start = PPWaveConditionGroups.GetGroupStart(GetConditions(mTarget.Wave.Graph.FindNode(mSelectedNodeId)), aGroupIndex);
            if (start < 0) return false;
            PPWaveGraphEditing.RemoveConditionGroupAt(conditions, start);
            EndEdit("条件の組を消す");
            return true;
        }

        // 選んでいるノードの編集を始める。前の入力を確定させてから最新の値を読み、この操作を Undo 1 回にまとめる
        private bool BeginEditSelected(out SerializedProperty aNode)
        {
            aNode = null;
            if (!IsGraphEditable || !PrepareSerializedObject()) return false;
            mSerializedObject.ApplyModifiedProperties();
            mSerializedObject.Update();
            aNode = PPWaveGraphEditing.FindNode(mSerializedObject, mSelectedNodeId);
            if (aNode == null) return false;
            Undo.IncrementCurrentGroup();
            return true;
        }

        private void EndEdit(string aUndoName)
        {
            mSerializedObject.ApplyModifiedProperties();
            Undo.SetCurrentGroupName(aUndoName);
            ScheduleSync();
            RepaintAll();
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
            ScheduleSync();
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

        // 打っている途中の欄を閉じ、書き込み待ちの値を確定させる。ノード図の操作の前に呼ぶ
        private void CommitTyping()
        {
            GUIUtility.keyboardControl = 0;
            EditorGUIUtility.editingTextField = false;
            mTypingControl = -1;
            mTypingUndoGroup = -1;
            if (mSerializedObject != null && mSerializedObject.hasModifiedProperties) mSerializedObject.ApplyModifiedProperties();
        }

        /* 描画 */

        // 上の帯。ツールバー・バトル設定・テストの帯
        private void DrawTop()
        {
            DrawToolbar();
            if (!BeginDraw())
            {
                EditorGUILayout.HelpBox("「対象」でバトル定義を選ぶか、バトル定義のインスペクタの「バトルエディタで開く」で開いてください", MessageType.Info);
                return;
            }
            DrawBattleSettings();
            PPBattleTestGUI.DrawBar(mTarget, mRightTab == RightTab.Test, () => RunAfterCommit(() => mRightTab = mRightTab == RightTab.Test ? RightTab.Node : RightTab.Test));
            if (EditorApplication.isPlaying) PPWaveRuntimeGUI.DrawBattleBar(this, mRuntime);
            else if (!IsEditable) EditorGUILayout.HelpBox("Play 中は編集できません(表示だけです)。Play を止めると編集できます", MessageType.Info);
            else if (!mTarget.Wave.UsesGraph) EditorGUILayout.HelpBox("このウェーブは段階の形のままです。メニューの「ウェーブを段階からノード形式へ変換(一時)」で変換すると編集できます", MessageType.Warning);
            ApplyEdits();
        }

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("対象", GUILayout.Width(30f));
                var target = (PPBattleDefinition)EditorGUILayout.ObjectField(mTarget, typeof(PPBattleDefinition), false, GUILayout.Width(260f));
                if (target != mTarget) RunAfterCommit(() => SetTarget(target));
                // Play していないときも描いて、帯のコントロールの数を変えない
                using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
                {
                    mFollowsStarted = GUILayout.Toggle(mFollowsStarted, new GUIContent("出し始めたノードを追う", "Play 中、スポーンが出し始めるたびにそのノードを選びます"), GUILayout.Width(150f));
                }
                GUILayout.FlexibleSpace();
                if (mTarget == null) return;

                using (new EditorGUI.DisabledScope(!IsGraphEditable))
                {
                    foreach (var kind in AddableKinds)
                    {
                        if (GUILayout.Button(new GUIContent($"+ {PPWaveNode.GetKindName(kind)}", "ノード図の表示の中央にノードを足します(ノード図の右クリックや Space でも足せます)"), EditorStyles.toolbarButton, GUILayout.ExpandWidth(false))) RunAfterCommit(() => AddNode(kind));
                    }
                }
                if (GUILayout.Button(new GUIContent("全体を表示", "ノード図の全体が収まるように表示を合わせます"), EditorStyles.toolbarButton, GUILayout.ExpandWidth(false))) RunAfterCommit(() => mGraphView?.FrameAll());
                GUILayout.Space(8f);

                var wave = mTarget.Wave;
                var graph = wave.Graph;
                var traits = CurrentTraits;
                bool usesGraph = wave.UsesGraph;
                string traitsText = $"層の深さ {traits.Depth}・{(traits.IsElite ? "エリート戦" : "通常戦・ボス")}({(LiveRunner != null ? "戦っているバトル" : "テストの設定")})";
                int enemies = usesGraph ? graph.CountFiniteEnemies(traits) : wave.CountFiniteEnemies();
                float length = usesGraph ? graph.EstimateLength(traits) : wave.EstimateLength();
                bool hasInfinite = usesGraph ? graph.HasInfinite(traits) : wave.HasInfinite();
                DrawPill($"敵 {enemies} 体", $"{traitsText}で開始からたどれる各スポーンを 1 回ずつ出したときの敵の数(数が無限の行は数えない)", PPWaveEditorStyles.TextColor);
                DrawPill($"所要 約 {Mathf.RoundToInt(length)} 秒", $"{traitsText}で、時間の条件だけで進んだとして、開始からたどれる各スポーンを最初に 1 度出し終えるまでの秒数(ほかの条件でしか進まない流れは数えない)", PPWaveEditorStyles.TextColor);
                DrawPill(hasInfinite ? "無限 あり" : "無限 なし", $"{traitsText}で、数が 0(無限)の敵を出すスポーンにたどり着くか", PPWaveEditorStyles.TextColor);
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
                    PPWaveNodeEditorGUI.DrawFloatField(mSerializedObject.FindProperty("mFieldLength"), PPBattleDefinition.MinFieldLength, 52f);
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
            PPWaveNodeEditorGUI.DrawFloatField(aBase.FindPropertyRelative("mMaxHp"), 1f, 64f);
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

        // 右の欄。上のタブで、選んだノードの中身とテストの設定を切り替える
        private void DrawPanel()
        {
            if (!BeginDraw()) return;
            EditorGUI.BeginChangeCheck();
            int tab = GUILayout.Toolbar((int)mRightTab, RightTabNames, EditorStyles.toolbarButton);
            if (EditorGUI.EndChangeCheck()) RunAfterCommit(() => mRightTab = (RightTab)tab);

            mPanelScroll = EditorGUILayout.BeginScrollView(mPanelScroll);
            if (mRightTab == RightTab.Test)
            {
                PPBattleTestGUI.DrawPanel(RunAfterCommit);
            }
            else
            {
                var graph = mTarget.Wave.Graph;
                var node = graph.FindNode(mSelectedNodeId);
                var property = node != null ? PPWaveGraphEditing.FindNode(mSerializedObject, mSelectedNodeId) : null;
                if (node == null || property == null)
                {
                    EditorGUILayout.HelpBox("ノード図でノードを選ぶと、ここで中身を編集できます。\n右クリックか Space でノードを足し、出口から入口へドラッグして線をつなぎます", MessageType.Info);
                }
                else
                {
                    using (new EditorGUI.DisabledScope(!IsGraphEditable))
                    {
                        PPWaveNodeEditorGUI.Draw(this, graph, node, property);
                    }
                }
            }
            EditorGUILayout.EndScrollView();
            ApplyEdits();
        }

        // 下の段。誤りの一覧(押すとそのノードを選んで中央へ寄せる)と、Play 中は右に履歴(押すとそのノードを選ぶ)
        private void DrawProblems()
        {
            if (!BeginDraw()) return;
            var runner = LiveRunner;
            if (runner == null)
            {
                if (mShowsProblems && mProblems.Count > 0)
                {
                    mProblemScroll = EditorGUILayout.BeginScrollView(mProblemScroll, GUILayout.MaxHeight(ProblemListHeight));
                    DrawProblemRows();
                    EditorGUILayout.EndScrollView();
                }
                return;
            }

            var rect = GUILayoutUtility.GetRect(0f, BottomHeightPlaying, GUILayout.ExpandWidth(true));
            float historyWidth = Mathf.Min(PPWaveRuntimeGUI.HistoryWidth, rect.width * 0.6f);
            var problemRect = new Rect(rect.x, rect.y, rect.width - historyWidth, rect.height);
            GUILayout.BeginArea(problemRect);
            mProblemScroll = EditorGUILayout.BeginScrollView(mProblemScroll);
            if (mShowsProblems) DrawProblemRows();
            EditorGUILayout.EndScrollView();
            GUILayout.EndArea();
            string clicked = PPWaveRuntimeGUI.DrawHistory(new Rect(problemRect.xMax, rect.y, historyWidth, rect.height), runner, mTarget.Wave.Graph, ref mHistoryScroll);
            if (clicked != null) RunAfterCommit(() => SelectNode(clicked, true));
        }

        private void DrawProblemRows()
        {
            foreach (var problem in mProblems)
            {
                string id = problem.StageId;
                if (GUILayout.Button(problem.Message, PPWaveEditorStyles.ProblemRow) && !string.IsNullOrEmpty(id)) RunAfterCommit(() => SelectNode(id, true));
            }
        }

        // 描く前に、バトル定義と設定の最新の値を読む。対象が無ければ false
        private bool BeginDraw()
        {
            if (!PrepareSerializedObject()) return false;
            mSerializedObject.Update();
            if (PrepareSettingsObject()) mSettingsObject.Update();
            if (Event.current.type == EventType.Layout) RefreshProblems();
            return true;
        }

        /* ノード図 */

        // 対象のノード図を作り直す。対象が無ければ説明だけを出す
        private void RebuildGraphView()
        {
            if (mGraphHost == null) return;
            mGraphHost.Clear();
            mGraphView = null;
            if (!PrepareSerializedObject())
            {
                mGraphHost.Add(new Label("バトル定義を選んでください") { style = { unityTextAlign = TextAnchor.MiddleCenter, flexGrow = 1 } });
                return;
            }
            RefreshProblems();
            mGraphView = new PPWaveGraphView(mSerializedObject, mTarget) { style = { flexGrow = 1 } };
            mGraphView.SetEditable(IsGraphEditable);
            mGraphView.SetProblems(mProblems);
            UpdateDimming();
            mGraphView.OnNodeSelected += HandleNodeSelected;
            mGraphView.OnEdited += HandleGraphEdited;
            mGraphHost.Add(mGraphView);
            if (!string.IsNullOrEmpty(mSelectedNodeId)) mGraphView.SelectNode(mSelectedNodeId, false);
        }

        // ノード図をバトル定義の今の内容に合わせる。ノードや線が変わっていれば組み直し、そうでなければ見出しと要約だけを直す
        private void SyncGraph()
        {
            mIsSyncScheduled = false;
            if (mGraphView == null || mTarget == null) return;
            RefreshProblems();
            if (mGraphView.IsInSync()) mGraphView.RefreshAllNodes();
            else mGraphView.Rebuild();
            mGraphView.SetProblems(mProblems);
            if (LiveRunner != null) UpdateGraphRuntime();
            else UpdateDimming();
        }

        // 描画の途中ではノード図を変えられないため、次の更新で合わせ直す
        private void ScheduleSync()
        {
            if (mIsSyncScheduled || rootVisualElement == null) return;
            mIsSyncScheduled = true;
            rootVisualElement.schedule.Execute(SyncGraph);
        }

        // ノード図の表示の中央(ノード図の座標)
        private Vector2 GetViewCenter()
        {
            if (mGraphView == null) return Vector2.zero;
            var center = mGraphView.LocalToWorld(mGraphView.layout.size * 0.5f);
            return mGraphView.contentViewContainer.WorldToLocal(center);
        }

        /* イベントハンドラ */

        private void HandleNodeSelected(string aId) => RunAfterCommit(() =>
        {
            mSelectedNodeId = aId;
            mRightTab = RightTab.Node;
        });

        private void HandleGraphEdited()
        {
            ScheduleSync();
            RepaintAll();
        }

        private void HandleUndoRedo()
        {
            mSerializedObject?.Update();
            mSettingsObject?.Update();
            ScheduleSync();
            RepaintAll();
        }

        // Play を止めたら、戦っていたバトルへのつなぎと、ノード図に重ねた様子を外す(止めてもドメインは読み直さないため)
        private void HandlePlayModeChanged(PlayModeStateChange aState)
        {
            if (aState == PlayModeStateChange.ExitingPlayMode || aState == PlayModeStateChange.EnteredEditMode)
            {
                mRuntime.Clear();
                UpdateGraphRuntime();
            }
            mGraphView?.SetEditable(IsGraphEditable);
            RepaintAll();
        }

        /* ヘルパー */

        private static readonly PPWaveNodeKind[] AddableKinds = { PPWaveNodeKind.Branch, PPWaveNodeKind.Wait, PPWaveNodeKind.Spawn };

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

        // ウィンドウ全体と、帯・欄・一覧を描き直す
        private void RepaintAll()
        {
            Repaint();
            mTopView?.MarkDirtyRepaint();
            mPanelView?.MarkDirtyRepaint();
            mProblemView?.MarkDirtyRepaint();
        }

        private bool PrepareSerializedObject()
        {
            if (mTarget == null) return false;
            if (mSerializedObject == null || mSerializedObject.targetObject != mTarget)
            {
                mSerializedObject = new SerializedObject(mTarget);
                // ノード図は SerializedObject を共有するため、作り直したらノード図も作り直す
                if (mGraphView != null) EditorApplication.delayCall += RebuildGraphView;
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
            if (mTarget != null) mTarget.Wave.Validate(mProblems);
        }

        // 待機・分岐の条件の行。それ以外のノードなら空
        private static IReadOnlyList<PPWaveStartCondition> GetConditions(PPWaveNode aNode) => aNode switch
        {
            PPWaveWaitNode wait => wait.Conditions,
            PPWaveBranchNode branch => branch.Conditions,
            _ => Array.Empty<PPWaveStartCondition>(),
        };

        // 全滅の条件の既定の対象。このノードへ線をつないでいるスポーン、無ければ最初のスポーン。スポーンが無ければ null
        private static string FindDefaultWipeTarget(PPWaveGraph aGraph, string aNodeId)
        {
            foreach (var link in aGraph.Links)
            {
                if (link != null && link.ToId == aNodeId && aGraph.FindSpawn(link.FromId) != null) return link.FromId;
            }
            return aGraph.Spawns.Count > 0 ? aGraph.Spawns[0].Id : null;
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
