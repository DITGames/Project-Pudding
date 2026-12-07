/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveRunner.cs
 * @author hqrse
 * @date 2026/11/24
 * @brief ウェーブの進行(開始から線をたどる・待機の条件・分岐・スポーンでの敵の出現)と履歴・実行中の様子の読み取り、マスの深さによるレベルの割り振り
 * =====================================*/

using System;
using System.Collections.Generic;
using CustomConsole;
using UnityEngine;

namespace PPCore
{
    // 目標の難易度に向けて、出てくる敵の種類へレベルを割り振る。難易度は種類ごとの難易度ポイントの合計
    public static class PPWaveLevelAllocator
    {
        /* 定数 */

        // 割り振るレベルの上限と、繰り返しの上限。設定の誤りで終わらなくならないようにする
        public const int MaxLevel = 999;
        private const int MaxSteps = 100000;

        /* 操作 */

        // すべての種類を Lv1 から始め、重みで選んだ種類を +1 レベルする。選ばれた種類の重みには aDecay を掛けて正規化し直し、
        // 同じ種類に偏りにくくする。合計が目標に届くまで繰り返し、最後の 1 回で目標を越えるときは、越える前と後の近い方で止める
        // 種類ごとのレベル(1 以上)を返す。aAchieved は割り振った後の合計
        public static Dictionary<PPUnitDefinition, int> Allocate(IReadOnlyList<PPUnitDefinition> aUnits, float aTarget, IRandomProvider aRandom, float aDecay, out float aAchieved)
        {
            var levels = new Dictionary<PPUnitDefinition, int>();
            var units = new List<PPUnitDefinition>();
            foreach (var unit in aUnits)
            {
                if (unit == null || levels.ContainsKey(unit)) continue;
                levels[unit] = 1;
                units.Add(unit);
            }
            float total = 0f;
            foreach (var unit in units) total += unit.EvaluateDifficultyPoint(1);
            aAchieved = total;
            if (units.Count == 0) return levels;

            var weights = new float[units.Count];
            for (int i = 0; i < weights.Length; i++) weights[i] = 1f / weights.Length;
            for (int step = 0; step < MaxSteps && total < aTarget; step++)
            {
                int index = Pick(weights, aRandom);
                if (index < 0) break;
                var unit = units[index];
                int level = levels[unit];
                if (level >= MaxLevel)
                {
                    // これ以上上げられない種類は選ばない
                    weights[index] = 0f;
                    Normalize(weights);
                    continue;
                }
                float next = total - unit.EvaluateDifficultyPoint(level) + unit.EvaluateDifficultyPoint(level + 1);
                if (next >= aTarget)
                {
                    if (next - aTarget < aTarget - total)
                    {
                        levels[unit] = level + 1;
                        total = next;
                    }
                    break;
                }
                levels[unit] = level + 1;
                total = next;
                weights[index] *= Mathf.Clamp01(aDecay);
                Normalize(weights);
            }
            aAchieved = total;
            return levels;
        }

        /* ヘルパー */

        // 重みの比で 1 つ選ぶ。重みがすべて 0 なら -1
        private static int Pick(float[] aWeights, IRandomProvider aRandom)
        {
            float sum = 0f;
            foreach (var weight in aWeights) sum += weight;
            if (sum <= 0f) return -1;
            float roll = aRandom.NextFloat() * sum;
            int last = -1;
            for (int i = 0; i < aWeights.Length; i++)
            {
                if (aWeights[i] <= 0f) continue;
                last = i;
                roll -= aWeights[i];
                if (roll < 0f) return i;
            }
            // 合計が丸めでわずかに届かないときは、最後に重みのある種類にする
            return last;
        }

        // 合計が 1 になるようにそろえる。すべて 0 ならそのまま
        private static void Normalize(float[] aWeights)
        {
            float sum = 0f;
            foreach (var weight in aWeights) sum += weight;
            if (sum <= 0f) return;
            for (int i = 0; i < aWeights.Length; i++) aWeights[i] /= sum;
        }
    }

    // バトル 1 回分のウェーブの進行。開始ノードから線をたどり、待機ノードを条件で進め、スポーンノードで敵を出す
    // バトル専用の時計で進めるため、メニューを開いている間は止まる。出来事は履歴に残し、実行中の様子は読み取りの口で読める
    public class PPWaveRunner
    {
        /* 内部型 */

        // 待機ノード 1 つ分の実行中の状態
        private class WaitState
        {
            public readonly PPWaveWaitNode Node;
            public bool IsWaiting;
            public int ReachCount;
            // 待ち始めた時刻と、待ち始めた時点で各拠点がダメージを受けていた回数・各陣営のユニットが道に出ていた数
            public float ArmedTime;
            public int AllyDamageCountAtArm;
            public int EnemyDamageCountAtArm;
            public int AllySpawnCountAtArm;
            public int EnemySpawnCountAtArm;
            // 行ごとの「1 度だけ」を使ったか
            public readonly bool[] IsConditionUsed;
            // 行ごとの、進んだ時点ですでに全滅していた対象の回の番号。同じ全滅では 2 度進まない
            public readonly int[] LastWipedRunNumber;
            public int FiredFrame = -1;
            public int FireCount;
            public int LastGroupIndex = NotStarted;

