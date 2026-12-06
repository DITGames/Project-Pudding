/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveGraph.cs
 * @author hqrse
 * @date 2026/12/07
 * @brief ウェーブのノード(開始・分岐・待機・スポーン)と線・出す敵の表の行、そのたどり方(出る敵の収集・長さの目安)と点検
 * =====================================*/

using System;
using System.Collections.Generic;
using AttributeUtility;
using UnityEngine;

namespace PPCore
{
    // ノードの種類
    public enum PPWaveNodeKind
    {
        Start,
        Branch,
        Wait,
        Spawn,
    }

    // ノードの出口の種類。開始と待機は Out、分岐は Yes / No、スポーンは Started / Finished / Wiped を使う
    public enum PPWavePort
    {
        [InspectorName("次へ")]
        Out,
        [InspectorName("はい")]
        Yes,
        [InspectorName("いいえ")]
        No,
        [InspectorName("出し始めたら")]
        Started,
        [InspectorName("出し終えたら")]
        Finished,
        [InspectorName("全滅したら")]
        Wiped,
    }

    // スポーンノードの中で 1 種類の敵を出す設定(表の 1 行)。出し始めてから「最初の待ち」後に 1 体目を出し、以降は間隔ごとに出す
    [Serializable]
    public class PPWaveSpawn
    {
        /* インスペクタ設定 */

        [Label("ユニット")]
        [SerializeField] private PPUnitDefinition mUnit;
        // 0 なら、バトルが終わるまで出し続ける
        [Label("数(0 で無限)")]
        [Min(0)]
        [SerializeField] private int mCount = 5;
        [Label("間隔(秒)")]
        [Min(0.1f)]
        [SerializeField] private float mInterval = 3f;
        [Label("最初の待ち(秒)")]
        [Min(0f)]
        [SerializeField] private float mFirstDelay = 0f;

        /* プロパティ */

        public PPUnitDefinition Unit => mUnit;
        public int Count => Mathf.Max(0, mCount);
        public bool IsInfinite => mCount <= 0;
        public float Interval => Mathf.Max(0.1f, mInterval);
        public float FirstDelay => Mathf.Max(0f, mFirstDelay);
        // 最後の 1 体を出すまでの秒数(出し始めてから)。無限なら最初の 1 体まで
        public float Duration => IsInfinite ? FirstDelay : FirstDelay + Interval * Mathf.Max(0, Count - 1);

        /* 生成 */

        public PPWaveSpawn() { }

        public PPWaveSpawn(PPUnitDefinition aUnit, int aCount, float aInterval, float aFirstDelay = 0f)
        {
            mUnit = aUnit;
            mCount = aCount;
            mInterval = aInterval;
            mFirstDelay = aFirstDelay;
        }
    }

    // ノードの共通の欄。定義アセットで共有されるため、実行中の状態は持たない(ランナーが持つ)
    [Serializable]
    public abstract class PPWaveNode
    {
        /* 定数 */

        // ノードの種類ごとの出口
        private static readonly PPWavePort[] OutPorts = { PPWavePort.Out };
        private static readonly PPWavePort[] BranchPorts = { PPWavePort.Yes, PPWavePort.No };
        private static readonly PPWavePort[] SpawnPorts = { PPWavePort.Started, PPWavePort.Finished, PPWavePort.Wiped };

        /* インスペクタ設定 */

        // 線・全滅の条件から指す。画面には出さない
        [HideInInspector]
        [SerializeField] private string mId = NewId();
        [Label("名前")]
        [SerializeField] private string mName;
        // ノード図での位置
        [HideInInspector]
        [SerializeField] private Vector2 mPosition;

        /* プロパティ */

        public string Id => mId;
        public string Name => mName;
        public Vector2 Position => mPosition;
        public abstract PPWaveNodeKind Kind { get; }

        /* static 関数 */

        public static string NewId() => Guid.NewGuid().ToString("N");

        // ノードの種類が使う出口
        public static IReadOnlyList<PPWavePort> GetPorts(PPWaveNodeKind aKind) => aKind switch
        {
            PPWaveNodeKind.Branch => BranchPorts,
            PPWaveNodeKind.Spawn => SpawnPorts,
            _ => OutPorts,
        };

        // ノードの種類の呼び名
        public static string GetKindName(PPWaveNodeKind aKind) => aKind switch
        {
            PPWaveNodeKind.Start => "開始",
            PPWaveNodeKind.Branch => "分岐",
            PPWaveNodeKind.Wait => "待機",
            _ => "スポーン",
        };

