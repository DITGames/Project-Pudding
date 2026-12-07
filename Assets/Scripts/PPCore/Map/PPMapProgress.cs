/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPMapProgress.cs
 * @author hqrse
 * @date 2026/11/21
 * @brief シーンをまたいで残るステージの進行状態と、始める前に選んだ内容
 * =====================================*/

using System.Collections.Generic;
using UnityEngine;
using CustomConsole;

namespace PPCore
{
    // 所持ユニット 1 体分。同じユニット定義を複数体持てるため、参照で見分ける
    public sealed class PPMapOwnedUnit
    {
        public readonly PPUnitDefinition Unit;
        public int Level;

        public PPMapOwnedUnit(PPUnitDefinition aUnit, int aLevel)
        {
            Unit = aUnit;
            Level = aLevel;
        }
    }

    // バトルの決着を進行状態へ反映した結果
    public enum PPMapBattleOutcome
    {
        // 勝って、マップに戻って続ける
        Continue,
        // 負けて、進行状態を捨てた
        Defeated,
        // ボスに勝ってステージをクリアし、進行状態を捨てた
        Cleared,
    }

    // マップからバトルのシーンへ渡す、これから戦うバトルの内容
    public sealed class PPMapBattleRequest
    {
        public readonly Vector2Int Node;
        public readonly PPMapNodeType Type;
        // 戦うバトル定義(ウェーブと敵拠点)
        public readonly PPBattleDefinition Battle;

        // マスの深さ。バトルのマスは 1 段目から始まるため、段の番号をそのまま使う
        public int Depth => Node.x;
        // エリートのマスか。ボスはエリートではない
        public bool IsElite => Type == PPMapNodeType.Elite;

        public PPMapBattleRequest(Vector2Int aNode, PPMapNodeType aType, PPBattleDefinition aBattle)
        {
            Node = aNode;
            Type = aType;
            Battle = aBattle;
        }
    }

    // タイトルからマップに入るまでの画面で選んだ内容。マップのシーンを開いたときに、これで進行状態を始める
    public sealed class PPMapStartSelection
    {
        /* 定数 */

        private const string LogTag = "StageMap";

        /* static 変数 */

        // 選んでいる途中の内容。null なら選んでいない（マップのシーンを単体で Play したときなど）
        private static PPMapStartSelection sCurrent;

        /* 状態 */

        // 空ならマップ定義の初期パーティを使う
        private readonly List<PPPartySaveUnitEntry> mInitialUnits = new();

        /* プロパティ */

        public static PPMapStartSelection Current => sCurrent;

        public IReadOnlyList<PPPartySaveUnitEntry> InitialUnits => mInitialUnits;
        // まだ選んでいなければ null。null のままマップのシーンを開くと、そのシーンのマップ定義で始める
        public PPMapDefinition Definition { get; private set; }
        // null ならマップ定義の設定でシードを決める
        public int? Seed { get; private set; }

        /* static 関数 */

        // 選び直すときは前の内容を捨てて新しく始める
        public static PPMapStartSelection Begin()
        {
            sCurrent = new PPMapStartSelection();
            return sCurrent;
        }

        public static void Clear() => sCurrent = null;

        /* 操作 */

        // 所持ユニットの並びはこの順で編成に入る
        public void SetInitialUnits(IEnumerable<PPPartySaveUnitEntry> aUnits)
        {
            mInitialUnits.Clear();
            var names = new List<string>();
            foreach (var entry in aUnits)
            {
                if (entry.Unit == null) continue;
                mInitialUnits.Add(entry);
                names.Add($"{entry.Unit.DisplayName} Lv{entry.Level}");
            }
            CustomConsoleLog.Log(LogTag, $"初期ユニットを選択: {string.Join("、", names)}");
        }