            public WaitState(PPWaveWaitNode aNode)
            {
                Node = aNode;
                IsConditionUsed = new bool[aNode.Conditions.Count];
                LastWipedRunNumber = new int[aNode.Conditions.Count];
            }
        }

        // 分岐ノード 1 つ分の実行中の状態
        private class BranchState
        {
            public readonly PPWaveBranchNode Node;
            public int ReachCount;
            public int YesCount;
            public int NoCount;
            public int LastGroupIndex = NotStarted;

            public BranchState(PPWaveBranchNode aNode) => Node = aNode;
        }

        // スポーンノード 1 つ分の実行中の状態
        private class SpawnState
        {
            public readonly PPWaveSpawnNode Node;
            public int ReachCount;
            // たどり着いて、次の判定で出し始める予定か。同じフレームのうちに何度たどり着いても(出し始めた後も)1 回にまとめる
            public bool IsPending;
            // 出し始めの予定を入れたノード(開始・待機・分岐・スポーン)
            public string PendingSourceId;
            public int StartedFrame = -1;
            public int StartCount;
            public int RunningCount;
            public int SpawnedCount;
            public SpawnRun LatestRun;
            // 続けて出し始めたフレーム数。待ちのない繰り返しの警告に使う
            public int StartStreak;
            public bool IsLoopWarned;

            public SpawnState(PPWaveSpawnNode aNode) => Node = aNode;

            public bool IsOnceUsed => Node.IsOnce && StartCount > 0;
        }

        // スポーンの 1 回分。同じスポーンがまた出し始めたら、別の回として作る
        private class SpawnRun
        {
            public readonly SpawnState Owner;
            public readonly int Number;
            public readonly float StartTime;
            public readonly SpawnEntry[] Spawns;
            public readonly List<BattleUnit> SpawnedUnits = new();
            public bool IsFinishedNotified;
            public bool IsWipedNotified;

            public SpawnRun(SpawnState aOwner, int aNumber, float aStartTime)
            {
                Owner = aOwner;
                Number = aNumber;
                StartTime = aStartTime;
                var spawns = aOwner.Node.Spawns;
                Spawns = new SpawnEntry[spawns.Count];
                for (int i = 0; i < Spawns.Length; i++) Spawns[i] = new SpawnEntry(spawns[i], i, aStartTime);
            }

            public bool IsFinished
            {
                get
                {
                    foreach (var spawn in Spawns)
                    {
                        if (!spawn.IsFinished) return false;
                    }
                    return true;
                }
            }

            // 出し終えていて、出した敵が 1 体以上いて、すべて倒されているか
            public bool IsWiped
            {
                get
                {
                    if (!IsFinished || SpawnedUnits.Count == 0) return false;
                    foreach (var unit in SpawnedUnits)
                    {
                        if (unit.IsAlive) return false;
                    }
                    return true;
                }
            }
        }

        // 表の 1 行の敵を出す進み具合
        private class SpawnEntry
        {
            public readonly PPWaveSpawn Spawn;
            public readonly int Row;
            public float NextTime;
            public int SpawnedCount;

            public SpawnEntry(PPWaveSpawn aSpawn, int aRow, float aStartTime)
            {
                Spawn = aSpawn;
                Row = aRow;
                NextTime = aStartTime + (aSpawn?.FirstDelay ?? 0f);
            }

            public bool IsFinished => Spawn?.Unit == null || (!Spawn.IsInfinite && SpawnedCount >= Spawn.Count);
        }

        /* 定数 */

        // LastGroupIndex の値。条件なしで進んだ / まだ進んでいない
        public const int StartedWithoutCondition = -1;
        public const int NotStarted = -2;
        private const string LogTag = "Battle";
        private const float CompareEpsilon = 0.0001f;
        // 同じスポーンが続けてこのフレーム数だけ出し始めたら、待ちのない繰り返しとして警告する
        private const int LoopWarnFrames = 10;
        // 1 フレームにたどり着きを処理する上限。分岐だけの輪で終わらなくならないようにする
        private const int MaxReachesPerFrame = 10000;
        // 履歴に残す件数。超えたら古いものから捨てる
        private const int MaxHistory = 300;

        /* 状態 */

