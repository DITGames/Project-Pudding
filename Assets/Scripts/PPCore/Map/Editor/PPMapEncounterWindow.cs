/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPMapEncounterWindow.cs
 * @author hqrse
 * @date 2026/11/30
 * @brief マップ定義のエンカウント(マスの出現・通常敵とエリートの候補・ボス)を、段ごとの出現と集計を見ながら調整するウィンドウ
 * =====================================*/

using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // エンカウント表。上から、誤り・1 周の目安・マスの出現の設定・通常敵とエリートの候補の表・ボス・段ごとの表を並べる
    // 候補の「出てくる段」はバトル定義の値を直接書き換えるため、同じバトル定義を使うほかのマップにも効く
    public class PPMapEncounterWindow : EditorWindow
    {
        /* 内部型 */

        private readonly struct Problem
        {
            public readonly string Message;
            public readonly MessageType Type;

            public Problem(string aMessage, MessageType aType)
            {
                Message = aMessage;
                Type = aType;
            }
        }

        /* 定数 */

        private const string LastTargetKey = "PPCore.EncounterTable.LastTargetGuid";
        private const string NormalPath = "mNormalBattles";
        private const string ElitePath = "mEliteBattles";
        private const int DefaultMapCount = 300;
        private const int MaxMapCount = 5000;
        private const float BattleWidth = 200f;
        private const float WeightWidth = 48f;
        private const float FloorFieldWidth = 34f;
        private const float CellWidth = 16f;
        private const float NumberWidth = 54f;
        private const float ButtonWidth = 52f;
        private const float FloorLabelWidth = 48f;
        private static readonly string[] NodeSettingPaths =
        {
            "mBattleWeight", "mEliteWeight", "mUpgradeWeight", "mRecruitWeight",
            "mSpecialMinFloor", "mRecruitFloor", "mTopFloorType", "mBaseLevel", "mDepthLevelCurve",
        };
        private static readonly string[] ShapePaths = { "mWidth", "mHeight", "mPathCount" };

        /* static 変数 */

        private static GUIStyle sCenteredMiniLabel;

        /* 状態 */

        // 調整の対象。ドメインを読み直しても保つ
        [SerializeField] private PPMapDefinition mTarget;
        [SerializeField] private int mMapCount = DefaultMapCount;
        [SerializeField] private int mFirstSeed;
        // 「試す」で使う段。段ごとの表と候補の段の目盛りで選ぶ
        [SerializeField] private int mSelectedFloor = 1;
        [SerializeField] private bool mShowsNodeSettings = true;
        [SerializeField] private bool mShowsShape;
        private SerializedObject mSerializedObject;
        private readonly Dictionary<PPBattleDefinition, SerializedObject> mBattleObjects = new();
        // この描画で Update 済みのバトル定義
        private readonly HashSet<PPBattleDefinition> mUpdatedBattles = new();
        private PPMapEncounterStats mStats;
        private readonly List<Problem> mProblems = new();
        private bool mIsStale = true;
        private int mLastSignature;
        private Vector2 mScroll;

        /* プロパティ */

        private static GUIStyle CenteredMiniLabel => sCenteredMiniLabel ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset() };
        // 色は Editor の明暗のテーマで変える
        private static Color AvailableColor => Pick(new Color(0.30f, 0.75f, 0.40f), new Color(0.20f, 0.62f, 0.30f));
        private static Color DimColor => Pick(new Color(0.28f, 0.36f, 0.30f), new Color(0.70f, 0.80f, 0.72f));
        private static Color EmptyColor => Pick(new Color(0.20f, 0.20f, 0.20f), new Color(0.82f, 0.82f, 0.82f));
        private static Color SelectedColor => Pick(new Color(1.00f, 0.85f, 0.30f), new Color(0.85f, 0.55f, 0.00f));
        private static Color SelectedRowColor => Pick(new Color(1.00f, 0.85f, 0.30f, 0.12f), new Color(0.85f, 0.55f, 0.00f, 0.15f));
        private static Color MutedTextColor => Pick(new Color(1f, 1f, 1f, 0.35f), new Color(0f, 0f, 0f, 0.35f));
        private static Color ErrorTextColor => Pick(new Color(1.00f, 0.45f, 0.40f), new Color(0.80f, 0.10f, 0.10f));

        /* static 関数 */

        [MenuItem("Window/Project-Pudding/エンカウント表")]
        public static void ShowWindow() => GetWindow<PPMapEncounterWindow>("エンカウント表").Show();

        // マップ定義を対象にしてウィンドウを開く
        public static PPMapEncounterWindow Open(PPMapDefinition aTarget)
        {
            var window = GetWindow<PPMapEncounterWindow>("エンカウント表");
            window.SetTarget(aTarget);
            window.Show();
            window.Focus();
            return window;
        }

        /* Unity イベント */

        private void OnEnable()
        {
            Undo.undoRedoPerformed += HandleUndoRedo;
            if (mTarget == null) mTarget = LoadLastTarget();
            mIsStale = true;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= HandleUndoRedo;
            SaveLastTarget();
        }

        // ウィンドウの外(インスペクタ・ウェーブエディタ)での変更も、変更の回数で見つけて集計し直す
        private void OnInspectorUpdate()
        {
            int signature = ComputeSignature();
            if (signature == mLastSignature) return;
            mLastSignature = signature;
            mIsStale = true;
            Repaint();
        }

        private void OnGUI()
        {
            DrawToolbar();
            if (mTarget == null)
            {
                EditorGUILayout.HelpBox("「対象」でマップ定義を選ぶか、マップ定義のインスペクタの「エンカウント表で開く」で開いてください", MessageType.Info);
                return;
            }
            if (mSerializedObject == null || mSerializedObject.targetObject != mTarget) mSerializedObject = new SerializedObject(mTarget);
            mSerializedObject.Update();
            mUpdatedBattles.Clear();
            if (Event.current.type == EventType.Layout && (mIsStale || mStats == null || mStats.Height != mTarget.Height)) Recompute();
            if (mStats == null) return;
            mSelectedFloor = Mathf.Clamp(mSelectedFloor, 1, mTarget.Height);

            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                mScroll = EditorGUILayout.BeginScrollView(mScroll);
                DrawProblems();
                DrawRouteSummary();
                EditorGUILayout.Space();
                DrawNodeSettings();
                EditorGUILayout.Space();
                DrawCandidates("通常敵", NormalPath, mTarget.NormalBattles, PPMapNodeType.Battle);
                EditorGUILayout.Space();
                DrawCandidates("エリート", ElitePath, mTarget.EliteBattles, PPMapNodeType.Elite);
                EditorGUILayout.Space();
                DrawBoss();
                EditorGUILayout.Space();
                DrawFloorTable();
                EditorGUILayout.EndScrollView();
            }

            ApplyEdits();
        }

        /* 操作 */

        public void SetTarget(PPMapDefinition aTarget)
        {
            mTarget = aTarget;
            mSerializedObject = null;
            mBattleObjects.Clear();
            mIsStale = true;
            SaveLastTarget();
            Repaint();
        }

        // 多数のマップを作って集計し、誤りを集め直す
        private void Recompute()
        {
            mIsStale = false;
            mLastSignature = ComputeSignature();
            mStats = PPMapEncounterSimulator.Run(mTarget, Mathf.Clamp(mMapCount, 1, MaxMapCount), mFirstSeed);
            CollectProblems();
        }

        private void ApplyEdits()
        {
            bool isChanged = mSerializedObject.ApplyModifiedProperties();
            foreach (var pair in mBattleObjects)
            {
                if (pair.Key != null && pair.Value.ApplyModifiedProperties()) isChanged = true;
            }
            if (isChanged) mIsStale = true;
        }

        /* 評価・判定 */

        private void CollectProblems()
        {
            mProblems.Clear();
            foreach (var message in mTarget.FindMismatchedBattles()) mProblems.Add(new Problem(message, MessageType.Warning));
            if (mTarget.Boss == null) mProblems.Add(new Problem("「ボス」が未設定です", MessageType.Error));

            for (int floor = 1; floor <= mTarget.Height; floor++)
            {
                int missing = mStats.GetMissingCount(floor);
                if (missing > 0) mProblems.Add(new Problem($"{floor} 段目: 通常戦のマスに出せる通常敵がありません(集計で {missing} マス)", MessageType.Error));
            }

            var checkedBattles = new HashSet<PPBattleDefinition>();
            CollectCandidateProblems(mTarget.NormalBattles, "通常敵", checkedBattles);
            CollectCandidateProblems(mTarget.EliteBattles, "エリート", checkedBattles);

            if (mTarget.EliteWeight > 0f && mTarget.EliteBattles.Count > 0 && !HasTypeOnAnyFloor(PPMapNodeType.Elite))
            {
                mProblems.Add(new Problem("エリートの重みがありますが、集計でエリートのマスが 1 つも出ませんでした。エリートの候補の「出てくる段」と「特殊なマスが出始める段」を見直してください", MessageType.Warning));
            }
        }

        private void CollectCandidateProblems(IReadOnlyList<PPMapBattleEntry> aEntries, string aListName, HashSet<PPBattleDefinition> aChecked)
        {
            foreach (var entry in aEntries)
            {
                var battle = entry?.Battle;
                if (battle == null || !aChecked.Add(battle)) continue;
                if (battle.MinFloor > battle.MaxFloor) mProblems.Add(new Problem($"「{aListName}」の {battle.name}: 最小の段 {battle.MinFloor} が最大の段 {battle.MaxFloor} より大きいため、どの段にも出ません", MessageType.Warning));
                else if (!battle.HasEnemies) mProblems.Add(new Problem($"「{aListName}」の {battle.name}: ウェーブに出す敵が無いため、どの段にも出ません", MessageType.Warning));
                else if (entry.Weight > 0f && mStats.GetBattlesPerMap(battle) <= 0f) mProblems.Add(new Problem($"「{aListName}」の {battle.name}: 集計で 1 度も出ませんでした。出てくる段にそのマスが出ないか、ほかの候補に重みで負けています", MessageType.Info));
            }
        }

        private bool HasTypeOnAnyFloor(PPMapNodeType aType)
        {
            for (int floor = 0; floor <= mTarget.Height; floor++)
            {
                if (mStats.HasType(floor, aType)) return true;
            }
            return false;
        }

        // 「試す」で使う段。選んでいる段が候補の出てくる段(ボスの段を除く)の外なら、範囲の端へ寄せる
        private int ResolveTryFloor(PPBattleDefinition aBattle)
        {
            int min = Mathf.Max(1, aBattle.MinFloor);
            int max = Mathf.Min(mTarget.Height - 1, aBattle.MaxFloor);
            if (min > max) return mSelectedFloor;
            return Mathf.Clamp(mSelectedFloor, min, max);
        }

        /* 描画 */

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("対象", GUILayout.Width(30f));
                var target = (PPMapDefinition)EditorGUILayout.ObjectField(mTarget, typeof(PPMapDefinition), false, GUILayout.Width(220f));
                if (target != mTarget) SetTarget(target);

                EditorGUI.BeginChangeCheck();
                GUILayout.Label(new GUIContent("マップの数", "集計に使うマップの数。シードを 1 つずつ変えて作ります"), GUILayout.Width(60f));
                mMapCount = Mathf.Clamp(EditorGUILayout.IntField(mMapCount, EditorStyles.toolbarTextField, GUILayout.Width(50f)), 1, MaxMapCount);
                GUILayout.Label(new GUIContent("シード", "最初のマップのシード。同じ値なら、設定を変えたときの差だけが集計に出ます"), GUILayout.Width(36f));
                mFirstSeed = EditorGUILayout.IntField(mFirstSeed, EditorStyles.toolbarTextField, GUILayout.Width(70f));
                if (EditorGUI.EndChangeCheck()) mIsStale = true;
                if (GUILayout.Button("集計し直す", EditorStyles.toolbarButton, GUILayout.Width(70f))) mIsStale = true;

                GUILayout.FlexibleSpace();
                if (mTarget != null && GUILayout.Button("インスペクタで選ぶ", EditorStyles.toolbarButton, GUILayout.Width(100f)))
                {
                    Selection.activeObject = mTarget;
                    EditorGUIUtility.PingObject(mTarget);
                }
            }
        }

        private void DrawProblems()
        {
            if (mProblems.Count == 0)
            {
                EditorGUILayout.HelpBox("誤りはありません", MessageType.None);
                return;
            }
            foreach (var problem in mProblems) EditorGUILayout.HelpBox(problem.Message, problem.Type);
        }

        // 1 周(始点からボスまで)で通るマスの平均。次のマスを等しい確率で選んでたどったもの
        private void DrawRouteSummary()
        {
            EditorGUILayout.LabelField($"1 周の目安(集計 {mStats.MapCount} マップ・次のマスを等しい確率で選んでボスまでたどる)", EditorStyles.boldLabel);
            float battles = mStats.GetTypePerRoute(PPMapNodeType.Battle);
            float elites = mStats.GetTypePerRoute(PPMapNodeType.Elite);
            EditorGUILayout.LabelField(
                $"バトル {battles + elites + mStats.GetTypePerRoute(PPMapNodeType.Boss):F1} 回(通常戦 {battles:F1}・エリート {elites:F1}・ボス 1)   " +
                $"強化 {mStats.GetTypePerRoute(PPMapNodeType.Upgrade):F1}   ユニット獲得 {mStats.GetTypePerRoute(PPMapNodeType.Recruit):F1}");
        }

        // マスの出現の重み・決め打ちの段・敵の強さ。重みの下に、重みだけで引いたときの割合を出す
        private void DrawNodeSettings()
        {
            mShowsNodeSettings = EditorGUILayout.Foldout(mShowsNodeSettings, "マスの出現と敵の強さ(マップ定義)", true, EditorStyles.foldoutHeader);
            if (!mShowsNodeSettings) return;

            EditorGUI.indentLevel++;
            foreach (var path in NodeSettingPaths) EditorGUILayout.PropertyField(mSerializedObject.FindProperty(path), true);
            float total = mTarget.BattleWeight + mTarget.EliteWeight + mTarget.UpgradeWeight + mTarget.RecruitWeight;
            if (total > 0f)
            {
                EditorGUILayout.LabelField("重みの割合",
                    $"通常戦 {Percent(mTarget.BattleWeight / total)}・エリート {Percent(mTarget.EliteWeight / total)}・強化 {Percent(mTarget.UpgradeWeight / total)}・獲得 {Percent(mTarget.RecruitWeight / total)}",
                    EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField(" ", "特殊なマスは、出始める段より下・同じ経路での連続・左隣と同じ種類のときに引き直され、引けなければ通常戦になります。実際の割合は段ごとの表を見てください", EditorStyles.wordWrappedMiniLabel);
            }
            mShowsShape = EditorGUILayout.Foldout(mShowsShape, "マップ形状", true);
            if (mShowsShape)
            {
                EditorGUI.indentLevel++;
                foreach (var path in ShapePaths) EditorGUILayout.PropertyField(mSerializedObject.FindProperty(path), true);
                EditorGUI.indentLevel--;
            }
            EditorGUI.indentLevel--;
        }

        // 候補の表。重みはマップ定義、出てくる段はバトル定義の値を書き換える
        private void DrawCandidates(string aTitle, string aPath, IReadOnlyList<PPMapBattleEntry> aEntries, PPMapNodeType aType)
        {
            EditorGUILayout.LabelField($"{aTitle}の候補", EditorStyles.boldLabel);
            DrawCandidateHeader();

            var list = mSerializedObject.FindProperty(aPath);
            int removeIndex = -1;
            for (int i = 0; i < list.arraySize; i++)
            {
                var element = list.GetArrayElementAtIndex(i);
                float weight = i < aEntries.Count && aEntries[i] != null ? aEntries[i].Weight : 0f;
                if (DrawCandidateRow(element, aType, weight)) removeIndex = i;
            }
            if (removeIndex >= 0) list.DeleteArrayElementAtIndex(removeIndex);

            if (GUILayout.Button($"+ {aTitle}の候補を足す", GUILayout.Width(160f)))
            {
                list.arraySize++;
                var added = list.GetArrayElementAtIndex(list.arraySize - 1);
                added.FindPropertyRelative("Battle").objectReferenceValue = null;
                added.FindPropertyRelative("Weight").floatValue = 1f;
            }
        }

        private void DrawCandidateHeader()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var style = EditorStyles.miniLabel;
                GUILayout.Label("バトル定義", style, GUILayout.Width(BattleWidth));
                GUILayout.Label(new GUIContent("重み", "マップ定義の値。同じ段に出てくる候補どうしの重みの比で選ばれます"), style, GUILayout.Width(WeightWidth));
                GUILayout.Label(new GUIContent("最小", "バトル定義の「最小の段」。同じバトル定義を使うほかのマップにも効きます"), style, GUILayout.Width(FloorFieldWidth));
                GUILayout.Label(new GUIContent("最大", "バトル定義の「最大の段」。同じバトル定義を使うほかのマップにも効きます"), style, GUILayout.Width(FloorFieldWidth));
                DrawFloorScale();
                GUILayout.Label(new GUIContent("難易度", "ウェーブに出てくるユニットの種類ごとの難易度ポイント(Lv1)の合計"), style, GUILayout.Width(NumberWidth));
                GUILayout.Label(new GUIContent("敵", "各段階を 1 回ずつ出したときの敵の数。+∞ は数が無限の行があること"), style, GUILayout.Width(NumberWidth));
                GUILayout.Label(new GUIContent("/マップ", "1 マップに、このバトル定義のマスがいくつあるか(集計の平均)"), style, GUILayout.Width(NumberWidth));
                GUILayout.Label(new GUIContent("/1周", "1 周で、このバトル定義と何回戦うか(集計の平均)"), style, GUILayout.Width(NumberWidth));
            }
        }

        // 段の目盛り。1 段目と 5 の倍数の段に番号を出す
        private void DrawFloorScale()
        {
            int count = mTarget.Height - 1;
            var rect = GUILayoutUtility.GetRect(CellWidth * count, EditorGUIUtility.singleLineHeight, GUILayout.Width(CellWidth * count));
            for (int floor = 1; floor <= count; floor++)
            {
                if (floor != 1 && floor % 5 != 0) continue;
                var cell = new Rect(rect.x + (floor - 1) * CellWidth, rect.y, CellWidth, rect.height);
                GUI.Label(cell, floor.ToString(), CenteredMiniLabel);
            }
        }

        // 候補 1 行。外すボタンが押されたら true
        private bool DrawCandidateRow(SerializedProperty aElement, PPMapNodeType aType, float aWeight)
        {
            var battleProperty = aElement.FindPropertyRelative("Battle");
            var weightProperty = aElement.FindPropertyRelative("Weight");
            var battle = battleProperty.objectReferenceValue as PPBattleDefinition;
            bool isRemoved = false;

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.ObjectField(battleProperty, typeof(PPBattleDefinition), GUIContent.none, GUILayout.Width(BattleWidth));

                EditorGUI.BeginChangeCheck();
                float weight = EditorGUILayout.FloatField(weightProperty.floatValue, GUILayout.Width(WeightWidth));
                if (EditorGUI.EndChangeCheck()) weightProperty.floatValue = Mathf.Max(0f, weight);

                DrawFloorRangeFields(battle);
                DrawFloorCells(battle, aType, aWeight);

                using (new EditorGUI.DisabledScope(battle == null))
                {
                    GUILayout.Label(battle != null ? battle.DifficultyPoints.ToString() : "-", GUILayout.Width(NumberWidth));
                    string enemies = battle != null ? battle.Wave.CountFiniteEnemies() + (battle.Wave.HasInfinite() ? "+∞" : string.Empty) : "-";
                    GUILayout.Label(enemies, GUILayout.Width(NumberWidth));
                    GUILayout.Label(battle != null ? mStats.GetBattlesPerMap(battle).ToString("F2") : "-", GUILayout.Width(NumberWidth));
                    GUILayout.Label(battle != null ? mStats.GetBattlesPerRoute(battle).ToString("F2") : "-", GUILayout.Width(NumberWidth));
                    DrawBattleButtons(battle, battle != null ? ResolveTryFloor(battle) : mSelectedFloor);
                }
                if (GUILayout.Button("外す", GUILayout.Width(40f))) isRemoved = true;
            }
            return isRemoved;
        }

        // バトル定義の最小・最大の段。バトル定義が無ければ欄だけを無効で出す
        private void DrawFloorRangeFields(PPBattleDefinition aBattle)
        {
            if (aBattle == null)
            {
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.IntField(0, GUILayout.Width(FloorFieldWidth));
                    EditorGUILayout.IntField(0, GUILayout.Width(FloorFieldWidth));
                }
                return;
            }

            var battleObject = GetBattleObject(aBattle);
            var minProperty = battleObject.FindProperty("mMinFloor");
            var maxProperty = battleObject.FindProperty("mMaxFloor");
            EditorGUI.BeginChangeCheck();
            int min = EditorGUILayout.IntField(minProperty.intValue, GUILayout.Width(FloorFieldWidth));
            int max = EditorGUILayout.IntField(maxProperty.intValue, GUILayout.Width(FloorFieldWidth));
            if (!EditorGUI.EndChangeCheck()) return;
            minProperty.intValue = Mathf.Max(0, min);
            maxProperty.intValue = Mathf.Max(0, max);
        }

        // 段ごとに、その候補が出るかを色で出す。濃いほど、その段で選ばれる割合が高い。押すとその段を選ぶ
        private void DrawFloorCells(PPBattleDefinition aBattle, PPMapNodeType aType, float aWeight)
        {
            int count = mTarget.Height - 1;
            var rect = GUILayoutUtility.GetRect(CellWidth * count, EditorGUIUtility.singleLineHeight, GUILayout.Width(CellWidth * count));
            var entries = aType == PPMapNodeType.Elite ? mTarget.EliteBattles : mTarget.NormalBattles;
            for (int floor = 1; floor <= count; floor++)
            {
                var cell = new Rect(rect.x + (floor - 1) * CellWidth + 1f, rect.y + 2f, CellWidth - 2f, rect.height - 4f);
                bool isInRange = aBattle != null && aWeight > 0f && aBattle.IsAvailableOnFloor(floor);
                bool hasNode = mStats.HasType(floor, aType);
                float share = isInRange ? FindShare(PPMapEncounterSimulator.GetShares(entries, floor), aBattle) : 0f;

                string tooltip;
                Color color;
                if (isInRange && hasNode)
                {
                    color = Color.Lerp(DimColor, AvailableColor, 0.35f + 0.65f * share);
                    tooltip = $"{floor} 段目: {TypeName(aType)}のマスの {Percent(share)} がこの候補";
                }
                else if (isInRange)
                {
                    color = DimColor;
                    tooltip = $"{floor} 段目: 出てくる段だが、{TypeName(aType)}のマスが出ない";
                }
                else
                {
                    color = EmptyColor;
                    tooltip = $"{floor} 段目: 出ない";
                }

                if (Event.current.type == EventType.Repaint)
                {
                    EditorGUI.DrawRect(cell, color);
                    if (floor == mSelectedFloor) DrawOutline(cell, SelectedColor);
                }
                GUI.Label(cell, new GUIContent(string.Empty, tooltip));
                if (Event.current.type == EventType.MouseDown && cell.Contains(Event.current.mousePosition))
                {
                    mSelectedFloor = floor;
                    Event.current.Use();
                    Repaint();
                }
            }
        }

        // ウェーブエディタで開くボタンと、デバッグバトルで試すボタン
        private void DrawBattleButtons(PPBattleDefinition aBattle, int aTryFloor)
        {
            if (GUILayout.Button(new GUIContent("ウェーブ", "ウェーブエディタで開きます"), GUILayout.Width(ButtonWidth)) && aBattle != null)
            {
                PPBattleWaveEditorWindow.Open(aBattle);
            }
            int levelPoints = mTarget.GetLevelPoints(aTryFloor);
            var content = new GUIContent("試す", $"{aTryFloor} 段目(層の深さ {aTryFloor}・割り振るレベル {levelPoints})としてデバッグバトルに入れます。味方がいなければ初期パーティを並べます");
            if (GUILayout.Button(content, GUILayout.Width(ButtonWidth)) && aBattle != null)
            {
                PPDebugBattleWindow.OpenWith(aBattle, levelPoints, aTryFloor, mTarget.InitialParty);
            }
        }

        private void DrawBoss()
        {
            EditorGUILayout.LabelField("ボス", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                var bossProperty = mSerializedObject.FindProperty("mBoss");
                EditorGUILayout.ObjectField(bossProperty, typeof(PPBattleDefinition), GUIContent.none, GUILayout.Width(BattleWidth));
                var boss = bossProperty.objectReferenceValue as PPBattleDefinition;
                int depth = mTarget.Height;
                GUILayout.Label($"{depth} 段目・割り振るレベル {mTarget.GetLevelPoints(depth)}", GUILayout.Width(180f));
                using (new EditorGUI.DisabledScope(boss == null))
                {
                    GUILayout.Label(boss != null ? $"難易度 {boss.DifficultyPoints}" : "-", GUILayout.Width(80f));
                    GUILayout.Label(boss != null ? $"敵 {boss.Wave.CountFiniteEnemies()}{(boss.Wave.HasInfinite() ? "+∞" : string.Empty)}" : "-", GUILayout.Width(80f));
                    DrawBattleButtons(boss, depth);
                }
                GUILayout.FlexibleSpace();
            }
        }

        // 段ごとの表。マスの種類の割合は集計、候補の割合は重みから決まる値。行の段を押すと「試す」の段に選ぶ
        private void DrawFloorTable()
        {
            EditorGUILayout.LabelField("段ごとの表", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                var style = EditorStyles.miniLabel;
                GUILayout.Label("段", style, GUILayout.Width(FloorLabelWidth));
                GUILayout.Label(new GUIContent("Lv", "割り振るレベル。(基底レベル - 1) + 深さごとに足すレベル"), style, GUILayout.Width(32f));
                GUILayout.Label(new GUIContent("マス", "1 マップでのこの段のマスの数(集計の平均)"), style, GUILayout.Width(36f));
                GUILayout.Label("通常戦", style, GUILayout.Width(44f));
                GUILayout.Label("エリート", style, GUILayout.Width(44f));
                GUILayout.Label("強化", style, GUILayout.Width(44f));
                GUILayout.Label("獲得", style, GUILayout.Width(44f));
                GUILayout.Label(new GUIContent("難易度", "通常敵の候補の難易度ポイントを、選ばれる割合で平均したもの"), style, GUILayout.Width(44f));
                GUILayout.Label("通常敵の候補", style, GUILayout.MinWidth(120f));
                GUILayout.Label("エリートの候補", style, GUILayout.MinWidth(120f));
            }

            for (int floor = 0; floor <= mTarget.Height; floor++) DrawFloorRow(floor);
        }

        private void DrawFloorRow(int aFloor)
        {
            bool isBoss = aFloor == mTarget.Height;
            var rowRect = EditorGUILayout.BeginHorizontal();
            if (Event.current.type == EventType.Repaint && aFloor == mSelectedFloor) EditorGUI.DrawRect(rowRect, SelectedRowColor);

            string label = aFloor == 0 ? "0 開始" : isBoss ? $"{aFloor} ボス" : aFloor.ToString();
            using (new EditorGUI.DisabledScope(aFloor == 0))
            {
                if (GUILayout.Button(label, EditorStyles.miniButton, GUILayout.Width(FloorLabelWidth))) mSelectedFloor = aFloor;
            }
            GUILayout.Label(aFloor == 0 ? "-" : mTarget.GetLevelPoints(aFloor).ToString(), GUILayout.Width(32f));
            GUILayout.Label(mStats.GetNodesPerMap(aFloor).ToString("F1"), GUILayout.Width(36f));

            if (aFloor == 0 || isBoss)
            {
                GUILayout.Label(aFloor == 0 ? "スタート" : mTarget.Boss != null ? mTarget.Boss.name : "未設定", GUILayout.Width(44f * 5f + 12f));
                EditorGUILayout.EndHorizontal();
                return;
            }

            DrawRatio(aFloor, PPMapNodeType.Battle);
            DrawRatio(aFloor, PPMapNodeType.Elite);
            DrawRatio(aFloor, PPMapNodeType.Upgrade);
            DrawRatio(aFloor, PPMapNodeType.Recruit);

            var normals = PPMapEncounterSimulator.GetShares(mTarget.NormalBattles, aFloor);
            var elites = PPMapEncounterSimulator.GetShares(mTarget.EliteBattles, aFloor);
            GUILayout.Label(normals.Count > 0 ? AverageDifficulty(normals).ToString("F0") : "-", GUILayout.Width(44f));
            DrawShares(normals, mStats.HasType(aFloor, PPMapNodeType.Battle), mStats.GetMissingCount(aFloor) > 0);
            DrawShares(elites, mStats.HasType(aFloor, PPMapNodeType.Elite), false);
            EditorGUILayout.EndHorizontal();
        }

        private void DrawRatio(int aFloor, PPMapNodeType aType)
        {
            float ratio = mStats.GetTypeRatio(aFloor, aType);
            var previous = GUI.contentColor;
            if (ratio <= 0f) GUI.contentColor = MutedTextColor;
            GUILayout.Label(ratio > 0f ? Percent(ratio) : "-", GUILayout.Width(44f));
            GUI.contentColor = previous;
        }

        // 候補と割合を 1 つの欄に並べる。その種類のマスが出ない段は薄く、マスが出るのに候補が無い段は赤で出す
        private static void DrawShares(List<PPMapEncounterShare> aShares, bool aHasNode, bool aIsMissing)
        {
            var previous = GUI.contentColor;
            if (aIsMissing) GUI.contentColor = ErrorTextColor;
            else if (!aHasNode) GUI.contentColor = MutedTextColor;

            var text = new StringBuilder();
            foreach (var share in aShares)
            {
                if (text.Length > 0) text.Append("・");
                text.Append(share.Battle.name).Append(' ').Append(Percent(share.Share));
            }
            if (text.Length == 0) text.Append(aIsMissing ? "候補なし" : "-");
            GUILayout.Label(text.ToString(), EditorStyles.wordWrappedMiniLabel, GUILayout.MinWidth(120f));
            GUI.contentColor = previous;
        }

        /* イベントハンドラ */

        private void HandleUndoRedo()
        {
            mIsStale = true;
            Repaint();
        }

        /* ヘルパー */

        private static Color Pick(Color aDark, Color aLight) => EditorGUIUtility.isProSkin ? aDark : aLight;

        private static string Percent(float aRatio) => $"{Mathf.RoundToInt(aRatio * 100f)}%";

        private static string TypeName(PPMapNodeType aType) => aType == PPMapNodeType.Elite ? "エリート" : "通常戦";

        private static float FindShare(List<PPMapEncounterShare> aShares, PPBattleDefinition aBattle)
        {
            // 同じバトル定義が複数の行にあれば、割合を足す
            float total = 0f;
            foreach (var share in aShares)
            {
                if (share.Battle == aBattle) total += share.Share;
            }
            return total;
        }

        private static float AverageDifficulty(List<PPMapEncounterShare> aShares)
        {
            float total = 0f;
            foreach (var share in aShares) total += share.Battle.DifficultyPoints * share.Share;
            return total;
        }

        private static void DrawOutline(Rect aRect, Color aColor)
        {
            EditorGUI.DrawRect(new Rect(aRect.x - 1f, aRect.y - 1f, aRect.width + 2f, 1f), aColor);
            EditorGUI.DrawRect(new Rect(aRect.x - 1f, aRect.yMax, aRect.width + 2f, 1f), aColor);
            EditorGUI.DrawRect(new Rect(aRect.x - 1f, aRect.y, 1f, aRect.height), aColor);
            EditorGUI.DrawRect(new Rect(aRect.xMax, aRect.y, 1f, aRect.height), aColor);
        }

        // この描画で初めて使うときに Update する。変更は描画の最後にまとめて書き戻す
        private SerializedObject GetBattleObject(PPBattleDefinition aBattle)
        {
            if (!mBattleObjects.TryGetValue(aBattle, out var battleObject) || battleObject.targetObject == null)
            {
                battleObject = new SerializedObject(aBattle);
                mBattleObjects[aBattle] = battleObject;
            }
            if (mUpdatedBattles.Add(aBattle)) battleObject.Update();
            return battleObject;
        }

        // 対象と候補のバトル定義の変更の回数をまとめた値。変わったら集計し直す
        private int ComputeSignature()
        {
            if (mTarget == null) return 0;
            unchecked
            {
                int signature = mTarget.GetInstanceID() * 31 + EditorUtility.GetDirtyCount(mTarget);
                signature = AddSignature(signature, mTarget.NormalBattles);
                signature = AddSignature(signature, mTarget.EliteBattles);
                return signature;
            }
        }

        private static int AddSignature(int aSignature, IReadOnlyList<PPMapBattleEntry> aEntries)
        {
            unchecked
            {
                foreach (var entry in aEntries)
                {
                    var battle = entry?.Battle;
                    aSignature = aSignature * 31 + (battle != null ? battle.GetInstanceID() * 17 + EditorUtility.GetDirtyCount(battle) : 0);
                }
                return aSignature;
            }
        }

        private void SaveLastTarget()
        {
            string path = mTarget != null ? AssetDatabase.GetAssetPath(mTarget) : string.Empty;
            EditorPrefs.SetString(LastTargetKey, string.IsNullOrEmpty(path) ? string.Empty : AssetDatabase.AssetPathToGUID(path));
        }

        private static PPMapDefinition LoadLastTarget()
        {
            string guid = EditorPrefs.GetString(LastTargetKey, string.Empty);
            if (string.IsNullOrEmpty(guid)) return null;
            string path = AssetDatabase.GUIDToAssetPath(guid);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<PPMapDefinition>(path);
        }
    }
}
