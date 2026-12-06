/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPUnitCreatorWindow.cs
 * @author hqrse
 * @date 2026/09/09
 * @brief 既存ユニットの一覧とタブ切替式のビューで、ユニットの作成と編集を支援する
 * =====================================*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AttributeUtility;
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // 左に既存ユニットの一覧、上に要点の帯、下に基本・能力・戦闘・撃破ボーナス・ビジュアルのタブを並べ、下書きを編集して保存する
    public sealed class PPUnitCreatorWindow : EditorWindow
    {
        /* 内部型 */

        // 操作ツール（MCP の pp_unit_creator_window）が表示状態と矩形を読み書きする口。描画には関与せず、下書きの内容も変えない
        internal static class PPWindowAccess
        {
            /* プロパティ */

            internal static string[] TabNames => PPUnitCreatorWindow.TabNames;
            internal static string[] ParameterViews => PPUnitCreatorWindow.ParameterViews;

            /* 操作 */

            internal static string DraftId(PPUnitCreatorWindow aWindow) => aWindow.mDraftId;

            internal static int Tab(PPUnitCreatorWindow aWindow) => Mathf.Clamp(aWindow.mTab, 0, PPUnitCreatorWindow.TabNames.Length - 1);

            internal static int ParameterView(PPUnitCreatorWindow aWindow) => Mathf.Clamp(aWindow.mParameterView, 0, PPUnitCreatorWindow.ParameterViews.Length - 1);

            internal static int RankingLevel(PPUnitCreatorWindow aWindow) => aWindow.mRankingEvalLevel;

            internal static int RankingStat(PPUnitCreatorWindow aWindow) => aWindow.mRankingStat;

            internal static bool PreviewPending(PPUnitCreatorWindow aWindow) => aWindow.mPreviewPending;

            internal static bool[] Series(PPUnitCreatorWindow aWindow) => aWindow.mSeries;

            internal static Vector2 BodyScroll(PPUnitCreatorWindow aWindow) => aWindow.mScroll[Tab(aWindow)];

            internal static IReadOnlyDictionary<string, Rect> Rects(PPUnitCreatorWindow aWindow) => aWindow.mControlRects;

            internal static Vector2? ScreenOrigin(PPUnitCreatorWindow aWindow) => aWindow.mScreenOrigin;

            internal static Vector2? LastMousePosition(PPUnitCreatorWindow aWindow) => aWindow.mLastMousePosition;

            internal static void ClearLastMousePosition(PPUnitCreatorWindow aWindow) => aWindow.mLastMousePosition = null;

            // 指定された項目だけを変える。値の範囲は描画時と同じく丸める
            internal static void Set(PPUnitCreatorWindow aWindow, int? aTab, int? aParameterView, int? aCompareLevel, int? aRankingLevel, int? aRankingStat, bool[] aSeries)
            {
                if (aTab.HasValue) aWindow.mTab = Mathf.Clamp(aTab.Value, 0, PPUnitCreatorWindow.TabNames.Length - 1);
                if (aParameterView.HasValue) aWindow.mParameterView = Mathf.Clamp(aParameterView.Value, 0, PPUnitCreatorWindow.ParameterViews.Length - 1);
                if (aCompareLevel.HasValue) aWindow.mCompareEvalLevel = Mathf.Max(1, aCompareLevel.Value);
                if (aRankingLevel.HasValue) aWindow.mRankingEvalLevel = Mathf.Max(1, aRankingLevel.Value);
                if (aRankingStat.HasValue) aWindow.mRankingStat = Mathf.Clamp(aRankingStat.Value, 0, PPUnitStatComparer.StatCount - 1);
                if (aSeries != null) for (var i = 0; i < Mathf.Min(aSeries.Length, aWindow.mSeries.Length); i++) aWindow.mSeries[i] = aSeries[i];
            }

            /* 評価・判定 */

            internal static int CompareLevel(PPUnitCreatorWindow aWindow) => aWindow.mCompareEvalLevel;

            internal static int DisplayLevelMax(PPUnitCreatorWindow aWindow, PPUnitCreationDraft aDraft) => aWindow.DisplayLevelMax(aDraft);
        }

        /* 定数 */

        private static readonly string[] TabNames = { "基本", "能力", "戦闘", "撃破ボーナス", "ビジュアル" };
        private const int BasicTab = 0;
        private const int ParameterTab = 1;
        private const int CombatTab = 2;
        private const int BonusTab = 3;
        private const int VisualTab = 4;
        private static readonly string[] ParameterViews = { "編集", "比較", "ランキング", "レベル別" };
        private const int CompareView = 1;
        private const int RankingView = 2;
        private const int LevelTableView = 3;
        private static readonly Color[] SeriesColors = { new(0.4f, 0.8f, 1), new(1, 0.7f, 0.2f), new(0.6f, 1, 0.5f) };
        private static readonly Color[] CompareColors = { new(0.4f, 0.8f, 1), new(1, 0.45f, 0.45f) };
        // 編集ビューの表の列幅と棒グラフの高さ。既定サイズ付近で1画面に収まるよう詰めている
        private const float NameWidth = 60;
        private const float CellWidth = 64;
        private const float ApplyWidth = 40;
        private const float ChartHeight = 170;
        // 画面の組み立て。左の一覧の幅・上の帯の高さ・下の検証と保存の欄の高さ
        private const float SideWidth = 210;
        private const float HeaderHeight = 84;
        private const float FooterHeight = 150;
        private const float ToolbarHeight = 21;
        // 編集元との違いを確かめる画面に並べる行数の上限
        private const int SourceDifferenceLines = 20;
        // 攻撃のタイミングの図に出す秒数
        private const float TimelineSeconds = 6f;
        // 道の図の高さ・地面までの高さ・絵に使う高さ・左右の余白と、距離の目盛りの間隔の目安(ピクセル)
        private const float LaneHeight = 250;
        private const float LaneGroundY = 136;
        private const float LaneSpriteHeight = 116;
        private const float LaneSidePadding = 8;
        // 地面の下に並べる、自分と敵の帯の上端と高さ
        private const float LaneSelfBandY = 21;
        private const float LaneEnemyBandY = 39;
        private const float LaneBandHeight = 14;
        // 道の上の絵の大きさは、バトル画面で使うプレハブの「絵の高さ」に合わせる
        private const string StageUnitPrefabPath = "Assets/Prefab/Battle/PR_StageUnitView.prefab";
        // 図に出す距離の既定と、攻撃範囲に合わせる指定
        private const float LaneDefaultDistance = 10f;
        private const float LaneFitDistance = 0f;
        // 自分と敵をつかめる幅の下限(ピクセル)。道全体を出すと絵が小さくなるため
        private const float LaneGrabWidth = 24f;
        private static readonly int LaneDragHint = "PPUnitCreatorLaneDrag".GetHashCode();
        // 敵として並べるユニットの選択肢のうち、ユニットの一覧より前に置くもの
        private static readonly string[] OpponentHeads = { "なし", "自分自身(編集中の値)" };
        private const float LaneTickPixels = 40f;
        private static readonly Color RangeColor = new(0.31f, 0.64f, 0.88f, 0.75f);
        private static readonly Color OpponentColor = new(0.88f, 0.4f, 0.4f, 0.75f);
        private static readonly Color AreaColor = new(0.88f, 0.7f, 0.31f, 0.6f);
        private static readonly Color HitColor = new(0.88f, 0.7f, 0.31f, 1f);
        // レベル別の表。表示の上限Lv の自動の最低値、1 刻みで並べる行数の上限、刻みを広げるときの目安の行数と候補
        private const int DisplayLevelAutoMin = 20;
        private const int LevelTableFullRows = 25;
        private const int LevelTableTargetRows = 20;
        private static readonly int[] LevelTableSteps = { 2, 5, 10, 20, 25, 50, 100 };
        private const float LevelColumnWidth = 56;
        private static readonly Color SelectedRowColor = new(1, 0.7f, 0.2f, 0.3f);
        private static readonly Color ExtendedRowColor = new(0.5f, 0.5f, 0.5f, 0.15f);

        /* インスペクタ設定 */

        [Label("下書きID")][SerializeField] private string mDraftId;
        [Label("選択中タブ")][SerializeField] private int mTab;
        [Label("パラメータ表示")][SerializeField] private int mParameterView;
        // 比較・ランキングの評価レベルは編集のプレビューレベルと独立に持つ。初期値は表示の上限Lvへ丸められる
        [Label("比較の評価レベル")][SerializeField] private int mCompareEvalLevel = int.MaxValue;
        [Label("ランキング能力")][SerializeField] private int mRankingStat;
        [Label("ランキングの評価レベル")][SerializeField] private int mRankingEvalLevel = int.MaxValue;
        // スライダーとレベル別の表で扱うレベルの上限。0 なら自動(曲線の終点Lv × 2 と 20 の大きい方)。ユニットには保存しない
        [Label("表示の上限レベル")][SerializeField] private int mDisplayLevelMax;
        // 道の図に敵として並べるユニットと、体の端どうしの距離(負なら自分の攻撃範囲の終わりに合わせる)。ユニットには保存しない
        [Label("敵として並べるユニット")][SerializeField] private PPUnitDefinition mOpponent;
        [Label("敵として自分自身を並べる")][SerializeField] private bool mOpponentIsSelf;
        [Label("敵との距離")][SerializeField] private float mOpponentGap = -1f;
        // 自分を図の左端の既定の位置から右へ動かした距離。ユニットには保存しない
        [Label("自分の位置")][SerializeField] private float mSelfShift;
        // 図に出す体の端からの距離。自分と敵を置ける距離の上限にもなる
        [Label("図に出す距離")][SerializeField] private float mLaneDistance = LaneDefaultDistance;
        [Label("敵との距離を決めた下書き")][SerializeField] private string mOpponentGapDraftId;

        /* 状態 */

        private PPUnitCreationDraft mDraft;
        // タブごとのスクロールと、最後の 2 つは下の欄・左の一覧のスクロール
        private readonly Vector2[] mScroll = new Vector2[TabNames.Length + 2];
        private string mSearch = "";
        // 開いてから保存していない変更があるか。一覧や新規で切り替える前に確かめる
        [Label("保存していない変更")][SerializeField] private bool mHasUnsavedEdits;
        // 一覧に出すアイコン。プロジェクトが変わったら作り直す
        [NonSerialized] private readonly Dictionary<PPUnitDefinition, Sprite> mIconCache = new();
        // 道の図に出すユニットの見た目の定義と、バトル画面での絵の高さ。プロジェクトが変わったら作り直す
        [NonSerialized] private readonly Dictionary<PPUnitDefinition, PPUnitVisualDefinition> mVisualCache = new();
        [NonSerialized] private float mStageSpriteHeight;
        // 自分か敵をドラッグしている間のコントロールと、どちらをつかんでいるか、つかんだ所から体の端までのずれ(ピクセル)
        [NonSerialized] private int mLaneDragControl;
        [NonSerialized] private bool mLaneDragsSelf;
        [NonSerialized] private float mLaneGrabOffset;
        private readonly int[] mTemplates = new int[PPUnitCreationDraft.StatNames.Length];
        private int mBonusTemplate;
        private readonly bool[] mSeries = { true, true, true };
        [NonSerialized] private PPUnitCreationValidation mValidation;
        [NonSerialized] private int mValidatedRevision = -1;
        // バトル定義に使われている道の長さ(重複なし、短い順)。プロジェクトが変わったら読み直す
        [NonSerialized] private List<float> mFieldLengths;
        // ランキングの母集団。再コンパイルやプロジェクト変更で破棄し、次の描画で読み直す
        [NonSerialized] private List<PPUnitDefinition> mUnits;
        // ドラッグ中のプレビューレベル変更。ドラッグを離した時点で確定（Commit）する
        [NonSerialized] private bool mPreviewPending;
        private string mError;
        // 操作ツール（MCP の pp_unit_creator_window）へ渡す主要な操作対象の矩形（ウィンドウ座標）。Repaint のたびに記録し直す
        [NonSerialized] private readonly Dictionary<string, Rect> mControlRects = new();
        // Repaint 時のウィンドウ内容の左上（スクリーン座標）。矩形の換算と、SendEvent の座標とのずれの算出に使う
        [NonSerialized] private Vector2? mScreenOrigin;
        // 直近のマウスイベントが OnGUI に届いた時点の座標。操作ツールが送信座標と突き合わせてずれを実測する
        [NonSerialized] private Vector2? mLastMousePosition;

        /* static 関数 */

        [MenuItem("Window/Project-Pudding/ユニット作成")]
        public static void Open() => GetWindow<PPUnitCreatorWindow>("ユニット作成");

        public static void OpenDraft(string aId)
        {
            var window = GetWindow<PPUnitCreatorWindow>("ユニット作成");
            window.mDraftId = aId;
            window.mValidatedRevision = -1;
            window.Repaint();
        }

        /* Unity イベント */

        private void OnEnable()
        {
            // 再コンパイルでは検証結果と更新番号を必ず一緒に破棄する
            mValidation = null;
            mValidatedRevision = -1;
            minSize = new Vector2(1000, 640);
            // 一覧の行にマウスが乗ったときの色を出すため、マウスの移動でも描き直す
            wantsMouseMove = true;
            EditorApplication.projectChanged += Invalidate;
            Undo.undoRedoPerformed += OnUndo;
        }

        private void OnDisable()
        {
            EditorApplication.projectChanged -= Invalidate;
            Undo.undoRedoPerformed -= OnUndo;
            ReleaseLaneDrag();
        }

        private void OnLostFocus() => ReleaseLaneDrag();

        private void OnGUI()
        {
            if (Event.current.type == EventType.Repaint) { mControlRects.Clear(); mScreenOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero); }
            if (Event.current.isMouse || Event.current.type == EventType.MouseMove) mLastMousePosition = Event.current.mousePosition;
            try
            {
                if (string.IsNullOrEmpty(mDraftId))
                {
                    mDraftId = PPUnitDraftStore.LastId;
                    if (string.IsNullOrEmpty(mDraftId)) NewDraft();
                }
                mDraft = PPUnitDraftStore.Load(mDraftId);
            }
            catch (Exception error)
            {
                EditorGUILayout.HelpBox(error.Message, MessageType.Error);
                if (GUILayout.Button("新しい下書きを作成")) NewDraft();
                return;
            }
            var revision = mDraft.Revision;
            DrawToolbar(revision);
            var top = ToolbarHeight + 2;
            DrawUnitList(new Rect(0, top, SideWidth, position.height - top));
            var contentX = SideWidth + 4;
            var contentWidth = position.width - contentX - 4;
            var headerRect = new Rect(contentX, top + 2, contentWidth, HeaderHeight);
            var tabRect = new Rect(contentX, headerRect.yMax + 2, contentWidth, 22);
            var footerRect = new Rect(contentX, position.height - FooterHeight - 4, contentWidth, FooterHeight);
            var body = new Rect(contentX, tabRect.yMax + 4, contentWidth, Mathf.Max(200, footerRect.y - tabRect.yMax - 8));
            mTab = Mathf.Clamp(mTab, 0, TabNames.Length - 1);
            EditorGUI.BeginChangeCheck();
            using (new EditorGUI.DisabledScope(mDraft.IsCreated)) DrawHeader(headerRect);
            // 切替は描画後に反映し、同じイベント内でレイアウトの要素数が変わらないようにする
            var tab = KeepChanged(() => GUI.Toolbar(tabRect, mTab, TabNames));
            RecordRect("tabToolbar", tabRect);
            GUILayout.BeginArea(body, EditorStyles.helpBox);
            // スクロールは表示操作なので、下書きの変更として扱わない
            mScroll[mTab] = KeepChanged(() => EditorGUILayout.BeginScrollView(mScroll[mTab]));
            // 生成済みの下書きは編集できないが、パラメータの比較・ランキングは閲覧できる
            if (mTab == ParameterTab) DrawParameterTab();
            else
            {
                using (new EditorGUI.DisabledScope(mDraft.IsCreated))
                {
                    if (mTab == BasicTab) DrawBasics();
                    else if (mTab == CombatTab) DrawCombat();
                    else if (mTab == BonusTab) DrawBonus();
                    else DrawVisual();
                }
            }
            KeepChanged(() => EditorGUILayout.EndScrollView());
            RecordRect("bodyScroll");
            GUILayout.EndArea();
            var changed = EditorGUI.EndChangeCheck();
            if (mPreviewPending && GUIUtility.hotControl == 0) { mPreviewPending = false; changed = true; }
            if (changed && !mDraft.IsCreated)
            {
                try { mDraft.RequireRevision(revision); mDraft.Commit(); mHasUnsavedEdits = true; }
                catch (Exception error) { mError = error.Message; }
            }
            DrawFooter(footerRect);
            if (Event.current.type == EventType.MouseMove) Repaint();
            if (tab != mTab) { mTab = tab; Repaint(); }
        }

        /* 操作 */

        private void Invalidate() { mValidatedRevision = -1; mUnits = null; mFieldLengths = null; mIconCache.Clear(); mVisualCache.Clear(); mStageSpriteHeight = 0f; Repaint(); }

        // 保存していない変更があれば、捨てて切り替えてよいかを確かめる。切り替えてよければ true
        private bool ConfirmDiscard()
        {
            if (!mHasUnsavedEdits || mDraft == null || mDraft.IsCreated) return true;
            return EditorUtility.DisplayDialog("ユニット作成", "保存していない変更があります。変更を捨てて切り替えますか？", "切り替える", "やめる");
        }

        // 下書きを切り替える前に、入力中の欄から抜ける。抜けないと入力中の文字が切り替えた先のユニットへ入る
        private void BeginSwitch()
        {
            GUI.FocusControl(null);
            GUIUtility.keyboardControl = 0;
            EditorGUIUtility.editingTextField = false;
            mHasUnsavedEdits = false;
        }

        // 既存ユニットを編集用の下書きへ読み込んで開く。元アセットは「保存」まで変わらない
        private void OpenExisting(PPUnitDefinition aSource)
        {
            BeginSwitch();
            try
            {
                mDraft = PPUnitCreationDraft.CreateFrom(aSource);
                PPUnitDraftStore.Save(mDraft);
                mDraftId = mDraft.DraftId;
                mValidatedRevision = -1;
                mPreviewPending = false;
                mError = null;
            }
            catch (Exception error) { mError = error.Message; }
        }

        private void NewDraft()
        {
            BeginSwitch();
            mDraft = PPUnitCreationDraft.Create();
            PPUnitDraftStore.Save(mDraft);
            mDraftId = mDraft.DraftId;
            mValidatedRevision = -1;
            mPreviewPending = false;
            mError = null;
        }

        // 既存ユニットの値を写した新規作成の下書きを作る。ユニットIDは空にして、別のユニットとして作らせる
        private void DuplicateAsNew(PPUnitDefinition aSource)
        {
            BeginSwitch();
            try
            {
                var draft = PPUnitCreationDraft.CreateFrom(aSource).AsNewCopy();
                PPUnitDraftStore.Save(draft);
                mDraft = draft;
                mDraftId = draft.DraftId;
                mValidatedRevision = -1;
                mPreviewPending = false;
                mError = null;
            }
            catch (Exception error) { mError = error.Message; }
        }

        // 評価レベルのスライダー。表示の上限Lv が下がった場合もここで 1〜上限 に丸める
        private int LevelSlider(int aLevel)
        {
            var max = DisplayLevelMax(mDraft);
            var level = Mathf.Clamp(aLevel, 1, max);
            return KeepChanged(() => EditorGUILayout.IntSlider("評価レベル", level, 1, max));
        }

        // スライダーと表で扱うレベルの上限。自動なら曲線の終点Lv × 2 と 20 の大きい方。プレビューレベルは必ず含める
        private int DisplayLevelMax(PPUnitCreationDraft aDraft)
        {
            var max = mDisplayLevelMax > 0 ? mDisplayLevelMax : Mathf.Max(aDraft.CurveEndLevel * 2, DisplayLevelAutoMin);
            return Mathf.Clamp(Mathf.Max(max, aDraft.PreviewLevel), 1, PPUnitCreationDraft.LevelLimit);
        }

        // 直前に描いた要素（または指定の矩形）をウィンドウ座標で記録する。スライダーは値を動かす溝の範囲も「〜Track」で記録する
        private void RecordRect(string aKey, Rect? aRect = null, bool aSlider = false)
        {
            if (Event.current.type != EventType.Repaint || mScreenOrigin == null) return;
            var rect = aRect ?? GUILayoutUtility.GetLastRect();
            rect.position = GUIUtility.GUIToScreenPoint(rect.position) - mScreenOrigin.Value;
            mControlRects[aKey] = rect;
            // EditorGUI のスライダーは「ラベル幅 | 溝 | 5px | 数値欄（fieldWidth）」の並び
            if (aSlider) mControlRects[aKey + "Track"] = new Rect(rect.x + EditorGUIUtility.labelWidth, rect.y, rect.width - EditorGUIUtility.labelWidth - EditorGUIUtility.fieldWidth - 5, rect.height);
        }

        /* 描画 */

        // 幅があればアイコンと立ち絵を横に並べ、狭ければ縦に積む。立ち絵は縦長なので高さを大きく取る
        private void DrawVisual()
        {
            var wide = position.width >= 760;
            if (wide) EditorGUILayout.BeginHorizontal();
            using (new EditorGUILayout.VerticalScope(wide ? GUILayout.Width(position.width * 0.4f) : GUILayout.ExpandWidth(true)))
                mDraft.Icon = DrawSprite("アイコン", mDraft.Icon, 150);
            using (new EditorGUILayout.VerticalScope())
                mDraft.Portrait = DrawSprite("立ち絵", mDraft.Portrait, 360);
            if (wide) EditorGUILayout.EndHorizontal();
        }

        // 選び直したSpriteは次のイベントからプレビューし、同じイベント内でレイアウトの要素数が変わらないようにする
        private static Sprite DrawSprite(string aLabel, Sprite aSprite, float aHeight)
        {
            var result = (Sprite)EditorGUILayout.ObjectField(aLabel, aSprite, typeof(Sprite), false);
            if (aSprite == null)
            {
                EditorGUILayout.HelpBox("未設定でも作成できます。", MessageType.Info);
                return result;
            }
            var rect = GUILayoutUtility.GetRect(aHeight, aHeight, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return result;
            var texture = aSprite.texture;
            if (texture == null)
            {
                var preview = AssetPreview.GetAssetPreview(aSprite) ?? AssetPreview.GetMiniThumbnail(aSprite);
                if (preview != null) GUI.DrawTexture(rect, preview, ScaleMode.ScaleToFit);
                return result;
            }
            // 低解像度のプレビュー画像ではなく元テクスチャの該当範囲を縦横比を保って描く（ScaleToFit相当）
            var source = aSprite.rect;
            var fit = rect;
            var aspect = source.width / Mathf.Max(1, source.height);
            if (rect.width / rect.height > aspect) { fit.width = rect.height * aspect; fit.x = rect.center.x - fit.width / 2; }
            else { fit.height = rect.width / aspect; fit.y = rect.center.y - fit.height / 2; }
            GUI.DrawTextureWithTexCoords(fit, texture, new Rect(source.x / texture.width, source.y / texture.height, source.width / texture.width, source.height / texture.height));
            return result;
        }

        // 上の帯の下の、ツールバー。新規・複製と、今の下書きの場所を出す
        private void DrawToolbar(int aRevision)
        {
            GUILayout.BeginHorizontal(EditorStyles.toolbar);
            if (GUILayout.Button("＋ 新規ユニット", EditorStyles.toolbarButton, GUILayout.Width(100)) && ConfirmDiscard()) { NewDraft(); GUIUtility.ExitGUI(); }
            using (new EditorGUI.DisabledScope(mDraft.Source == null))
            {
                if (GUILayout.Button("複製して新規", EditorStyles.toolbarButton, GUILayout.Width(90)) && ConfirmDiscard()) { DuplicateAsNew(mDraft.Source); GUIUtility.ExitGUI(); }
            }
            GUILayout.Label(mDraft.IsEditing ? "編集: " + AssetDatabase.GUIDToAssetPath(mDraft.SourceGuid) : "新規作成", EditorStyles.miniBoldLabel);
            GUILayout.FlexibleSpace();
            GUILayout.Label("下書き " + mDraftId.Substring(0, Mathf.Min(6, mDraftId.Length)) + "… / 更新 " + aRevision, EditorStyles.miniLabel);
            GUILayout.EndHorizontal();
        }

        // 左の一覧。既存のユニットを生成コストの順に並べ、押すとそのユニットを編集用の下書きで開く
        private void DrawUnitList(Rect aRect)
        {
            EditorGUI.DrawRect(aRect, new Color(0, 0, 0, 0.12f));
            GUILayout.BeginArea(new Rect(aRect.x + 4, aRect.y + 4, aRect.width - 8, aRect.height - 8));
            mSearch = KeepChanged(() => EditorGUILayout.TextField(mSearch, EditorStyles.toolbarSearchField));
            mUnits ??= PPUnitStatComparer.FindUnits();
            var units = mUnits.Where(aUnit => aUnit != null && (string.IsNullOrEmpty(mSearch)
                    || (aUnit.DisplayName ?? "").IndexOf(mSearch, StringComparison.OrdinalIgnoreCase) >= 0
                    || (aUnit.UnitId ?? "").IndexOf(mSearch, StringComparison.OrdinalIgnoreCase) >= 0))
                .OrderBy(aUnit => aUnit.SpawnCost).ThenBy(aUnit => aUnit.DisplayName).ToList();
            var listScrollIndex = mScroll.Length - 1;
            // 一覧が窓より長くなってもスクロールで見られるよう、残りの高さいっぱいに広げる
            mScroll[listScrollIndex] = KeepChanged(() => EditorGUILayout.BeginScrollView(mScroll[listScrollIndex], GUILayout.ExpandHeight(true)));
            PPUnitDefinition clicked = null;
            foreach (var unit in units)
            {
                var rect = GUILayoutUtility.GetRect(0, 36, GUILayout.ExpandWidth(true));
                bool isCurrent = mDraft.Source == unit;
                if (isCurrent) EditorGUI.DrawRect(rect, new Color(0.17f, 0.36f, 0.53f, 1f));
                else if (rect.Contains(Event.current.mousePosition)) EditorGUI.DrawRect(rect, new Color(1, 1, 1, 0.05f));
                if (!mIconCache.TryGetValue(unit, out var icon)) mIconCache[unit] = icon = FindIcon(unit);
                DrawIcon(new Rect(rect.x + 4, rect.y + 4, 28, 28), icon);
                GUI.Label(new Rect(rect.x + 38, rect.y + 2, rect.width - 40, 16), unit.DisplayName, EditorStyles.boldLabel);
                GUI.Label(new Rect(rect.x + 38, rect.y + 18, rect.width - 40, 16),
                    PPUnitDisplay.AttributeName(unit.TypeAttribute) + "  生成 " + unit.SpawnCost + "・" + PPUnitDisplay.RangeTypeText(unit) + " " + PPUnitDisplay.RangeText(unit), EditorStyles.miniLabel);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && rect.Contains(Event.current.mousePosition)) clicked = unit;
            }
            KeepChanged(() => EditorGUILayout.EndScrollView());
            RecordRect("unitListScroll");
            GUILayout.Label(units.Count + " 体(生成コストの順)", EditorStyles.miniLabel);
            GUILayout.EndArea();
            if (clicked != null && clicked != mDraft.Source)
            {
                Event.current.Use();
                if (!ConfirmDiscard()) return;
                OpenExisting(clicked);
                GUIUtility.ExitGUI();
            }
        }

        // 上の帯。アイコン・表示名・ユニットID・属性と、作ったユニットの要点を並べる
        private void DrawHeader(Rect aRect)
        {
            DrawIcon(new Rect(aRect.x + 4, aRect.y + 8, 68, 68), mDraft.Icon);
            var so = new SerializedObject(mDraft.Unit);
            var oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 70;
            // 項目に付いた見出しや表示名の設定が欄と一緒に描かれないよう、欄を直接描く
            var fieldRect = new Rect(aRect.x + 82, aRect.y + 6, 260, 18);
            var displayName = so.FindProperty("mDisplayName");
            displayName.stringValue = EditorGUI.TextField(fieldRect, "表示名", displayName.stringValue);
            fieldRect.y += 22;
            // 編集モードではユニットIDは元アセットのまま固定する
            var unitId = so.FindProperty("mUnitId");
            using (new EditorGUI.DisabledScope(mDraft.IsEditing)) unitId.stringValue = EditorGUI.TextField(fieldRect, "ユニットID", unitId.stringValue);
            fieldRect.y += 22;
            var attribute = so.FindProperty("mTypeAttribute");
            attribute.intValue = (int)(PPTypeAttribute)EditorGUI.EnumPopup(fieldRect, "属性", (PPTypeAttribute)attribute.intValue);
            EditorGUIUtility.labelWidth = oldLabelWidth;
            so.ApplyModifiedPropertiesWithoutUndo();

            var chipArea = new Rect(fieldRect.xMax + 12, aRect.y + 6, aRect.xMax - fieldRect.xMax - 16, aRect.height - 8);
            DrawChips(chipArea, BuildChips());
        }

        // 要点の帯に出す文。生成コスト・難易度・プレビューレベルの能力・秒間ダメージの目安・プレビューレベルの撃破ボーナス
        private List<string> BuildChips()
        {
            var unit = mDraft.Unit;
            var stats = PPUnitStatComparer.Evaluate(unit, mDraft.PreviewLevel);
            float itemRate = unit.Drops.Sum(aDrop => aDrop.Item != null ? Mathf.Clamp01(aDrop.Chance) : 0f);
            return new List<string>
            {
                "生成コスト <b>" + unit.SpawnCost + "</b>(コイン " + unit.SpawnCost + " 枚で 1 体)",
                "難易度 Lv1 <b>" + unit.EvaluateDifficultyPoint(1).ToString("0.0") + "</b>・Lv" + mDraft.PreviewLevel + " <b>" + unit.EvaluateDifficultyPoint(mDraft.PreviewLevel).ToString("0.0") + "</b>",
                "Lv" + mDraft.PreviewLevel + " HP <b>" + stats[0].ToString("0") + "</b>・" + PPUnitAbilityDefinition.NameAttack + " <b>" + stats[1].ToString("0") + "</b>",
                "秒間ダメージ目安 <b>" + (stats[1] / unit.AttackCycle).ToString("0") + "</b>" + (unit.IsAreaAttack ? " × 範囲" : ""),
                "撃破ボーナス Lv" + mDraft.PreviewLevel + " コイン <b>" + unit.EvaluateBonusCoinCount(mDraft.PreviewLevel) + "</b>・アイテム <b>" + (itemRate * 100f).ToString("0.#") + "%</b>",
            };
        }

        // 文を角の丸い札にして、右寄せで折り返して並べる
        private static void DrawChips(Rect aArea, List<string> aChips)
        {
            var style = new GUIStyle(EditorStyles.helpBox) { richText = true, fontSize = 11, alignment = TextAnchor.MiddleCenter, wordWrap = false, padding = new RectOffset(8, 8, 2, 2) };
            float x = aArea.xMax;
            float y = aArea.y;
            foreach (var chip in aChips)
            {
                var size = style.CalcSize(new GUIContent(chip));
                if (x - size.x < aArea.x) { x = aArea.xMax; y += 22; }
                x -= size.x;
                GUI.Label(new Rect(x, y, size.x, 19), chip, style);
                x -= 6;
            }
        }

        // 基本タブ。生成コスト・難易度の基本ポイント・保存先・カタログ登録
        private void DrawBasics()
        {
            var so = new SerializedObject(mDraft.Unit);
            GroupLabel("生成とレベルデザイン");
            var cost = so.FindProperty("mSpawnCost");
            cost.intValue = Mathf.Max(1, EditorGUILayout.IntField("生成コスト", cost.intValue));
            Hint("コイン " + cost.intValue + " 枚で 1 体生まれる。ほかのユニット: " + OtherUnitsText(aUnit => aUnit.SpawnCost.ToString()));
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorGUILayout.Space(6);
            GroupLabel("難易度ポイント(能力値と戦闘の設定から自動で計算)");
            DrawDifficulty(so);

            EditorGUILayout.Space(6);
            GroupLabel("保存先");
            // 編集モードでは保存先は元アセットのまま固定する
            using (new EditorGUI.DisabledScope(mDraft.IsEditing)) mDraft.Folder = EditorGUILayout.TextField("保存先フォルダー", mDraft.Folder);

            EditorGUILayout.Space(6);
            GroupLabel("カタログ登録(任意)");
            mDraft.UnitCatalog = (PPUnitCatalog)EditorGUILayout.ObjectField("ユニット", mDraft.UnitCatalog, typeof(PPUnitCatalog), false);
            mDraft.VisualCatalog = (PPUnitVisualCatalog)EditorGUILayout.ObjectField("ビジュアル", mDraft.VisualCatalog, typeof(PPUnitVisualCatalog), false);
        }

        // 難易度ポイントの内訳(Lv1 とプレビューレベル)と、補正(倍率)の欄
        private void DrawDifficulty(SerializedObject aObject)
        {
            var unit = mDraft.Unit;
            var formula = PPRuntimeSettings.Current.Difficulty;
            foreach (var level in new[] { 1, mDraft.PreviewLevel })
            {
                var parts = formula.Explain(unit, level);
                EditorGUILayout.LabelField("Lv" + level,
                    DescribeDifficulty(parts) + " → √ = " + parts.Value.ToString("0.0") + " × 補正 = " + unit.EvaluateDifficultyPoint(level).ToString("0.0"));
            }
            var scale = aObject.FindProperty("mDifficultyScale");
            EditorGUI.BeginChangeCheck();
            var value = EditorGUILayout.FloatField("補正(倍率)", scale.floatValue);
            if (EditorGUI.EndChangeCheck()) scale.floatValue = Mathf.Max(0f, value);
            aObject.ApplyModifiedPropertiesWithoutUndo();
            Hint("耐久 = HP ÷ 基準の敵の攻撃力、秒間の火力 = 攻撃力 ÷ 攻撃 1 周の秒数(キャスト時間 + 攻撃間隔)、範囲の分 = 範囲攻撃なら 1 + 攻撃範囲の長さ ÷ 重み(上限あり)、"
                + "距離の分 = 1 + 攻撃範囲の長さ(終わり − 始まり)÷ 重み、移動の分 = 1 + 移動速度 ÷ 重み。基準の値は Resources の PPRuntimeSettings の「難易度ポイントの計算」で変えられる。バトル定義は出てくるユニットの種類ごとに Lv1 の値を合計する");
        }

        // 難易度ポイントの内訳を 1 行の式にする
        private static string DescribeDifficulty(PPDifficultyBreakdown aParts)
            => "耐久 " + aParts.Durability.ToString("0.0") + " 回 × 秒間の火力 " + aParts.Firepower.ToString("0.0") + " × 範囲の分 " + aParts.AreaFactor.ToString("0.00")
                + " × 距離の分 " + aParts.RangeFactor.ToString("0.00") + " × 移動の分 " + aParts.MoveFactor.ToString("0.00");

        // 戦闘タブ。左に移動・攻撃・ノックバックの値、右に道の上の攻撃範囲の図と、攻撃のタイミングの図
        private void DrawCombat()
        {
            var so = new SerializedObject(mDraft.Unit);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(Mathf.Max(360, (position.width - SideWidth) * 0.48f))))
            {
                GroupLabel("移動");
                // 距離はどれもバトルの道と同じ単位(道の距離)で、道の長さに対してどのくらいかを下に添える
                var move = Slider(so, "mMoveSpeed", "移動速度(道の距離/秒)", 0f, 20f);
                Hint(move > 0f
                    ? "1 秒に道の距離 " + move.ToString("0.##") + " を進む。" + FieldLengthText("端から端まで ", aLength => (aLength / move).ToString("0.0") + " 秒")
                    : "進まない");

                EditorGUILayout.Space(6);
                GroupLabel("攻撃");
                Slider(so, "mBodyRadius", "体の半径(道の距離)", 0f, 10f);
                Hint("立ち位置から体の端までの距離。間合いは体の端から測り、相手は体のどこかが範囲に入れば攻撃される。体の幅 " + (mDraft.Unit.BodyRadius * 2f).ToString("0.##") + " は" + FieldRatioText(mDraft.Unit.BodyRadius * 2f));
                var rangeStart = Slider(so, "mAttackRangeStart", "攻撃範囲の始まり(道の距離)", 0f, 30f);
                var rangeEnd = Slider(so, "mAttackRangeEnd", "攻撃範囲の終わり(道の距離)", 0.1f, 30f);
                Hint(PPUnitDisplay.RangeTypeText(mDraft.Unit) + "。" + (rangeStart > 0f ? "体の端から " + rangeStart.ToString("0.##") + "〜" + rangeEnd.ToString("0.##") + " に、敵の体が少しでも入ると攻撃する。体がまるごとそれより手前にいる敵には攻撃できず、止まって待つ。" : "体の端から " + rangeEnd.ToString("0.##") + " までに、敵の体が少しでも入ると攻撃する。")
                    + "終わりまでの距離は" + FieldRatioText(rangeEnd));
                var cast = Slider(so, "mAttackCastTime", "キャスト時間(秒)", 0f, 5f);
                var interval = Slider(so, "mAttackInterval", "攻撃間隔(秒)", 0.05f, 10f);
                Hint("攻撃 1 周 " + (cast + interval).ToString("0.##") + " 秒(キャスト時間 + 攻撃間隔)。攻撃間隔は当ててから次のキャストを始められるまでのクールタイム");
                var area = so.FindProperty("mIsAreaAttack");
                var isArea = GUILayout.Toolbar(area.boolValue ? 1 : 0, new[] { "単体", "範囲" }) == 1;
                if (isArea != area.boolValue) area.boolValue = isArea;
                Hint(isArea ? "攻撃範囲にいる敵すべてと、終わりまでに入った拠点に当てる" : "攻撃範囲で最も近い敵 1 体に当てる(敵がいなければ拠点)");

                EditorGUILayout.Space(6);
                GroupLabel("ノックバック");
                var count = so.FindProperty("mKnockbackCount");
                count.intValue = Mathf.Max(1, EditorGUILayout.IntField("ノックバックの回数", count.intValue));
                Hint(KnockbackText(count.intValue));
                var hasKnockback = so.FindProperty("mHasAttackKnockback");
                hasKnockback.boolValue = EditorGUILayout.Toggle("攻撃でノックバックさせる", hasKnockback.boolValue);
                using (new EditorGUI.DisabledScope(!hasKnockback.boolValue))
                {
                    PercentSlider(so.FindProperty("mAttackKnockbackChance"), "確率(%)");
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            using (new EditorGUILayout.VerticalScope())
            {
                GroupLabel("道の上の見え方(実寸。目盛りは体の端からの道の距離)");
                DrawLaneOpponent();
                DrawLane(GUILayoutUtility.GetRect(300, LaneHeight, GUILayout.ExpandWidth(true)), mDraft.Unit);
                Hint("バトル画面で味方として出したときの向きで描く。自分と敵は図の上で左右にドラッグして動かせる。0 が自分の体の端(攻撃範囲の始点)。下の印はほかのユニットの攻撃範囲の終わり(体の端から)");
                EditorGUILayout.Space(6);
                GroupLabel("攻撃のタイミング(最初の " + TimelineSeconds.ToString("0") + " 秒)");
                DrawTimeline(GUILayoutUtility.GetRect(300, 52, GUILayout.ExpandWidth(true)), mDraft.Unit.AttackCastTime, mDraft.Unit.AttackCycle,
                    PPUnitStatComparer.Evaluate(mDraft.Unit, mDraft.PreviewLevel)[1]);
            }
            EditorGUILayout.EndHorizontal();
        }

        // 撃破ボーナスタブ。ボーナスコインの Lv1 の枚数と成長曲線、ドロップの一覧(確率は % で入れる)
        private void DrawBonus()
        {
            var so = new SerializedObject(mDraft.Unit);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(Mathf.Max(380, (position.width - SideWidth) * 0.55f))))
            {
                GroupLabel("ボーナスコイン(必ず落ちる。倒した敵のレベルで枚数が変わる)");
                var coins = so.FindProperty(PPUnitCreationDraft.BonusBaseField);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.PrefixLabel("Lv1 の枚数");
                // ボタンは押しても変更の合図が立たないため、自分で立てて下書きへ反映させる
                if (GUILayout.Button("−", GUILayout.Width(24))) { coins.intValue = Mathf.Max(0, coins.intValue - 1); GUI.changed = true; }
                RecordRect("bonusCoinMinus");
                coins.intValue = Mathf.Max(0, EditorGUILayout.IntField(coins.intValue, GUILayout.Width(50)));
                RecordRect("bonusCoinField");
                if (GUILayout.Button("＋", GUILayout.Width(24))) { coins.intValue++; GUI.changed = true; }
                RecordRect("bonusCoinPlus");
                GUILayout.Label("枚(所持コインは使わない)", EditorStyles.miniLabel);
                EditorGUILayout.EndHorizontal();
                // 曲線の行は下書きの操作で直接書き換えるため、先に枚数を反映し、あとで読み直す
                so.ApplyModifiedPropertiesWithoutUndo();
                DrawBonusGrowth();
                so.Update();

                EditorGUILayout.Space(6);
                GroupLabel("ドロップの一覧(行ごとに別々に判定)");
                var drops = so.FindProperty("mDrops");
                int removeAt = -1;
                for (int i = 0; i < drops.arraySize; i++)
                {
                    var row = drops.GetArrayElementAtIndex(i);
                    var item = row.FindPropertyRelative("Item");
                    var chance = row.FindPropertyRelative("Chance");
                    EditorGUILayout.BeginHorizontal();
                    item.objectReferenceValue = EditorGUILayout.ObjectField(item.objectReferenceValue, typeof(PPDropItemDefinition), false, GUILayout.Width(170));
                    GUILayout.Label(item.objectReferenceValue is PPDropItemDefinition definition ? KindName(definition.Kind) : "(未設定)", GUILayout.Width(100));
                    PercentSlider(chance, null);
                    GUILayout.Label("%", GUILayout.Width(14));
                    if (GUILayout.Button("✕", GUILayout.Width(22))) removeAt = i;
                    EditorGUILayout.EndHorizontal();
                }
                if (removeAt >= 0) { drops.DeleteArrayElementAtIndex(removeAt); GUI.changed = true; }
                var addDrop = GUILayout.Button("＋ 行を足す", GUILayout.Width(100));
                RecordRect("dropAdd");
                if (addDrop)
                {
                    GUI.changed = true;
                    drops.InsertArrayElementAtIndex(drops.arraySize);
                    var added = drops.GetArrayElementAtIndex(drops.arraySize - 1);
                    added.FindPropertyRelative("Item").objectReferenceValue = null;
                    added.FindPropertyRelative("Chance").floatValue = 0.1f;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            using (new EditorGUILayout.VerticalScope())
            {
                GroupLabel("Lv" + mDraft.PreviewLevel + " の敵を 1 体倒したときの目安(プレビューレベル)");
                var unit = mDraft.Unit;
                int bonusCoins = unit.EvaluateBonusCoinCount(mDraft.PreviewLevel);
                float itemRate = unit.Drops.Where(aDrop => aDrop.Item != null && aDrop.Item.Kind == PPDropItemKind.UnitItem).Sum(aDrop => Mathf.Clamp01(aDrop.Chance));
                EditorGUILayout.LabelField("落ちてくるコイン", (bonusCoins + itemRate).ToString("0.##") + " 枚(ボーナス " + bonusCoins + "・アイテム " + itemRate.ToString("0.##") + ")");
                EditorGUILayout.LabelField("ユニットアイテム", itemRate > 0f ? (1f / itemRate).ToString("0.#") + " 体に 1 回" : "出ない");
                Hint("ユニットアイテムの絵は、戦うときの編成の生成コストで決まる");
            }
            EditorGUILayout.EndHorizontal();
        }

        // ボーナスコインの成長の行。終点Lv の枚数・テンプレート＋適用・成長曲線・プレビューレベルの枚数を能力の表と同じ考え方で並べる
        private void DrawBonusGrowth()
        {
            var initial = mDraft.GetBonusInitial();
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PrefixLabel("終点 Lv" + mDraft.CurveEndLevel + " の枚数");
            int final;
            using (new EditorGUI.DisabledScope(mDraft.CurveEndLevel == 1 || initial == 0))
                final = EditorGUILayout.DelayedIntField(Mathf.RoundToInt(mDraft.GetBonusFinal()), GUILayout.Width(50));
            GUILayout.Label("Lv" + mDraft.PreviewLevel + " で " + mDraft.Unit.EvaluateBonusCoinCount(mDraft.PreviewLevel) + " 枚", EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PrefixLabel("成長曲線");
            // テンプレートの選択は適用ボタンを押すまで下書きを変えない
            mBonusTemplate = KeepChanged(() => EditorGUILayout.Popup(mBonusTemplate, PPUnitGrowthTemplate.Names, GUILayout.Width(CellWidth)));
            var apply = GUILayout.Button("適用", GUILayout.Width(ApplyWidth));
            EditorGUI.BeginChangeCheck();
            var curve = EditorGUILayout.CurveField(mDraft.GetBonusCurve(), GUILayout.MinWidth(80), GUILayout.ExpandWidth(true));
            var curveChanged = EditorGUI.EndChangeCheck();
            EditorGUILayout.EndHorizontal();
            Hint("枚数 = Lv1 の枚数 × 曲線の倍率(四捨五入)。終点 Lv" + mDraft.CurveEndLevel + " より上は最後の区間の傾きで増える。Lv1 が 0 枚ならどのレベルでも 0 枚");
            if (initial > 0 && final != Mathf.RoundToInt(mDraft.GetBonusFinal()))
            {
                if (final < initial) mError = "終点の枚数は Lv1 の枚数以上にしてください。";
                else { mDraft.SetBonusCoins(initial, final); mError = null; }
            }
            if (apply)
            {
                var ratio = initial > 0 ? mDraft.GetBonusFinal() / initial : 1;
                mDraft.SetBonusCurve(PPUnitGrowthTemplate.Create(mBonusTemplate, mDraft.CurveEndLevel, ratio));
                GUI.changed = true;
            }
            else if (curveChanged)
            {
                try { mDraft.SetBonusCurve(curve); mError = null; }
                catch (Exception error) { mError = error.Message; }
            }
        }

        // 敵として並べるユニットと、自分の位置・体の端どうしの距離を選び、その距離でお互いが攻撃できるかを書く
        // 選んでいないときも欄の数は変えず、触れないようにする
        private void DrawLaneOpponent()
        {
            mUnits ??= PPUnitStatComparer.FindUnits();
            var units = mUnits.Where(aUnit => aUnit != null).ToList();
            if (mOpponentGapDraftId != mDraftId) { mOpponentGapDraftId = mDraftId; mOpponentGap = -1f; mSelfShift = 0f; }

            // 名前に / があると選択肢が階層になるため、似た字に置き換える
            var names = OpponentHeads.Concat(units.Select(aUnit => aUnit.DisplayName.Replace('/', '／') + (aUnit == mDraft.Source ? "(保存済みの値)" : ""))).Select(aName => new GUIContent(aName)).ToArray();
            int index = mOpponentIsSelf ? 1 : mOpponent != null ? units.IndexOf(mOpponent) + OpponentHeads.Length : 0;
            if (!mOpponentIsSelf && index == OpponentHeads.Length - 1) index = 0;
            int selected = KeepChanged(() => EditorGUILayout.Popup(new GUIContent("敵として並べる", "表示だけに使い、ユニットや下書きには保存しない"), index, names));
            if (selected != index)
            {
                mOpponentIsSelf = selected == 1;
                mOpponent = selected >= OpponentHeads.Length ? units[selected - OpponentHeads.Length] : null;
                FollowRangeEnd();
            }

            var opponent = Opponent;
            DrawLaneDistance();
            using (new EditorGUILayout.HorizontalScope())
            {
                float shift = SelfShift;
                float value = KeepChanged(() => EditorGUILayout.Slider(new GUIContent("自分の位置(左端から)", "図の左端の既定の位置から、敵拠点の方へ動かした道の距離。敵の位置は動かない"), shift, 0f, SelfShiftLimit));
                if (!Mathf.Approximately(value, shift)) SetSelfShift(value);
                bool reset = KeepChanged(() => GUILayout.Button(new GUIContent("位置を戻す", "自分と敵の両方を、既定の位置へ戻す"), EditorStyles.miniButton, GUILayout.Width(84)));
                if (reset) { mSelfShift = 0f; mOpponentGap = -1f; GUI.FocusControl(null); Repaint(); }
            }
            using (new EditorGUI.DisabledScope(opponent == null))
            using (new EditorGUILayout.HorizontalScope())
            {
                float current = OpponentGap;
                float value = KeepChanged(() => EditorGUILayout.Slider(new GUIContent("体の端どうしの距離", "道の距離。0 で体が触れる。変えると敵だけが動く"), current, 0f, LaneFarthest(mDraft.Unit) - SelfShift));
                if (!Mathf.Approximately(value, current)) SetOpponentGap(value);
                bool reset = KeepChanged(() => GUILayout.Button(new GUIContent("範囲の終わり", "敵を、自分の攻撃範囲の終わりの距離に置く。図に収まらなければ自分も左へ動かす"), EditorStyles.miniButton, GUILayout.Width(84)));
                if (reset) { FollowRangeEnd(); GUI.FocusControl(null); }
            }
            float gap = OpponentGap;
            float labelWidth = EditorGUIUtility.labelWidth;
            // 最小の幅でも理由まで収まるよう、見出しの幅を詰める
            EditorGUIUtility.labelWidth = 70;
            EditorGUILayout.LabelField("自分の攻撃", opponent != null ? DescribeReach(mDraft.Unit, opponent, gap) : "敵を選ぶと、この距離で攻撃できるかを出す");
            EditorGUILayout.LabelField("相手の攻撃", opponent != null ? DescribeReach(opponent, mDraft.Unit, gap) : "―");
            EditorGUIUtility.labelWidth = labelWidth;
        }

        // 図に出す距離を、攻撃範囲・10・バトル定義の道の長さから選ぶ。変えると自分と敵の位置もその中へ収める
        private void DrawLaneDistance()
        {
            float fit = LaneFitFarthest(mDraft.Unit);
            var distances = new List<float> { LaneFitDistance };
            distances.AddRange(FieldLengths.Append(LaneDefaultDistance).Where(aLength => aLength > fit).Distinct().OrderBy(aLength => aLength));
            var names = distances.Select(aLength => new GUIContent(aLength > LaneFitDistance ? aLength.ToString("0.##") + (FieldLengths.Contains(aLength) ? "(道の長さ)" : "") : "攻撃範囲まで(" + fit.ToString("0.##") + ")")).ToArray();
            int index = Mathf.Max(0, distances.IndexOf(mLaneDistance));
            int selected = KeepChanged(() => EditorGUILayout.Popup(new GUIContent("図に出す距離", "自分と敵を置ける距離の上限。広げると図の縮尺が小さくなる"), index, names));
            if (selected == index) return;
            mLaneDistance = distances[selected];
            if (mOpponentGap >= 0f) mOpponentGap = OpponentGap;
            mSelfShift = SelfShift;
            Repaint();
        }

        // 敵として並べるユニット。選んでいなければ null
        private PPUnitDefinition Opponent => mOpponentIsSelf ? mDraft.Unit : mOpponent;

        // 敵との体の端どうしの距離。決めていなければ自分の攻撃範囲の終わり
        private float OpponentGap => mOpponentGap >= 0f ? Mathf.Min(mOpponentGap, LaneFarthest(mDraft.Unit)) : mDraft.Unit.AttackRangeEnd;

        // 自分を既定の位置から右へ動かした距離。敵が図からはみ出すときは、敵との距離を優先して左へ寄せる
        private float SelfShift => Mathf.Clamp(mSelfShift, 0f, LaneFarthest(mDraft.Unit) - (Opponent != null ? OpponentGap : 0f));

        // 自分を右へ動かせる上限。敵がいれば体が触れる所まで
        private float SelfShiftLimit => Opponent != null ? SelfShift + OpponentGap : LaneFarthest(mDraft.Unit);

        // 自分だけを動かす。敵の位置はそのままで、体の端どうしの距離が変わる
        private void SetSelfShift(float aShift)
        {
            float limit = SelfShiftLimit;
            float shift = Mathf.Clamp(aShift, 0f, limit);
            if (Opponent != null) mOpponentGap = limit - shift;
            mSelfShift = shift;
            Repaint();
        }

        // 敵だけを動かす。自分の位置はそのまま
        private void SetOpponentGap(float aGap)
        {
            mSelfShift = SelfShift;
            mOpponentGap = Mathf.Clamp(aGap, 0f, LaneFarthest(mDraft.Unit) - mSelfShift);
            Repaint();
        }

        // 敵を自分の攻撃範囲の終わりに置き、図に収まらない分だけ自分を左へ戻す
        private void FollowRangeEnd()
        {
            mOpponentGap = -1f;
            mSelfShift = SelfShift;
            Repaint();
        }

        // その距離で、相手の体(aGap から aTarget の体の幅まで)のどこかが範囲に入って攻撃できるかと、できない理由。判定はバトルの道と同じものを使う
        private static string DescribeReach(PPUnitDefinition aUnit, PPUnitDefinition aTarget, float aGap)
        {
            float bodyWidth = aTarget.BodyRadius * 2f;
            if (PPBattleFieldState.IsGapInRange(aGap, bodyWidth, aUnit.AttackRangeStart, aUnit.AttackRangeEnd)) return "攻撃できる";
            return aGap + bodyWidth < aUnit.AttackRangeStart
                ? "攻撃できない。近すぎる(あと " + (aUnit.AttackRangeStart - aGap - bodyWidth).ToString("0.##") + " 離れると届く)"
                : "攻撃できない。遠すぎる(あと " + (aGap - aUnit.AttackRangeEnd).ToString("0.##") + " 近づくと届く)";
        }

        // 図に収める、体の端からの最も遠い距離。自分や敵を動かしても縮尺が変わらないよう、置いた位置には左右されない
        private float LaneFarthest(PPUnitDefinition aUnit) => Mathf.Max(mLaneDistance, LaneFitFarthest(aUnit));

        // すべてのユニットの攻撃範囲が収まる距離
        private float LaneFitFarthest(PPUnitDefinition aUnit)
        {
            mUnits ??= PPUnitStatComparer.FindUnits();
            float farthest = mUnits.Where(aOther => aOther != null).Select(aOther => aOther.AttackRangeEnd).DefaultIfEmpty(1f).Max();
            return Mathf.Max(0.1f, Mathf.Max(aUnit.AttackRangeEnd, farthest) * 1.15f);
        }

        // 道を横に引き、味方として出した自分と選んだ敵の絵・体・攻撃範囲を、実際の距離の比とバトル画面の向きで描く
        // 目盛りは自分の体の端を 0 とした道の距離。攻撃できない手前は薄く塗る。自分と敵は左右のドラッグで動かせ、敵の攻撃範囲は自分の下の段に、左へ伸びる帯で出す
        private void DrawLane(Rect aRect, PPUnitDefinition aUnit)
        {
            // どのイベントでも欄の数が変わらないよう、先に取る
            int control = GUIUtility.GetControlID(LaneDragHint, FocusType.Passive);
            mUnits ??= PPUnitStatComparer.FindUnits();
            var opponent = Opponent;
            float gap = OpponentGap;
            float body = aUnit.BodyRadius;
            float farthest = LaneFarthest(aUnit);
            var selfVisual = StageVisual(mDraft.Source);
            var enemyVisual = opponent == null ? null : StageVisual(mOpponentIsSelf ? mDraft.Source : opponent);
            var enemySprite = mOpponentIsSelf ? DraftStageSprite : StageSprite(enemyVisual);
            // 体の帯と絵の左右の端が、どこに置いても図に収まるようにする
            GetStageExtent(aUnit, DraftStageSprite, selfVisual, BattleSide.Ally, out float left, out float selfRight);
            float right = Mathf.Max(0f, selfRight - body);
            if (opponent != null)
            {
                GetStageExtent(opponent, enemySprite, enemyVisual, BattleSide.Enemy, out float enemyLeft, out float enemyRight);
                left = Mathf.Max(left, enemyLeft - opponent.BodyRadius - body);
                right = Mathf.Max(right, opponent.BodyRadius + enemyRight);
            }
            var lane = new Rect(LaneSidePadding, LaneGroundY, aRect.width - LaneSidePadding * 2f, 5);
            // 絵も同じ縮尺で描くため、絵の高さにも収まる縮尺にする
            float scale = Mathf.Min(lane.width / (left + body + farthest + right), LaneSpriteHeight / StageSpriteHeight);
            // 自分を左端に置いたときの体の端
            float origin = lane.x + (left + body) * scale;
            HandleLaneDrag(aRect, control, aUnit, opponent, aRect.x + origin, scale);
            // ドラッグで動いた後の位置を描く
            gap = OpponentGap;
            float front = origin + SelfShift * scale;
            float selfX = front - body * scale;
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(aRect, new Color(0, 0, 0, 0.2f));

            // 大きい絵が図の外へはみ出さないように切る
            GUI.BeginClip(aRect);
            EditorGUI.DrawRect(new Rect(0, lane.y, aRect.width, lane.height), new Color(0.45f, 0.45f, 0.45f));
            if (opponent != null)
            {
                float enemyX = front + (gap + opponent.BodyRadius) * scale;
                DrawStageSprite(enemyX, lane.y, scale, enemySprite, enemyVisual, BattleSide.Enemy);
                DrawLaneRange(lane.yMax + LaneEnemyBandY, enemyX, -1f, scale, opponent, "敵 ", OpponentColor, aRect.width);
            }
            DrawStageSprite(selfX, lane.y, scale, DraftStageSprite, selfVisual, BattleSide.Ally);
            // 絵に隠れないよう、絵の後に描く
            if (opponent != null) DrawLaneGap(front, lane.y, gap, scale);
            DrawLaneRange(lane.yMax + LaneSelfBandY, selfX, 1f, scale, aUnit, "自分 ", aUnit.IsAreaAttack ? AreaColor : RangeColor, aRect.width);
            DrawLaneTicks(lane, front, scale);
            var centered = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.UpperCenter };
            // 近い値の名前が重ならないよう、2 段に分けて書く
            int row = 0;
            foreach (var unit in mUnits)
            {
                if (unit == null || unit == mDraft.Source) continue;
                float x = front + unit.AttackRangeEnd * scale;
                EditorGUI.DrawRect(new Rect(x, lane.yMax + 57, 1, 6), new Color(0.75f, 0.75f, 0.75f));
                GUI.Label(new Rect(x - 40, lane.yMax + 62 + row * 12, 80, 14), unit.DisplayName + " " + unit.AttackRangeEnd.ToString("0.##"), centered);
                row = 1 - row;
            }
            GUI.Label(new Rect(4, aRect.height - 16, 120, 14), "← 味方拠点", EditorStyles.miniLabel);
            GUI.Label(new Rect(aRect.width - 124, aRect.height - 16, 120, 14), "敵拠点 →", new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.UpperRight });
            GUI.EndClip();
        }

        // 体の端どうしの距離を、線と数字で地面の上に描く
        private static void DrawLaneGap(float aFront, float aGroundY, float aGap, float aScale)
        {
            float width = aGap * aScale;
            EditorGUI.DrawRect(new Rect(aFront, aGroundY - 7, width, 4), Color.black);
            EditorGUI.DrawRect(new Rect(aFront - 1, aGroundY - 11, 3, 11), Color.black);
            EditorGUI.DrawRect(new Rect(aFront + width - 1, aGroundY - 11, 3, 11), Color.black);
            EditorGUI.DrawRect(new Rect(aFront, aGroundY - 6, width, 2), Color.white);
            EditorGUI.DrawRect(new Rect(aFront, aGroundY - 10, 1, 10), Color.white);
            EditorGUI.DrawRect(new Rect(aFront + width, aGroundY - 10, 1, 10), Color.white);
            var style = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter };
            style.normal.textColor = Color.white;
            var content = new GUIContent(aGap.ToString("0.##"));
            float labelWidth = style.CalcSize(content).x + 4;
            var rect = new Rect(aFront + width * 0.5f - labelWidth * 0.5f, aGroundY - 28, labelWidth, 16);
            EditorGUI.DrawRect(rect, new Color(0, 0, 0, 0.7f));
            GUI.Label(rect, content, style);
        }

        // 立ち位置から左右へ、体と絵が占める幅(道の距離)
        private void GetStageExtent(PPUnitDefinition aUnit, Sprite aSprite, PPUnitVisualDefinition aVisual, BattleSide aSide, out float aLeft, out float aRight)
        {
            float min = -StageSpriteHeight * 0.25f;
            float max = StageSpriteHeight * 0.25f;
            if (aSprite != null)
            {
                float scale = PPStageUnitView.GetSpriteScale(aSprite, StageSpriteHeight, out _);
                var vertices = aSprite.vertices;
                min = (vertices.Length > 0 ? vertices.Min(aVertex => aVertex.x) : aSprite.bounds.min.x) * scale;
                max = (vertices.Length > 0 ? vertices.Max(aVertex => aVertex.x) : aSprite.bounds.max.x) * scale;
                if (PPStageUnitView.IsFlipped(aSide)) (min, max) = (-max, -min);
                float offset = aVisual != null ? aVisual.SpawnOffset.x : 0f;
                min += offset;
                max += offset;
            }
            aLeft = Mathf.Max(aUnit.BodyRadius, -min);
            aRight = Mathf.Max(aUnit.BodyRadius, max);
        }

        // 自分か敵の、絵か体の帯をつかみ、左右に動かして位置を決める。aOriginX は自分を左端に置いたときの体の端
        // つかんでいる間は hotControl を持つので、図やウィンドウの外で離しても MouseUp が届く
        private void HandleLaneDrag(Rect aRect, int aControl, PPUnitDefinition aUnit, PPUnitDefinition aOpponent, float aOriginX, float aScale)
        {
            var current = Event.current;
            bool isDragging = GUIUtility.hotControl == aControl;
            if (!GUI.enabled || isDragging && !mLaneDragsSelf && aOpponent == null)
            {
                if (isDragging) ReleaseLaneDrag();
                return;
            }

            float frontX = aOriginX + SelfShift * aScale;
            float enemyFrontX = frontX + OpponentGap * aScale;
            float selfX = frontX - aUnit.BodyRadius * aScale;
            float enemyX = aOpponent != null ? enemyFrontX + aOpponent.BodyRadius * aScale : 0f;
            var selfGrab = LaneGrabRect(aRect, selfX, aUnit, aScale);
            var enemyGrab = aOpponent != null ? LaneGrabRect(aRect, enemyX, aOpponent, aScale) : default;
            EditorGUIUtility.AddCursorRect(selfGrab, MouseCursor.SlideArrow, aControl);
            if (aOpponent != null) EditorGUIUtility.AddCursorRect(enemyGrab, MouseCursor.SlideArrow, aControl);
            var mouse = current.mousePosition;
            switch (current.GetTypeForControl(aControl))
            {
                case EventType.MouseDown:
                    bool hitsSelf = selfGrab.Contains(mouse);
                    bool hitsEnemy = aOpponent != null && enemyGrab.Contains(mouse);
                    if (current.button != 0 || !hitsSelf && !hitsEnemy) break;
                    mLaneDragsSelf = hitsSelf && (!hitsEnemy || IsSelfNearer(mouse, aRect.y, selfX, enemyX));
                    mLaneGrabOffset = (mLaneDragsSelf ? frontX : enemyFrontX) - mouse.x;
                    GUIUtility.hotControl = aControl;
                    mLaneDragControl = aControl;
                    // 入力中の数値欄に古い値が残らないようにする
                    GUI.FocusControl(null);
                    current.Use();
                    break;
                case EventType.MouseDrag:
                    if (!isDragging) break;
                    float edge = mouse.x + mLaneGrabOffset;
                    if (mLaneDragsSelf) SetSelfShift(Mathf.Round((edge - aOriginX) / aScale * 100f) / 100f);
                    else SetOpponentGap(Mathf.Round((edge - frontX) / aScale * 100f) / 100f);
                    current.Use();
                    break;
                // 離したことが届かなかったとき。つかんでいる間の移動は MouseDrag になる
                case EventType.MouseMove:
                    if (isDragging) ReleaseLaneDrag();
                    break;
                case EventType.MouseUp:
                    if (!isDragging) break;
                    ReleaseLaneDrag();
                    current.Use();
                    break;
            }
        }

        // つかめる範囲。横は体と絵の広い方、縦は絵の上端から敵の帯の下端まで
        private Rect LaneGrabRect(Rect aRect, float aX, PPUnitDefinition aUnit, float aScale)
        {
            float half = Mathf.Max(LaneGrabWidth * 0.5f, Mathf.Max(aUnit.BodyRadius, StageSpriteHeight * 0.5f) * aScale);
            return Rect.MinMaxRect(Mathf.Max(aRect.xMin, aX - half), aRect.y, Mathf.Min(aRect.xMax, aX + half), aRect.y + LaneGroundY + LaneEnemyBandY + LaneBandHeight + 5);
        }

        // 自分と敵が重なった所をつかんだとき、自分を選ぶか。帯の段ならその段の持ち主、それ以外は立ち位置が近い方
        private static bool IsSelfNearer(Vector2 aMouse, float aTop, float aSelfX, float aEnemyX)
        {
            float y = aMouse.y - aTop - LaneGroundY - 5;
            if (y >= LaneEnemyBandY) return false;
            if (y >= LaneSelfBandY) return true;
            return Mathf.Abs(aMouse.x - aSelfX) < Mathf.Abs(aMouse.x - aEnemyX);
        }

        private void ReleaseLaneDrag()
        {
            if (mLaneDragControl != 0 && GUIUtility.hotControl == mLaneDragControl) GUIUtility.hotControl = 0;
            mLaneDragControl = 0;
        }

        // 立ち位置 aX から、体(灰)・攻撃できない手前(薄い白)・攻撃範囲(aColor)の帯を向いている方へ伸ばす。文字は帯の先に、図からはみ出さないように出す
        private static void DrawLaneRange(float aY, float aX, float aDirection, float aScale, PPUnitDefinition aUnit, string aLead, Color aColor, float aWidth)
        {
            float body = aUnit.BodyRadius * aScale;
            float front = aX + body * aDirection;
            float start = front + aUnit.AttackRangeStart * aScale * aDirection;
            float end = front + aUnit.AttackRangeEnd * aScale * aDirection;
            // 半径 0 でも立ち位置が分かるよう、最低の幅を残す
            float bodyWidth = Mathf.Max(2f, body * 2f);
            EditorGUI.DrawRect(new Rect(aX - bodyWidth * 0.5f, aY, bodyWidth, LaneBandHeight), new Color(0.6f, 0.6f, 0.6f, 0.5f));
            EditorGUI.DrawRect(new Rect(Mathf.Min(front, start), aY, Mathf.Abs(start - front), LaneBandHeight), new Color(1f, 1f, 1f, 0.08f));
            EditorGUI.DrawRect(new Rect(Mathf.Min(start, end), aY, Mathf.Abs(end - start), LaneBandHeight), aColor);
            var content = new GUIContent(aLead + "体 " + aUnit.BodyRadius.ToString("0.##") + "・" + PPUnitDisplay.RangeTypeText(aUnit) + " " + PPUnitDisplay.RangeText(aUnit));
            float width = EditorStyles.miniLabel.CalcSize(content).x;
            float x = aDirection > 0f ? end + 4 : end - 4 - width;
            // 向いている方に置けなければ、帯と重ならないよう体の後ろへ置く
            if (x < 2f || x + width > aWidth - 2f) x = aDirection > 0f ? aX - body - 4 - width : aX + body + 4;
            GUI.Label(new Rect(Mathf.Clamp(x, 2f, Mathf.Max(2f, aWidth - width - 2f)), aY - 1, width, 16), content, EditorStyles.miniLabel);
        }

        // 立ち位置を足元にして、バトル画面の道と同じ大きさ・向き・位置の補正で絵を描く。絵が無ければ灰色の四角
        private void DrawStageSprite(float aX, float aGroundY, float aScale, Sprite aSprite, PPUnitVisualDefinition aVisual, BattleSide aSide)
        {
            if (aSprite == null || aSprite.texture == null)
            {
                float size = StageSpriteHeight * aScale;
                EditorGUI.DrawRect(new Rect(aX - size * 0.25f, aGroundY - size, size * 0.5f, size), new Color(0.6f, 0.6f, 0.6f, 0.3f));
                return;
            }
            float pixel = PPStageUnitView.GetSpriteScale(aSprite, StageSpriteHeight, out float lift) * aScale / aSprite.pixelsPerUnit;
            var offset = aVisual != null ? aVisual.SpawnOffset : Vector3.zero;
            bool flipped = PPStageUnitView.IsFlipped(aSide);
            var source = aSprite.rect;
            float left = flipped ? source.width - aSprite.pivot.x : aSprite.pivot.x;
            float footY = aGroundY - (lift + offset.y) * aScale;
            var rect = new Rect(aX + offset.x * aScale - left * pixel, footY - (source.height - aSprite.pivot.y) * pixel, source.width * pixel, source.height * pixel);
            var texture = aSprite.texture;
            var coords = new Rect(source.x / texture.width, source.y / texture.height, source.width / texture.width, source.height / texture.height);
            if (flipped) { coords.x += coords.width; coords.width = -coords.width; }
            GUI.DrawTextureWithTexCoords(rect, texture, coords);
        }

        // バトル画面の道の上の絵の高さ(道の距離)
        private float StageSpriteHeight
        {
            get
            {
                if (mStageSpriteHeight > 0f) return mStageSpriteHeight;
                var view = AssetDatabase.LoadAssetAtPath<PPStageUnitView>(StageUnitPrefabPath);
                mStageSpriteHeight = view != null ? view.SpriteHeight : 3.2f;
                return mStageSpriteHeight;
            }
        }

        // 編集中のユニットを道に出したときの絵。バトル画面と同じく立ち絵を優先する
        private Sprite DraftStageSprite => mDraft.Portrait != null ? mDraft.Portrait : mDraft.Icon;

        private static Sprite StageSprite(PPUnitVisualDefinition aVisual)
            => aVisual == null ? null : aVisual.UnitPortrait != null ? aVisual.UnitPortrait : aVisual.UnitIcon;

        private PPUnitVisualDefinition StageVisual(PPUnitDefinition aUnit)
        {
            if (aUnit == null || string.IsNullOrEmpty(aUnit.UnitId)) return null;
            if (!mVisualCache.TryGetValue(aUnit, out var visual)) mVisualCache[aUnit] = visual = PPUnitCreationDraft.FindVisuals(aUnit.UnitId).FirstOrDefault();
            return visual;
        }

        // 体の端を 0 とした道の距離の目盛りを、重ならない間隔で道の下に付ける
        private static void DrawLaneTicks(Rect aLane, float aFront, float aScale)
        {
            float step = TickStep(LaneTickPixels / aScale);
            var style = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.UpperCenter };
            int count = Mathf.FloorToInt((aLane.xMax - aFront) / aScale / step);
            for (int i = 0; i <= count; i++)
            {
                float x = aFront + i * step * aScale;
                EditorGUI.DrawRect(new Rect(x, aLane.yMax, 1, 6), Color.white);
                GUI.Label(new Rect(x - 20, aLane.yMax + 5, 40, 14), (i * step).ToString("0.##"), style);
            }
        }

        // 1・2・5 と 10 の累乗の組のうち、aMinimum 以上で最も小さい間隔
        private static float TickStep(float aMinimum)
        {
            float power = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(aMinimum)));
            foreach (var factor in new[] { 1f, 2f, 5f })
            {
                if (power * factor >= aMinimum) return power * factor;
            }
            return power * 10f;
        }

        // バトル定義に使われている道の長さ(重複なし、短い順)
        private List<float> FieldLengths => mFieldLengths ??= AssetDatabase.FindAssets("t:" + nameof(PPBattleDefinition)).Select(AssetDatabase.GUIDToAssetPath)
            .Select(AssetDatabase.LoadAssetAtPath<PPBattleDefinition>).Where(aBattle => aBattle != null).Select(aBattle => aBattle.FieldLength).Distinct().OrderBy(aLength => aLength).ToList();

        // 道の長さごとの値を「道の長さ 30 で 10 秒」の形で並べる。実際の道の長さはバトル定義が決めるので、使われている長さすべてを出す
        private string FieldLengthText(string aLead, Func<float, string> aValue)
        {
            if (FieldLengths.Count == 0) return "(バトル定義が無いため、道の長さは分からない)";
            return aLead + string.Join("、", FieldLengths.Select(aLength => aValue(aLength) + "(道の長さ " + aLength.ToString("0.##") + ")"));
        }

        private string FieldRatioText(float aDistance)
            => FieldLengthText("道全体の ", aLength => (aDistance / aLength * 100f).ToString("0.#") + "%");

        // キャスト中の区間を塗って当たる時刻を印で出し、決まった秒数の中で何回当たるかを書く。aCycle は攻撃から次の攻撃までの秒数
        private static void DrawTimeline(Rect aRect, float aCastTime, float aCycle, float aDamage)
        {
            if (Event.current.type != EventType.Repaint) return;
            var bar = new Rect(aRect.x + 4, aRect.y + 16, aRect.width - 8, 10);
            EditorGUI.DrawRect(bar, new Color(0.3f, 0.3f, 0.3f));
            float scale = bar.width / TimelineSeconds;
            GUI.Label(new Rect(bar.x, aRect.y, 240, 14), "キャスト " + aCastTime.ToString("0.##") + " 秒・1 周 " + aCycle.ToString("0.##") + " 秒", EditorStyles.miniLabel);
            int hits = 0;
            // 最後に当たらないキャストも塗るため、キャストの始まりで回す
            for (float start = 0f; start < TimelineSeconds && hits < 200; start += aCycle)
            {
                float time = start + aCastTime;
                float castEnd = Mathf.Min(time, TimelineSeconds);
                EditorGUI.DrawRect(new Rect(bar.x + start * scale, bar.y, (castEnd - start) * scale, bar.height), new Color(0.5f, 0.5f, 0.5f));
                if (time > TimelineSeconds) break;
                EditorGUI.DrawRect(new Rect(bar.x + time * scale - 1, bar.y - 4, 3, bar.height + 8), HitColor);
                hits++;
            }
            GUI.Label(new Rect(bar.x, bar.yMax + 4, 40, 14), "0 秒", EditorStyles.miniLabel);
            GUI.Label(new Rect(bar.xMax - 40, bar.yMax + 4, 40, 14), TimelineSeconds.ToString("0") + " 秒", new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.UpperRight });
            GUI.Label(new Rect(bar.center.x - 120, bar.yMax + 4, 240, 14), hits + " 回当たる・1 回 " + aDamage.ToString("0"), new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.UpperCenter });
        }

        // スライダー付きの数値の欄。変えたときだけフィールドへ書き戻す
        // 上限を超える値は切り詰めずに表示できるよう、そのときは上限を値まで広げる
        private static float Slider(SerializedObject aObject, string aPath, string aLabel, float aMin, float aMax)
        {
            var property = aObject.FindProperty(aPath);
            EditorGUI.BeginChangeCheck();
            var value = EditorGUILayout.Slider(aLabel, property.floatValue, aMin, Mathf.Max(aMax, property.floatValue));
            if (EditorGUI.EndChangeCheck()) property.floatValue = value;
            return property.floatValue;
        }

        // 0〜1 の確率を % のスライダーで出す。変えたときだけ書き戻し、触らない値が計算の誤差でずれないようにする
        private static void PercentSlider(SerializedProperty aProperty, string aLabel)
        {
            EditorGUI.BeginChangeCheck();
            var percent = aLabel != null
                ? EditorGUILayout.Slider(aLabel, aProperty.floatValue * 100f, 0f, 100f)
                : EditorGUILayout.Slider(aProperty.floatValue * 100f, 0f, 100f);
            if (EditorGUI.EndChangeCheck()) aProperty.floatValue = Mathf.Clamp01(percent / 100f);
        }

        private static void GroupLabel(string aText) => GUILayout.Label(aText, EditorStyles.boldLabel);

        private static void Hint(string aText) => GUILayout.Label(aText, EditorStyles.wordWrappedMiniLabel);

        // HP を回数で等分した区切りを書き出す(3 回なら HP 2/3・1/3 と撃破時)
        private static string KnockbackText(int aCount)
        {
            if (aCount <= 1) return "撃破時だけ押し戻される";
            var parts = Enumerable.Range(1, aCount - 1).Select(aIndex => "HP " + (aCount - aIndex) + "/" + aCount);
            return string.Join("・", parts) + " と撃破時に押し戻される";
        }

        private static string KindName(PPDropItemKind aKind) => aKind switch
        {
            PPDropItemKind.UnitItem => "ユニットアイテム",
            _ => aKind.ToString(),
        };

        // 編集中のユニット以外の値を「名前 値」で並べる
        private string OtherUnitsText(Func<PPUnitDefinition, string> aValue)
        {
            mUnits ??= PPUnitStatComparer.FindUnits();
            var others = mUnits.Where(aUnit => aUnit != null && aUnit != mDraft.Source).Select(aUnit => aUnit.DisplayName + " " + aValue(aUnit)).ToList();
            return others.Count > 0 ? string.Join("・", others) : "なし";
        }

        // ユニットのアイコン。ビジュアル定義が見つからなければ null
        private static Sprite FindIcon(PPUnitDefinition aUnit)
        {
            if (aUnit == null || string.IsNullOrEmpty(aUnit.UnitId)) return null;
            return PPUnitCreationDraft.FindVisuals(aUnit.UnitId).FirstOrDefault()?.UnitIcon;
        }

        // アイコンを枠いっぱいに縦横比を保って描く。無ければ灰色の四角
        private static void DrawIcon(Rect aRect, Sprite aSprite)
        {
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(aRect, new Color(0, 0, 0, 0.25f));
            if (aSprite == null || aSprite.texture == null) return;
            var source = aSprite.rect;
            var texture = aSprite.texture;
            var fit = aRect;
            var aspect = source.width / Mathf.Max(1, source.height);
            if (aRect.width / aRect.height > aspect) { fit.width = aRect.height * aspect; fit.x = aRect.center.x - fit.width / 2; }
            else { fit.height = aRect.width / aspect; fit.y = aRect.center.y - fit.height / 2; }
            GUI.DrawTextureWithTexCoords(fit, texture, new Rect(source.x / texture.width, source.y / texture.height, source.width / texture.width, source.height / texture.height));
        }

        private void DrawParameterTab()
        {
            mParameterView = Mathf.Clamp(mParameterView, 0, ParameterViews.Length - 1);
            var view = KeepChanged(() => GUILayout.Toolbar(mParameterView, ParameterViews));
            RecordRect("parameterViewToolbar");
            EditorGUILayout.Space(4);
            if (mParameterView == CompareView) DrawCompare();
            else if (mParameterView == RankingView) DrawRanking();
            else if (mParameterView == LevelTableView) DrawLevelTable();
            else DrawParameters();
            if (view != mParameterView) { mParameterView = view; Repaint(); }
        }

        // 編集ビューは既定サイズ付近で1画面に収まるよう、レベル1行・棒グラフ・能力ごと1行の表の順に詰める
        private void DrawParameters()
        {
            using (new EditorGUI.DisabledScope(mDraft.IsCreated)) DrawLevelRow();
            var labels = PPUnitStatComparer.LevelLabels(mDraft);
            DrawBarChart(labels, SeriesColors, PPUnitStatComparer.SeriesLevels(mDraft).Select(aLevel => PPUnitStatComparer.Evaluate(mDraft.Unit, aLevel)).ToArray(), mSeries);
            using (new EditorGUI.DisabledScope(mDraft.IsCreated)) DrawStatTable();
        }

        // 曲線の終点Lv・プレビューレベル・表示の上限Lv の 1 行。編集ビューとレベル別ビューで共有する
        private void DrawLevelRow()
        {
            var displayMax = DisplayLevelMax(mDraft);
            EditorGUILayout.BeginHorizontal();
            var oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 76;
            var end = EditorGUILayout.DelayedIntField(new GUIContent("曲線の終点Lv", "成長曲線を描く範囲。上限ではなく、これより上のレベルは最後の区間の傾きで延びる"), mDraft.CurveEndLevel, GUILayout.Width(150));
            EditorGUIUtility.labelWidth = 100;
            // プレビューレベルはドラッグ中に毎フレーム確定せず、離した時点で確定する（OnGUI末尾）
            var preview = KeepChanged(() => EditorGUILayout.IntSlider("プレビューレベル", mDraft.PreviewLevel, 1, displayMax));
            RecordRect("previewSlider", aSlider: true);
            // 表示の上限はウィンドウの状態なので、下書きの変更として扱わない
            EditorGUIUtility.labelWidth = 64;
            var limit = KeepChanged(() => EditorGUILayout.DelayedIntField(new GUIContent("表示の上限", "スライダーとレベル別の表で扱うレベルの上限(ユニットには保存しない)"), displayMax, GUILayout.Width(120)));
            var auto = KeepChanged(() => GUILayout.Toggle(mDisplayLevelMax <= 0, "自動", EditorStyles.miniButton, GUILayout.Width(40)));
            EditorGUIUtility.labelWidth = oldLabelWidth;
            EditorGUILayout.EndHorizontal();
            if (preview != mDraft.PreviewLevel) { mDraft.PreviewLevel = preview; mPreviewPending = true; }
            if (auto && mDisplayLevelMax > 0) { mDisplayLevelMax = 0; Repaint(); }
            else if (limit != displayMax || (!auto && mDisplayLevelMax <= 0)) { mDisplayLevelMax = Mathf.Clamp(limit, 1, PPUnitCreationDraft.LevelLimit); Repaint(); }
            if (end != mDraft.CurveEndLevel)
            {
                try { mDraft.SetCurveEndLevel(end); mError = null; }
                catch (Exception error) { mError = error.Message; }
                Repaint();
            }
        }

        // 列: 能力 / 初期 / 終点Lvの値 / 指定Lvの値 / テンプレート＋適用 / 成長曲線 / 基準値
        private void DrawStatTable()
        {
            var values = PPUnitStatComparer.Evaluate(mDraft.Unit, mDraft.PreviewLevel);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("能力", EditorStyles.boldLabel, GUILayout.Width(NameWidth));
            GUILayout.Label("初期", EditorStyles.boldLabel, GUILayout.Width(CellWidth));
            GUILayout.Label("終点", EditorStyles.boldLabel, GUILayout.Width(CellWidth));
            GUILayout.Label("Lv" + mDraft.PreviewLevel, EditorStyles.boldLabel, GUILayout.Width(CellWidth));
            GUILayout.Label("テンプレート", EditorStyles.boldLabel, GUILayout.Width(CellWidth + ApplyWidth + 4));
            GUILayout.Label("成長曲線", EditorStyles.boldLabel, GUILayout.MinWidth(80), GUILayout.ExpandWidth(true));
            GUILayout.Label("基準値", EditorStyles.boldLabel, GUILayout.Width(CellWidth));
            EditorGUILayout.EndHorizontal();
            for (var i = 0; i < PPUnitCreationDraft.StatNames.Length; i++)
            {
                var index = i;
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(PPUnitCreationDraft.StatNames[i], GUILayout.Width(NameWidth));
                var initial = EditorGUILayout.DelayedFloatField(mDraft.GetInitial(i), GUILayout.Width(CellWidth));
                float final;
                using (new EditorGUI.DisabledScope(mDraft.CurveEndLevel == 1))
                    final = EditorGUILayout.DelayedFloatField(mDraft.CurveEndLevel == 1 ? initial : mDraft.GetFinal(i), GUILayout.Width(CellWidth));
                GUILayout.Label(values[i].ToString("G7"), GUILayout.Width(CellWidth));
                // テンプレートの選択は適用ボタンを押すまで下書きを変えない
                mTemplates[i] = KeepChanged(() => EditorGUILayout.Popup(mTemplates[index], PPUnitGrowthTemplate.Names, GUILayout.Width(CellWidth)));
                var apply = GUILayout.Button("適用", GUILayout.Width(ApplyWidth));
                EditorGUI.BeginChangeCheck();
                var curve = EditorGUILayout.CurveField(mDraft.GetCurve(i), GUILayout.MinWidth(80), GUILayout.ExpandWidth(true));
                var curveChanged = EditorGUI.EndChangeCheck();
                mDraft.Scales[i] = EditorGUILayout.FloatField(mDraft.Scales[i], GUILayout.Width(CellWidth));
                EditorGUILayout.EndHorizontal();
                if (initial != mDraft.GetInitial(i) || final != mDraft.GetFinal(i))
                {
                    if (!PPUnitCreationValidator.IsFinite(initial) || !PPUnitCreationValidator.IsFinite(final) || initial < 0 || final < initial || (initial == 0 && final != 0) || (mDraft.CurveEndLevel == 1 && initial != final))
                        mError = "初期値・終点値が不正です。初期値0は終点0、曲線の終点Lv 1 は初期値と終点を同じにしてください。";
                    else { mDraft.SetStat(i, initial, final); mError = null; }
                }
                if (apply)
                {
                    mDraft.SetCurve(i, PPUnitGrowthTemplate.Create(mTemplates[i], mDraft.CurveEndLevel, mDraft.GetInitial(i) > 0 ? mDraft.GetFinal(i) / mDraft.GetInitial(i) : 1));
                    GUI.changed = true;
                }
                else if (curveChanged)
                {
                    try { mDraft.SetCurve(i, curve); mError = null; }
                    catch (Exception error) { mError = error.Message; }
                }
            }
        }

        private void DrawCompare()
        {
            // 選び直した比較対象は次のイベントから描画し、同じイベント内でレイアウトの要素数が変わらないようにする
            var target = mDraft.CompareTarget;
            using (new EditorGUI.DisabledScope(mDraft.IsCreated))
                mDraft.CompareTarget = (PPUnitDefinition)EditorGUILayout.ObjectField("比較対象", mDraft.CompareTarget, typeof(PPUnitDefinition), false);
            mCompareEvalLevel = LevelSlider(mCompareEvalLevel);
            RecordRect("compareSlider", aSlider: true);
            if (target == null)
            {
                EditorGUILayout.HelpBox("比較する既存ユニット（PPUnitDefinition）を選択してください。比較対象も下書きと同じレベルで評価します。", MessageType.Info);
                return;
            }
            var comparison = PPUnitStatComparer.Compare(mDraft, target, mCompareEvalLevel);
            var suffix = " (Lv" + comparison.Level + ")";
            DrawBarChart(new[] { "下書き" + suffix, target.DisplayName + " [" + target.UnitId + "]" + suffix }, CompareColors, new[] { comparison.Draft, comparison.Target });
            DrawCompareRow(EditorStyles.boldLabel, "能力", "下書き", "比較対象", "差分（下書き − 比較対象）" + suffix);
            for (var i = 0; i < PPUnitStatComparer.StatCount; i++)
            {
                var diff = comparison.Diff[i];
                DrawCompareRow(EditorStyles.label, PPUnitCreationDraft.StatNames[i], comparison.Draft[i].ToString("G7"), comparison.Target[i].ToString("G7"), (diff > 0 ? "+" : "") + diff.ToString("G7"));
            }
        }

        private static void DrawCompareRow(GUIStyle aStyle, params string[] aCells)
        {
            EditorGUILayout.BeginHorizontal();
            for (var i = 0; i < aCells.Length; i++) GUILayout.Label(aCells[i], aStyle, i < aCells.Length - 1 ? GUILayout.Width(100) : GUILayout.ExpandWidth(true));
            EditorGUILayout.EndHorizontal();
        }

        private void DrawRanking()
        {
            mRankingStat = KeepChanged(() => EditorGUILayout.Popup("能力", Mathf.Clamp(mRankingStat, 0, PPUnitStatComparer.StatCount - 1), PPUnitCreationDraft.StatNames));
            RecordRect("rankingStatPopup");
            mRankingEvalLevel = LevelSlider(mRankingEvalLevel);
            RecordRect("rankingSlider", aSlider: true);
            mUnits ??= PPUnitStatComparer.FindUnits();
            var ranking = PPUnitStatComparer.Rank(mDraft, mUnits, mRankingStat, mRankingEvalLevel);
            var own = ranking.First(aRow => aRow.IsDraft);
            EditorGUILayout.LabelField("下書きの順位 (Lv" + mRankingEvalLevel + ")", own.Rank + " 位 / " + ranking.Count + " 体（同値は同順位）", EditorStyles.boldLabel);
            DrawRankingRow(EditorStyles.boldLabel, Color.clear, "順位", "ユニット名", "ID", PPUnitCreationDraft.StatNames[mRankingStat] + " (Lv" + mRankingEvalLevel + ")");
            foreach (var row in ranking)
            {
                if (row.IsDraft) DrawRankingRow(EditorStyles.boldLabel, new Color(1, 0.7f, 0.2f, 0.3f), row.Rank + " 位", row.Unit.DisplayName + "（下書き）", row.Unit.UnitId, row.Value.ToString("G7"));
                else DrawRankingRow(EditorStyles.label, Color.clear, row.Rank + " 位", row.Unit.DisplayName, row.Unit.UnitId, row.Value.ToString("G7"));
            }
        }

        private static void DrawRankingRow(GUIStyle aStyle, Color aBackground, string aRank, string aName, string aId, string aValue)
        {
            var rect = GUILayoutUtility.GetRect(0, 20, GUILayout.ExpandWidth(true));
            if (aBackground.a > 0) EditorGUI.DrawRect(rect, aBackground);
            GUI.Label(new Rect(rect.x + 4, rect.y, 54, rect.height), aRank, aStyle);
            GUI.Label(new Rect(rect.x + 58, rect.y, Mathf.Max(60, rect.width - 348), rect.height), aName, aStyle);
            GUI.Label(new Rect(rect.xMax - 286, rect.y, 150, rect.height), aId, aStyle);
            GUI.Label(new Rect(rect.xMax - 132, rect.y, 130, rect.height), aValue, aStyle);
        }

        // レベル別ビュー。レベルごとに変わる値を表にし、プレビューレベルの行を強調して内訳を出す。終点Lv より上の行は延長として色を変える
        // 表の行数は Layout と同じでなければならないため、レベル行が値を変える前に読んだ値でこのイベントの表を並べる。変更は次のイベントから表に出る
        private void DrawLevelTable()
        {
            var unit = mDraft.Unit;
            var end = mDraft.CurveEndLevel;
            var preview = mDraft.PreviewLevel;
            var max = DisplayLevelMax(mDraft);
            var step = LevelTableStep(max);
            using (new EditorGUI.DisabledScope(mDraft.IsCreated)) DrawLevelRow();
            Hint("Lv1〜Lv" + max + "(" + step + " 刻み。Lv1・終点・プレビューの行は必ず出す)。終点 Lv" + end + " より上(灰色の行)は最後の区間の傾きで延びる。"
                + "秒間の火力は攻撃力 ÷ 攻撃 1 周の秒数(1 体に与える値)");
            DrawLevelTableRow(EditorStyles.boldLabel, Color.clear, "Lv", PPUnitAbilityDefinition.NameHp, PPUnitAbilityDefinition.NameAttack, "難易度", "ボーナスコイン", "秒間の火力");
            var formula = PPRuntimeSettings.Current.Difficulty;
            foreach (var level in LevelTableLevels(max, step, end, preview))
            {
                var stats = PPUnitStatComparer.Evaluate(unit, level);
                var background = level == preview ? SelectedRowColor : level > end ? ExtendedRowColor : Color.clear;
                DrawLevelTableRow(level == preview ? EditorStyles.boldLabel : EditorStyles.label, background, "Lv" + level,
                    stats[0].ToString("0"), stats[1].ToString("0"), unit.EvaluateDifficultyPoint(level).ToString("0.0"),
                    unit.EvaluateBonusCoinCount(level).ToString(), formula.Explain(unit, level).Firepower.ToString("0.0"));
            }
            EditorGUILayout.Space(6);
            GroupLabel("Lv" + preview + " の内訳" + (preview > end ? "(終点 Lv" + end + " より上の延長)" : ""));
            DrawLevelBreakdown(preview);
        }

        // 選んだレベルの、能力の倍率・難易度ポイント・ボーナスコイン・ノックバックの区切りの内訳
        private void DrawLevelBreakdown(int aLevel)
        {
            var unit = mDraft.Unit;
            var rates = Enumerable.Range(0, PPUnitCreationDraft.StatNames.Length)
                .Select(aIndex => PPUnitCreationDraft.StatNames[aIndex] + " ×" + PPUnitDefinition.EvaluateGrowthRate(mDraft.GetCurve(aIndex), aLevel).ToString("0.###"));
            EditorGUILayout.LabelField("能力の倍率", string.Join("・", rates));
            var parts = PPRuntimeSettings.Current.Difficulty.Explain(unit, aLevel);
            EditorGUILayout.LabelField("難易度ポイント", DescribeDifficulty(parts) + " → √ = " + parts.Value.ToString("0.0") + " × 補正 " + unit.DifficultyScale.ToString("0.##") + " = " + unit.EvaluateDifficultyPoint(aLevel).ToString("0.0"));
            var bonusRate = PPUnitDefinition.EvaluateGrowthRate(mDraft.GetBonusCurve(), aLevel);
            EditorGUILayout.LabelField("ボーナスコイン", "Lv1 の " + unit.BonusCoinCount + " 枚 × 倍率 " + bonusRate.ToString("0.###") + " = " + (unit.BonusCoinCount * bonusRate).ToString("0.##")
                + " → " + unit.EvaluateBonusCoinCount(aLevel) + " 枚(四捨五入)");
            var hp = PPUnitStatComparer.Evaluate(unit, aLevel)[0];
            var count = Mathf.Max(1, unit.KnockbackCount);
            var lines = Enumerable.Range(1, count - 1).Select(aIndex => (hp * (count - aIndex) / count).ToString("0"));
            EditorGUILayout.LabelField("ノックバックの区切り", count <= 1 ? "撃破時だけ" : "HP " + string.Join("・", lines) + " と撃破時(HP " + hp.ToString("0") + ")");
        }

        // 表の刻み。上限が 1 刻みで収まる行数以下なら 1、超えるなら目安の行数に収まる最小の候補(どれも足りなければ最大の候補)
        private static int LevelTableStep(int aMax)
        {
            if (aMax <= LevelTableFullRows) return 1;
            foreach (var step in LevelTableSteps)
                if (aMax / step <= LevelTableTargetRows) return step;
            return LevelTableSteps[LevelTableSteps.Length - 1];
        }

        // 表に出すレベル。Lv1・刻みごと・終点・プレビューを上限まで、重なりを除いて昇順に並べる
        private static List<int> LevelTableLevels(int aMax, int aStep, int aEnd, int aPreview)
        {
            var levels = new SortedSet<int> { 1, aPreview };
            for (var level = aStep; level <= aMax; level += aStep) levels.Add(level);
            if (aEnd <= aMax) levels.Add(aEnd);
            return levels.ToList();
        }

        // レベル別の表の 1 行。先頭はレベル、残りは同じ幅の列
        private static void DrawLevelTableRow(GUIStyle aStyle, Color aBackground, params string[] aCells)
        {
            var rect = GUILayoutUtility.GetRect(0, 18, GUILayout.ExpandWidth(true));
            if (aBackground.a > 0) EditorGUI.DrawRect(rect, aBackground);
            GUI.Label(new Rect(rect.x + 4, rect.y, LevelColumnWidth, rect.height), aCells[0], aStyle);
            var width = Mathf.Max(CellWidth, (rect.width - LevelColumnWidth - 8) / (aCells.Length - 1));
            for (var i = 1; i < aCells.Length; i++) GUI.Label(new Rect(rect.x + 4 + LevelColumnWidth + width * (i - 1), rect.y, width, rect.height), aCells[i], aStyle);
        }

        // 能力ごとに系列の縦棒を並べる。高さは基準値で正規化し、基準超過は上端で止めて赤線で示す
        private void DrawBarChart(string[] aNames, Color[] aColors, float[][] aValues, bool[] aVisible = null)
        {
            var rect = GUILayoutUtility.GetRect(300, ChartHeight, GUILayout.ExpandWidth(true));
            var legendStyle = new GUIStyle(aVisible != null ? EditorStyles.toggle : EditorStyles.label) { richText = true };
            for (var series = 0; series < aNames.Length; series++)
            {
                var legendRect = new Rect(rect.x + series * 180, rect.y, 175, 18);
                var content = "<color=#" + ColorUtility.ToHtmlStringRGB(aColors[series]) + ">■</color> " + aNames[series];
                var index = series;
                if (aVisible != null) aVisible[series] = KeepChanged(() => GUI.Toggle(legendRect, aVisible[index], content, legendStyle));
                else if (Event.current.type == EventType.Repaint) GUI.Label(legendRect, content, legendStyle);
            }
            if (Event.current.type != EventType.Repaint) return;
            // 上から 凡例1行・値ラベル・棒・能力名（基準値）の順
            var plot = new Rect(rect.x + 8, rect.y + 34, rect.width - 16, rect.height - 54);
            for (var line = 0; line <= 4; line++)
                EditorGUI.DrawRect(new Rect(plot.x, plot.yMax - plot.height * line / 4, plot.width, 1), new Color(0.5f, 0.5f, 0.5f, line == 0 ? 0.8f : 0.35f));
            var shown = Enumerable.Range(0, aNames.Length).Where(aIndex => aVisible == null || aVisible[aIndex]).ToArray();
            var group = plot.width / PPUnitStatComparer.StatCount;
            var width = shown.Length == 0 ? 0 : Mathf.Min(28, group * 0.8f / shown.Length);
            var valueStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.LowerCenter };
            var nameStyle = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.UpperCenter };
            var overflow = false;
            for (var stat = 0; stat < PPUnitStatComparer.StatCount; stat++)
            {
                var left = plot.x + group * stat + (group - width * shown.Length) / 2;
                for (var slot = 0; slot < shown.Length; slot++)
                {
                    var series = shown[slot];
                    var value = aValues[series][stat];
                    var ratio = value / Mathf.Max(0.001f, mDraft.Scales[stat]);
                    if (!PPUnitCreationValidator.IsFinite(ratio) || ratio < 0) ratio = 0;
                    overflow |= ratio > 1;
                    var height = plot.height * Mathf.Min(1, ratio);
                    var bar = new Rect(left + width * slot + 1, plot.yMax - height, width - 2, height);
                    EditorGUI.DrawRect(bar, aColors[series]);
                    if (ratio > 1) EditorGUI.DrawRect(new Rect(bar.x, plot.y - 3, bar.width, 3), Color.red);
                    GUI.Label(new Rect(bar.center.x - 30, bar.y - 15, 60, 14), value.ToString("G7"), valueStyle);
                }
                GUI.Label(new Rect(plot.x + group * stat, plot.yMax + 2, group, 18), PPUnitCreationDraft.StatNames[stat] + "（基準 " + mDraft.Scales[stat].ToString("G7") + "）", nameStyle);
            }
            if (overflow) GUI.Label(new Rect(rect.xMax - 300, rect.y, 300, 18), "基準超過あり（赤線の棒は上端で制限）", new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.UpperRight });
        }

        private void DrawFooter(Rect aRect)
        {
            GUILayout.BeginArea(aRect, EditorStyles.helpBox);
            if (mDraft.IsCreated)
            {
                GUILayout.Label("作成完了。下書きは生成結果として保持しています。", EditorStyles.boldLabel);
                mScroll[mScroll.Length - 2] = KeepChanged(() => EditorGUILayout.BeginScrollView(mScroll[mScroll.Length - 2]));
                foreach (var path in mDraft.CreatedPaths)
                    if (GUILayout.Button(path)) Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(path);
                KeepChanged(() => EditorGUILayout.EndScrollView());
                RecordRect("footerScroll");
            }
            else
            {
                // 同じイベントの途中で下の欄の数が変わらないよう、やり直すのは Layout のときだけ。最初の 1 回はどのイベントでも作る
                if (mValidation == null || Event.current.type == EventType.Layout && mValidatedRevision != mDraft.Revision)
                {
                    mValidation = PPUnitCreationValidator.Validate(mDraft);
                    mValidatedRevision = mDraft.Revision;
                }
                // 下の保存ボタンが押し出されないよう、一覧の高さを決めておく
                mScroll[mScroll.Length - 2] = KeepChanged(() => EditorGUILayout.BeginScrollView(mScroll[mScroll.Length - 2], GUILayout.Height(aRect.height - 44)));
                if (!string.IsNullOrEmpty(mError))
                {
                    EditorGUILayout.HelpBox(mError, MessageType.Error);
                    if (GUILayout.Button("入力エラーを閉じる（現在の下書きの値を使用）")) mError = null;
                }
                if (mValidation.IsSourceChanged) DrawSourceChanged();
                foreach (var message in mValidation.Errors) EditorGUILayout.HelpBox(message, MessageType.Error);
                foreach (var message in mValidation.Warnings) EditorGUILayout.HelpBox(message, MessageType.Warning);
                if (mDraft.IsEditing)
                {
                    // 保存は元アセットを上書きするため、書き換える・作成するアセットを事前に示す（Undo は非対応）
                    var lines = mValidation.Paths.Select(aPath => (File.Exists(aPath) ? "更新: " : "新規: ") + aPath)
                        .Concat(mValidation.CatalogPaths.Select(aPath => "カタログ登録: " + aPath));
                    GUILayout.Label("保存で書き換える・作成するアセット（Undo 不可）:\n" + string.Join("\n", lines), EditorStyles.wordWrappedLabel);
                    if (mDraft.SavedRevision >= 0) GUILayout.Label("最終保存: 更新 " + mDraft.SavedRevision + " の内容", EditorStyles.miniLabel);
                }
                else GUILayout.Label("生成予定: " + string.Join("\n", mValidation.Paths), EditorStyles.wordWrappedLabel);
                KeepChanged(() => EditorGUILayout.EndScrollView());
                RecordRect("footerScroll");
                using (new EditorGUI.DisabledScope(!mValidation.IsValid || !string.IsNullOrEmpty(mError) || EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    if (GUILayout.Button(mDraft.IsEditing ? "保存" : "ユニットと関連アセットを作成", GUILayout.Height(28)))
                    {
                        GUI.FocusControl(null);
                        try { PPUnitCreationService.Create(mDraft, mDraft.Revision, Guid.NewGuid().ToString("N")); mError = null; mHasUnsavedEdits = false; }
                        catch (Exception error) { mError = error.Message; Invalidate(); }
                    }
                }
            }
            GUILayout.EndArea();
        }

        // 編集元が読み込み後に変わったときの選択肢。今の編集元を読み直すか、入力を残して保存できるようにする
        private void DrawSourceChanged()
        {
            EditorGUILayout.BeginHorizontal();
            var reopen = GUILayout.Button("今の編集元を開き直す");
            var keep = GUILayout.Button("入力を残して続ける(違いを確かめる)");
            EditorGUILayout.EndHorizontal();
            if (!reopen && !keep) return;
            var lines = mDraft.DescribeSourceDifferences();
            var text = lines.Count == 0 ? "編集元と下書きの値に違いはありません。"
                : string.Join("\n", lines.Take(SourceDifferenceLines)) + (lines.Count > SourceDifferenceLines ? "\nほか " + (lines.Count - SourceDifferenceLines) + " 件" : "");
            if (reopen)
            {
                if (lines.Count == 0 || EditorUtility.DisplayDialog("ユニット作成", "下書きの次の入力を捨てて、今の編集元を読み直します(編集元 → 下書き)。\n\n" + text, "開き直す", "やめる"))
                    OpenExisting(mDraft.Source);
            }
            else if (EditorUtility.DisplayDialog("ユニット作成", "下書きの値を残します。保存すると、編集元は次のように変わります(編集元 → 下書き)。\n\n" + text, "入力を残す", "やめる"))
            {
                mDraft.AcceptSourceChange();
                mError = null;
                // 残した入力を、別のユニットへ切り替えるときに確かめるようにする
                if (lines.Count > 0) mHasUnsavedEdits = true;
            }
            GUIUtility.ExitGUI();
        }

        /* イベントハンドラ */

        private void OnInspectorUpdate() => Repaint();

        private void OnUndo() { if (mDraft != null && !mDraft.IsCreated) mDraft.Commit(); Invalidate(); }

        /* ヘルパー */

        // 表示の切替はウィンドウの状態なので、下書きの変更（更新番号の加算）として扱わない
        private static T KeepChanged<T>(Func<T> aDraw)
        {
            var changed = GUI.changed;
            var result = aDraw();
            GUI.changed = changed;
            return result;
        }

        private static void KeepChanged(Action aDraw)
        {
            var changed = GUI.changed;
            aDraw();
            GUI.changed = changed;
        }
    }
}