        private readonly PPWaveDefinition mWave;
        private readonly PPWaveGraph mGraph;
        private readonly BattleManager mManager;
        private readonly float mSpawnPosition;
        private readonly PPWaveBattleTraits mTraits;
        private readonly Dictionary<PPUnitDefinition, int> mLevels;
        // ノードの状態。定義の並び順
        private readonly List<WaitState> mWaits = new();
        private readonly List<SpawnState> mSpawns = new();
        private readonly Dictionary<string, WaitState> mWaitsById = new();
        private readonly Dictionary<string, BranchState> mBranchesById = new();
        private readonly Dictionary<string, SpawnState> mSpawnsById = new();
        // 出している最中か、まだ全滅し得る回
        private readonly List<SpawnRun> mRuns = new();
        // 1 回の判定で進む待機と満たした組の番号、出し始めるスポーン
        private readonly List<(WaitState State, int Group)> mFireBatch = new();
        private readonly List<SpawnState> mStartBatch = new();
        // 線の先として、まだ処理していないたどり着き(先のノード, たどり着かせたノード)。進んだ・出し始めたなどをまとめて処理したあとに入れた順に処理する
        private readonly List<(string TargetId, string SourceId)> mPendingReaches = new();
        // 出来事の履歴。古い順
        private readonly List<PPWaveHistoryEntry> mHistory = new();
        private int mFrame;
        private int mReachesThisFrame;
        private bool mIsReachLimitWarned;
        private int mAllyBaseDamageCount;
        private int mEnemyBaseDamageCount;
        // 道に出た各陣営のユニットの累計(倒されたものも含む。拠点は含まない)
        private int mAllySpawnCount;
        private int mEnemySpawnCount;

        /* プロパティ */

        public PPWaveDefinition Definition => mWave;
        public PPWaveGraph Graph => mGraph;
        // ユニットの種類ごとのレベル。載っていない種類は Lv1
        public IReadOnlyDictionary<PPUnitDefinition, int> Levels => mLevels;
        // 条件の「層の深さ」「エリート戦のとき」が比べる、バトルの間変わらない性質
        public PPWaveBattleTraits Traits => mTraits;
        // マップの層の深さ(開始のマスが 0)
        public int Depth => mTraits.Depth;
        public bool IsElite => mTraits.IsElite;
        public float Now => mManager.Context?.Clock.Now ?? 0f;
        // 待ち始め・待機の進み・分岐・出し始め・出し終え・全滅・一度きりで出さなかったことの履歴(古い順。新しい MaxHistory 件まで)
        public IReadOnlyList<PPWaveHistoryEntry> History => mHistory;

        /* イベント */

        // ノードにたどり着いたとき(ノード, たどり着かせたノードの識別子。バトル開始なら開始ノード)
        public event Action<PPWaveNode, string> OnNodeReached;
        // 待機ノードの条件が成り立って進んだとき(ノード, 満たした条件の組の番号。条件なしなら -1)
        public event Action<PPWaveWaitNode, int> OnWaitFired;
        // 分岐ノードで判定したとき(ノード, 「はい」か)
        public event Action<PPWaveBranchNode, bool> OnBranchEvaluated;
        // スポーンが出し始めたとき(ノード, 回の番号)
        public event Action<PPWaveSpawnNode, int> OnSpawnStarted;
        // スポーンの回が出し終えたとき(ノード, 回の番号)
        public event Action<PPWaveSpawnNode, int> OnSpawnFinished;
        // スポーンの回が出し終えたうえで全滅したとき(ノード, 回の番号)
        public event Action<PPWaveSpawnNode, int> OnSpawnWiped;
        // スポーンが敵を出したとき(ノード, 表の行の番号, 出したユニット)
        public event Action<PPWaveSpawnNode, int, BattleUnit> OnEnemySpawned;

        /* 生成 */

        // aSpawnPosition は敵を出す道の位置(味方拠点からの距離)。aLevels はユニットの種類ごとのレベル(載っていない種類は Lv1)、
        // aTraits は層の深さ・エリート戦の条件が比べる性質。作った時点で開始ノードから進む
        public PPWaveRunner(PPWaveDefinition aWave, BattleManager aManager, float aSpawnPosition, IReadOnlyDictionary<PPUnitDefinition, int> aLevels, PPWaveBattleTraits aTraits)
        {
            mWave = aWave;
            mGraph = aWave.Graph;
            mManager = aManager;
            mSpawnPosition = aSpawnPosition;
            mTraits = aTraits;
            mLevels = new Dictionary<PPUnitDefinition, int>();
            if (aLevels != null)
            {
                foreach (var pair in aLevels) mLevels[pair.Key] = Mathf.Max(1, pair.Value);
            }
            BuildStates();

            Follow(mGraph.Start.Id, PPWavePort.Out);
            FlushPendingReaches();

            aManager.OnBaseDamaged += (fieldBase, _) =>
            {
                if (fieldBase.Side == BattleSide.Ally) mAllyBaseDamageCount++;
                else mEnemyBaseDamageCount++;
            };
            aManager.OnFieldUnitSpawned += fieldUnit =>
            {
                if (fieldUnit.Side == BattleSide.Ally) mAllySpawnCount++;
                else mEnemySpawnCount++;
            };
        }

        // ノードの状態を作る。識別子が空・重なったノードは、線が取り違えられるため使わない
        private void BuildStates()
        {
            var ids = new HashSet<string> { mGraph.Start.Id };
            foreach (var node in mGraph.AllNodes)
            {
                if (node.Kind == PPWaveNodeKind.Start) continue;
                if (string.IsNullOrEmpty(node.Id) || !ids.Add(node.Id))
                {
                    CustomConsoleLog.Warning(LogTag, $"ウェーブ: {PPWaveNode.GetKindName(node.Kind)}「{node.Name}」の識別子が空か他と重なっているため、使いません。バトルエディタでノードを複製し直してください");
                    continue;
                }
                switch (node)
                {
                    case PPWaveWaitNode wait:
                        var waitState = new WaitState(wait);
                        mWaits.Add(waitState);
                        mWaitsById[wait.Id] = waitState;
                        break;
                    case PPWaveBranchNode branch:
                        mBranchesById[branch.Id] = new BranchState(branch);
                        break;
                    case PPWaveSpawnNode spawn:
                        var spawnState = new SpawnState(spawn);
                        mSpawns.Add(spawnState);
                        mSpawnsById[spawn.Id] = spawnState;
                        break;
                }
            }
        }