        // 出口の呼び名
        public static string GetPortName(PPWavePort aPort) => aPort switch
        {
            PPWavePort.Yes => "はい",
            PPWavePort.No => "いいえ",
            PPWavePort.Started => "出し始め",
            PPWavePort.Finished => "出し終え",
            PPWavePort.Wiped => "全滅",
            _ => "次へ",
        };

        /* 生成 */

        protected PPWaveNode() { }

        protected PPWaveNode(string aId, string aName, Vector2 aPosition)
        {
            if (!string.IsNullOrEmpty(aId)) mId = aId;
            mName = aName;
            mPosition = aPosition;
        }

        /* 問い合わせ */

        public bool HasPort(PPWavePort aPort)
        {
            foreach (var port in GetPorts(Kind))
            {
                if (port == aPort) return true;
            }
            return false;
        }
    }

    // 開始。バトル開始で 1 回だけ出口へ進む。1 つだけで、識別子は StartId
    [Serializable]
    public class PPWaveStartNode : PPWaveNode
    {
        /* 定数 */

        public const string StartId = "start";

        /* プロパティ */

        public override PPWaveNodeKind Kind => PPWaveNodeKind.Start;

        /* 生成 */

        public PPWaveStartNode() : base(StartId, "開始", Vector2.zero) { }

        public PPWaveStartNode(Vector2 aPosition) : base(StartId, "開始", aPosition) { }
    }

    // 分岐。たどり着いたその場で条件の組を判定し、どれかが成り立てば「はい」、そうでなければ「いいえ」へ進む。条件が無ければ「はい」
    [Serializable]
    public class PPWaveBranchNode : PPWaveNode
    {
        /* インスペクタ設定 */

        // かつ でつながった行が 1 つの組で、組どうしは または(PPWaveConditionGroups)。「1 度だけ」は使わない
        [Label("条件", true)]
        [SerializeField] private List<PPWaveStartCondition> mConditions = new();

        /* プロパティ */

        public override PPWaveNodeKind Kind => PPWaveNodeKind.Branch;
        public IReadOnlyList<PPWaveStartCondition> Conditions => mConditions;
        // 始まる前に決まる行(層の深さ・エリート戦)だけでできているか。条件が無ければ true(いつも「はい」)
        public bool IsStaticOnly
        {
            get
            {
                foreach (var row in mConditions)
                {
                    if (row == null || !row.IsStatic) return false;
                }
                return true;
            }
        }

        /* 生成 */

        public PPWaveBranchNode() { }

        public PPWaveBranchNode(string aName, IEnumerable<PPWaveStartCondition> aConditions, Vector2 aPosition = default, string aId = null) : base(aId, aName, aPosition)
        {
            mConditions = new List<PPWaveStartCondition>(aConditions ?? Array.Empty<PPWaveStartCondition>());
        }

        /* 評価・判定 */

        // 始まる前に決まる行だけでできた分岐の結果。そうでない分岐では null
        public bool? EvaluateStatic(PPWaveBattleTraits aTraits)
        {
            if (!IsStaticOnly) return null;
            if (mConditions.Count == 0) return true;
            for (int start = 0; start < mConditions.Count; start = PPWaveConditionGroups.GetGroupEnd(mConditions, start))
            {
                if (PPWaveConditionGroups.IsStaticRowsMet(mConditions, start, PPWaveConditionGroups.GetGroupEnd(mConditions, start), aTraits)) return true;
            }
            return false;
        }
    }

    // 待機。たどり着いたら待ち始め(待っている途中なら待ち始めをやり直す)、条件の組のどれかが成り立ったら出口へ進んで待つのをやめる
    // 条件が無ければ、たどり着いたらすぐ進む
    [Serializable]
    public class PPWaveWaitNode : PPWaveNode
    {
        /* インスペクタ設定 */

        // かつ でつながった行が 1 つの組で、組どうしは または(PPWaveConditionGroups)
        [Label("条件", true)]
        [SerializeField] private List<PPWaveStartCondition> mConditions = new();

        /* プロパティ */

        public override PPWaveNodeKind Kind => PPWaveNodeKind.Wait;
        public IReadOnlyList<PPWaveStartCondition> Conditions => mConditions;

        /* 生成 */

        public PPWaveWaitNode() { }

        public PPWaveWaitNode(string aName, IEnumerable<PPWaveStartCondition> aConditions, Vector2 aPosition = default, string aId = null) : base(aId, aName, aPosition)
        {
            mConditions = new List<PPWaveStartCondition>(aConditions ?? Array.Empty<PPWaveStartCondition>());
        }
    }

    // スポーン。たどり着くたびに新しい回として敵を出し始める(同じフレームのたどり着きは 1 回にまとめる)。一度きりなら 2 回目以降は出さず、出口も進まない
    [Serializable]
    public class PPWaveSpawnNode : PPWaveNode
    {
        /* インスペクタ設定 */

