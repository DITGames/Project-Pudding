/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveStartCondition.cs
 * @author hqrse
 * @date 2026/11/29
 * @brief ウェーブの段階の始まる条件(1 行)と、かつ・または でできた組の分け方・性質の判定・文。始まる前に決まるバトルの性質(層の深さ・エリート戦か)
 * =====================================*/

using System.Collections.Generic;
using AttributeUtility;
using UnityEngine;

namespace PPCore
{
    // 段階が始まる条件の種類
    public enum PPWaveStartKind
    {
        // 待ち始めてから指定の秒数が経ったら
        [InspectorName("時間が経ったら")]
        Elapsed,
        // 指定の段階の最新の回が、出し終えたうえで全滅したら
        [InspectorName("段階の敵が全滅したら")]
        StageWiped,
        // 待ち始めてから、指定の陣営の拠点がダメージを受けたら
        [InspectorName("拠点がダメージを受けたら")]
        BaseDamaged,
        [InspectorName("拠点の HP が x% 以下になったら")]
        BaseHp,
        // マップの層の深さ(開始のマスが 0、1 層進むごとに +1)が、指定の値と比べて成り立つなら。バトルの間は変わらない
        [InspectorName("層の深さが x のとき")]
        Depth,
        // 道に出たユニット(倒されたものも含む累計。拠点は数えない)が x 体以上になったら
        [InspectorName("ユニットが x 体出たら")]
        SpawnedCount,
        // マップのエリートのマスのバトルなら。否定すると通常戦とボス戦で成り立つ。バトルの間は変わらない
        [InspectorName("エリート戦のとき")]
        Elite,
    }

    // バトルが始まる前に決まり、バトルの間は変わらない性質。条件の「層の深さ」「エリート戦のとき」が比べる
    public readonly struct PPWaveBattleTraits
    {
        /* プロパティ */

        // 開始のマスが 0。マップの最初のバトルは 1
        public int Depth { get; }
        public bool IsElite { get; }

        /* 生成 */

        public PPWaveBattleTraits(int aDepth, bool aIsElite)
        {
            Depth = aDepth < 0 ? 0 : aDepth;
            IsElite = aIsElite;
        }

        /* 説明文 */

        public override string ToString() => $"層の深さ {Depth}・{(IsElite ? "エリート戦" : "通常戦")}";
    }

    // 層の深さの条件の比べ方
    public enum PPWaveDepthCompare
    {
        [InspectorName("以上")]
        AtLeast,
        [InspectorName("以下")]
        AtMost,
        [InspectorName("ちょうど")]
        Exactly,
    }

    // 前の行とのつなぎ。かつ は または より先にまとめる(かつ でつながった行が 1 つの組になる)
    public enum PPWaveConditionJoin
    {
        [InspectorName("または")]
        Or,
        [InspectorName("かつ")]
        And,
    }

    // 出現数の条件で数えるユニット
    public enum PPWaveUnitScope
    {
        [InspectorName("味方")]
        Ally,
        [InspectorName("敵")]
        Enemy,
        [InspectorName("全体")]
        All,
    }

    // 出現数を数え始めるとき
    public enum PPWaveCountOrigin
    {
        [InspectorName("バトル開始から")]
        BattleStart,
        [InspectorName("待ち始めから")]
        Armed,
    }

    // 段階が始まる条件 1 行。種類ごとに使う欄が違う(使わない欄は無視する)。否定すると「その条件が今成り立っていない」になる
    [System.Serializable]
    public class PPWaveStartCondition
    {
        /* インスペクタ設定 */