        public void SetStage(PPMapDefinition aDefinition, int? aSeed = null)
        {
            Definition = aDefinition;
            Seed = aSeed;
            CustomConsoleLog.Log(LogTag, $"ステージを選択: {(aDefinition != null ? aDefinition.name : "-")} シード={(aSeed.HasValue ? aSeed.Value.ToString() : "マップ定義の設定")}");
        }

        /* ヘルパー */

        // Play を始めるたびに空に戻す。ドメインの再読み込みを切っているため、前回の Play の状態が残るのを防ぐ
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => sCurrent = null;
    }

    // マップのシード・通過したマス・所持ユニット・編成など、シーンをまたいで残す進行状態
    // メモリ上だけに持ち、Play を始めるたびに空に戻す
    public sealed class PPMapProgress : IPPPartySaveSource
    {
        /* 定数 */

        // 編成の枠の数
        public const int MaxPartySize = PPPartyFactory.MaxMembers;
        private const string LogTag = "StageMap";

        /* static 変数 */

        // 進行中の状態。null ならステージに入っていない（バトルのシーンを単体で Play したときなど）
        private static PPMapProgress sCurrent;

        /* 状態 */

        public readonly PPMapDefinition Definition;
        public readonly int Seed;
        // バトルが終わった後に戻るシーンの名前
        public string ReturnSceneName;

        // 通過したマスを通った順に持つ。最後が現在地
        private readonly List<Vector2Int> mPath = new();
        private readonly List<PPMapOwnedUnit> mOwnedUnits = new();
        // 枠ごとの編成。添字は枠の番号(0 から)。空の枠は null
        private readonly PPMapOwnedUnit[] mFormation = new PPMapOwnedUnit[MaxPartySize];
        // バトルの最初に落ちたコインを分配するユニット。null ならバランスで始める。編成にいるユニットだけを持つ
        private PPMapOwnedUnit mStartUnit;

        /* プロパティ */

        public static PPMapProgress Current => sCurrent;

        public IReadOnlyList<Vector2Int> Path => mPath;
        public IReadOnlyList<PPMapOwnedUnit> OwnedUnits => mOwnedUnits;
        public PPMapOwnedUnit StartUnit => mStartUnit;
        // まだマスを選んでいなければ null
        public Vector2Int? CurrentNode => mPath.Count > 0 ? mPath[^1] : null;
        // バトルのシーンで戦う内容。バトルのマスを選んでから決着するまでの間だけ null 以外
        public PPMapBattleRequest PendingBattle { get; private set; }
        // 編成に 1 体もいないとバトルを始められない
        public bool CanEnterBattle
        {
            get
            {
                foreach (var owned in mFormation)
                {
                    if (owned != null) return true;
                }
                return false;
            }
        }

        /* static 関数 */

        // 新しく始める。初期ユニットを渡せばそれを、空ならマップ定義の初期パーティを所持ユニットと編成にする
        public static PPMapProgress Begin(PPMapDefinition aDefinition, int aSeed, IReadOnlyList<PPPartySaveUnitEntry> aInitialUnits = null)
        {
            sCurrent = new PPMapProgress(aDefinition, aSeed, aInitialUnits);
            CustomConsoleLog.Log(LogTag, $"ステージ開始: {aDefinition.name} シード={aSeed} 所持ユニット={sCurrent.mOwnedUnits.Count}");
            return sCurrent;
        }

        // 進行状態を捨てる。次にマップを開くと最初からになる
        public static void Clear() => sCurrent = null;

        /* 生成 */