        /* 操作 */

        // 待っている待機を条件で進め、出す予定のスポーンを出し始め、始まっている回から時刻の来た敵を出す。決着後は何もしない
        public void Update()
        {
            if (mManager.Context == null || mManager.StateMachine.Current == BattleState.BattleEnd) return;
            mFrame++;
            mReachesThisFrame = 0;
            float now = Now;
            Step(now);
            UpdateRuns(now);
            Step(now);
        }

        // 待っている全待機の条件と出す予定のスポーンを先に集めてから、まとめて進め・出し始め、そのあとで線の先へたどり着かせる
        // 判定・進み・たどり着きを分けるため、同じフレームの結果はノードの並び順に左右されない。待ち始めた待機は同じフレームのうちにもう一度判定する
        // 1 つの待機は 1 フレームに 1 回まで進み、1 つのスポーンは同じフレームのたどり着きを 1 回にまとめて出し始めるため、待ちのない繰り返しでも止まる
        private void Step(float aNow)
        {
            do
            {
                mFireBatch.Clear();
                mStartBatch.Clear();
                foreach (var state in mWaits)
                {
                    if (!state.IsWaiting || state.FiredFrame == mFrame) continue;
                    int group = FindSatisfiedGroup(state);
                    if (group != NotStarted) mFireBatch.Add((state, group));
                }
                foreach (var state in mSpawns)
                {
                    if (state.IsPending && state.StartedFrame != mFrame) mStartBatch.Add(state);
                }
                foreach (var (state, group) in mFireBatch) Fire(state, group);
                foreach (var state in mStartBatch) StartSpawn(state, aNow);
                FlushPendingReaches();
            }
            while (mFireBatch.Count > 0 || mStartBatch.Count > 0);
        }

        // 出口 aPort から出る線の先を、たどり着かせる予定に入れる
        private void Follow(string aFromId, PPWavePort aPort)
        {
            foreach (var link in mGraph.GetLinks(aFromId, aPort)) mPendingReaches.Add((link.ToId, aFromId));
        }

        // 予定に入れたたどり着きを、入れた順に処理する。分岐の先は同じ処理の中で後ろに足す
        private void FlushPendingReaches()
        {
            for (int i = 0; i < mPendingReaches.Count; i++)
            {
                if (++mReachesThisFrame > MaxReachesPerFrame)
                {
                    if (!mIsReachLimitWarned) CustomConsoleLog.Warning(LogTag, "ウェーブ: 1 フレームのうちに分岐をたどり続けています。待ちのない繰り返しになっていないか、バトル定義のウェーブを確かめてください");
                    mIsReachLimitWarned = true;
                    break;
                }
                var (targetId, sourceId) = mPendingReaches[i];
                Reach(targetId, sourceId);
            }
            mPendingReaches.Clear();
        }

        // ノードにたどり着く。待機は待ち始め、スポーンは出し始めの予定に入れ、分岐はその場で判定して出口の先を予定に入れる
        private void Reach(string aTargetId, string aSourceId)
        {
            if (mWaitsById.TryGetValue(aTargetId ?? string.Empty, out var wait))
            {
                Arm(wait, aSourceId);
                OnNodeReached?.Invoke(wait.Node, aSourceId);
            }
            else if (mSpawnsById.TryGetValue(aTargetId ?? string.Empty, out var spawn))
            {
                spawn.ReachCount++;
                OnNodeReached?.Invoke(spawn.Node, aSourceId);
                if (spawn.IsOnceUsed)
                {
                    CustomConsoleLog.Verbose(LogTag, $"ウェーブ: 「{GetName(spawn.Node)}」は一度きりで、もう出したため出さない(時刻 {Now:F1})");
                    AddHistory(PPWaveHistoryKind.OnceSkipped, spawn.Node.Id, aSourceId, -1, 0);
                    return;
                }
                // 同じフレームのたどり着きは 1 回にまとめる。出し始めた後に来た分も、次のフレームへは回さない
                if (spawn.IsPending || spawn.StartedFrame == mFrame) return;
                spawn.IsPending = true;
                spawn.PendingSourceId = aSourceId;
            }
            else if (mBranchesById.TryGetValue(aTargetId ?? string.Empty, out var branch))
            {
                OnNodeReached?.Invoke(branch.Node, aSourceId);
                Evaluate(branch, aSourceId);
            }
        }