        [Label("種類")]
        [SerializeField] private PPWaveStartKind mKind = PPWaveStartKind.Elapsed;
        // 時間: バトル専用の時計で数えるため、メニューを開いている間は進まない
        [Label("待ち始めてからの秒数")]
        [Min(0f)]
        [SerializeField] private float mSeconds = 20f;
        // 全滅: 対象の段階の識別子
        [Label("対象の段階")]
        [SerializeField] private string mStageId;
        [Label("拠点")]
        [SerializeField] private BattleSide mSide = BattleSide.Enemy;
        [Label("HP の割合(%)")]
        [Min(0f)]
        [SerializeField] private float mPercent = 50f;
        // 深さ: 開始のマスを 0 として数えた層。単体の Play やデバッグバトルでは、その設定の値
        [Label("深さの比べ方")]
        [SerializeField] private PPWaveDepthCompare mDepthCompare = PPWaveDepthCompare.AtLeast;
        [Label("層の深さ")]
        [Min(0)]
        [SerializeField] private int mDepth = 1;
        // 入れると、この行を含む組で 1 度始まったら、以降は待ち直してもこの行は成り立たない(否定でも)
        [Label("1 度だけ")]
        [SerializeField] private bool mIsOnce = false;
        // 先頭の行では使わない
        [Label("前の行とのつなぎ")]
        [SerializeField] private PPWaveConditionJoin mJoin = PPWaveConditionJoin.Or;
        [Label("否定")]
        [SerializeField] private bool mIsNegated = false;
        [Label("数えるユニット")]
        [SerializeField] private PPWaveUnitScope mUnitScope = PPWaveUnitScope.Enemy;
        [Label("出た数")]
        [Min(1)]
        [SerializeField] private int mUnitCount = 10;
        [Label("数え始め")]
        [SerializeField] private PPWaveCountOrigin mCountOrigin = PPWaveCountOrigin.BattleStart;

        /* プロパティ */

        public PPWaveStartKind Kind => mKind;
        public float Seconds => Mathf.Max(0f, mSeconds);
        public string StageId => mStageId;
        public BattleSide Side => mSide;
        public float Percent => Mathf.Clamp(mPercent, 0f, 100f);
        public PPWaveDepthCompare DepthCompare => mDepthCompare;
        public int Depth => Mathf.Max(0, mDepth);
        public bool IsOnce => mIsOnce;
        public PPWaveConditionJoin Join => mJoin;
        public bool IsNegated => mIsNegated;
        public PPWaveUnitScope UnitScope => mUnitScope;
        public int UnitCount => Mathf.Max(1, mUnitCount);
        public PPWaveCountOrigin CountOrigin => mCountOrigin;
        // バトルが始まる前に決まる条件(層の深さ・エリート戦)か
        public bool IsStatic => mKind is PPWaveStartKind.Depth or PPWaveStartKind.Elite;

        /* static 関数 */

        public static PPWaveStartCondition Elapsed(float aSeconds, bool aIsOnce = false) => new() { mKind = PPWaveStartKind.Elapsed, mSeconds = aSeconds, mIsOnce = aIsOnce };

        public static PPWaveStartCondition StageWiped(string aStageId, bool aIsOnce = false) => new() { mKind = PPWaveStartKind.StageWiped, mStageId = aStageId, mIsOnce = aIsOnce };

        public static PPWaveStartCondition BaseDamaged(BattleSide aSide, bool aIsOnce = false) => new() { mKind = PPWaveStartKind.BaseDamaged, mSide = aSide, mIsOnce = aIsOnce };

        public static PPWaveStartCondition BaseHp(BattleSide aSide, float aPercent, bool aIsOnce = false) => new() { mKind = PPWaveStartKind.BaseHp, mSide = aSide, mPercent = aPercent, mIsOnce = aIsOnce };

        public static PPWaveStartCondition AtDepth(PPWaveDepthCompare aCompare, int aDepth, bool aIsOnce = false) => new() { mKind = PPWaveStartKind.Depth, mDepthCompare = aCompare, mDepth = aDepth, mIsOnce = aIsOnce };

        public static PPWaveStartCondition Elite(bool aIsOnce = false) => new() { mKind = PPWaveStartKind.Elite, mIsOnce = aIsOnce };

        public static PPWaveStartCondition Spawned(PPWaveUnitScope aScope, int aCount, PPWaveCountOrigin aOrigin = PPWaveCountOrigin.BattleStart, bool aIsOnce = false)
            => new() { mKind = PPWaveStartKind.SpawnedCount, mUnitScope = aScope, mUnitCount = aCount, mCountOrigin = aOrigin, mIsOnce = aIsOnce };

        // 拠点の呼び名(「敵拠点」など)
        public static string GetBaseName(BattleSide aSide) => aSide == BattleSide.Ally ? "味方拠点" : "敵拠点";