        [Label("出す敵", true)]
        [SerializeField] private List<PPWaveSpawn> mSpawns = new();
        [Label("一度きり")]
        [SerializeField] private bool mIsOnce;

        /* プロパティ */

        public override PPWaveNodeKind Kind => PPWaveNodeKind.Spawn;
        public IReadOnlyList<PPWaveSpawn> Spawns => mSpawns;
        public bool IsOnce => mIsOnce;
        // ユニットを選んだ行に、数が 0(無限)の行があるか。あれば、出し終えることも全滅することもない
        public bool IsInfinite
        {
            get
            {
                foreach (var spawn in mSpawns)
                {
                    if (spawn?.Unit != null && spawn.IsInfinite) return true;
                }
                return false;
            }
        }
        // ユニットを選んだ行があるか
        public bool HasSpawnUnit
        {
            get
            {
                foreach (var spawn in mSpawns)
                {
                    if (spawn?.Unit != null) return true;
                }
                return false;
            }
        }
        // 1 回で出す敵の数(無限の行は数えない)
        public int FiniteEnemyCount
        {
            get
            {
                int count = 0;
                foreach (var spawn in mSpawns)
                {
                    if (spawn?.Unit != null && !spawn.IsInfinite) count += spawn.Count;
                }
                return count;
            }
        }
        // 出し始めてから出し終えるまでの秒数(無限の行は最初の 1 体まで)
        public float SpawnDuration
        {
            get
            {
                float duration = 0f;
                foreach (var spawn in mSpawns)
                {
                    if (spawn?.Unit != null) duration = Mathf.Max(duration, spawn.Duration);
                }
                return duration;
            }
        }

        /* 生成 */

        public PPWaveSpawnNode() { }

        public PPWaveSpawnNode(string aName, IEnumerable<PPWaveSpawn> aSpawns, bool aIsOnce = false, Vector2 aPosition = default, string aId = null) : base(aId, aName, aPosition)
        {
            mSpawns = new List<PPWaveSpawn>(aSpawns ?? Array.Empty<PPWaveSpawn>());
            mIsOnce = aIsOnce;
        }
    }

    // 線 1 本。出口のノードの識別子と出口の種類から、入口のノードの識別子へ
    [Serializable]
    public class PPWaveLink
    {
        /* インスペクタ設定 */

        [Label("元のノード")]
        [SerializeField] private string mFromId;
        [Label("出口")]
        [SerializeField] private PPWavePort mPort;
        [Label("先のノード")]
        [SerializeField] private string mToId;

        /* プロパティ */

        public string FromId => mFromId;
        public PPWavePort Port => mPort;
        public string ToId => mToId;

        /* 生成 */

        public PPWaveLink() { }

        public PPWaveLink(string aFromId, PPWavePort aPort, string aToId)
        {
            mFromId = aFromId;
            mPort = aPort;
            mToId = aToId;
        }
    }

    // ウェーブのノードと線。ノードは種類ごとの一覧に持ち、識別子で引く
    [Serializable]
    public class PPWaveGraph
    {
        /* 定数 */

        // 出し終えるまでの秒数をすぐ(0 秒)とみなす幅
        private const float InstantEpsilon = 0.0001f;

        /* インスペクタ設定 */

        [Label("開始", true)]
        [SerializeField] private PPWaveStartNode mStart = new();
        [Label("分岐", true)]
        [SerializeField] private List<PPWaveBranchNode> mBranches = new();
        [Label("待機", true)]
        [SerializeField] private List<PPWaveWaitNode> mWaits = new();
        [Label("スポーン", true)]
        [SerializeField] private List<PPWaveSpawnNode> mSpawns = new();
        [Label("線", true)]
        [SerializeField] private List<PPWaveLink> mLinks = new();

        /* プロパティ */

        public PPWaveStartNode Start => mStart ??= new PPWaveStartNode();
        public IReadOnlyList<PPWaveBranchNode> Branches => mBranches;
        public IReadOnlyList<PPWaveWaitNode> Waits => mWaits;
        public IReadOnlyList<PPWaveSpawnNode> Spawns => mSpawns;
        public IReadOnlyList<PPWaveLink> Links => mLinks;
        // 開始のほかにノードか線があるか
        public bool HasContent => mBranches.Count + mWaits.Count + mSpawns.Count + mLinks.Count > 0;
        // 開始・分岐・待機・スポーンの順に、すべてのノード
        public IEnumerable<PPWaveNode> AllNodes
        {
            get
            {
                yield return Start;
                foreach (var node in mBranches) if (node != null) yield return node;
                foreach (var node in mWaits) if (node != null) yield return node;
                foreach (var node in mSpawns) if (node != null) yield return node;
            }
        }