        // 待機を待ち始め、待ち始めた時刻・拠点の被ダメージ回数・ユニットの出た数を覚える。待っている途中なら、待ち始めをやり直す
        private void Arm(WaitState aState, string aSourceId)
        {
            aState.IsWaiting = true;
            aState.ReachCount++;
            aState.ArmedTime = Now;
            aState.AllyDamageCountAtArm = mAllyBaseDamageCount;
            aState.EnemyDamageCountAtArm = mEnemyBaseDamageCount;
            aState.AllySpawnCountAtArm = mAllySpawnCount;
            aState.EnemySpawnCountAtArm = mEnemySpawnCount;
            AddHistory(PPWaveHistoryKind.Armed, aState.Node.Id, aSourceId, -1, 0);
        }

        // 待機の条件が成り立ったので、待つのをやめて出口へ進む。満たした組の「1 度だけ」の行はすべて使用済みにする
        private void Fire(WaitState aState, int aGroupIndex)
        {
            aState.IsWaiting = false;
            var rows = aState.Node.Conditions;
            int groupStart = aGroupIndex >= 0 ? PPWaveConditionGroups.GetGroupStart(rows, aGroupIndex) : -1;
            int groupEnd = groupStart >= 0 ? PPWaveConditionGroups.GetGroupEnd(rows, groupStart) : -1;
            for (int i = Mathf.Max(0, groupStart); i < groupEnd; i++)
            {
                if (rows[i] != null && rows[i].IsOnce) aState.IsConditionUsed[i] = true;
            }
            RememberSeenWipes(aState);
            aState.FiredFrame = mFrame;
            aState.FireCount++;
            aState.LastGroupIndex = aGroupIndex;
            AddHistory(PPWaveHistoryKind.WaitFired, aState.Node.Id, null, aGroupIndex, 0);
            OnWaitFired?.Invoke(aState.Node, aGroupIndex);
            Follow(aState.Node.Id, PPWavePort.Out);
        }

        // 全滅の行(否定でないもの)ごとに、進んだ時点ですでに全滅していた対象の回を覚える。どの組で進んでも、同じ全滅ではもう進まない
        private void RememberSeenWipes(WaitState aState)
        {
            var conditions = aState.Node.Conditions;
            for (int i = 0; i < conditions.Count; i++)
            {
                if (conditions[i] == null || conditions[i].Kind != PPWaveStartKind.StageWiped || conditions[i].IsNegated) continue;
                if (mSpawnsById.TryGetValue(conditions[i].StageId ?? string.Empty, out var target) && target.LatestRun != null && target.LatestRun.IsWiped)
                {
                    aState.LastWipedRunNumber[i] = target.LatestRun.Number;
                }
            }
        }

        // 分岐の条件をその場で判定し、「はい」か「いいえ」の出口の先を予定に入れる
        private void Evaluate(BranchState aState, string aSourceId)
        {
            aState.ReachCount++;
            int group = FindSatisfiedGroup(aState.Node.Conditions, null);
            bool isYes = group != NotStarted;
            aState.LastGroupIndex = group;
            if (isYes) aState.YesCount++;
            else aState.NoCount++;
            AddHistory(isYes ? PPWaveHistoryKind.BranchYes : PPWaveHistoryKind.BranchNo, aState.Node.Id, aSourceId, isYes ? group : -1, 0);
            OnBranchEvaluated?.Invoke(aState.Node, isYes);
            Follow(aState.Node.Id, isYes ? PPWavePort.Yes : PPWavePort.No);
        }

        // スポーンの新しい回を出し始め、「出し始めたら」の先を予定に入れる
        private void StartSpawn(SpawnState aState, float aNow)
        {
            aState.IsPending = false;
            WarnIfLooping(aState);
            aState.StartedFrame = mFrame;
            aState.StartCount++;
            aState.RunningCount++;
            var run = new SpawnRun(aState, aState.StartCount, aNow);
            aState.LatestRun = run;
            mRuns.Add(run);

            CustomConsoleLog.Log(LogTag, $"ウェーブ: 「{GetName(aState.Node)}」を出し始める(時刻 {aNow:F1} {run.Number} 回目 きっかけ={DescribeCause(aState.PendingSourceId)})");
            AddHistory(PPWaveHistoryKind.Started, aState.Node.Id, aState.PendingSourceId, -1, run.Number);
            OnSpawnStarted?.Invoke(aState.Node, run.Number);
            Follow(aState.Node.Id, PPWavePort.Started);
        }

        // 同じスポーンが続けてフレームごとに出し始めていたら、待ちのない繰り返しとして 1 度だけ警告する
        private void WarnIfLooping(SpawnState aState)
        {
            aState.StartStreak = aState.StartedFrame == mFrame - 1 ? aState.StartStreak + 1 : 1;
            if (aState.IsLoopWarned || aState.StartStreak < LoopWarnFrames) return;
            aState.IsLoopWarned = true;
            CustomConsoleLog.Warning(LogTag, $"ウェーブ: スポーン「{GetName(aState.Node)}」が 1 フレームに 1 回ずつ出し始め続けています。待ちのない繰り返しになっていないか、バトル定義のウェーブを確かめてください");
        }

