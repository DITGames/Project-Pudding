/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPMap.cs
 * @author hqrse
 * @date 2026/11/21
 * @brief ステージマップの生成
 * =====================================*/

using System.Collections.Generic;
using UnityEngine;
using CustomConsole;

namespace PPCore
{
    // マスの種類。アセットへ数値で保存されるため、値は明示的に振り、追加するときは末尾へ足す
    public enum PPMapNodeType
    {
        [InspectorName("通常戦")]
        Battle = 0,
        [InspectorName("エリート")]
        Elite = 1,
        [InspectorName("ボス")]
        Boss = 2,
        [InspectorName("強化")]
        Upgrade = 3,
        [InspectorName("ユニット獲得")]
        Recruit = 4,
        // 最下段の始点。ステージを始めた時点で通過済みとして扱い、イベントは起きない
        [InspectorName("スタート")]
        Start = 5,
    }

    // マップ上の 1 マス。前後のマスへの参照を持つ有向グラフのノード
    public class PPMapNode
    {
        /* 状態 */

        // 最下段を 0 とした段と、左から数えた列。ボスは段数と同じ段に置く
        public readonly Vector2Int Key;
        public readonly List<PPMapNode> Next = new();
        public readonly List<PPMapNode> Prev = new();

        public PPMapNodeType Type;
        // バトルのマスで戦うバトル定義。通常戦・エリートでは候補から引いたもの、ボスではボスのもの。バトル以外のマスでは null
        public PPBattleDefinition Battle;
        // 表示位置のゆらぎ。-1〜1 で持ち、表示側が間隔を掛ける
        public Vector2 Jitter;

        /* プロパティ */

        public int Floor => Key.x;
        public int Column => Key.y;
        public bool IsBattle => Type is PPMapNodeType.Battle or PPMapNodeType.Elite or PPMapNodeType.Boss;

        /* 生成 */

        public PPMapNode(int aFloor, int aColumn)
        {
            Key = new Vector2Int(aFloor, aColumn);
        }

        /* 操作 */

        public void Connect(PPMapNode aTo)
        {
            if (aTo == null || Next.Contains(aTo)) return;
            Next.Add(aTo);
            aTo.Prev.Add(this);
        }
    }

    // 生成されたマップ全体。マスは [段, 列] の格子に置き、使わない格子は null
    public class PPMap
    {
        /* 状態 */

        public readonly int Width;
        // ボスの段を含まない段数
        public readonly int Height;
        public PPMapNode Boss;
        // 最下段の始点の 1 マス
        public PPMapNode Start;

        private readonly PPMapNode[,] mGrid;

        /* 生成 */

        public PPMap(int aWidth, int aHeight)
        {
            Width = aWidth;
            Height = aHeight;
            mGrid = new PPMapNode[aHeight, aWidth];
        }

        /* 問い合わせ */

        // 段と列からマスを返す。ボスの段も引ける。無ければ null
        public PPMapNode Get(Vector2Int aKey)
        {
            if (Boss != null && aKey == Boss.Key) return Boss;
            if (aKey.x < 0 || aKey.x >= Height || aKey.y < 0 || aKey.y >= Width) return null;
            return mGrid[aKey.x, aKey.y];
        }

        public PPMapNode GetOrCreate(int aFloor, int aColumn)
        {
            var node = Get(new Vector2Int(aFloor, aColumn));
            if (node != null) return node;

            node = new PPMapNode(aFloor, aColumn);
            mGrid[aFloor, aColumn] = node;
            return node;
        }

        // ボスを除く全マスを、下の段から左の列の順に返す
        public IEnumerable<PPMapNode> AllNodes()
        {
            for (int f = 0; f < Height; f++)
            {
                for (int c = 0; c < Width; c++)
                {
                    if (mGrid[f, c] != null) yield return mGrid[f, c];
                }
            }
        }

        public IEnumerable<PPMapNode> AllNodesWithBoss()
        {
            foreach (var node in AllNodes()) yield return node;
            if (Boss != null) yield return Boss;
        }

        public List<PPMapNode> FloorNodes(int aFloor)
        {
            var list = new List<PPMapNode>();
            for (int c = 0; c < Width; c++)
            {
                var node = Get(new Vector2Int(aFloor, c));
                if (node != null) list.Add(node);
            }
            return list;
        }
    }

    // マップ定義とシードからマップを作る。同じ定義とシードからは同じマップになる
    // 経路は最下段の 1 マスから上へ交差しないように引き、最上段からボスの 1 マスへ集める。マスの種類と敵は階層ごとのイベントの重みで決める
    public static class PPMapGenerator
    {
        /* 定数 */

        private const string LogTag = "StageMap";
        // 規則に合う種類が引けなかったときに引き直す回数
        private const int PickAttemptCount = 30;