        // 渡された初期ユニットは選んだ順に枠の前から置き、枠が埋まったら控えにする
        private PPMapProgress(PPMapDefinition aDefinition, int aSeed, IReadOnlyList<PPPartySaveUnitEntry> aInitialUnits)
        {
            Definition = aDefinition;
            Seed = aSeed;

            var initial = aDefinition.InitialParty;
            if (aInitialUnits != null && aInitialUnits.Count > 0)
            {
                foreach (var entry in aInitialUnits)
                {
                    if (entry.Unit == null) continue;
                    var owned = new PPMapOwnedUnit(entry.Unit, Mathf.Max(1, entry.Level));
                    mOwnedUnits.Add(owned);
                    PlaceInFirstEmpty(owned);
                }
                return;
            }

            if (initial.Count == 0)
            {
                CustomConsoleLog.Error(LogTag, $"マップ定義 {aDefinition.name} の「初期パーティ」が空です。ユニットを並べてください");
                return;
            }

            foreach (var entry in initial)
            {
                if (entry == null || entry.Unit == null) continue;

                var owned = new PPMapOwnedUnit(entry.Unit, Mathf.Max(1, entry.Level));
                mOwnedUnits.Add(owned);
                PlaceInFirstEmpty(owned);
            }
        }

        /* 問い合わせ */

        // 枠のユニット。空の枠や範囲外なら null
        public PPMapOwnedUnit GetMember(int aSlot) => aSlot >= 0 && aSlot < MaxPartySize ? mFormation[aSlot] : null;

        // 編成されている枠の番号(0 から)を返す。編成されていなければ null
        public int? FindSlot(PPMapOwnedUnit aUnit)
        {
            for (int i = 0; i < MaxPartySize; i++)
            {
                if (aUnit != null && mFormation[i] == aUnit) return i;
            }
            return null;
        }

        public bool IsVisited(Vector2Int aNode) => mPath.Contains(aNode);

        public IReadOnlyList<PPPartySaveUnitEntry> GetOwnedUnits()
        {
            var list = new List<PPPartySaveUnitEntry>(mOwnedUnits.Count);
            foreach (var owned in mOwnedUnits) list.Add(new PPPartySaveUnitEntry(owned.Unit, owned.Level));
            return list;
        }

        // 開始時の供給先が、味方のパーティの何番目か(0 から。空の枠は数えない)。無ければバランスを表す -1
        public int GetStartMemberIndex()
        {
            int index = 0;
            foreach (var owned in mFormation)
            {
                if (owned == null) continue;
                if (owned == mStartUnit) return index;
                index++;
            }
            return PPCoinDistribution.BalanceIndex;
        }

        // 今の編成から味方のパーティを作る。枠の順に並べ、空の枠は飛ばす
        public PPBattleParty CreateAllyParty()
        {
            var members = new List<PPPartyMemberEntry>(MaxPartySize);
            foreach (var owned in mFormation)
            {
                if (owned != null) members.Add(new PPPartyMemberEntry { Unit = owned.Unit, Level = owned.Level });
            }
            return PPPartyFactory.CreateFromMembers(members, BattleSide.Ally, new PPUnitBuildSource(PPUserDataStore.Current, this));
        }

        /* 編成 */

        // 枠にユニットを置く。ほかの枠にいたユニットなら、その枠と入れ替える。null を渡すと枠を空にする
        // 開始時の供給先はユニットについていき、そのユニットが編成から外れたら外す
        public void SetMember(int aSlot, PPMapOwnedUnit aUnit)
        {
            if (aSlot < 0 || aSlot >= MaxPartySize) return;
            if (aUnit != null && !mOwnedUnits.Contains(aUnit))
            {
                CustomConsoleLog.Error(LogTag, $"所持していないユニット {aUnit.Unit?.DisplayName} は編成できません");
                return;
            }

            var previous = mFormation[aSlot];
            var from = FindSlot(aUnit);
            if (from.HasValue) mFormation[from.Value] = previous;
            mFormation[aSlot] = aUnit;
            if (mStartUnit != null && !FindSlot(mStartUnit).HasValue) mStartUnit = null;
        }

        // 枠のユニットを開始時の供給先にする。すでに供給先のユニットなら外す。空の枠では何もしない
        public void ToggleStartUnit(int aSlot)
        {
            var owned = GetMember(aSlot);
            if (owned == null) return;
            mStartUnit = mStartUnit == owned ? null : owned;
        }

        /* 所持ユニット */