        // 始まっている回から時刻の来た敵を出し、出し終えた・全滅した回の出口の先を予定に入れる
        // 1 フレームの遅れでまとめて出さないよう、出すのは 1 行につき 1 フレームに 1 体まで
        private void UpdateRuns(float aNow)
        {
            int kept = 0;
            for (int i = 0; i < mRuns.Count; i++)
            {
                var run = mRuns[i];
                foreach (var spawn in run.Spawns)
                {
                    if (spawn.IsFinished || aNow < spawn.NextTime) continue;

                    var definition = spawn.Spawn.Unit;
                    var unit = PPUnitBuilder.CreateEnemyUnit(definition, mLevels.GetValueOrDefault(definition, 1));
                    spawn.SpawnedCount++;
                    spawn.NextTime = Mathf.Max(spawn.NextTime + spawn.Spawn.Interval, aNow);
                    if (mManager.SpawnFieldUnit(unit, BattleSide.Enemy, mSpawnPosition) == null) continue;
                    run.SpawnedUnits.Add(unit);
                    run.Owner.SpawnedCount++;
                    OnEnemySpawned?.Invoke(run.Owner.Node, spawn.Row, unit);
                }

                if (!run.IsFinishedNotified && run.IsFinished)
                {
                    run.IsFinishedNotified = true;
                    run.Owner.RunningCount--;
                    AddHistory(PPWaveHistoryKind.Finished, run.Owner.Node.Id, null, -1, run.Number);
                    OnSpawnFinished?.Invoke(run.Owner.Node, run.Number);
                    Follow(run.Owner.Node.Id, PPWavePort.Finished);
                }
                if (!run.IsWipedNotified && run.IsWiped)
                {
                    run.IsWipedNotified = true;
                    AddHistory(PPWaveHistoryKind.Wiped, run.Owner.Node.Id, null, -1, run.Number);
                    OnSpawnWiped?.Invoke(run.Owner.Node, run.Number);
                    Follow(run.Owner.Node.Id, PPWavePort.Wiped);
                }
                // 全滅を知らせた回と、1 体も出さずに出し終えた回は、もう見る必要がない
                if (run.IsWipedNotified || (run.IsFinishedNotified && run.SpawnedUnits.Count == 0)) continue;
                mRuns[kept++] = run;
            }
            mRuns.RemoveRange(kept, mRuns.Count - kept);
            FlushPendingReaches();
        }

        // 履歴に 1 件足す。上限を超えたら古いものを捨てる
        private void AddHistory(PPWaveHistoryKind aKind, string aNodeId, string aOtherNodeId, int aGroupIndex, int aRunNumber)
        {
            if (mHistory.Count >= MaxHistory) mHistory.RemoveAt(0);
            mHistory.Add(new PPWaveHistoryEntry(Now, aKind, aNodeId, aOtherNodeId, aGroupIndex, aRunNumber));
        }

        /* 評価・判定 */

        // 条件 1 行が、否定を含めて今成り立つか。aSpawnedCount は数え始めから、行の数えるユニットが道に出た数
        // 全滅の否定は「対象の最新の回が今全滅していない」で見る(同じ全滅で 2 度進まない決まりは、否定でない行だけに当てる)
        protected virtual bool IsConditionSatisfied(PPWaveStartCondition aCondition, float aArmedTime, int aDamageCountSinceArmed, int aLastWipedRunNumber, int aSpawnedCount)
        {
            bool isMet;
            switch (aCondition.Kind)
            {
                case PPWaveStartKind.Elapsed:
                    isMet = Now - aArmedTime >= aCondition.Seconds - CompareEpsilon;
                    break;
                case PPWaveStartKind.StageWiped:
                    bool isWiped = mSpawnsById.TryGetValue(aCondition.StageId ?? string.Empty, out var target) && target.LatestRun != null && target.LatestRun.IsWiped;
                    if (aCondition.IsNegated) return !isWiped;
                    isMet = isWiped && target.LatestRun.Number != aLastWipedRunNumber;
                    break;
                case PPWaveStartKind.BaseDamaged:
                    isMet = aDamageCountSinceArmed > 0;
                    break;
                case PPWaveStartKind.BaseHp:
                    isMet = GetBaseHpRatio(aCondition.Side) <= aCondition.Percent / 100f + CompareEpsilon;
                    break;
                case PPWaveStartKind.Depth:
                case PPWaveStartKind.Elite:
                    isMet = aCondition.IsStaticMet(mTraits);
                    break;
                case PPWaveStartKind.SpawnedCount:
                    isMet = aSpawnedCount >= aCondition.UnitCount;
                    break;
                default:
                    return false;
            }
            return isMet != aCondition.IsNegated;
        }

        // 待機の、上の組から見てすべての行が成り立つ最初の組の番号。条件が無ければ StartedWithoutCondition、どの組も満たさなければ NotStarted
        private int FindSatisfiedGroup(WaitState aState) => FindSatisfiedGroup(aState.Node.Conditions, aState);

        // aState が null なら分岐として、今たどり着いたものとして判定する(時間・被弾は 0、出現数はバトル開始から、全滅はどの回でも)
        private int FindSatisfiedGroup(IReadOnlyList<PPWaveStartCondition> aRows, WaitState aState)
        {
            if (aRows.Count == 0) return StartedWithoutCondition;
            int group = 0;
            for (int start = 0; start < aRows.Count; group++)
            {
                int end = PPWaveConditionGroups.GetGroupEnd(aRows, start);
                if (IsGroupSatisfied(aRows, aState, start, end)) return group;
                start = end;
            }
            return NotStarted;
        }