        /* 生成 */

        public PPWaveGraph() { }

        public PPWaveGraph(PPWaveStartNode aStart, IEnumerable<PPWaveBranchNode> aBranches, IEnumerable<PPWaveWaitNode> aWaits, IEnumerable<PPWaveSpawnNode> aSpawns, IEnumerable<PPWaveLink> aLinks)
        {
            mStart = aStart ?? new PPWaveStartNode();
            mBranches = new List<PPWaveBranchNode>(aBranches ?? Array.Empty<PPWaveBranchNode>());
            mWaits = new List<PPWaveWaitNode>(aWaits ?? Array.Empty<PPWaveWaitNode>());
            mSpawns = new List<PPWaveSpawnNode>(aSpawns ?? Array.Empty<PPWaveSpawnNode>());
            mLinks = new List<PPWaveLink>(aLinks ?? Array.Empty<PPWaveLink>());
        }

        /* 問い合わせ */

        // 識別子のノード。見つからなければ null。識別子が重なっていれば、AllNodes の順で最初のもの
        public PPWaveNode FindNode(string aId)
        {
            if (string.IsNullOrEmpty(aId)) return null;
            foreach (var node in AllNodes)
            {
                if (node.Id == aId) return node;
            }
            return null;
        }

        public PPWaveSpawnNode FindSpawn(string aId) => FindNode(aId) as PPWaveSpawnNode;

        // 種類ごとの一覧での番号(0 から)。見つからなければ -1
        public int IndexOf(string aId)
        {
            if (string.IsNullOrEmpty(aId)) return -1;
            if (Start.Id == aId) return 0;
            int index = FindIndex(mBranches, aId);
            if (index >= 0) return index;
            index = FindIndex(mWaits, aId);
            return index >= 0 ? index : FindIndex(mSpawns, aId);
        }

        // aFromId の出口 aPort から出る線
        public IEnumerable<PPWaveLink> GetLinks(string aFromId, PPWavePort aPort)
        {
            foreach (var link in mLinks)
            {
                if (link != null && link.FromId == aFromId && link.Port == aPort) yield return link;
            }
        }

        // aId のノードへ入る線があるか
        public bool HasIncoming(string aId)
        {
            foreach (var link in mLinks)
            {
                if (link != null && link.ToId == aId) return true;
            }
            return false;
        }

        // 開始から線をたどって届くノード。aTraits を渡すと、始まる前に決まる行だけでできた分岐では、その結果の出口だけをたどる
        public HashSet<string> CollectReachable(PPWaveBattleTraits? aTraits = null)
        {
            var reached = new HashSet<string> { Start.Id };
            var stack = new Stack<PPWaveNode>();
            stack.Push(Start);
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                bool? branch = aTraits.HasValue && node is PPWaveBranchNode branchNode ? branchNode.EvaluateStatic(aTraits.Value) : null;
                foreach (var link in mLinks)
                {
                    if (link == null || link.FromId != node.Id || !node.HasPort(link.Port)) continue;
                    if (branch.HasValue && link.Port != (branch.Value ? PPWavePort.Yes : PPWavePort.No)) continue;
                    var target = FindNode(link.ToId);
                    if (target != null && target.Kind != PPWaveNodeKind.Start && reached.Add(target.Id)) stack.Push(target);
                }
            }
            return reached;
        }

        // たどり着くスポーン。aTraits を渡すと CollectReachable と同じく分岐を絞る。定義の並び順
        public List<PPWaveSpawnNode> CollectReachableSpawns(PPWaveBattleTraits? aTraits = null)
        {
            var reached = CollectReachable(aTraits);
            var spawns = new List<PPWaveSpawnNode>();
            foreach (var spawn in mSpawns)
            {
                if (spawn != null && reached.Contains(spawn.Id)) spawns.Add(spawn);
            }
            return spawns;
        }

        // すべてのスポーンに出てくるユニットの種類(条件を見ない)。同じユニットは 1 度だけ、定義の並び順に並べる
        public List<PPUnitDefinition> CollectUnits() => CollectUnits(mSpawns);

        // aTraits のバトルで出てくるユニットの種類。たどり着くスポーンの敵を、定義の並び順に重複なく並べる
        public List<PPUnitDefinition> CollectUnits(PPWaveBattleTraits aTraits) => CollectUnits(CollectReachableSpawns(aTraits));

        // 始まる前に決まる行(層の深さ・エリート戦)を持つ分岐・待機があるか
        public bool HasStaticConditions()
        {
            foreach (var rows in EnumerateConditionLists())
            {
                foreach (var row in rows)
                {
                    if (row != null && row.IsStatic) return true;
                }
            }
            return false;
        }

