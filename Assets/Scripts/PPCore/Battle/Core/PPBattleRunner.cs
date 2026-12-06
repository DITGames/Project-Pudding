/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPBattleRunner.cs
 * @author hqrse
 * @date 2026/08/02
 * @brief バトルの実行ランナー
 * =====================================*/

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using AttributeUtility;
using CustomConsole;

namespace PPCore
{
    // バトルの始まり方
    public enum PPBattleStartSource
    {
        // マップのマスから来た
        Map,
        // Editor のデバッグバトルから始めた
        DebugBattle,
        // シーンを単体で Play した
        Standalone,
    }

    // プッシャーとバトルを組み立てるエントリポイント（本番用）
    // パーティ生成は PPPartyFactory を経由し、プッシャーの読み込みを待ってからバトルを始める
    public class PPBattleRunner : MonoBehaviour
    {
        /* インスペクタ設定 */

        // ロード画面を出してプッシャーを準備する役。設定するとバトルの開始を読み込みの後まで待つ。未設定なら待たない
        [Header("プッシャー")]
        [Label("プッシャーの読み込み")]
        [SerializeField] private PPPusherLoader mPusherLoader;
        // 未設定なら、落ちたコインからユニットが生まれない
        [Label("コインとバトルの橋渡し")]
        [SerializeField] private PPCoinUnitBridge mCoinBridge;

        // ユニットが進む道。未設定なら道を使わない
        [Header("バトル画面")]
        [Label("バトルの道")]
        [SerializeField] private PPBattleField mField;
        // 味方と敵の拠点の真上に出す HP バー
        [Label("拠点の HP バー", true)]
        [SerializeField] private PPBattleBaseView[] mBaseViews = new PPBattleBaseView[0];

        // ユニットとビューを対応付けるバインダー
        [Header("UI")]
        [Label("バトルビューバインダー")]
        [SerializeField] private PPStageUnitViewBinder mBattleUnitViewBinder;
        // そのバトルで出てくる敵を画面の右に並べる。未設定なら出さない
        [Label("敵の一覧")]
        [SerializeField] private PPEnemyRosterView mEnemyRoster;

        // バトル中のメニューを開く入力。キー設定では変更できない
        [Header("インプット")]
        [Label("メニューを開く入力")]
        [SerializeField] private InputActionReference mOpenConfigAction;
        // 未設定なら、メニューを挟まずにキー設定を開く
        [Label("バトル中のメニュー")]
        [SerializeField] private PPBattlePauseMenuView mPauseMenu;
        // メニューが未設定のときに直接開く。メニューを使うときは、メニュー側のキー設定を使う
        [Label("キー設定")]
        [SerializeField] private PPInputConfigMenuView mConfigMenu;

        // マップのマスからもデバッグバトルからも来ずに、このシーンを単体で Play したときに使う
        [Header("単体で Play したとき")]
        // 並べた順にパーティを作る(最大 PPPartyFactory.MaxMembers 体)
        [Label("味方パーティ", true)]
        [SerializeField] private List<PPPartyMemberEntry> mAllyMembers = new();
        [Label("バトル定義")]
        [FormerlySerializedAs("mStageDefinition")]
        [SerializeField] private PPBattleDefinition mBattleDefinition;
        // マップのマスの階層の代わりに、出てくる敵の種類へレベルを割り振って近づける難易度。0 ならレベルを足さない
        [Label("目標難易度")]
        [Min(0f)]
        [SerializeField] private float mTargetDifficulty = 0f;
        // マップのマスの層の深さの代わりに、ウェーブの「層の深さ」の条件が比べる値(開始のマスが 0。マップの最初のバトルは 1)
        [Label("層の深さ")]
        [Min(0)]
        [SerializeField] private int mDepth = 1;
        // ウェーブの「エリート戦のとき」の条件と、出る敵の収集に使う。目標難易度は変えない
        [Label("エリート戦として遊ぶ")]
        [SerializeField] private bool mIsElite = false;
        // マップのマスの階層の「拠点HP倍率」の代わりに、敵拠点の HP(バトル定義の値)に掛ける倍率。1 なら掛けない
        [Label("敵拠点HPの倍率")]
        [Min(PPBaseHpScaleRange.MinScale)]
        [SerializeField] private float mEnemyBaseScale = 1f;