        // 出現数で数えるユニットの呼び名
        public static string GetScopeName(PPWaveUnitScope aScope) => aScope switch
        {
            PPWaveUnitScope.Ally => "味方",
            PPWaveUnitScope.All => "ユニット",
            _ => "敵",
        };

        // 否定した深さの比べ方の言い方(「未満」など)
        public static string GetNegatedDepthCompareText(PPWaveDepthCompare aCompare) => aCompare switch
        {
            PPWaveDepthCompare.AtMost => "より深い",
            PPWaveDepthCompare.Exactly => "以外",
            _ => "未満",
        };

        // 秒数・割合を文に入れる形(小数は 2 桁まで、末尾の 0 は省く)
        public static string FormatNumber(float aValue) => aValue.ToString("0.##");

        // 待機ノードに置ける種類か。層の深さ・エリート戦は分岐ノードで振り分ける
        public static bool IsAllowedInWait(PPWaveStartKind aKind) => aKind is not (PPWaveStartKind.Depth or PPWaveStartKind.Elite);

        // 分岐ノードに置ける行か。分岐はたどり着いたその場で判定するため、待ち始めから数える条件(時間・被弾・待ち始めからの出現数)は置けない
        public static bool IsAllowedInBranch(PPWaveStartCondition aRow) => aRow.Kind switch
        {
            PPWaveStartKind.Elapsed or PPWaveStartKind.BaseDamaged => false,
            PPWaveStartKind.SpawnedCount => aRow.CountOrigin == PPWaveCountOrigin.BattleStart,
            _ => true,
        };

        /* 操作 */

        // 前の行とのつなぎと否定を決める。生成した直後に使う
        public PPWaveStartCondition With(PPWaveConditionJoin aJoin, bool aIsNegated = false)
        {
            mJoin = aJoin;
            mIsNegated = aIsNegated;
            return this;
        }

        /* 評価・判定 */

        // 層の深さの条件(否定は含めない)が、aCurrentDepth(開始のマスが 0)で成り立つか。深さの条件でなければ false
        public bool IsDepthMet(int aCurrentDepth)
        {
            if (mKind != PPWaveStartKind.Depth) return false;
            return mDepthCompare switch
            {
                PPWaveDepthCompare.AtMost => aCurrentDepth <= Depth,
                PPWaveDepthCompare.Exactly => aCurrentDepth == Depth,
                _ => aCurrentDepth >= Depth,
            };
        }

        // 始まる前に決まる条件(否定は含めない)が、aTraits で成り立つか。そのような条件でなければ false
        public bool IsStaticMet(PPWaveBattleTraits aTraits) => mKind switch
        {
            PPWaveStartKind.Depth => IsDepthMet(aTraits.Depth),
            PPWaveStartKind.Elite => aTraits.IsElite,
            _ => false,
        };

        /* 説明文 */

        // 条件の文(否定を含む)。aIsShort なら段階の一覧に並べる短い形。時間の起点は、段階がいつ待ち始めるかで言い分ける
        public string Describe(PPWaveDefinition aWave, PPWaveStage aOwner, bool aIsShort)
            => Describe(aIsShort ? null : aWave.GetWaitOriginText(aOwner), aIsShort ? aWave.GetStageName(mStageId) : aWave.GetStageLabel(mStageId), aIsShort);

        // ノードの条件の文(否定を含む)。aIsShort ならノードの上に出す短い形。時間の起点は待ち始め
        public string Describe(PPWaveGraph aGraph, bool aIsShort) => Describe("待ち始め", aGraph.GetNodeName(mStageId), aIsShort);