        // 分岐・待機の層の深さの条件の値の最大。深さの条件が無ければ -1
        public int GetMaxConditionDepth()
        {
            int max = -1;
            foreach (var rows in EnumerateConditionLists()) max = Mathf.Max(max, PPWaveConditionGroups.GetMaxDepth(rows));
            return max;
        }

        // スポーンを 1 回ずつ出したときの敵の数(無限の行は数えない)。aTraits を渡すと、そのバトルでたどり着くスポーンだけ
        public int CountFiniteEnemies(PPWaveBattleTraits? aTraits = null)
        {
            int count = 0;
            foreach (var spawn in aTraits.HasValue ? CollectReachableSpawns(aTraits) : mSpawns)
            {
                if (spawn != null) count += spawn.FiniteEnemyCount;
            }
            return count;
        }

        // 数が 0(無限)の行を持つスポーンがあるか。aTraits を渡すと、そのバトルでたどり着くスポーンだけ
        public bool HasInfinite(PPWaveBattleTraits? aTraits = null)
        {
            foreach (var spawn in aTraits.HasValue ? CollectReachableSpawns(aTraits) : mSpawns)
            {
                if (spawn != null && spawn.IsInfinite) return true;
            }
            return false;
        }

        // 長さの目安(秒)。時間の条件だけでできた組で進んだとして、各スポーンを最初に 1 度出し終えるまで。aTraits を渡すと分岐を絞る
        // 動く条件の分岐は両方の道を見る。ほかの条件の組でしか進まない待機の先は数えない
        public float EstimateLength(PPWaveBattleTraits? aTraits = null)
        {
            var arrivals = EstimateArrivals(aTraits);
            float length = 0f;
            foreach (var spawn in mSpawns)
            {
                if (spawn != null && arrivals.TryGetValue(spawn.Id, out float time)) length = Mathf.Max(length, time + spawn.SpawnDuration);
            }
            return length;
        }

        // ノードごとの、時間の条件だけで進んだときに最初にたどり着く時刻。たどり着かないノードは入れない
        public Dictionary<string, float> EstimateArrivals(PPWaveBattleTraits? aTraits = null)
        {
            var arrivals = new Dictionary<string, float> { [Start.Id] = 0f };
            var done = new HashSet<string>();
            // 時刻の早い順に確定させる(線をたどると時刻は減らないため、早い順で決まる)
            while (true)
            {
                string best = null;
                float bestTime = float.PositiveInfinity;
                foreach (var pair in arrivals)
                {
                    if (!done.Contains(pair.Key) && pair.Value < bestTime)
                    {
                        best = pair.Key;
                        bestTime = pair.Value;
                    }
                }
                if (best == null) break;
                done.Add(best);
                var node = FindNode(best);
                if (node == null) continue;
                foreach (var (port, leave) in GetLeaveTimes(node, bestTime, aTraits))
                {
                    foreach (var link in GetLinks(node.Id, port))
                    {
                        var target = FindNode(link.ToId);
                        if (target == null || target.Kind == PPWaveNodeKind.Start || done.Contains(target.Id)) continue;
                        arrivals[target.Id] = Mathf.Min(arrivals.GetValueOrDefault(target.Id, float.PositiveInfinity), leave);
                    }
                }
            }
            return arrivals;
        }

        // ノードに aArrival にたどり着いたときの、出口ごとの進む時刻(時間の条件だけで見る)。進まない出口は返さない
        private IEnumerable<(PPWavePort Port, float Time)> GetLeaveTimes(PPWaveNode aNode, float aArrival, PPWaveBattleTraits? aTraits)
        {
            switch (aNode)
            {
                case PPWaveBranchNode branch:
                    bool? result = aTraits.HasValue ? branch.EvaluateStatic(aTraits.Value) : null;
                    if (result != false) yield return (PPWavePort.Yes, aArrival);
                    if (result != true && branch.Conditions.Count > 0) yield return (PPWavePort.No, aArrival);
                    break;
                case PPWaveWaitNode wait:
                    float delay = GetTimeOnlyWait(wait.Conditions);
                    if (delay < float.PositiveInfinity) yield return (PPWavePort.Out, aArrival + delay);
                    break;
                case PPWaveSpawnNode spawn:
                    yield return (PPWavePort.Started, aArrival);
                    if (!spawn.IsInfinite) yield return (PPWavePort.Finished, aArrival + spawn.SpawnDuration);
                    break;
                default:
                    yield return (PPWavePort.Out, aArrival);
                    break;
            }
        }

