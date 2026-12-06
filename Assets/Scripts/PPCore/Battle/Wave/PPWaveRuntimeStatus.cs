/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveRuntimeStatus.cs
 * @author hqrse
 * @date 2026/11/29
 * @brief ウェーブの実行中の様子を読むための型(ノードの様子・条件の行の今の値・回の様子・表の行の様子・履歴の 1 件)
 * =====================================*/

namespace PPCore
{
    // ノード 1 つの、今の実行の様子。実行中の表示や検証で読む
    public readonly struct PPWaveNodeStatus
    {
        /* プロパティ */

        // ノードが見つかったか。見つからなければ他の値は使わない
        public bool IsValid { get; }
        public PPWaveNodeKind Kind { get; }
        // たどり着いた回数(一度きりで出さなかった分も含む)
        public int ReachCount { get; }
        // 待機: 待っているか。スポーン: 出し始めを次の判定まで待っているか
        public bool IsWaiting { get; }
        // 待機: 最後に待ち始めたバトルの時刻(秒)。待ち始めたことが無ければ 0
        public float ArmedTime { get; }
        // 待機: 進んだ回数。スポーン: 出し始めた回数。分岐: 「はい」へ進んだ回数
        public int StartCount { get; }
        // 分岐: 「いいえ」へ進んだ回数
        public int NoCount { get; }
        // スポーン: 出している最中の回の数と、これまでに出した敵の数(すべての回の合計)
        public int RunningCount { get; }
        public int SpawnedCount { get; }
        // 待機・分岐: 最後に満たした条件の組の番号(0 から)。条件なしなら -1、まだなら -2
        public int LastGroupIndex { get; }
        // スポーン: 一度きりを使い終えたか
        public bool IsOnceUsed { get; }

        /* 生成 */

        public PPWaveNodeStatus(PPWaveNodeKind aKind, int aReachCount, bool aIsWaiting, float aArmedTime, int aStartCount, int aNoCount, int aRunningCount, int aSpawnedCount, int aLastGroupIndex, bool aIsOnceUsed)
        {
            IsValid = true;
            Kind = aKind;
            ReachCount = aReachCount;
            IsWaiting = aIsWaiting;
            ArmedTime = aArmedTime;
            StartCount = aStartCount;
            NoCount = aNoCount;
            RunningCount = aRunningCount;
            SpawnedCount = aSpawnedCount;
            LastGroupIndex = aLastGroupIndex;
            IsOnceUsed = aIsOnceUsed;
        }
    }

    // 待っている段階の条件 1 行の、今の値と成り立ちの読み取り
    public readonly struct PPWaveConditionProgress
    {
        /* プロパティ */

        // 段階と行が見つかったか。見つからなければ他の値は使わない
        public bool IsValid { get; }
        // 否定を含めて、今成り立つか
        public bool IsMet { get; }
        // 「1 度だけ」を使った行か(使った行は成り立たない)
        public bool IsUsed { get; }
        // 種類ごとの今の値。時間は待ち始めからの秒、全滅は対象の最新の回の番号(回が無ければ 0)、被弾は待ち始めからの回数、
        // HP は割合(0〜100)、深さは今の層の深さ、エリートはエリート戦なら 1・そうでなければ 0、出現は数え始めからの数
        public float Value { get; }
        // 全滅の行で、対象の最新の回の全滅をこの段階がもう使ったか(同じ全滅では 2 度始めない)
        public bool IsSeenWipe { get; }

        /* 生成 */

        public PPWaveConditionProgress(bool aIsValid, bool aIsMet, bool aIsUsed, float aValue, bool aIsSeenWipe)
        {
            IsValid = aIsValid;
            IsMet = aIsMet;
            IsUsed = aIsUsed;
            Value = aValue;
            IsSeenWipe = aIsSeenWipe;
        }
    }

    // 段階の最新の回 1 つの様子
    public readonly struct PPWaveRunStatus
    {
        /* プロパティ */

        // 回の番号(1 から)。まだ始めていなければ 0
        public int Number { get; }
        // 回が始まったバトルの時刻(秒)
        public float StartTime { get; }
        public bool IsFinished { get; }
        public bool IsWiped { get; }
        // この回で道に出した敵の数と、そのうち生きている数
        public int SpawnedCount { get; }
        public int AliveCount { get; }

        /* 生成 */

        public PPWaveRunStatus(int aNumber, float aStartTime, bool aIsFinished, bool aIsWiped, int aSpawnedCount, int aAliveCount)
        {
            Number = aNumber;
            StartTime = aStartTime;
            IsFinished = aIsFinished;
            IsWiped = aIsWiped;
            SpawnedCount = aSpawnedCount;
            AliveCount = aAliveCount;
        }
    }

    // 段階の最新の回の、出す敵の表 1 行の進み具合
    public readonly struct PPWaveSpawnRowStatus
    {
        /* プロパティ */

        // 行が見つかったか(最新の回が無い・行が無ければ false)
        public bool IsValid { get; }
        // この回で出した数(道に出せなかった分も含む)
        public int SpawnedCount { get; }
        // 予定の数。無限なら 0
        public int PlannedCount { get; }
        public bool IsInfinite { get; }
        public bool IsFinished { get; }
        // 次の 1 体を出すまでの秒(出し終えていれば 0)
        public float SecondsToNext { get; }

        /* 生成 */

        public PPWaveSpawnRowStatus(bool aIsValid, int aSpawnedCount, int aPlannedCount, bool aIsInfinite, bool aIsFinished, float aSecondsToNext)
        {
            IsValid = aIsValid;
            SpawnedCount = aSpawnedCount;
            PlannedCount = aPlannedCount;
            IsInfinite = aIsInfinite;
            IsFinished = aIsFinished;
            SecondsToNext = aSecondsToNext;
        }
    }

    // ウェーブの履歴に残す出来事の種類
    public enum PPWaveHistoryKind
    {
        Armed,
        Started,
        Finished,
        Wiped,
        // 行き先へ進むときの条件が成り立たず、進まなかった
        NextSkipped,
        // 待機ノードの条件が成り立って進んだ
        WaitFired,
        // 分岐ノードで「はい」「いいえ」へ進んだ
        BranchYes,
        BranchNo,
        // 一度きりのスポーンに、使い終えた後でたどり着いた(出さず、出口も進まない)
        OnceSkipped,
    }

    // ウェーブの履歴 1 件
    public readonly struct PPWaveHistoryEntry
    {
        /* プロパティ */

        // バトルの時刻(秒)
        public float Time { get; }
        public PPWaveHistoryKind Kind { get; }
        // 出来事のあった段階かノードの識別子
        public string NodeId { get; }
        // 待ち始め・出し始め・一度きりで出さないなら、たどり着かせたノード(バトル開始なら null)。進まなかったなら進まなかった行き先の段階
        public string OtherNodeId { get; }
        // 始まり・待機の進み・分岐なら満たした組の番号(0 から。条件なしは -1)。ほかは -1
        public int GroupIndex { get; }
        // 始まり・出し終え・全滅なら回の番号。ほかは 0
        public int RunNumber { get; }

        /* 生成 */

        public PPWaveHistoryEntry(float aTime, PPWaveHistoryKind aKind, string aNodeId, string aOtherNodeId, int aGroupIndex, int aRunNumber)
        {
            Time = aTime;
            Kind = aKind;
            NodeId = aNodeId;
            OtherNodeId = aOtherNodeId;
            GroupIndex = aGroupIndex;
            RunNumber = aRunNumber;
        }
    }
}
