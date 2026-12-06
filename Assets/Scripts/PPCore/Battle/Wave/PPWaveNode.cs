/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveNode.cs
 * @author hqrse
 * @date 2026/12/07
 * @brief ウェーブのノード(開始・分岐・待機・スポーン)とその出口・線・出す敵の表の行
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
}