        // 時間の条件だけでできた組を見たときの、待ち始めてから進むまでの秒数。条件が無ければ 0、そのような組が無ければ +∞
        private static float GetTimeOnlyWait(IReadOnlyList<PPWaveStartCondition> aRows)
        {
            if (aRows.Count == 0) return 0f;
            float wait = float.PositiveInfinity;
            for (int start = 0; start < aRows.Count; start = PPWaveConditionGroups.GetGroupEnd(aRows, start))
            {
                wait = Mathf.Min(wait, PPWaveConditionGroups.GetTimeOnlyWait(aRows, start, PPWaveConditionGroups.GetGroupEnd(aRows, start)));
            }
            return wait;
        }

        /* 説明文 */

        // ノードの名前。名前が空なら「種類 番号」、見つからなければ「(見つからないノード)」
        public string GetNodeName(string aId)
        {
            var node = FindNode(aId);
            if (node == null) return "(見つからないノード)";
            if (!string.IsNullOrEmpty(node.Name)) return node.Name;
            return node.Kind == PPWaveNodeKind.Start ? "開始" : $"{PPWaveNode.GetKindName(node.Kind)} {IndexOf(aId) + 1}";
        }

        /* 評価・判定 */

        // 定義の誤りを、どのノードの誤りかを添えて aProblems に足す。値は直さない
        public void Validate(List<PPWaveProblem> aProblems)
        {
            ValidateIds(aProblems);
            ValidateLinks(aProblems);
            foreach (var branch in mBranches)
            {
                if (branch != null) ValidateConditions(branch, branch.Conditions, aProblems);
            }
            foreach (var wait in mWaits)
            {
                if (wait != null) ValidateConditions(wait, wait.Conditions, aProblems);
            }
            foreach (var spawn in mSpawns)
            {
                if (spawn != null) ValidateSpawn(spawn, aProblems);
            }

            var reached = CollectReachable();
            foreach (var node in AllNodes)
            {
                if (!reached.Contains(node.Id)) aProblems.Add(new PPWaveProblem($"{Label(node)}は、開始から線をたどっても届かないため使われません", node.Id));
            }
            if (mSpawns.Count > 0 && !HasLinkFrom(Start.Id)) aProblems.Add(new PPWaveProblem("開始から線が出ていないため、どのスポーンも出し始めません", Start.Id));

            var looped = FindInstantLoopNode(false);
            if (looped != null)
            {
                aProblems.Add(new PPWaveProblem($"{Label(looped)}を通る繰り返しに待ちがないため、1 フレームに 1 回ずつ進み続けます。待機ノードに時間の条件などを足してください", looped.Id));
                return;
            }
            var mayLoop = FindInstantLoopNode(true);
            if (mayLoop != null)
            {
                aProblems.Add(new PPWaveProblem($"{Label(mayLoop)}を通る繰り返しは、条件によっては待ちがなくなり、1 フレームに 1 回ずつ進み続けます(待ち始めた時点で満たしている拠点の HP・出現数の条件や否定の条件や、すぐ出し終えるスポーンを通るとき)。待機ノードに時間の条件などを足してください", mayLoop.Id));
            }
        }

        private void ValidateIds(List<PPWaveProblem> aProblems)
        {
            if (Start.Id != PPWaveStartNode.StartId) aProblems.Add(new PPWaveProblem($"開始ノードの識別子が「{PPWaveStartNode.StartId}」ではありません", Start.Id));
            var ids = new HashSet<string>();
            foreach (var node in AllNodes)
            {
                if (string.IsNullOrEmpty(node.Id)) aProblems.Add(new PPWaveProblem($"{Label(node)}の識別子が空です。ノードを消して足し直してください"));
                else if (!ids.Add(node.Id)) aProblems.Add(new PPWaveProblem($"{Label(node)}の識別子が他のノードと重なっています。バトルエディタで複製し直してください", node.Id));
            }
        }

        private void ValidateLinks(List<PPWaveProblem> aProblems)
        {
            for (int i = 0; i < mLinks.Count; i++)
            {
                var link = mLinks[i];
                if (link == null) continue;
                var from = FindNode(link.FromId);
                var to = FindNode(link.ToId);
                if (from == null) aProblems.Add(new PPWaveProblem($"線 {i + 1} の元のノードが見つかりません"));
                else if (!from.HasPort(link.Port)) aProblems.Add(new PPWaveProblem($"{Label(from)}には出口「{PPWaveNode.GetPortName(link.Port)}」がありません(線 {i + 1})", from.Id));
                if (to == null) aProblems.Add(new PPWaveProblem($"{(from != null ? Label(from) : $"線 {i + 1}")}から出る線の先のノードが見つかりません", from?.Id));
                else if (to.Kind == PPWaveNodeKind.Start) aProblems.Add(new PPWaveProblem("開始ノードへ入る線があります。開始ノードには入口がありません", from?.Id));
            }
        }