        // aOrigin は時間・出現数の起点の言い方、aTargetName は全滅の対象の名前
        private string Describe(string aOrigin, string aTargetName, bool aIsShort)
        {
            bool no = mIsNegated;
            string text = mKind switch
            {
                PPWaveStartKind.Elapsed => $"{(aIsShort ? string.Empty : $"{aOrigin}から ")}{FormatNumber(Seconds)} 秒{(no ? "以内" : string.Empty)}",
                PPWaveStartKind.StageWiped => $"{(aIsShort ? aTargetName : $"「{aTargetName}」")}が{(no ? (aIsShort ? "全滅していない" : "まだ全滅していない") : "全滅")}",
                PPWaveStartKind.BaseDamaged => $"{GetBaseName(mSide)}が被弾{(no ? "していない" : string.Empty)}",
                PPWaveStartKind.BaseHp => $"{GetBaseName(mSide)}の HP {FormatNumber(Percent)}% {(no ? "より上" : "以下")}",
                PPWaveStartKind.Depth => $"{(aIsShort ? "深さ" : "層の深さ")} {Depth} {(no ? GetNegatedDepthCompareText(mDepthCompare) : GetDepthCompareText(mDepthCompare))}",
                PPWaveStartKind.SpawnedCount => DescribeSpawned(aOrigin, aIsShort),
                PPWaveStartKind.Elite => aIsShort ? (no ? "エリートでない" : "エリート") : (no ? "エリート戦でない" : "エリート戦"),
                _ => mKind.ToString(),
            };
            return mIsOnce ? $"{text}(1 度だけ)" : text;
        }

        private string DescribeSpawned(string aOrigin, bool aIsShort)
        {
            string scope = GetScopeName(mUnitScope);
            if (aIsShort) return mIsNegated ? $"{scope} {UnitCount} 体未満" : $"{scope} {UnitCount} 体出た";
            string origin = mCountOrigin == PPWaveCountOrigin.Armed ? aOrigin : "バトル開始";
            return mIsNegated ? $"{origin}から{scope}がまだ {UnitCount} 体出ていない" : $"{origin}から{scope}が {UnitCount} 体出た";
        }

        /* ヘルパー */

        private static string GetDepthCompareText(PPWaveDepthCompare aCompare) => aCompare switch
        {
            PPWaveDepthCompare.AtMost => "以下",
            PPWaveDepthCompare.Exactly => "ちょうど",
            _ => "以上",
        };
    }

    // 始まる条件の行を、かつ でつながった組に分ける。組は [先頭, 末尾) の行の範囲で表し、組どうしは または
    // 組の性質(決して成り立たない・待ち始めたその場で成り立つ・時間だけで始まるまでの秒数)もここで判定する
    public static class PPWaveConditionGroups
    {
        /* 定数 */

        private const float CompareEpsilon = 0.0001f;

        /* 問い合わせ */

        // 行 aIndex が組の先頭か(先頭の行と、つなぎが「または」の行)
        public static bool IsGroupHead(IReadOnlyList<PPWaveStartCondition> aRows, int aIndex)
            => aIndex == 0 || aRows[aIndex] == null || aRows[aIndex].Join == PPWaveConditionJoin.Or;

        // 先頭 aStart の組の末尾(この組の最後の行の次の番号)
        public static int GetGroupEnd(IReadOnlyList<PPWaveStartCondition> aRows, int aStart)
        {
            int end = aStart + 1;
            while (end < aRows.Count && !IsGroupHead(aRows, end)) end++;
            return end;
        }

        public static int CountGroups(IReadOnlyList<PPWaveStartCondition> aRows)
        {
            int count = 0;
            for (int i = 0; i < aRows.Count; i++)
            {
                if (IsGroupHead(aRows, i)) count++;
            }
            return count;
        }

        // 組の番号(0 から)の先頭の行の番号。無ければ -1
        public static int GetGroupStart(IReadOnlyList<PPWaveStartCondition> aRows, int aGroupIndex)
        {
            int group = -1;
            for (int i = 0; i < aRows.Count; i++)
            {
                if (IsGroupHead(aRows, i) && ++group == aGroupIndex) return i;
            }
            return -1;
        }

        /* 評価・判定 */

        // 組の中に「1 度だけ」の行があるか
        public static bool HasOnce(IReadOnlyList<PPWaveStartCondition> aRows, int aStart, int aEnd)
        {
            for (int i = aStart; i < aEnd; i++)
            {
                if (aRows[i] != null && aRows[i].IsOnce) return true;
            }
            return false;
        }