        // 決着してから、マップへ戻るか結果画面を出すまでの秒数
        [Header("ステージ")]
        [Label("決着後にマップへ戻るまでの秒数")]
        [Min(0f)]
        [SerializeField] private float mReturnToStageDelay = 2f;
        // ステージで負けたときと、ボスに勝ったときに出す。単体で Play したときは決着のたびに出す。未設定なら結果を出さずにタイトルへ戻る
        [Label("決着の結果画面")]
        [SerializeField] private PPBattleResultView mResultView;
        // 結果画面が未設定のときに戻るシーン。Build Profiles に登録したシーンの名前
        [Label("結果のあとに戻るシーン名")]
        [SerializeField] private string mTitleSceneName = "S_Title";

        // 攻撃が当たるたびにコンソールへ書き出すため、ユニットが多いと重くなる。調べるときだけ入れる
        [Header("デバッグ")]
        [Label("バトルのログを出す")]
        [SerializeField] private bool mOutputBattleLog = false;

        /* 状態 */

        // バトル進行を統括するマネージャ
        private BattleManager mBattleManager = new();
        // このバトルで戦うバトル定義。コンテキストを作るときに決める
        private PPBattleDefinition mBattle;
        // 目指す難易度。ボスのように手で決めたレベルで戦うときは負
        private float mBattleTargetDifficulty;
        // 手で決めたレベル(ボス)。割り振るときは null
        private Dictionary<PPUnitDefinition, int> mBattleFixedLevels;
        // 割り振った後(手で決めたときはその)の難易度。ウェーブを始めたときに決まる
        private float mBattleDifficulty;
        private int mBattleDepth;
        private bool mBattleIsElite;
        // 敵拠点の HP に掛ける倍率の範囲と、その中の位置(0〜1)。マップのマスは階層とマスから、デバッグバトル・単体の Play は 1 つの値(最小 = 最大)で決める
        private PPBaseHpScaleRange mEnemyBaseScaleRange = PPBaseHpScaleRange.One;
        private float mEnemyBaseRoll;
        private PPBattleStartSource mStartSource = PPBattleStartSource.Standalone;
        // 最初の分配先にするパーティの何番目(0 から。空き枠は数えない)。-1 ならバランス
        private int mInitialDistribution = PPCoinDistribution.BalanceIndex;
        // ウェーブの進行。バトル定義が無いバトルと、段階の形のウェーブでは null
        private PPWaveRunner mWaveRunner;
        // 段階の形のウェーブの進行。ノード形式のウェーブとバトル定義が無いバトルでは null
        private PPWaveLegacyRunner mLegacyWaveRunner;
        // このバトルで出てくる敵の種類(層の深さ・エリート戦の条件で始まり得る段階のもの)。ウェーブを始めたときに決まる
        private readonly List<PPUnitDefinition> mEnemyUnits = new();

        /* プロパティ */

        // プッシャーの読み込み中はまだバトルを組み立てていないため、Context が null
        public BattleManager BattleManager => mBattleManager;
        // ウェーブの進行。ノードの動きを読むのに使う。バトルを組み立てる前と、バトル定義が無いバトル・段階の形のウェーブでは null
        public PPWaveRunner WaveRunner => mWaveRunner;
        // 段階の形のウェーブの進行。ノード形式へ移すまでの間だけ使う
        public PPWaveLegacyRunner LegacyWaveRunner => mLegacyWaveRunner;
        // 戦っているバトル定義(無ければ null)と、始まり方・深さで割り振るレベル・層の深さ。Start の最初に決まる
        public PPBattleDefinition Battle => mBattle;
        public PPBattleStartSource StartSource => mStartSource;
        // 目指す難易度。手で決めたレベルで戦うときは負
        public float TargetDifficulty => mBattleTargetDifficulty;
        // 敵のレベルを決めた後の難易度(種類ごとの難易度ポイントの合計)
        public float Difficulty => mBattleDifficulty;
        public int Depth => mBattleDepth;
        public bool IsElite => mBattleIsElite;
        // 敵拠点の HP に掛けた倍率。掛けていなければ 1
        public float EnemyBaseScale => mEnemyBaseScaleRange.IsOne ? 1f : mEnemyBaseScaleRange.GetScale(mEnemyBaseRoll);
        // ウェーブの始まる条件が比べる、バトルの間変わらない性質(層の深さ・エリート戦か)
        public PPWaveBattleTraits Traits => new(mBattleDepth, mBattleIsElite);
        // このバトルで出てくる敵の種類(定義の並び順)。レベルは WaveRunner.Levels。ウェーブを始める前と、バトル定義が無いバトルでは空
        public IReadOnlyList<PPUnitDefinition> EnemyUnits => mEnemyUnits;