        // 分岐・待機の条件の行の誤り。置けない種類・全滅の対象・組の食い違いなど
        private void ValidateConditions(PPWaveNode aNode, IReadOnlyList<PPWaveStartCondition> aRows, List<PPWaveProblem> aProblems)
        {
            string label = Label(aNode);
            bool isBranch = aNode.Kind == PPWaveNodeKind.Branch;
            if (aRows.Count == 0)
            {
                aProblems.Add(new PPWaveProblem(isBranch ? $"{label}に条件がありません(いつも「はい」へ進みます)" : $"{label}に条件がありません(たどり着いたらすぐ進みます)", aNode.Id));
            }
            foreach (var row in aRows)
            {
                if (row == null) continue;
                if (!(isBranch ? PPWaveStartCondition.IsAllowedInBranch(row) : PPWaveStartCondition.IsAllowedInWait(row.Kind)))
                {
                    string reason = isBranch ? "分岐はたどり着いたその場で判定するため、待ち始めから数える条件は使えません" : "層の深さ・エリート戦は分岐ノードで振り分けてください(待機では成り立たないまま待ち続けます)";
                    aProblems.Add(new PPWaveProblem($"{label}: 条件「{row.Describe(this, true)}」は{(isBranch ? "分岐" : "待機")}では使えません。{reason}", aNode.Id));
                }
                if (row.Kind != PPWaveStartKind.StageWiped) continue;
                var target = FindSpawn(row.StageId);
                if (target == null) aProblems.Add(new PPWaveProblem($"{label}: 条件「全滅」の対象のスポーンが見つかりません", aNode.Id));
                // 無限のスポーンの「まだ全滅していない」は常に成り立つだけなので誤りにしない
                else if (target.IsInfinite && !row.IsNegated) aProblems.Add(new PPWaveProblem($"{label}: 条件の「{GetNodeName(target.Id)}」は数が無限の敵を出すため、全滅しません", aNode.Id));
            }

            bool hasMany = PPWaveConditionGroups.CountGroups(aRows) > 1;
            int group = 0;
            for (int start = 0; start < aRows.Count; group++)
            {
                int end = PPWaveConditionGroups.GetGroupEnd(aRows, start);
                string name = $"{(hasMany ? $"条件の組 {group + 1}" : "条件")}「{PPWaveConditionGroups.DescribeGroup(aRows, this, start, end, true)}」";
                if (PPWaveConditionGroups.IsNeverSatisfied(aRows, start, end))
                {
                    aProblems.Add(new PPWaveProblem($"{label}: {name}は、同じものを見る条件どうしが食い違っているため、決して成り立ちません", aNode.Id));
                }
                else if (!isBranch && PPWaveConditionGroups.IsAllNegated(aRows, start, end) && PPWaveConditionGroups.IsGroupInstant(aRows, start, end, false))
                {
                    aProblems.Add(new PPWaveProblem($"{label}: {name}は否定の条件だけで、待ち始めたその場で成り立つため、すぐ進みます(条件なしと同じ)。時間などの条件と「かつ」で組んでください", aNode.Id));
                }
                start = end;
            }
            if (PPWaveConditionGroups.IsStaticAlwaysMet(aRows))
            {
                aProblems.Add(new PPWaveProblem($"{label}: 層の深さ・エリート戦の条件を「または」でつないでいるため、どのバトルでも成り立ちます。範囲にするなら「かつ」でつないでください", aNode.Id));
            }
        }

        private void ValidateSpawn(PPWaveSpawnNode aSpawn, List<PPWaveProblem> aProblems)
        {
            string label = Label(aSpawn);
            if (aSpawn.Spawns.Count == 0) aProblems.Add(new PPWaveProblem($"{label}に出す敵がありません", aSpawn.Id));
            for (int s = 0; s < aSpawn.Spawns.Count; s++)
            {
                if (aSpawn.Spawns[s]?.Unit == null) aProblems.Add(new PPWaveProblem($"{label}: 出す敵の {s + 1} 行目のユニットが選ばれていません", aSpawn.Id));
            }
            if (!aSpawn.IsInfinite) return;
            foreach (var link in mLinks)
            {
                if (link == null || link.FromId != aSpawn.Id || link.Port == PPWavePort.Started) continue;
                aProblems.Add(new PPWaveProblem($"{label}は数が無限の敵を出すため、出し終えることも全滅することもありません。「{PPWaveNode.GetPortName(link.Port)}」からの線は進みません", aSpawn.Id));
                break;
            }
        }