        // 待ち始めた瞬間に必ず成り立つ行か(0 秒の時間・時間の否定・被弾の否定・待ち始めから数える出現数の否定)
        public static bool IsCertainAtArm(PPWaveStartCondition aRow)
        {
            if (aRow == null) return false;
            return aRow.Kind switch
            {
                PPWaveStartKind.Elapsed => aRow.IsNegated ? aRow.Seconds > CompareEpsilon : aRow.Seconds <= CompareEpsilon,
                PPWaveStartKind.BaseDamaged => aRow.IsNegated,
                PPWaveStartKind.SpawnedCount => aRow.IsNegated && aRow.CountOrigin == PPWaveCountOrigin.Armed,
                _ => false,
            };
        }

        // 待ち始めた瞬間に、状況によっては成り立つ行か(必ず成り立つ行・HP・深さ・エリート・全滅の否定・バトル開始から数える出現数)
        public static bool IsPossibleAtArm(PPWaveStartCondition aRow)
        {
            if (aRow == null) return false;
            if (IsCertainAtArm(aRow)) return true;
            return aRow.Kind switch
            {
                PPWaveStartKind.BaseHp or PPWaveStartKind.Depth or PPWaveStartKind.Elite => true,
                PPWaveStartKind.StageWiped => aRow.IsNegated,
                PPWaveStartKind.SpawnedCount => aRow.CountOrigin == PPWaveCountOrigin.BattleStart,
                _ => false,
            };
        }

        // 組のすべての行が、待ち始めた瞬間に必ず成り立つか。aIsPossible なら「状況によっては成り立つ」行も含める
        public static bool IsGroupInstant(IReadOnlyList<PPWaveStartCondition> aRows, int aStart, int aEnd, bool aIsPossible)
        {
            for (int i = aStart; i < aEnd; i++)
            {
                if (!(aIsPossible ? IsPossibleAtArm(aRows[i]) : IsCertainAtArm(aRows[i]))) return false;
            }
            return true;
        }

        // 組が否定の行だけでできているか
        public static bool IsAllNegated(IReadOnlyList<PPWaveStartCondition> aRows, int aStart, int aEnd)
        {
            for (int i = aStart; i < aEnd; i++)
            {
                if (aRows[i] == null || !aRows[i].IsNegated) return false;
            }
            return true;
        }

        // 組の中で、同じものを見る行どうしが食い違い、決して成り立たないか。異なるものどうしの食い違いは見ない
        public static bool IsNeverSatisfied(IReadOnlyList<PPWaveStartCondition> aRows, int aStart, int aEnd)
        {
            float elapsedAtLeast = -1f;
            float elapsedBelow = float.PositiveInfinity;
            var hpAtMost = new float[2] { float.PositiveInfinity, float.PositiveInfinity };
            var hpAbove = new float[2] { -1f, -1f };
            var damaged = new bool[2];
            var notDamaged = new bool[2];
            var wiped = new HashSet<string>();
            var notWiped = new HashSet<string>();
            // 出現数は (対象, 数え始め) ごとに、x 以上 の最大と x 未満 の最小
            var spawnedAtLeast = new Dictionary<(PPWaveUnitScope, PPWaveCountOrigin), int>();
            var spawnedBelow = new Dictionary<(PPWaveUnitScope, PPWaveCountOrigin), int>();
            int maxDepth = 0;
            bool hasDepth = false;
            bool elite = false;
            bool notElite = false;
            for (int i = aStart; i < aEnd; i++)
            {
                var row = aRows[i];
                if (row == null) return true;
                int side = row.Side == BattleSide.Ally ? 0 : 1;
                switch (row.Kind)
                {
                    case PPWaveStartKind.Elapsed:
                        if (row.IsNegated) elapsedBelow = Mathf.Min(elapsedBelow, row.Seconds);
                        else elapsedAtLeast = Mathf.Max(elapsedAtLeast, row.Seconds);
                        break;
                    case PPWaveStartKind.BaseDamaged:
                        if (row.IsNegated) notDamaged[side] = true;
                        else damaged[side] = true;
                        break;
                    case PPWaveStartKind.StageWiped:
                        (row.IsNegated ? notWiped : wiped).Add(row.StageId ?? string.Empty);
                        break;
                    case PPWaveStartKind.BaseHp:
                        if (row.IsNegated) hpAbove[side] = Mathf.Max(hpAbove[side], row.Percent);
                        else hpAtMost[side] = Mathf.Min(hpAtMost[side], row.Percent);
                        break;
                    case PPWaveStartKind.Depth:
                        hasDepth = true;
                        maxDepth = Mathf.Max(maxDepth, row.Depth);
                        break;
                    case PPWaveStartKind.Elite:
                        if (row.IsNegated) notElite = true;
                        else elite = true;
                        break;
                    case PPWaveStartKind.SpawnedCount:
                        var key = (row.UnitScope, row.CountOrigin);
                        if (row.IsNegated) spawnedBelow[key] = Mathf.Min(spawnedBelow.GetValueOrDefault(key, int.MaxValue), row.UnitCount);
                        else spawnedAtLeast[key] = Mathf.Max(spawnedAtLeast.GetValueOrDefault(key, 0), row.UnitCount);
                        break;
                }
            }
            // 時間は「x 秒経った」と「y 秒以内」が同時に成り立つには x < y が要る
            if (elapsedAtLeast >= 0f && elapsedBelow <= elapsedAtLeast + CompareEpsilon) return true;
            for (int side = 0; side < 2; side++)
            {
                if (damaged[side] && notDamaged[side]) return true;
                if (hpAbove[side] >= 0f && hpAtMost[side] <= hpAbove[side] + CompareEpsilon) return true;
            }
            if (wiped.Overlaps(notWiped) || (elite && notElite)) return true;
            foreach (var pair in spawnedAtLeast)
            {
                if (spawnedBelow.TryGetValue(pair.Key, out int below) && below <= pair.Value) return true;
            }
            return hasDepth && !HasDepthMet(aRows, aStart, aEnd, maxDepth);
        }