        private bool IsGroupSatisfied(IReadOnlyList<PPWaveStartCondition> aRows, WaitState aState, int aStart, int aEnd)
        {
            for (int i = aStart; i < aEnd; i++)
            {
                if (!IsRowSatisfied(aRows, aState, i)) return false;
            }
            return true;
        }

        // 行 aIndex が今成り立つか。待機の「1 度だけ」を使った行は(否定でも)成り立たない
        private bool IsRowSatisfied(IReadOnlyList<PPWaveStartCondition> aRows, WaitState aState, int aIndex)
        {
            var condition = aRows[aIndex];
            if (condition == null) return false;
            if (aState == null) return IsConditionSatisfied(condition, Now, 0, 0, GetSpawnedCount(null, condition));
            if (aIndex >= aState.IsConditionUsed.Length || aState.IsConditionUsed[aIndex]) return false;
            return IsConditionSatisfied(condition, aState.ArmedTime, GetDamageCountSinceArmed(aState, condition.Side), aState.LastWipedRunNumber[aIndex], GetSpawnedCount(aState, condition));
        }

        // 待ち始めてから、その陣営の拠点がダメージを受けた回数
        private int GetDamageCountSinceArmed(WaitState aState, BattleSide aSide)
            => aSide == BattleSide.Ally ? mAllyBaseDamageCount - aState.AllyDamageCountAtArm : mEnemyBaseDamageCount - aState.EnemyDamageCountAtArm;

        // 行の数えるユニットが、数え始めから道に出た数。aState が null(分岐)なら待ち始めから数える行は 0
        private int GetSpawnedCount(WaitState aState, PPWaveStartCondition aCondition)
        {
            bool isFromArm = aCondition.CountOrigin == PPWaveCountOrigin.Armed;
            if (isFromArm && aState == null) return 0;
            int ally = mAllySpawnCount - (isFromArm ? aState.AllySpawnCountAtArm : 0);
            int enemy = mEnemySpawnCount - (isFromArm ? aState.EnemySpawnCountAtArm : 0);
            return aCondition.UnitScope switch
            {
                PPWaveUnitScope.Ally => ally,
                PPWaveUnitScope.Enemy => enemy,
                _ => ally + enemy,
            };
        }

        /* 問い合わせ */

        // 識別子のノードの今の様子。見つからなければ IsValid が false
        public PPWaveNodeStatus GetStatus(string aNodeId)
        {
            string id = aNodeId ?? string.Empty;
            if (mWaitsById.TryGetValue(id, out var wait))
            {
                return new PPWaveNodeStatus(PPWaveNodeKind.Wait, wait.ReachCount, wait.IsWaiting, wait.ArmedTime, wait.FireCount, 0, 0, 0, wait.LastGroupIndex, false);
            }
            if (mSpawnsById.TryGetValue(id, out var spawn))
            {
                return new PPWaveNodeStatus(PPWaveNodeKind.Spawn, spawn.ReachCount, spawn.IsPending, 0f, spawn.StartCount, 0, spawn.RunningCount, spawn.SpawnedCount, NotStarted, spawn.IsOnceUsed);
            }
            if (mBranchesById.TryGetValue(id, out var branch))
            {
                return new PPWaveNodeStatus(PPWaveNodeKind.Branch, branch.ReachCount, false, 0f, branch.YesCount, branch.NoCount, 0, 0, branch.LastGroupIndex, false);
            }
            if (id == mGraph.Start.Id) return new PPWaveNodeStatus(PPWaveNodeKind.Start, 1, false, 0f, 1, 0, 0, 0, StartedWithoutCondition, false);
            return default;
        }

        // 識別子の待機・分岐の条件の行(番号は 0 から)の今の値と成り立ち。待機は最後に待ち始めた時点から、分岐は今たどり着いたとして見る
        // 読むだけで、判定には影響しない
        public PPWaveConditionProgress GetConditionProgress(string aNodeId, int aIndex)
        {
            if (!TryGetConditionRows(aNodeId, out var rows, out var state) || aIndex < 0 || aIndex >= rows.Count) return default;
            // 行の数が実行中に変わっても、状態の配列の外を読まない
            if (state != null && aIndex >= state.IsConditionUsed.Length) return default;
            var condition = rows[aIndex];
            if (condition == null) return default;

            float value = 0f;
            bool isSeenWipe = false;
            switch (condition.Kind)
            {
                case PPWaveStartKind.Elapsed:
                    value = state != null ? Now - state.ArmedTime : 0f;
                    break;
                case PPWaveStartKind.StageWiped:
                    var run = mSpawnsById.TryGetValue(condition.StageId ?? string.Empty, out var target) ? target.LatestRun : null;
                    value = run?.Number ?? 0;
                    isSeenWipe = state != null && run != null && run.IsWiped && run.Number == state.LastWipedRunNumber[aIndex];
                    break;
                case PPWaveStartKind.BaseDamaged:
                    value = state != null ? GetDamageCountSinceArmed(state, condition.Side) : 0f;
                    break;
                case PPWaveStartKind.BaseHp:
                    value = GetBaseHpRatio(condition.Side) * 100f;
                    break;
                case PPWaveStartKind.Depth:
                    value = mTraits.Depth;
                    break;
                case PPWaveStartKind.Elite:
                    value = mTraits.IsElite ? 1f : 0f;
                    break;
                case PPWaveStartKind.SpawnedCount:
                    value = GetSpawnedCount(state, condition);
                    break;
            }
            bool isUsed = state != null && state.IsConditionUsed[aIndex];
            return new PPWaveConditionProgress(true, IsRowSatisfied(rows, state, aIndex), isUsed, value, isSeenWipe);
        }

