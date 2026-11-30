/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPMapEncounterSimulator.cs
 * @author hqrse
 * @date 2026/11/30
 * @brief マップ定義から多数のマップを作り、段ごとのマスの種類・バトル定義の出現数・1 周の経路で出会う数を集計する
 * =====================================*/

using System;
using System.Collections.Generic;

namespace PPCore
{
    // 段に出てくる候補 1 件と、その段で選ばれる割合(0〜1)
    public readonly struct PPMapEncounterShare
    {
        public PPBattleDefinition Battle { get; }
        public float Share { get; }

        public PPMapEncounterShare(PPBattleDefinition aBattle, float aShare)
        {
            Battle = aBattle;
            Share = aShare;
        }
    }

    // 集計の結果。段は最下段を 0、ボスの段を Height として数える
    public sealed class PPMapEncounterStats
    {
        /* static 変数 */

        // マスの種類の数。種類の値は 0 から振られている
        public static readonly int TypeCount = ComputeTypeCount();

        /* 状態 */

        private readonly int[] mNodeCounts;
        private readonly int[,] mTypeCounts;
        // 通常戦なのにバトル定義が引けなかったマスの数
        private readonly int[] mMissingCounts;
        private readonly Dictionary<PPBattleDefinition, int> mBattleCounts = new();
        private readonly Dictionary<PPBattleDefinition, int> mRouteBattleCounts = new();
        private readonly int[] mRouteTypeCounts;

        /* プロパティ */

        public int MapCount { get; private set; }
        public int Height { get; }
        // 引けなかったマスの合計
        public int MissingTotal { get; private set; }

        /* 生成 */

        public PPMapEncounterStats(int aHeight)
        {
            Height = aHeight;
            mNodeCounts = new int[aHeight + 1];
            mTypeCounts = new int[aHeight + 1, TypeCount];
            mMissingCounts = new int[aHeight + 1];
            mRouteTypeCounts = new int[TypeCount];
        }

        /* 操作 */

        public void AddMap(PPMap aMap)
        {
            MapCount++;
            foreach (var node in aMap.AllNodesWithBoss())
            {
                if (node.Floor < 0 || node.Floor > Height) continue;
                mNodeCounts[node.Floor]++;
                mTypeCounts[node.Floor, (int)node.Type]++;
                if (node.Battle != null) Increment(mBattleCounts, node.Battle);
                else if (node.Type == PPMapNodeType.Battle)
                {
                    mMissingCounts[node.Floor]++;
                    MissingTotal++;
                }
            }
        }

        // 始点の次からボスまでに通ったマスを数える
        public void AddRoute(List<PPMapNode> aRoute)
        {
            foreach (var node in aRoute)
            {
                mRouteTypeCounts[(int)node.Type]++;
                if (node.Battle != null) Increment(mRouteBattleCounts, node.Battle);
            }
        }

        /* 問い合わせ */

        // 段のマスのうち、その種類だった割合(0〜1)
        public float GetTypeRatio(int aFloor, PPMapNodeType aType)
        {
            if (!IsFloorInRange(aFloor) || mNodeCounts[aFloor] == 0) return 0f;
            return (float)mTypeCounts[aFloor, (int)aType] / mNodeCounts[aFloor];
        }

        // 段にその種類のマスが 1 つでも出たか
        public bool HasType(int aFloor, PPMapNodeType aType) => IsFloorInRange(aFloor) && mTypeCounts[aFloor, (int)aType] > 0;

        // 1 マップあたりの、段のマスの数の平均
        public float GetNodesPerMap(int aFloor) => IsFloorInRange(aFloor) && MapCount > 0 ? (float)mNodeCounts[aFloor] / MapCount : 0f;

        public int GetMissingCount(int aFloor) => IsFloorInRange(aFloor) ? mMissingCounts[aFloor] : 0;

        // 1 マップあたりに、そのバトル定義のマスがいくつあるか
        public float GetBattlesPerMap(PPBattleDefinition aBattle) => PerMap(mBattleCounts, aBattle);

        // 1 周の経路で、そのバトル定義と何回戦うか
        public float GetBattlesPerRoute(PPBattleDefinition aBattle) => PerMap(mRouteBattleCounts, aBattle);

        // 1 周の経路で、その種類のマスを何回通るか
        public float GetTypePerRoute(PPMapNodeType aType) => MapCount > 0 ? (float)mRouteTypeCounts[(int)aType] / MapCount : 0f;

        /* ヘルパー */

        private bool IsFloorInRange(int aFloor) => aFloor >= 0 && aFloor <= Height;

        private float PerMap(Dictionary<PPBattleDefinition, int> aCounts, PPBattleDefinition aBattle)
        {
            if (aBattle == null || MapCount == 0 || !aCounts.TryGetValue(aBattle, out int count)) return 0f;
            return (float)count / MapCount;
        }

        private static void Increment(Dictionary<PPBattleDefinition, int> aCounts, PPBattleDefinition aBattle)
        {
            aCounts.TryGetValue(aBattle, out int count);
            aCounts[aBattle] = count + 1;
        }

        private static int ComputeTypeCount()
        {
            int max = 0;
            foreach (int value in Enum.GetValues(typeof(PPMapNodeType))) max = Math.Max(max, value);
            return max + 1;
        }
    }

    // マップ定義からシードを 1 つずつ変えてマップを作り、集計する。生成はゲームと同じ PPMapGenerator を使う
    public static class PPMapEncounterSimulator
    {
        /* 操作 */

        // aFirstSeed から aCount 個のシードでマップを作る。経路は各マップで、次のマスを等しい確率で選んで 1 本たどる
        public static PPMapEncounterStats Run(PPMapDefinition aDefinition, int aCount, int aFirstSeed)
        {
            var stats = new PPMapEncounterStats(aDefinition.Height);
            var route = new List<PPMapNode>();
            for (int i = 0; i < aCount; i++)
            {
                int seed = unchecked(aFirstSeed + i);
                var map = PPMapGenerator.Generate(aDefinition, seed, false);
                stats.AddMap(map);
                WalkRoute(map, new Random(seed), route);
                stats.AddRoute(route);
            }
            return stats;
        }

        /* 問い合わせ */

        // 段に出てくる候補と、重みから決まる選ばれる割合。出てくる候補が無ければ空
        public static List<PPMapEncounterShare> GetShares(IReadOnlyList<PPMapBattleEntry> aEntries, int aFloor)
        {
            var shares = new List<PPMapEncounterShare>();
            float total = 0f;
            foreach (var entry in aEntries)
            {
                if (entry != null && entry.IsAvailable(aFloor)) total += entry.Weight;
            }
            if (total <= 0f) return shares;

            foreach (var entry in aEntries)
            {
                if (entry != null && entry.IsAvailable(aFloor)) shares.Add(new PPMapEncounterShare(entry.Battle, entry.Weight / total));
            }
            return shares;
        }

        /* ヘルパー */

        private static void WalkRoute(PPMap aMap, Random aRandom, List<PPMapNode> aRoute)
        {
            aRoute.Clear();
            var node = aMap.Start;
            while (node != null && node.Next.Count > 0)
            {
                node = node.Next[aRandom.Next(node.Next.Count)];
                aRoute.Add(node);
            }
        }
    }
}
