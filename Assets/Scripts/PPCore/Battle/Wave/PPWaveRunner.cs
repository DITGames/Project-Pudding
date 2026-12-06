/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveRunner.cs
 * @author hqrse
 * @date 2026/11/24
 * @brief ウェーブの進行(段階の待ち・条件の組での始まり・行き先に沿った敵の出現)と履歴・実行中の様子の読み取り、マスの深さによるレベルの割り振り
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

    // 段階 1 つの、今の実行の様子。実行中の表示や検証で読む
    public readonly struct PPWaveStageStatus
    {
        /* プロパティ */

        public bool IsWaiting { get; }
        // 最後に待ち始めたバトルの時刻(秒)。待ち始めたことが無ければ 0
        public float ArmedTime { get; }
        // 始めた回数
        public int StartCount { get; }
        // 出している最中の回の数
        public int RunningCount { get; }
        // これまでに出した敵の数(すべての回の合計)
        public int SpawnedCount { get; }
        // 最後に始めたときに満たした条件の組の番号(0 から)。条件なしで始めたら -1、まだ始めていなければ -2
        public int LastGroupIndex { get; }

        /* 生成 */

        public PPWaveStageStatus(bool aIsWaiting, float aArmedTime, int aStartCount, int aRunningCount, int aSpawnedCount, int aLastGroupIndex)
        {
            IsWaiting = aIsWaiting;
            ArmedTime = aArmedTime;
            StartCount = aStartCount;
            RunningCount = aRunningCount;
            SpawnedCount = aSpawnedCount;
            LastGroupIndex = aLastGroupIndex;
        }
    }

    // バトル 1 回分のウェーブの進行。待っている段階を条件の組で始め、出し始め・出し終え・全滅で行き先の段階を待ち始めさせる
    // バトル専用の時計で進めるため、メニューを開いている間は止まる。出来事は履歴に残し、実行中の様子は読み取りの口で読める
    public class PPWaveRunner
    {
        /* 内部型 */

        // 段階 1 つ分の実行中の状態
        private class StageState
        {
            public readonly PPWaveStage Stage;
            public bool IsWaiting;
            // 待ち始めた時刻と、待ち始めた時点で各拠点がダメージを受けていた回数・各陣営のユニットが道に出ていた数
            public float ArmedTime;
            public int AllyDamageCountAtArm;
            public int EnemyDamageCountAtArm;
            public int AllySpawnCountAtArm;
            public int EnemySpawnCountAtArm;
            // 行ごとの「1 度だけ」を使ったか
            public readonly bool[] IsConditionUsed;
            // 行ごとの、段階が始まった時点ですでに全滅していた対象の回の番号。同じ全滅では 2 度始めない
            public readonly int[] LastWipedRunNumber;
            public int StartCount;
            public int RunningCount;
            public int SpawnedCount;
            public int LastGroupIndex = NotStarted;
            public SpawnRun LatestRun;
            public int StartedFrame = -1;
            // 続けて始めたフレーム数。待ちのない繰り返しの警告に使う
            public int StartStreak;
            public bool IsLoopWarned;

            public StageState(PPWaveStage aStage)
            {
                Stage = aStage;
                IsConditionUsed = new bool[aStage.StartConditions.Count];
                LastWipedRunNumber = new int[aStage.StartConditions.Count];
            }
        }

        // 段階の 1 回分。同じ段階がまた始まったら、別の回として作る
        private class SpawnRun
        {
            public readonly StageState Owner;
            public readonly int Number;
            public readonly float StartTime;
            public readonly SpawnEntry[] Spawns;
            public readonly List<BattleUnit> SpawnedUnits = new();
            public bool IsFinishedNotified;
            public bool IsWipedNotified;

            public SpawnRun(StageState aOwner, int aNumber, float aStartTime)
            {
                Owner = aOwner;
                Number = aNumber;
                StartTime = aStartTime;
                var spawns = aOwner.Stage.Spawns;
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

        // LastGroupIndex の値。条件なしで始めた / まだ始めていない
        public const int StartedWithoutCondition = -1;
        public const int NotStarted = -2;
        private const string LogTag = "Battle";
        private const float CompareEpsilon = 0.0001f;
        // 同じ段階が続けてこのフレーム数だけ始まったら、待ちのない繰り返しとして警告する
        private const int LoopWarnFrames = 10;
        // 履歴に残す件数。超えたら古いものから捨てる
        private const int MaxHistory = 300;

        /* 状態 */

        private readonly PPWaveDefinition mWave;
        private readonly BattleManager mManager;
        private readonly float mSpawnPosition;
        private readonly PPWaveBattleTraits mTraits;
        private readonly Dictionary<PPUnitDefinition, int> mLevels;
        // 段階の状態。定義の並び順
        private readonly List<StageState> mStates = new();
        private readonly Dictionary<string, StageState> mStatesById = new();
        // 出している最中か、まだ全滅し得る回
        private readonly List<SpawnRun> mRuns = new();
        // 1 回の判定で始める段階と、満たした組の番号
        private readonly List<(StageState State, int Group)> mStartBatch = new();
        // 行き先にされて、まだ待ち始めさせていない段階と、行き先にした段階。始まりや出し終えをまとめて処理したあとに待ち始めさせる
        private readonly List<(StageState Target, StageState Source)> mPendingArms = new();
        // 出来事の履歴。古い順
        private readonly List<PPWaveHistoryEntry> mHistory = new();
        private int mFrame;
        private int mAllyBaseDamageCount;
        private int mEnemyBaseDamageCount;
        // 道に出た各陣営のユニットの累計(倒されたものも含む。拠点は含まない)
        private int mAllySpawnCount;
        private int mEnemySpawnCount;

        /* プロパティ */

        public PPWaveDefinition Definition => mWave;
        // ユニットの種類ごとのレベル。載っていない種類は Lv1
        public IReadOnlyDictionary<PPUnitDefinition, int> Levels => mLevels;
        // 始まる条件の「層の深さ」「エリート戦のとき」が比べる、バトルの間変わらない性質
        public PPWaveBattleTraits Traits => mTraits;
        // マップの層の深さ(開始のマスが 0)
        public int Depth => mTraits.Depth;
        public bool IsElite => mTraits.IsElite;
        public float Now => mManager.Context?.Clock.Now ?? 0f;
        // 段階の待ち始め・始まり・出し終え・全滅・行き先へ進まなかったことの履歴(古い順。新しい MaxHistory 件まで)
        public IReadOnlyList<PPWaveHistoryEntry> History => mHistory;

        /* イベント */

        // 段階が待ち始めたとき(段階, 行き先にした段階。バトル開始なら null)
        public event Action<PPWaveStage, PPWaveStage> OnStageArmed;
        // 段階が始まったとき(段階, 満たした条件の組の番号。条件なしなら -1, 回の番号)
        public event Action<PPWaveStage, int, int> OnStageStarted;
        // 段階の回が出し終えたとき(段階, 回の番号)
        public event Action<PPWaveStage, int> OnStageFinished;
        // 段階の回が出し終えたうえで全滅したとき(段階, 回の番号)
        public event Action<PPWaveStage, int> OnStageWiped;
        // 段階が敵を出したとき(段階, 表の行の番号, 出したユニット)
        public event Action<PPWaveStage, int, BattleUnit> OnEnemySpawned;

        /* 生成 */

        // aSpawnPosition は敵を出す道の位置(味方拠点からの距離)。aLevels はユニットの種類ごとのレベル(載っていない種類は Lv1)、
        // aTraits は層の深さ・エリート戦の条件が比べる性質
        public PPWaveRunner(PPWaveDefinition aWave, BattleManager aManager, float aSpawnPosition, IReadOnlyDictionary<PPUnitDefinition, int> aLevels, PPWaveBattleTraits aTraits)
        {
            mWave = aWave;
            mManager = aManager;
            mSpawnPosition = aSpawnPosition;
            mTraits = aTraits;
            mLevels = new Dictionary<PPUnitDefinition, int>();
            if (aLevels != null)
            {
                foreach (var pair in aLevels) mLevels[pair.Key] = Mathf.Max(1, pair.Value);
            }
            BuildStates();

            foreach (var state in mStates)
            {
                if (state.Stage.WaitsFromBattleStart) Arm(state, null);
            }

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

        private void BuildStates()
        {
            var stages = mWave.Stages;
            for (int i = 0; i < stages.Count; i++)
            {
                var stage = stages[i];
                if (stage == null) continue;
                // 識別子が空・重なった段階は、行き先が取り違えられるため使わない
                if (string.IsNullOrEmpty(stage.Id) || mStatesById.ContainsKey(stage.Id))
                {
                    CustomConsoleLog.Warning(LogTag, $"ウェーブ: 段階 {i + 1}「{stage.Name}」の識別子が空か他と重なっているため、使いません。バトルエディタで段階を複製し直してください");
                    continue;
                }
                var state = new StageState(stage);
                mStates.Add(state);
                mStatesById[stage.Id] = state;
            }
        }

        /* 操作 */

        // 待っている段階を条件で始め、始まっている回から時刻の来た敵を出し、行き先を待ち始めさせる。決着後は何もしない
        public void Update()
        {
            if (mManager.Context == null || mManager.StateMachine.Current == BattleState.BattleEnd) return;
            mFrame++;
            float now = Now;
            StartSatisfiedStages(now);
            UpdateRuns(now);
            StartSatisfiedStages(now);
        }

        // 待っている全段階の条件を先に判定してから、満たした段階をまとめて始め、そのあとで行き先を待ち始めさせる
        // 判定・始まり・待ち始めを分けるため、同じフレームの結果は段階の並び順に左右されない。待ち始めた段階は同じフレームのうちにもう一度判定する
        // 1 つの段階は 1 フレームに 1 回までしか始めないため、待ちのない繰り返しでも止まる
        private void StartSatisfiedStages(float aNow)
        {
            do
            {
                mStartBatch.Clear();
                foreach (var state in mStates)
                {
                    if (!state.IsWaiting || state.StartedFrame == mFrame) continue;
                    int group = FindSatisfiedGroup(state);
                    if (group != NotStarted) mStartBatch.Add((state, group));
                }
                foreach (var (state, group) in mStartBatch) Start(state, group, aNow);
                FlushPendingArms();
            }
            while (mStartBatch.Count > 0);
        }

        // 段階を待ち始めさせ、待ち始めた時刻・拠点の被ダメージ回数・ユニットの出た数を覚える。待っている途中なら、待ち始めをやり直す
        private void Arm(StageState aState, StageState aSource)
        {
            aState.IsWaiting = true;
            aState.ArmedTime = Now;
            aState.AllyDamageCountAtArm = mAllyBaseDamageCount;
            aState.EnemyDamageCountAtArm = mEnemyBaseDamageCount;
            aState.AllySpawnCountAtArm = mAllySpawnCount;
            aState.EnemySpawnCountAtArm = mEnemySpawnCount;
            AddHistory(PPWaveHistoryKind.Armed, aState, aSource?.Stage.Id, -1, 0);
            OnStageArmed?.Invoke(aState.Stage, aSource?.Stage);
        }

        // 段階の新しい回を始め、「出し始めたら」の行き先を待ち始めさせる予定に入れる。始めた組の「1 度だけ」の行はすべて使用済みにする
        private void Start(StageState aState, int aGroupIndex, float aNow)
        {
            aState.IsWaiting = false;
            var rows = aState.Stage.StartConditions;
            int groupStart = aGroupIndex >= 0 ? PPWaveConditionGroups.GetGroupStart(rows, aGroupIndex) : -1;
            int groupEnd = groupStart >= 0 ? PPWaveConditionGroups.GetGroupEnd(rows, groupStart) : -1;
            for (int i = Mathf.Max(0, groupStart); i < groupEnd; i++)
            {
                if (rows[i] != null && rows[i].IsOnce) aState.IsConditionUsed[i] = true;
            }
            RememberSeenWipes(aState);
            WarnIfLooping(aState);
            aState.StartedFrame = mFrame;
            aState.StartCount++;
            aState.RunningCount++;
            aState.LastGroupIndex = aGroupIndex;
            var run = new SpawnRun(aState, aState.StartCount, aNow);
            aState.LatestRun = run;
            mRuns.Add(run);

            string cause = "条件なし";
            if (groupStart >= 0)
            {
                cause = PPWaveConditionGroups.DescribeGroup(mWave, aState.Stage, groupStart, groupEnd, false);
                if (PPWaveConditionGroups.CountGroups(rows) > 1) cause = $"組 {aGroupIndex + 1}: {cause}";
            }
            CustomConsoleLog.Log(LogTag, $"ウェーブ: 「{GetName(aState)}」を出し始める(時刻 {aNow:F1} {run.Number} 回目 きっかけ={cause})");
            AddHistory(PPWaveHistoryKind.Started, aState, null, aGroupIndex, run.Number);
            OnStageStarted?.Invoke(aState.Stage, aGroupIndex, run.Number);
            ApplyNexts(aState, PPWaveNextTiming.Started);
        }

        // 全滅の行(否定でないもの)ごとに、始まった時点ですでに全滅していた対象の回を覚える。どの組で始めても、同じ全滅ではもう始めない
        private void RememberSeenWipes(StageState aState)
        {
            var conditions = aState.Stage.StartConditions;
            for (int i = 0; i < conditions.Count; i++)
            {
                if (conditions[i] == null || conditions[i].Kind != PPWaveStartKind.StageWiped || conditions[i].IsNegated) continue;
                if (mStatesById.TryGetValue(conditions[i].StageId ?? string.Empty, out var target) && target.LatestRun != null && target.LatestRun.IsWiped)
                {
                    aState.LastWipedRunNumber[i] = target.LatestRun.Number;
                }
            }
        }

        // 同じ段階が続けてフレームごとに始まっていたら、待ちのない繰り返しとして 1 度だけ警告する
        private void WarnIfLooping(StageState aState)
        {
            aState.StartStreak = aState.StartedFrame == mFrame - 1 ? aState.StartStreak + 1 : 1;
            if (aState.IsLoopWarned || aState.StartStreak < LoopWarnFrames) return;
            aState.IsLoopWarned = true;
            CustomConsoleLog.Warning(LogTag, $"ウェーブ: 段階「{GetName(aState)}」が 1 フレームに 1 回ずつ始まり続けています。待ちのない繰り返しになっていないか、バトル定義のウェーブを確かめてください");
        }

        // 始まっている回から時刻の来た敵を出し、出し終えた・全滅した回の行き先へ進む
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
                    var unit = definition.CreateRuntimeUnit(mLevels.GetValueOrDefault(definition, 1));
                    spawn.SpawnedCount++;
                    spawn.NextTime = Mathf.Max(spawn.NextTime + spawn.Spawn.Interval, aNow);
                    if (mManager.SpawnFieldUnit(unit, BattleSide.Enemy, mSpawnPosition) == null) continue;
                    run.SpawnedUnits.Add(unit);
                    run.Owner.SpawnedCount++;
                    OnEnemySpawned?.Invoke(run.Owner.Stage, spawn.Row, unit);
                }

                if (!run.IsFinishedNotified && run.IsFinished)
                {
                    run.IsFinishedNotified = true;
                    run.Owner.RunningCount--;
                    AddHistory(PPWaveHistoryKind.Finished, run.Owner, null, -1, run.Number);
                    OnStageFinished?.Invoke(run.Owner.Stage, run.Number);
                    ApplyNexts(run.Owner, PPWaveNextTiming.Finished);
                }
                if (!run.IsWipedNotified && run.IsWiped)
                {
                    run.IsWipedNotified = true;
                    AddHistory(PPWaveHistoryKind.Wiped, run.Owner, null, -1, run.Number);
                    OnStageWiped?.Invoke(run.Owner.Stage, run.Number);
                    ApplyNexts(run.Owner, PPWaveNextTiming.Wiped);
                }
                // 全滅を知らせた回と、1 体も出さずに出し終えた回は、もう見る必要がない
                if (run.IsWipedNotified || (run.IsFinishedNotified && run.SpawnedUnits.Count == 0)) continue;
                mRuns[kept++] = run;
            }
            mRuns.RemoveRange(kept, mRuns.Count - kept);
            FlushPendingArms();
        }

        // 段階のそのときの行き先のうち、条件が成り立つものを、待ち始めさせる予定に入れる。条件はこの時点で判定する
        private void ApplyNexts(StageState aState, PPWaveNextTiming aTiming)
        {
            foreach (var next in aState.Stage.Nexts)
            {
                if (next == null || next.Timing != aTiming) continue;
                if (!mStatesById.TryGetValue(next.TargetId ?? string.Empty, out var target)) continue;
                if (!next.IsConditionMet(GetBaseHpRatio(next.Side)))
                {
                    CustomConsoleLog.Verbose(LogTag, $"ウェーブ: 「{GetName(aState)}」の行き先「{GetName(target)}」は条件が成り立たないため進まない(時刻 {Now:F1})");
                    AddHistory(PPWaveHistoryKind.NextSkipped, aState, target.Stage.Id, -1, 0);
                    continue;
                }
                mPendingArms.Add((target, aState));
            }
        }

        // 予定に入れた段階を、入れた順に待ち始めさせる
        private void FlushPendingArms()
        {
            foreach (var (target, source) in mPendingArms) Arm(target, source);
            mPendingArms.Clear();
        }

        // 履歴に 1 件足す。上限を超えたら古いものを捨てる
        private void AddHistory(PPWaveHistoryKind aKind, StageState aState, string aOtherStageId, int aGroupIndex, int aRunNumber)
        {
            if (mHistory.Count >= MaxHistory) mHistory.RemoveAt(0);
            mHistory.Add(new PPWaveHistoryEntry(Now, aKind, aState.Stage.Id, aOtherStageId, aGroupIndex, aRunNumber));
        }

        /* 評価・判定 */

        // 待っている段階の条件 1 行が、否定を含めて今成り立つか。aSpawnedCount は数え始めから、行の数えるユニットが道に出た数
        // 全滅の否定は「対象の最新の回が今全滅していない」で見る(同じ全滅で 2 度始めない決まりは、否定でない行だけに当てる)
        protected virtual bool IsConditionSatisfied(PPWaveStartCondition aCondition, float aArmedTime, int aDamageCountSinceArmed, int aLastWipedRunNumber, int aSpawnedCount)
        {
            bool isMet;
            switch (aCondition.Kind)
            {
                case PPWaveStartKind.Elapsed:
                    isMet = Now - aArmedTime >= aCondition.Seconds - CompareEpsilon;
                    break;
                case PPWaveStartKind.StageWiped:
                    bool isWiped = mStatesById.TryGetValue(aCondition.StageId ?? string.Empty, out var target) && target.LatestRun != null && target.LatestRun.IsWiped;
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

        // 上の組から見て、すべての行が成り立つ最初の組の番号を返す。条件が無ければ StartedWithoutCondition、どの組も満たさなければ NotStarted
        private int FindSatisfiedGroup(StageState aState)
        {
            var rows = aState.Stage.StartConditions;
            if (rows.Count == 0) return StartedWithoutCondition;
            int group = 0;
            for (int start = 0; start < rows.Count; group++)
            {
                int end = PPWaveConditionGroups.GetGroupEnd(rows, start);
                if (IsGroupSatisfied(aState, start, end)) return group;
                start = end;
            }
            return NotStarted;
        }

        private bool IsGroupSatisfied(StageState aState, int aStart, int aEnd)
        {
            for (int i = aStart; i < aEnd; i++)
            {
                if (!IsConditionSatisfied(aState, i)) return false;
            }
            return true;
        }

        // 行 aIndex が今成り立つか。「1 度だけ」を使った行は(否定でも)成り立たない
        private bool IsConditionSatisfied(StageState aState, int aIndex)
        {
            var condition = aState.Stage.StartConditions[aIndex];
            if (condition == null || aState.IsConditionUsed[aIndex]) return false;
            return IsConditionSatisfied(condition, aState.ArmedTime, GetDamageCountSinceArmed(aState, condition.Side), aState.LastWipedRunNumber[aIndex], GetSpawnedCount(aState, condition));
        }

        // 待ち始めてから、その陣営の拠点がダメージを受けた回数
        private int GetDamageCountSinceArmed(StageState aState, BattleSide aSide)
            => aSide == BattleSide.Ally ? mAllyBaseDamageCount - aState.AllyDamageCountAtArm : mEnemyBaseDamageCount - aState.EnemyDamageCountAtArm;

        // 行の数えるユニットが、数え始めから道に出た数
        private int GetSpawnedCount(StageState aState, PPWaveStartCondition aCondition)
        {
            bool isFromArm = aCondition.CountOrigin == PPWaveCountOrigin.Armed;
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

        // 識別子の段階の今の様子。見つからなければ、待っていない・始めていない様子
        public PPWaveStageStatus GetStatus(string aStageId)
        {
            if (!TryGetState(aStageId, out var state)) return new PPWaveStageStatus(false, 0f, 0, 0, 0, NotStarted);
            return new PPWaveStageStatus(state.IsWaiting, state.ArmedTime, state.StartCount, state.RunningCount, state.SpawnedCount, state.LastGroupIndex);
        }

        // 識別子の段階の条件の行(番号は 0 から)の、最後に待ち始めた時点から見た今の値と成り立ち。読むだけで、判定には影響しない
        public PPWaveConditionProgress GetConditionProgress(string aStageId, int aIndex)
        {
            // 段階の行の数が実行中に変わっても、状態の配列の外を読まない
            if (!TryGetState(aStageId, out var state) || aIndex < 0 || aIndex >= state.Stage.StartConditions.Count || aIndex >= state.IsConditionUsed.Length) return default;
            var condition = state.Stage.StartConditions[aIndex];
            if (condition == null) return default;

            float value = 0f;
            bool isSeenWipe = false;
            switch (condition.Kind)
            {
                case PPWaveStartKind.Elapsed:
                    value = Now - state.ArmedTime;
                    break;
                case PPWaveStartKind.StageWiped:
                    var run = TryGetState(condition.StageId, out var target) ? target.LatestRun : null;
                    value = run?.Number ?? 0;
                    isSeenWipe = run != null && run.IsWiped && run.Number == state.LastWipedRunNumber[aIndex];
                    break;
                case PPWaveStartKind.BaseDamaged:
                    value = GetDamageCountSinceArmed(state, condition.Side);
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
            return new PPWaveConditionProgress(true, IsConditionSatisfied(state, aIndex), state.IsConditionUsed[aIndex], value, isSeenWipe);
        }

        // 識別子の段階の最新の回の様子。まだ始めていなければ番号 0
        public PPWaveRunStatus GetLatestRun(string aStageId)
        {
            if (!TryGetState(aStageId, out var state) || state.LatestRun == null) return default;
            var run = state.LatestRun;
            int alive = 0;
            foreach (var unit in run.SpawnedUnits)
            {
                if (unit.IsAlive) alive++;
            }
            return new PPWaveRunStatus(run.Number, run.StartTime, run.IsFinished, run.IsWiped, run.SpawnedUnits.Count, alive);
        }

        // 識別子の段階の最新の回の、出す敵の表の行(番号は 0 から)の進み具合
        public PPWaveSpawnRowStatus GetLatestRunRow(string aStageId, int aRow)
        {
            if (!TryGetState(aStageId, out var state) || state.LatestRun == null || aRow < 0 || aRow >= state.LatestRun.Spawns.Length) return default;
            var entry = state.LatestRun.Spawns[aRow];
            bool isInfinite = entry.Spawn != null && entry.Spawn.IsInfinite;
            int planned = entry.Spawn?.Unit == null || isInfinite ? 0 : entry.Spawn.Count;
            float toNext = entry.IsFinished ? 0f : Mathf.Max(0f, entry.NextTime - Now);
            return new PPWaveSpawnRowStatus(true, entry.SpawnedCount, planned, isInfinite, entry.IsFinished, toNext);
        }

        // 識別子の段階の条件の行(番号は 0 から)が、否定を含めて、最後に待ち始めた時点から見て今成り立つか
        public bool IsConditionSatisfied(string aStageId, int aIndex)
        {
            if (string.IsNullOrEmpty(aStageId) || !mStatesById.TryGetValue(aStageId, out var state)) return false;
            return aIndex >= 0 && aIndex < state.Stage.StartConditions.Count && IsConditionSatisfied(state, aIndex);
        }

        // 識別子の段階の条件の組(番号は 0 から)のすべての行が、最後に待ち始めた時点から見て今成り立つか
        public bool IsGroupSatisfied(string aStageId, int aGroupIndex)
        {
            if (string.IsNullOrEmpty(aStageId) || !mStatesById.TryGetValue(aStageId, out var state)) return false;
            var rows = state.Stage.StartConditions;
            int start = PPWaveConditionGroups.GetGroupStart(rows, aGroupIndex);
            return start >= 0 && IsGroupSatisfied(state, start, PPWaveConditionGroups.GetGroupEnd(rows, start));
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

        private string GetName(StageState aState) => mWave.GetStageName(aState.Stage.Id);

        private bool TryGetState(string aStageId, out StageState aState)
        {
            aState = null;
            return !string.IsNullOrEmpty(aStageId) && mStatesById.TryGetValue(aStageId, out aState);
        }
    }
}