        /* 状態 */

        // イベントの種類とバトル定義の食い違いを警告し終えたマップ定義
        private static readonly HashSet<PPMapDefinition> sWarnedDefinitions = new();

        /* 生成 */

        // aProblems を渡すと、設定の誤りをコンソールに出さずにそこへ集める。調整ツールが何度も作って集計するときに使う
        public static PPMap Generate(PPMapDefinition aDefinition, int aSeed, List<string> aProblems = null)
        {
            var random = new System.Random(aSeed);
            var map = new PPMap(aDefinition.Width, aDefinition.Height);

            // すべての経路を最下段の中央の 1 マスから始め、そこから枝分かれさせる
            int startColumn = (map.Width - 1) / 2;
            for (int i = 0; i < aDefinition.PathCount; i++) CreatePath(map, aDefinition, startColumn, random);
            map.Start = map.Get(new Vector2Int(0, startColumn));

            AssignTypes(map, aDefinition, random, aProblems);
            CreateBoss(map, aDefinition, aProblems);

            foreach (var node in map.AllNodes())
            {
                node.Jitter = new Vector2((float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f);
            }
            return map;
        }

        /* 経路 */

        // 最下段から最上段まで 1 段ずつ進む。1 マスに集める階層では、どの列からでも中央の列のマスへ進む
        private static void CreatePath(PPMap aMap, PPMapDefinition aDefinition, int aStartColumn, System.Random aRandom)
        {
            int x = aStartColumn;
            var current = aMap.GetOrCreate(0, x);

            for (int floor = 0; floor < aMap.Height - 1; floor++)
            {
                bool isMerged = aDefinition.GetFloor(floor + 1)?.IsMerged ?? false;
                int nextX = isMerged ? aStartColumn : ChooseNextColumn(aMap, floor, x, aRandom);
                var next = aMap.GetOrCreate(floor + 1, nextX);
                current.Connect(next);
                current = next;
                x = nextX;
            }
        }

        // 真上と斜め上から、既存の経路と交差しない列を選ぶ。選べなければ真上へ進む
        private static int ChooseNextColumn(PPMap aMap, int aFloor, int aX, System.Random aRandom)
        {
            var candidates = new List<int>(3);
            for (int d = -1; d <= 1; d++)
            {
                int nx = aX + d;
                if (nx < 0 || nx >= aMap.Width) continue;
                if (WouldCross(aMap, aFloor, aX, nx)) continue;
                candidates.Add(nx);
            }
            if (candidates.Count == 0) return aX;
            return candidates[aRandom.Next(candidates.Count)];
        }

        // (段, x) → (段+1, nx) は、隣の (段, nx) → (段+1, x) と必ず交差するので弾く
        private static bool WouldCross(PPMap aMap, int aFloor, int aX, int aNx)
        {
            if (aNx == aX) return false;
            var neighbor = aMap.Get(new Vector2Int(aFloor, aNx));
            if (neighbor == null) return false;

            foreach (var next in neighbor.Next)
            {
                if (next.Column == aX) return true;
            }
            return false;
        }

        /* マスの種類 */

        // 最下段はスタート、それ以外は階層のイベントから引く。バトルのイベントならバトル定義も決める
        private static void AssignTypes(PPMap aMap, PPMapDefinition aDefinition, System.Random aRandom, List<string> aProblems)
        {
            if (aProblems != null) aProblems.AddRange(aDefinition.FindMismatchedBattles());
            else WarnMismatchedBattles(aDefinition);
            foreach (var node in aMap.AllNodes())
            {
                if (node.Floor == 0)
                {
                    node.Type = PPMapNodeType.Start;
                    continue;
                }
                var floorEvent = PickEvent(aMap, node, aDefinition, aRandom);
                if (floorEvent == null)
                {
                    node.Type = PPMapNodeType.Battle;
                    Report(aProblems, $"{node.Floor} 階層に引けるイベントがありません。マップ定義 {aDefinition.name} の {node.Floor} 階層に、重みが 0 より大きいイベントを足してください");
                    continue;
                }
                node.Type = floorEvent.Type;
                node.Battle = floorEvent.IsBattle ? floorEvent.Battle : null;
            }
        }

        // イベントの種類とバトル定義の「エリート」の食い違いを警告する。バトルから戻るたびに生成し直すため、同じ定義では Play 中に 1 回だけ出す
        private static void WarnMismatchedBattles(PPMapDefinition aDefinition)
        {
            if (!sWarnedDefinitions.Add(aDefinition)) return;
            foreach (var message in aDefinition.FindMismatchedBattles())
            {
                CustomConsoleLog.Warning(LogTag, message, aDefinition);
            }
        }

        // Play を始めるたびに警告済みの記録を空にする。ドメインの再読み込みを切っているため、前回の Play の記録が残るのを防ぐ
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetWarnedDefinitions() => sWarnedDefinitions.Clear();

        // 階層のイベントを重みで引く。重みで引く階層では、通常戦以外が並びの制限に合うまで引き直し、合わなければ通常戦のイベントから引く
        private static PPMapFloorEvent PickEvent(PPMap aMap, PPMapNode aNode, PPMapDefinition aDefinition, System.Random aRandom)
        {
            var floor = aDefinition.GetFloor(aNode.Floor);
            if (floor == null) return null;
            if (floor.IsFixed) return Roll(floor.Events, false, aRandom);

            var nextFloor = aDefinition.GetFloor(aNode.Floor + 1);
            for (int attempt = 0; attempt < PickAttemptCount; attempt++)
            {
                var picked = Roll(floor.Events, false, aRandom);
                if (picked == null) return null;
                if (picked.Type == PPMapNodeType.Battle) return picked;
                if (HasParentOfType(aNode, picked.Type)) continue;
                if (HasNeighborOfType(aMap, aNode, picked.Type)) continue;
                // 次の階層が全マス固定で同じ種類を出すなら、その手前には置かない
                if (IsFixedWith(nextFloor, picked.Type)) continue;
                return picked;
            }
            // 通常戦のイベントが無い階層では、制限を外して引く
            return Roll(floor.Events, true, aRandom) ?? Roll(floor.Events, false, aRandom);
        }

        // 引けるイベントから重みで 1 つ選ぶ。aBattleOnly なら通常戦だけから選ぶ。無ければ null
        private static PPMapFloorEvent Roll(IReadOnlyList<PPMapFloorEvent> aEvents, bool aBattleOnly, System.Random aRandom)
        {
            float total = 0f;
            foreach (var floorEvent in aEvents)
            {
                if (IsRollable(floorEvent, aBattleOnly)) total += floorEvent.Weight;
            }
            if (total <= 0f) return null;

            float v = (float)aRandom.NextDouble() * total;
            PPMapFloorEvent last = null;
            foreach (var floorEvent in aEvents)
            {
                if (!IsRollable(floorEvent, aBattleOnly)) continue;
                last = floorEvent;
                if ((v -= floorEvent.Weight) < 0f) return floorEvent;
            }
            // 小数の誤差で最後まで引けなかったときは、最後のイベントにする
            return last;
        }

        private static bool IsRollable(PPMapFloorEvent aEvent, bool aBattleOnly) => aEvent != null && aEvent.IsAvailable && (!aBattleOnly || aEvent.Type == PPMapNodeType.Battle);

        // 全マス固定の階層で、指定した種類のイベントを引くことがあるか
        private static bool IsFixedWith(PPMapFloor aFloor, PPMapNodeType aType)
        {
            if (aFloor == null || !aFloor.IsFixed) return false;
            foreach (var floorEvent in aFloor.Events)
            {
                if (floorEvent != null && floorEvent.IsAvailable && floorEvent.Type == aType) return true;
            }
            return false;
        }

        private static bool HasParentOfType(PPMapNode aNode, PPMapNodeType aType)
        {
            foreach (var prev in aNode.Prev)
            {
                if (prev.Type == aType) return true;
            }
            return false;
        }

        // 同じ段の左右のマス。左から順に種類を決めるため、実際に効くのは左隣だけ
        private static bool HasNeighborOfType(PPMap aMap, PPMapNode aNode, PPMapNodeType aType)
        {
            for (int d = -1; d <= 1; d += 2)
            {
                var neighbor = aMap.Get(new Vector2Int(aNode.Floor, aNode.Column + d));
                if (neighbor != null && neighbor.Type == aType) return true;
            }
            return false;
        }

        /* ボス */

        // 最上段のすべてのマスから、中央の列に置いたボスへつなぐ
        private static void CreateBoss(PPMap aMap, PPMapDefinition aDefinition, List<string> aProblems)
        {
            var boss = new PPMapNode(aMap.Height, (aMap.Width - 1) / 2)
            {
                Type = PPMapNodeType.Boss,
                Battle = aDefinition.Boss,
            };
            aMap.Boss = boss;
            if (boss.Battle == null)
            {
                Report(aProblems, $"マップ定義 {aDefinition.name} の「ボス」が未設定です。バトル定義を割り当ててください");
            }

            foreach (var top in aMap.FloorNodes(aMap.Height - 1)) top.Connect(boss);
        }

        /* ヘルパー */

        // 集める先があればそこへ足し、無ければエラーとしてコンソールに出す
        private static void Report(List<string> aProblems, string aMessage)
        {
            if (aProblems != null) aProblems.Add(aMessage);
            else CustomConsoleLog.Error(LogTag, aMessage);
        }
    }
}