        // 識別子のスポーンの最新の回の様子。まだ出し始めていなければ番号 0
        public PPWaveRunStatus GetLatestRun(string aSpawnId)
        {
            if (!mSpawnsById.TryGetValue(aSpawnId ?? string.Empty, out var state) || state.LatestRun == null) return default;
            var run = state.LatestRun;
            int alive = 0;
            foreach (var unit in run.SpawnedUnits)
            {
                if (unit.IsAlive) alive++;
            }
            return new PPWaveRunStatus(run.Number, run.StartTime, run.IsFinished, run.IsWiped, run.SpawnedUnits.Count, alive);
        }

        // 識別子のスポーンの最新の回の、出す敵の表の行(番号は 0 から)の進み具合
        public PPWaveSpawnRowStatus GetLatestRunRow(string aSpawnId, int aRow)
        {
            if (!mSpawnsById.TryGetValue(aSpawnId ?? string.Empty, out var state) || state.LatestRun == null || aRow < 0 || aRow >= state.LatestRun.Spawns.Length) return default;
            var entry = state.LatestRun.Spawns[aRow];
            bool isInfinite = entry.Spawn != null && entry.Spawn.IsInfinite;
            int planned = entry.Spawn?.Unit == null || isInfinite ? 0 : entry.Spawn.Count;
            float toNext = entry.IsFinished ? 0f : Mathf.Max(0f, entry.NextTime - Now);
            return new PPWaveSpawnRowStatus(true, entry.SpawnedCount, planned, isInfinite, entry.IsFinished, toNext);
        }

        // 識別子の待機・分岐の条件の組(番号は 0 から)のすべての行が今成り立つか
        public bool IsGroupSatisfied(string aNodeId, int aGroupIndex)
        {
            if (!TryGetConditionRows(aNodeId, out var rows, out var state)) return false;
            int start = PPWaveConditionGroups.GetGroupStart(rows, aGroupIndex);
            return start >= 0 && IsGroupSatisfied(rows, state, start, PPWaveConditionGroups.GetGroupEnd(rows, start));
        }

        // 道に出た、その陣営のユニットの累計(倒されたものも含む。拠点は含まない)
        public int GetSpawnedCount(BattleSide aSide) => aSide == BattleSide.Ally ? mAllySpawnCount : mEnemySpawnCount;

        // その陣営の拠点の HP の割合(0〜1)。拠点が無ければ 1
        public float GetBaseHpRatio(BattleSide aSide)
        {
            var fieldBase = mManager.Context?.Field?.GetBase(aSide);
            return fieldBase != null ? fieldBase.Unit.Parameters.Hp.Ratio : 1f;
        }

        /* ヘルパー */

        private string GetName(PPWaveNode aNode) => mGraph.GetNodeName(aNode.Id);

        // 待機・分岐の条件の行と、待機ならその状態(分岐なら null)
        private bool TryGetConditionRows(string aNodeId, out IReadOnlyList<PPWaveStartCondition> aRows, out WaitState aState)
        {
            aRows = null;
            aState = null;
            string id = aNodeId ?? string.Empty;
            if (mWaitsById.TryGetValue(id, out aState))
            {
                aRows = aState.Node.Conditions;
                return true;
            }
            if (!mBranchesById.TryGetValue(id, out var branch)) return false;
            aRows = branch.Node.Conditions;
            return true;
        }

        // 出し始めのきっかけの文。待機から来たら満たした組の文、ほかは「条件なし」か来たノードの名前
        private string DescribeCause(string aSourceId)
        {
            if (!mWaitsById.TryGetValue(aSourceId ?? string.Empty, out var wait)) return aSourceId == mGraph.Start.Id ? "条件なし" : $"「{mGraph.GetNodeName(aSourceId)}」から";
            var rows = wait.Node.Conditions;
            int start = wait.LastGroupIndex >= 0 ? PPWaveConditionGroups.GetGroupStart(rows, wait.LastGroupIndex) : -1;
            if (start < 0) return "条件なし";
            string cause = PPWaveConditionGroups.DescribeGroup(rows, mGraph, start, PPWaveConditionGroups.GetGroupEnd(rows, start), false);
            return PPWaveConditionGroups.CountGroups(rows) > 1 ? $"組 {wait.LastGroupIndex + 1}: {cause}" : cause;
        }
    }
}