        // 組の深さの行(否定を含む)がすべて成り立つ深さがあるか。行の値より深いところはどれも同じ結果になるため、値 + 1 まで調べる
        public static bool HasDepthMet(IReadOnlyList<PPWaveStartCondition> aRows, int aStart, int aEnd, int aMaxDepth)
        {
            for (int depth = 0; depth <= aMaxDepth + 1; depth++)
            {
                if (IsStaticRowsMet(aRows, aStart, aEnd, new PPWaveBattleTraits(depth, false), true)) return true;
            }
            return false;
        }

        // 組の始まる前に決まる行(深さ・エリート。否定を含む)が、aTraits ですべて成り立つか。ほかの行は見ない
        // aIsDepthOnly なら深さの行だけを見る
        public static bool IsStaticRowsMet(IReadOnlyList<PPWaveStartCondition> aRows, int aStart, int aEnd, PPWaveBattleTraits aTraits, bool aIsDepthOnly = false)
        {
            for (int i = aStart; i < aEnd; i++)
            {
                var row = aRows[i];
                if (row == null || !row.IsStatic || (aIsDepthOnly && row.Kind != PPWaveStartKind.Depth)) continue;
                if (row.IsStaticMet(aTraits) == row.IsNegated) return false;
            }
            return true;
        }

        // aTraits のバトルで、この行の一覧の段階が始まり得るか。条件が無いか、どれかの組で始まる前に決まる行がすべて成り立てば true
        public static bool CanStart(IReadOnlyList<PPWaveStartCondition> aRows, PPWaveBattleTraits aTraits)
        {
            if (aRows.Count == 0) return true;
            for (int start = 0; start < aRows.Count; start = GetGroupEnd(aRows, start))
            {
                if (IsStaticRowsMet(aRows, start, GetGroupEnd(aRows, start), aTraits)) return true;
            }
            return false;
        }

        // 行の一覧の深さの条件の値の最大。深さの条件が無ければ -1
        public static int GetMaxDepth(IReadOnlyList<PPWaveStartCondition> aRows)
        {
            int max = -1;
            foreach (var row in aRows)
            {
                if (row != null && row.Kind == PPWaveStartKind.Depth) max = Mathf.Max(max, row.Depth);
            }
            return max;
        }