        // 待ちを含まない線だけでできた繰り返しにあるノードを 1 つ返す。無ければ null
        // aIncludesPossible なら、条件によってはその場で進む待機・分岐・すぐ出し終えるスポーンも待ちの無いものとして数える
        private PPWaveNode FindInstantLoopNode(bool aIncludesPossible)
        {
            // 0 = 未訪問, 1 = たどっている途中, 2 = 調べ終えた
            var marks = new Dictionary<string, int>();
            foreach (var node in AllNodes)
            {
                if (string.IsNullOrEmpty(node.Id) || marks.ContainsKey(node.Id)) continue;
                var found = VisitInstant(node, marks, aIncludesPossible);
                if (found != null) return found;
            }
            return null;
        }

        private PPWaveNode VisitInstant(PPWaveNode aNode, Dictionary<string, int> aMarks, bool aIncludesPossible)
        {
            aMarks[aNode.Id] = 1;
            foreach (var link in mLinks)
            {
                if (link == null || link.FromId != aNode.Id || !IsInstantPort(aNode, link.Port, aIncludesPossible)) continue;
                var target = FindNode(link.ToId);
                if (target == null || !IsPassableInstantly(target, aIncludesPossible)) continue;
                int mark = aMarks.GetValueOrDefault(target.Id);
                if (mark == 1) return target;
                if (mark == 0)
                {
                    var found = VisitInstant(target, aMarks, aIncludesPossible);
                    if (found != null) return found;
                }
            }
            aMarks[aNode.Id] = 2;
            return null;
        }

        // ノードがその場で出口 aPort へ進み得るか。スポーンは出し始めたら必ず、すぐ出し終えるなら条件によっては「出し終えたら」も
        // 分岐は条件の無いものの「はい」が必ずで、ほかは条件によっては
        private static bool IsInstantPort(PPWaveNode aNode, PPWavePort aPort, bool aIncludesPossible)
        {
            switch (aNode)
            {
                case PPWaveSpawnNode spawn:
                    if (aPort == PPWavePort.Started) return true;
                    return aIncludesPossible && aPort == PPWavePort.Finished && !spawn.IsInfinite && spawn.SpawnDuration <= InstantEpsilon;
                case PPWaveBranchNode branch:
                    if (branch.Conditions.Count == 0) return aPort == PPWavePort.Yes;
                    return aIncludesPossible;
                default:
                    return true;
            }
        }

        // たどり着いたその場で通り抜け得るノードか。待機は条件なしか、待ち始めた瞬間に成り立つ組があるとき(「1 度だけ」の行を含む組は数えない)
        // 一度きりのスポーンは繰り返しを続けられないため数えない
        private static bool IsPassableInstantly(PPWaveNode aNode, bool aIncludesPossible)
        {
            switch (aNode)
            {
                case PPWaveWaitNode wait:
                    var rows = wait.Conditions;
                    if (rows.Count == 0) return true;
                    for (int start = 0; start < rows.Count; start = PPWaveConditionGroups.GetGroupEnd(rows, start))
                    {
                        int end = PPWaveConditionGroups.GetGroupEnd(rows, start);
                        if (!PPWaveConditionGroups.HasOnce(rows, start, end) && PPWaveConditionGroups.IsGroupInstant(rows, start, end, aIncludesPossible)) return true;
                    }
                    return false;
                case PPWaveSpawnNode spawn:
                    return !spawn.IsOnce;
                case PPWaveStartNode:
                    return false;
                default:
                    return true;
            }
        }

        /* ヘルパー */

        // 「スポーン「主力」」の形
        private string Label(PPWaveNode aNode) => $"{PPWaveNode.GetKindName(aNode.Kind)}「{GetNodeName(aNode.Id)}」";

        private bool HasLinkFrom(string aId)
        {
            foreach (var link in mLinks)
            {
                if (link != null && link.FromId == aId) return true;
            }
            return false;
        }

        private IEnumerable<IReadOnlyList<PPWaveStartCondition>> EnumerateConditionLists()
        {
            foreach (var branch in mBranches) if (branch != null) yield return branch.Conditions;
            foreach (var wait in mWaits) if (wait != null) yield return wait.Conditions;
        }

        private static int FindIndex<T>(List<T> aNodes, string aId) where T : PPWaveNode
        {
            for (int i = 0; i < aNodes.Count; i++)
            {
                if (aNodes[i] != null && aNodes[i].Id == aId) return i;
            }
            return -1;
        }

        private static List<PPUnitDefinition> CollectUnits(IEnumerable<PPWaveSpawnNode> aSpawns)
        {
            var units = new List<PPUnitDefinition>();
            foreach (var node in aSpawns)
            {
                if (node == null) continue;
                foreach (var spawn in node.Spawns)
                {
                    if (spawn?.Unit != null && !units.Contains(spawn.Unit)) units.Add(spawn.Unit);
                }
            }
            return units;
        }
    }
}