        /* Unity イベント */

        // パーティを作り、プッシャーの読み込みを待ってからバトルを開始して、最後にプッシャーを動かし始める
        IEnumerator Start()
        {
            var context = CreateContext();
            if (mPusherLoader != null) yield return mPusherLoader.Load();
            StartBattle(context);
            if (mPusherLoader != null) mPusherLoader.Begin();
        }

        // バトル専用の時計を進め、メニューの開閉を受け付ける
        void Update()
        {
            // プッシャーの読み込み中は、まだバトルを組み立てていない
            if (mBattleManager.Context == null) return;

            mBattleManager.AdvanceTime(Time.deltaTime);
            mWaveRunner?.Update();
            mLegacyWaveRunner?.Update();
            UpdateMenu();
        }

        /* 初期化・接続 */

        // 味方パーティと道を持つコンテキストを作り、戦うバトル定義を決める。敵はウェーブで道に出すため、敵パーティは空にする
        // マップのマスから来たときは持ち越した編成とマスのバトル定義・深さ・開始時の供給先で、Editor のデバッグバトルから始めたときはその設定で、
        // 単体で Play したときはインスペクタの設定で戦う
        private BattleContext CreateContext()
        {
            var stage = PPMapProgress.Current;
            var stageBattle = stage?.PendingBattle;
            var debugBattle = stageBattle == null ? PPDebugBattleLauncher.TakeRequested() : null;
            // 道があるバトルは、拠点の破壊で勝敗を決める
            var context = new BattleContext() { Rules = new PPBattleRules { ResultChecker = new PPBaseResultChecker() } };
            context.EnemyParty = new PPBattleParty(BattleSide.Enemy, new List<BattleUnit>());
            if (stageBattle != null)
            {
                context.AllyParty = stage.CreateAllyParty();
                mBattle = stageBattle.Battle;
                // ボスは手で決めたレベル、ほかは階層の通常戦・エリートの難易度へ割り振る
                bool isBoss = stageBattle.Type == PPMapNodeType.Boss;
                mBattleFixedLevels = isBoss ? stage.Definition.GetBossLevels() : null;
                mBattleTargetDifficulty = isBoss ? -1f : stage.Definition.GetTargetDifficulty(stageBattle.Depth, stageBattle.Type);
                mBattleDepth = stageBattle.Depth;
                mBattleIsElite = stageBattle.IsElite;
                mEnemyBaseScaleRange = stage.Definition.GetEnemyBaseScale(stageBattle.Depth, stageBattle.Type);
                mEnemyBaseRoll = stage.GetNodeRoll(stageBattle.Node);
                mInitialDistribution = stage.GetStartMemberIndex();
            }
            else if (debugBattle != null)
            {
                context.AllyParty = debugBattle.CreateAllyParty();
                mBattle = debugBattle.Battle;
                mBattleTargetDifficulty = debugBattle.TargetDifficulty;
                mBattleDepth = debugBattle.Depth;
                mBattleIsElite = debugBattle.IsElite;
                mEnemyBaseScaleRange = new PPBaseHpScaleRange(debugBattle.EnemyBaseScale, debugBattle.EnemyBaseScale);
            }
            else
            {
                context.AllyParty = PPPartyFactory.CreateFromMembers(mAllyMembers, BattleSide.Ally);
                mBattle = mBattleDefinition;
                mBattleTargetDifficulty = mTargetDifficulty;
                mBattleDepth = mDepth;
                mBattleIsElite = mIsElite;
                mEnemyBaseScaleRange = new PPBaseHpScaleRange(mEnemyBaseScale, mEnemyBaseScale);
            }
            // 道の長さはバトル定義のもの。道の状態と表示は、この長さで作る
            if (mField != null)
            {
                if (mBattle != null) mField.SetLength(mBattle.FieldLength);
                context.Field = new PPBattleFieldState(mField.Length, mField.BaseFrontDistance, mField.KnockbackDistance, mField.KnockbackSpeed);
            }
            mStartSource = stageBattle != null ? PPBattleStartSource.Map : debugBattle != null ? PPBattleStartSource.DebugBattle : PPBattleStartSource.Standalone;
            string source = stageBattle != null ? "マップのマス" : debugBattle != null ? "デバッグバトル" : "単体の Play";
            CustomConsoleLog.Log("Battle", $"バトル: {source}。バトル定義={(mBattle != null ? mBattle.name : "なし")} 目標難易度={(mBattleFixedLevels != null ? "手で決めたレベル" : mBattleTargetDifficulty.ToString("0.#"))} 層の深さ={mBattleDepth} エリート戦={mBattleIsElite} 道の長さ={(mField != null ? mField.Length : 0f)} 敵拠点HP={DescribeEnemyBaseHp()}");
            return context;
        }

        // バトルを開始して道の両端に拠点を置き、View とコインの橋渡しを接続する
        // 最後に、編成の味方を閲覧済みにし、敵は道に出たときに閲覧済みにするよう繋いで、敵の一覧を出す
        private void StartBattle(BattleContext aContext)
        {
            mBattleManager = new BattleManager { TimeProvider = () => Time.time };
            if (mOpenConfigAction != null) mOpenConfigAction.action.Enable();

            var stage = PPMapProgress.Current;
            bool isStageBattle = stage?.PendingBattle != null;
            if (isStageBattle) mBattleManager.OnBattleEnded += r => StartCoroutine(ReturnToStage(stage, r));
            else mBattleManager.OnBattleEnded += r => StartCoroutine(ShowStandaloneResult(r));
            // 出さないときは、履歴を溜め続ける既定のロガーも外す
            if (mOutputBattleLog) PPBattleLogBinder.Bind(mBattleManager);
            else mBattleManager.Logger = null;
            mBattleManager.StartBattle(aContext);
            PlaceBases();
            mBattleUnitViewBinder.Bind(mBattleManager);
            if (mCoinBridge != null) mCoinBridge.Bind(mBattleManager, aContext.AllyParty, mInitialDistribution);
            StartWaves();
            // 閲覧済みの記録は、バトルの組み立てと View・ウェーブの購読を妨げないよう最後に繋ぐ。最初の敵はこの後の Update で出る
            MarkAlliesSeen(aContext.AllyParty);
            mBattleManager.OnFieldUnitSpawned += MarkSpawnedEnemySeen;
            if (mEnemyRoster != null) mEnemyRoster.Bind(mEnemyUnits, mWaveRunner?.Levels ?? mLegacyWaveRunner?.Levels);
        }

        // 道の両端に拠点を置き、HP バーを繋ぐ。味方の拠点は ResolveAllyBase、敵の拠点は ResolveEnemyBase で決める
        private void PlaceBases()
        {
            if (mBattleManager.Context?.Field == null) return;
            mBattleManager.SetFieldBase(ResolveAllyBase().CreateRuntimeUnit("AllyBase", "味方の拠点"), BattleSide.Ally);
            mBattleManager.SetFieldBase(ResolveEnemyBase().CreateRuntimeUnit("EnemyBase", "敵の拠点"), BattleSide.Enemy);
            foreach (var view in mBaseViews)
            {
                if (view != null) view.Bind(mBattleManager);
            }
        }

        // バトル定義のウェーブを始める。出てくる敵の種類を層の深さ・エリート戦の条件で集め、そのレベルを決める
        // 敵は敵拠点の近くに出すが、拠点の前で止まっている味方より左には出さない
        private void StartWaves()
        {
            var field = mBattleManager.Context?.Field;
            if (field == null) return;
            if (mBattle == null)
            {
                CustomConsoleLog.Warning("Battle", "バトル定義が無いため、敵を出しません。PPBattleRunner の「バトル定義」を割り当てるか、マップかデバッグバトルから始めてください", this);
                return;
            }
            float position = Mathf.Max(field.Length - mField.EnemySpawnDistance, field.GetStopLine(BattleSide.Ally));
            mEnemyUnits.Clear();
            mEnemyUnits.AddRange(mBattle.Wave.CollectUnits(Traits));
            var levels = ResolveEnemyLevels(mEnemyUnits);
            if (mBattle.Wave.UsesGraph) mWaveRunner = new PPWaveRunner(mBattle.Wave, mBattleManager, position, levels, Traits);
            else mLegacyWaveRunner = new PPWaveLegacyRunner(mBattle.Wave, mBattleManager, position, levels, Traits);
            var summary = new System.Text.StringBuilder();
            foreach (var pair in levels) summary.Append($" {pair.Key.DisplayName} Lv{pair.Value}");
            int excluded = mBattle.Wave.CollectUnits().Count - mEnemyUnits.Count;
            if (excluded > 0) summary.Append($"(条件で出ない種類 {excluded} を除く)");
            CustomConsoleLog.Log("Battle", $"ウェーブ: 難易度 {mBattleDifficulty:0.#}(目標 {(mBattleFixedLevels != null ? "手で決めたレベル" : mBattleTargetDifficulty.ToString("0.#"))}){summary}");
        }

        // 味方拠点の設定。全バトル共通の既定(PPRuntimeSettings)を返す。プレイ中の一時強化や報酬の恒久強化は、ここで既定に重ねた新しい設定を返す
        protected virtual PPBaseSettings ResolveAllyBase() => PPRuntimeSettings.Current.AllyBase;

        // 敵拠点の設定。バトル定義の HP に倍率を掛けた新しい設定を返す(定義のアセットは書き換えない)。倍率を掛けないときは定義の設定のまま
        protected virtual PPBaseSettings ResolveEnemyBase()
        {
            var settings = mBattle != null ? mBattle.EnemyBase : new PPBaseSettings(20000f);
            if (mEnemyBaseScaleRange.IsOne) return settings;
            return new PPBaseSettings(mEnemyBaseScaleRange.Evaluate(settings.MaxHp, mEnemyBaseRoll));
        }

        // 出てくる敵の種類ごとのレベルを決める。手で決めたレベルがあればそれを、無ければ目標の難易度へ割り振る
        private Dictionary<PPUnitDefinition, int> ResolveEnemyLevels(List<PPUnitDefinition> aUnits)
        {
            if (mBattleFixedLevels != null)
            {
                var levels = new Dictionary<PPUnitDefinition, int>();
                mBattleDifficulty = 0f;
                foreach (var unit in aUnits)
                {
                    if (unit == null) continue;
                    levels[unit] = mBattleFixedLevels.GetValueOrDefault(unit, 1);
                    mBattleDifficulty += unit.EvaluateDifficultyPoint(levels[unit]);
                }
                return levels;
            }
            return PPWaveLevelAllocator.Allocate(aUnits, mBattleTargetDifficulty, mBattleManager.Context.Rules.RandomProvider,
                PPRuntimeSettings.Current.Difficulty.AllocationDecay, out mBattleDifficulty);
        }

        /* 操作 */

        // メニューの開閉を受け付ける。メニューが未設定なら、キー設定を直接開閉する
        private void UpdateMenu()
        {
            bool canOpen = WasPressed(mOpenConfigAction) && mBattleManager.StateMachine.Current != BattleState.BattleEnd;
            if (mPauseMenu != null)
            {
                if (canOpen && !mPauseMenu.IsOpen) mPauseMenu.Open(mBattleManager);
                return;
            }

            if (mConfigMenu != null && canOpen) mConfigMenu.Toggle(mBattleManager);
        }

        // 決着をステージの進行状態へ反映し、少し待ってから次へ進む。勝って続けるならマップのシーンへ戻り、
        // 負けたときとボスに勝ったときは結果画面を出す(決定でタイトルへ戻る)
        // メニューを開いたまま決着して timeScale が 0 のまま残っても待てるよう、待ち時間は timeScale に左右されない時間で数える
        private IEnumerator ReturnToStage(PPMapProgress aStage, BattleResult aResult)
        {
            string returnScene = aStage.ReturnSceneName;
            string stageName = aStage.Definition.DisplayName;
            int floor = aStage.PendingBattle != null ? aStage.PendingBattle.Node.x : 0;
            var outcome = aStage.ResolveBattle(aResult.Type);
            CustomConsoleLog.Log("Battle", outcome == PPMapBattleOutcome.Continue
                ? $"決着: {aResult.Type}。{mReturnToStageDelay} 秒後に {returnScene} へ戻る"
                : $"決着: {aResult.Type}。{mReturnToStageDelay} 秒後に結果を出す ({outcome})");

            yield return new WaitForSecondsRealtime(mReturnToStageDelay);
            if (outcome != PPMapBattleOutcome.Continue && mResultView != null)
            {
                mResultView.Open(outcome, aResult.Type, stageName, floor);
                yield break;
            }
            if (outcome != PPMapBattleOutcome.Continue)
            {
                CustomConsoleLog.Warning("Battle", $"決着の結果画面が未設定のため、結果を出さずに {mTitleSceneName} へ戻ります。PPBattleRunner の「決着の結果画面」を割り当ててください");
                PPMapStartSelection.Clear();
                returnScene = mTitleSceneName;
            }
            // 次のバトルでプッシャーの物理が止まったままにならないよう、時間の流れを戻してから移る
            Time.timeScale = 1f;
            PPSceneTransition.Load(returnScene);
        }

        // ステージを通さずに Play したときの決着。少し待ってから結果画面を出す(決定でタイトルへ戻る)
        private IEnumerator ShowStandaloneResult(BattleResult aResult)
        {
            CustomConsoleLog.Log("Battle", $"決着: {aResult.Type}。{mReturnToStageDelay} 秒後に結果を出す");
            yield return new WaitForSecondsRealtime(mReturnToStageDelay);
            if (mResultView == null)
            {
                CustomConsoleLog.Warning("Battle", "決着の結果画面が未設定のため、結果を出しません。PPBattleRunner の「決着の結果画面」を割り当ててください", this);
                yield break;
            }
            mResultView.OpenBattleResult(aResult.Type);
        }

        /* ヘルパー */

        // ログに出す敵拠点の HP。倍率を掛けたときは「結果(基準×倍率)」
        private string DescribeEnemyBaseHp()
        {
            float baseHp = mBattle != null ? mBattle.EnemyBase.MaxHp : 20000f;
            if (mEnemyBaseScaleRange.IsOne) return $"{baseHp:0}";
            return $"{mEnemyBaseScaleRange.Evaluate(baseHp, mEnemyBaseRoll):0}({baseHp:0}×{EnemyBaseScale:0.###})";
        }

        // 編成の味方をまとめて閲覧済みにする(保存は増えたときに 1 回)
        private static void MarkAlliesSeen(BattleParty aParty)
        {
            if (aParty == null) return;
            var units = new List<PPUnitDefinition>();
            foreach (var member in aParty.ActiveMembers)
            {
                if (member?.SourceDefinition is PPUnitDefinition definition) units.Add(definition);
            }
            PPUserDataStore.MarkUnitsSeen(units);
        }

        // 道に出た敵を閲覧済みにする。拠点は道に出ないため来ない
        private static void MarkSpawnedEnemySeen(PPFieldUnit aUnit)
        {
            if (aUnit.Side != BattleSide.Enemy || aUnit.Definition == null || PPUserDataStore.IsUnitSeen(aUnit.Definition)) return;
            PPUserDataStore.MarkUnitsSeen(new[] { aUnit.Definition });
        }

        private static bool WasPressed(InputActionReference aAction) => aAction != null && aAction.action.WasPressedThisFrame();
    }
}