        // 始まる前に決まる行だけでできた組が 2 つ以上あり、それらを または でつなぐと、どの深さ × 通常 / エリートでも成り立つか
        public static bool IsStaticAlwaysMet(IReadOnlyList<PPWaveStartCondition> aRows)
        {
            var staticGroups = new List<(int Start, int End)>();
            for (int start = 0; start < aRows.Count; start = GetGroupEnd(aRows, start))
            {
                int end = GetGroupEnd(aRows, start);
                bool isStaticOnly = true;
                for (int i = start; i < end; i++)
                {
                    if (aRows[i] == null || !aRows[i].IsStatic) isStaticOnly = false;
                }
                if (isStaticOnly) staticGroups.Add((start, end));
            }
            if (staticGroups.Count < 2) return false;
            int maxDepth = Mathf.Max(0, GetMaxDepth(aRows));
            for (int depth = 0; depth <= maxDepth + 1; depth++)
            {
                foreach (bool isElite in new[] { false, true })
                {
                    var traits = new PPWaveBattleTraits(depth, isElite);
                    bool isMet = false;
                    foreach (var (start, end) in staticGroups) isMet |= IsStaticRowsMet(aRows, start, end, traits);
                    if (!isMet) return false;
                }
            }
            return true;
        }

        // 時間の条件だけで進んだとして、待ち始めてから組が成り立つまでの秒数。時間の行だけでできていなければ +∞
        public static float GetTimeOnlyWait(IReadOnlyList<PPWaveStartCondition> aRows, int aStart, int aEnd)
        {
            float wait = 0f;
            float below = float.PositiveInfinity;
            for (int i = aStart; i < aEnd; i++)
            {
                var row = aRows[i];
                if (row == null || row.Kind != PPWaveStartKind.Elapsed) return float.PositiveInfinity;
                if (row.IsNegated) below = Mathf.Min(below, row.Seconds);
                else wait = Mathf.Max(wait, row.Seconds);
            }
            return below > wait + CompareEpsilon ? wait : float.PositiveInfinity;
        }

        /* 説明文 */

        // 組の文。行を「かつ」でつなぐ
        public static string DescribeGroup(PPWaveDefinition aWave, PPWaveStage aOwner, int aStart, int aEnd, bool aIsShort)
            => DescribeGroup(aOwner.StartConditions, aRow => aRow.Describe(aWave, aOwner, aIsShort), aStart, aEnd);

        // ノードの条件の組の文
        public static string DescribeGroup(IReadOnlyList<PPWaveStartCondition> aRows, PPWaveGraph aGraph, int aStart, int aEnd, bool aIsShort)
            => DescribeGroup(aRows, aRow => aRow.Describe(aGraph, aIsShort), aStart, aEnd);

        // 始まる条件の全体の文。組を「または」(短い形は「か」)でつなぎ、組が 2 つ以上のときは 2 行以上の組を ( ) で囲む
        public static string DescribeAll(PPWaveDefinition aWave, PPWaveStage aOwner, bool aIsShort)
            => DescribeAll(aOwner.StartConditions, aRow => aRow.Describe(aWave, aOwner, aIsShort), aIsShort);

        // ノードの条件の全体の文
        public static string DescribeAll(IReadOnlyList<PPWaveStartCondition> aRows, PPWaveGraph aGraph, bool aIsShort)
            => DescribeAll(aRows, aRow => aRow.Describe(aGraph, aIsShort), aIsShort);

        private static string DescribeGroup(IReadOnlyList<PPWaveStartCondition> aRows, System.Func<PPWaveStartCondition, string> aDescribe, int aStart, int aEnd)
        {
            var parts = new List<string>();
            for (int i = aStart; i < aEnd; i++) parts.Add(aRows[i] != null ? aDescribe(aRows[i]) : "(空の条件)");
            return string.Join(" かつ ", parts);
        }

        private static string DescribeAll(IReadOnlyList<PPWaveStartCondition> aRows, System.Func<PPWaveStartCondition, string> aDescribe, bool aIsShort)
        {
            bool hasMany = CountGroups(aRows) > 1;
            var parts = new List<string>();
            for (int start = 0; start < aRows.Count; start = GetGroupEnd(aRows, start))
            {
                int end = GetGroupEnd(aRows, start);
                string text = DescribeGroup(aRows, aDescribe, start, end);
                parts.Add(hasMany && end - start > 1 ? $"({text})" : text);
            }
            return string.Join(aIsShort ? " か " : " または ", parts);
        }
    }
}