        // 所持ユニットに加え、編成に空きがあれば前から最初の空きの枠に入れる
        public PPMapOwnedUnit AddUnit(PPUnitDefinition aUnit, int aLevel)
        {
            var owned = new PPMapOwnedUnit(aUnit, Mathf.Max(1, aLevel));
            mOwnedUnits.Add(owned);
            PlaceInFirstEmpty(owned);
            CustomConsoleLog.Log(LogTag, $"ユニット獲得: {aUnit.DisplayName} Lv{owned.Level} 枠={(FindSlot(owned) is int slot ? (slot + 1).ToString() : "控え")}");
            return owned;
        }

        // 編成の前から最初の空きの枠に置く。空きがなければ控えのまま
        private void PlaceInFirstEmpty(PPMapOwnedUnit aUnit)
        {
            for (int i = 0; i < MaxPartySize; i++)
            {
                if (mFormation[i] != null) continue;
                mFormation[i] = aUnit;
                return;
            }
        }

        public void LevelUp(PPMapOwnedUnit aUnit)
        {
            aUnit.Level++;
            CustomConsoleLog.Log(LogTag, $"強化: {aUnit.Unit.DisplayName} Lv{aUnit.Level}");
        }

        /* 進行 */

        // マスを通過したことにして、現在地をそのマスへ進める
        public void CompleteNode(Vector2Int aNode)
        {
            if (!mPath.Contains(aNode)) mPath.Add(aNode);
        }

        // マス aNode に固有の 0〜1 の値。シードとマスだけで決まるため、同じマスでは何度でも同じ値になる
        // バトルの乱数(Rules.RandomProvider)を使うと入るたびに変わり、敵のレベルの割り振りの乱数列もずれるため、ここで作る
        public float GetNodeRoll(Vector2Int aNode)
        {
            unchecked
            {
                // 連番のシードや隣の列で値が規則的に並ばないよう、1 つずつ混ぜ込む
                uint hash = Mix((uint)Seed ^ 0x9E3779B9u);
                hash = Mix(hash ^ (uint)aNode.x);
                hash = Mix(hash ^ (uint)aNode.y);
                return (float)(hash / (double)uint.MaxValue);
            }
        }

        // バトルのマスに入る。決着するまでは現在地を進めない
        public void BeginBattle(PPMapBattleRequest aRequest) => PendingBattle = aRequest;

        // バトルの決着を反映する。勝てば現在地を進め、ボスに勝つか負けたら進行状態を捨てる
        // ボスに勝ったときは、このステージのクリアを記録して次のステージを選べるようにする
        public PPMapBattleOutcome ResolveBattle(BattleResultType aResult)
        {
            var request = PendingBattle;
            PendingBattle = null;
            if (request == null) return PPMapBattleOutcome.Continue;

            if (aResult != BattleResultType.Victory)
            {
                CustomConsoleLog.Log(LogTag, $"敗北: 進行状態を捨てる (結果={aResult})");
                Clear();
                return PPMapBattleOutcome.Defeated;
            }

            CompleteNode(request.Node);
            if (request.Type != PPMapNodeType.Boss) return PPMapBattleOutcome.Continue;

            PPMapClearRecord.MarkCleared(Definition);
            CustomConsoleLog.Log(LogTag, "ステージクリア: 進行状態を捨てる");
            Clear();
            return PPMapBattleOutcome.Cleared;
        }

        /* ヘルパー */

        // Play を始めるたびに空に戻す。ドメインの再読み込みを切っているため、前回の Play の状態が残るのを防ぐ
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => sCurrent = null;

        // 32 ビットの値をよく混ぜる(MurmurHash3 の仕上げ)
        private static uint Mix(uint aValue)
        {
            unchecked
            {
                aValue ^= aValue >> 16;
                aValue *= 0x85EBCA6Bu;
                aValue ^= aValue >> 13;
                aValue *= 0xC2B2AE35u;
                aValue ^= aValue >> 16;
                return aValue;
            }
        }
    }
}
