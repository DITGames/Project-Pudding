/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPEncounterSimulator.cs
 * @author hqrse
 * @date 2026/11/30
 * @brief マップ定義からマップを何度も作ってエンカウントの出方を集計し、設定の気になる点を調べる
 * =====================================*/

using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PPCore
{
    // 最小・最大・平均を数えるための集計
    public struct PPEncounterStat
    {
        /* 状態 */

        public int Count;
        public float Sum;
        public float Min;
        public float Max;

        /* プロパティ */

        public float Average => Count > 0 ? Sum / Count : 0f;

        /* 操作 */

        public void Add(float aValue)
        {
            Min = Count == 0 ? aValue : Mathf.Min(Min, aValue);
            Max = Count == 0 ? aValue : Mathf.Max(Max, aValue);
            Sum += aValue;
            Count++;
        }
    }

    // 何度もマップを作って数えた結果。段の添字は最下段を 0 とした段
    public sealed class PPEncounterReport
    {
        /* 状態 */

        public int MapCount;
        public int WalkCount;
        public float Seconds;
        // [段, マスの種類] ごとのマスの数
        public int[,] TypeCounts;
        public int[] NodeCounts;
        // 段ごとに、バトル定義が置かれたマスの数
        public Dictionary<PPBattleDefinition, int>[] BattleCounts;
        public PPEncounterStat[] Difficulty;
        public PPEncounterStat BattlesPerMap;
        public PPEncounterStat ElitesPerMap;
        public PPEncounterStat BattlesPerWalk;
        public PPEncounterStat RepeatsPerWalk;
        // 1 本の経路で、そのユニットが出てくるバトルに出会う回数の平均。多い順
        public readonly List<(PPUnitDefinition Unit, float PerWalk)> UnitEncounters = new();
        // マップを作るときに出た設定の誤りと、出たマップの数
        public readonly Dictionary<string, int> GenerateProblems = new();

        /* 問い合わせ */

        // 段 aFloor のマスのうち、種類が aType だった割合(0〜1)。マスが無ければ -1
        public float GetTypeRatio(int aFloor, PPMapNodeType aType)
        {
            if (aFloor < 0 || aFloor >= NodeCounts.Length || NodeCounts[aFloor] == 0) return -1f;
            return (float)TypeCounts[aFloor, (int)aType] / NodeCounts[aFloor];
        }

        // 段 aFloor で種類が aType のマスのうち、バトル定義 aBattle が置かれた割合(0〜1)。そのマスが無ければ -1
        public float GetBattleRatio(int aFloor, PPMapNodeType aType, PPBattleDefinition aBattle)
        {
            if (aFloor < 0 || aFloor >= NodeCounts.Length) return -1f;
            int total = TypeCounts[aFloor, (int)aType];
            if (total == 0) return -1f;
            return (float)BattleCounts[aFloor].GetValueOrDefault(aBattle) / total;
        }
    }

    // マップ定義のエンカウントの出方を、ゲームと同じマップ生成で集計し、設定の気になる点を調べる
    public static class PPEncounterSimulator
    {
        /* 定数 */

        // 1 つのマップで、スタートからボスまで歩く経路の数
        public const int WalksPerMap = 8;

        /* 集計 */

        // シード 0〜aMapCount-1 でマップを作り、マスの種類・置かれたバトル定義・経路で出会うバトルを数える
        public static PPEncounterReport Run(PPMapDefinition aDefinition, int aMapCount)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int floors = aDefinition.Height + 1;
            var report = new PPEncounterReport
            {
                MapCount = aMapCount,
                TypeCounts = new int[floors, System.Enum.GetValues(typeof(PPMapNodeType)).Length],
                NodeCounts = new int[floors],
                BattleCounts = new Dictionary<PPBattleDefinition, int>[floors],
                Difficulty = new PPEncounterStat[floors],
            };
            for (int f = 0; f < floors; f++) report.BattleCounts[f] = new Dictionary<PPBattleDefinition, int>();

            var unitsCache = new Dictionary<PPBattleDefinition, List<PPUnitDefinition>>();
            var pointsCache = new Dictionary<PPBattleDefinition, int>();
            var unitTotals = new Dictionary<PPUnitDefinition, int>();
            var problems = new List<string>();
            var seenProblems = new HashSet<string>();
            for (int seed = 0; seed < aMapCount; seed++)
            {
                problems.Clear();
                var map = PPMapGenerator.Generate(aDefinition, seed, problems);
                seenProblems.Clear();
                foreach (var problem in problems)
                {
                    if (seenProblems.Add(problem)) report.GenerateProblems[problem] = report.GenerateProblems.GetValueOrDefault(problem) + 1;
                }
                CountNodes(map, report, pointsCache);

                var random = new System.Random(seed);
                for (int w = 0; w < WalksPerMap; w++) Walk(map, random, report, unitsCache, unitTotals);
            }

            int walks = report.WalkCount;
            foreach (var pair in unitTotals) report.UnitEncounters.Add((pair.Key, walks > 0 ? (float)pair.Value / walks : 0f));
            report.UnitEncounters.Sort((a, b) => b.PerWalk.CompareTo(a.PerWalk));
            report.Seconds = (float)watch.Elapsed.TotalSeconds;
            return report;
        }

        private static void CountNodes(PPMap aMap, PPEncounterReport aReport, Dictionary<PPBattleDefinition, int> aPointsCache)
        {
            int battles = 0;
            int elites = 0;
            foreach (var node in aMap.AllNodesWithBoss())
            {
                int floor = node.Floor;
                aReport.NodeCounts[floor]++;
                aReport.TypeCounts[floor, (int)node.Type]++;
                if (!node.IsBattle || node.Battle == null) continue;
                battles++;
                if (node.Type == PPMapNodeType.Elite) elites++;
                var counts = aReport.BattleCounts[floor];
                counts[node.Battle] = counts.GetValueOrDefault(node.Battle) + 1;
                if (!aPointsCache.TryGetValue(node.Battle, out int points))
                {
                    points = node.Battle.DifficultyPoints;
                    aPointsCache[node.Battle] = points;
                }
                aReport.Difficulty[floor].Add(points);
            }
            aReport.BattlesPerMap.Add(battles);
            aReport.ElitesPerMap.Add(elites);
        }

        // スタートから次のマスを等しい確率で選んでボスまで進み、戦うバトルの数・同じバトル定義の続き・出会うユニットを数える
        private static void Walk(PPMap aMap, System.Random aRandom, PPEncounterReport aReport,
            Dictionary<PPBattleDefinition, List<PPUnitDefinition>> aUnitsCache, Dictionary<PPUnitDefinition, int> aUnitTotals)
        {
            var node = aMap.Start;
            if (node == null) return;
            int battles = 0;
            int repeats = 0;
            PPBattleDefinition last = null;
            while (node != null)
            {
                if (node.IsBattle && node.Battle != null)
                {
                    battles++;
                    if (node.Battle == last) repeats++;
                    last = node.Battle;
                    if (!aUnitsCache.TryGetValue(node.Battle, out var units))
                    {
                        units = node.Battle.Wave.CollectUnits();
                        aUnitsCache[node.Battle] = units;
                    }
                    foreach (var unit in units) aUnitTotals[unit] = aUnitTotals.GetValueOrDefault(unit) + 1;
                }
                node = node.Next.Count > 0 ? node.Next[aRandom.Next(node.Next.Count)] : null;
            }
            aReport.WalkCount++;
            aReport.BattlesPerWalk.Add(battles);
            aReport.RepeatsPerWalk.Add(repeats);
        }

        /* 設定の確率 */

        // 段 aFloor で候補 aEntries から aEntry が選ばれる確率(0〜1)。その段に候補が無ければ -1
        public static float GetPickChance(IReadOnlyList<PPMapBattleEntry> aEntries, PPMapBattleEntry aEntry, int aFloor)
        {
            float total = 0f;
            foreach (var entry in aEntries)
            {
                if (entry != null && entry.IsAvailable(aFloor)) total += entry.GetWeight(aFloor);
            }
            if (total <= 0f) return -1f;
            return aEntry != null && aEntry.IsAvailable(aFloor) ? aEntry.GetWeight(aFloor) / total : 0f;
        }

        // 段 aFloor のマスが通常戦になり得るか。スタート・ユニット獲得の段と、通常戦でもエリートでもない最上段はならない
        public static bool CanBeBattle(PPMapDefinition aDefinition, int aFloor)
        {
            if (aFloor <= 0 || aFloor >= aDefinition.Height) return false;
            if (aFloor == aDefinition.Height - 1) return aDefinition.TopFloorType is PPMapNodeType.Battle or PPMapNodeType.Elite;
            return aFloor != aDefinition.RecruitFloor;
        }

        /* 点検 */

        // 集計しなくても分かる設定の気になる点を返す
        public static List<string> FindSettingProblems(PPMapDefinition aDefinition)
        {
            var problems = new List<string>();
            int height = aDefinition.Height;
            var noNormal = new List<int>();
            for (int floor = 1; floor < height; floor++)
            {
                if (CanBeBattle(aDefinition, floor) && !HasAvailable(aDefinition.NormalBattles, floor)) noNormal.Add(floor);
            }
            if (noNormal.Count > 0) problems.Add($"{FormatFloors(noNormal)} 段に通常敵の候補がありません。通常戦のマスになるとゲーム中にエラーになります");

            CheckEntries(aDefinition, aDefinition.NormalBattles, "通常敵", problems);
            CheckEntries(aDefinition, aDefinition.EliteBattles, "エリート", problems);
            problems.AddRange(aDefinition.FindMismatchedBattles());

            if (aDefinition.Boss == null) problems.Add("ボスのバトル定義が未設定です");
            else CheckDepthStages(aDefinition.Boss, new List<int> { height }, problems);

            if (aDefinition.FloorLevels.Count < height + 1)
            {
                problems.Add($"割り振るレベルが {aDefinition.FloorLevels.Count} 段分しかありません(ボスを含めて {height + 1} 段分要ります)。足りない段は最後の値になります");
            }
            return problems;
        }

        private static void CheckEntries(PPMapDefinition aDefinition, IReadOnlyList<PPMapBattleEntry> aEntries, string aListName, List<string> aProblems)
        {
            foreach (var entry in aEntries)
            {
                if (entry == null || entry.Battle == null)
                {
                    aProblems.Add($"「{aListName}」にバトル定義が空の候補があります");
                    continue;
                }
                if (!entry.Battle.HasEnemies)
                {
                    aProblems.Add($"{entry.Battle.name} のウェーブに出す敵が無いため、どの段にも出ません");
                    continue;
                }
                var floors = new List<int>();
                for (int floor = 1; floor < aDefinition.Height; floor++)
                {
                    if (entry.IsAvailable(floor)) floors.Add(floor);
                }
                if (floors.Count == 0) aProblems.Add($"「{aListName}」の {entry.Battle.name} は、どの段の重みも 0 のため出ません");
                else CheckDepthStages(entry.Battle, floors, aProblems);
            }
        }

        // 層の深さの条件を持つ段階が、このマップで出てくる段(= 深さ)のどれでも始まらなければ知らせる
        private static void CheckDepthStages(PPBattleDefinition aBattle, List<int> aFloors, List<string> aProblems)
        {
            foreach (var stage in aBattle.Wave.Stages)
            {
                if (stage == null || !HasDepthRow(stage.StartConditions)) continue;
                bool canStart = false;
                foreach (int floor in aFloors)
                {
                    if (CanStartAtDepth(stage.StartConditions, floor))
                    {
                        canStart = true;
                        break;
                    }
                }
                if (!canStart) aProblems.Add($"{aBattle.name} の段階「{stage.Name}」は、このマップで出てくる段({FormatFloors(aFloors)})では層の深さの条件を満たさず始まりません");
            }
        }

        private static bool HasDepthRow(IReadOnlyList<PPWaveStartCondition> aRows)
        {
            foreach (var row in aRows)
            {
                if (row != null && row.Kind == PPWaveStartKind.Depth) return true;
            }
            return false;
        }

        // 組のどれか 1 つで、深さの行がすべて成り立つか。深さ以外の行は成り立ち得るものとして見る
        private static bool CanStartAtDepth(IReadOnlyList<PPWaveStartCondition> aRows, int aDepth)
        {
            if (aRows.Count == 0) return true;
            for (int start = 0; start < aRows.Count; start = PPWaveConditionGroups.GetGroupEnd(aRows, start))
            {
                if (PPWaveConditionGroups.IsDepthRowsMet(aRows, start, PPWaveConditionGroups.GetGroupEnd(aRows, start), aDepth)) return true;
            }
            return false;
        }

        /* ヘルパー */

        private static bool HasAvailable(IReadOnlyList<PPMapBattleEntry> aEntries, int aFloor)
        {
            foreach (var entry in aEntries)
            {
                if (entry != null && entry.IsAvailable(aFloor)) return true;
            }
            return false;
        }

        // 昇順の段の一覧を「1〜4, 7」のように縮めて書く
        public static string FormatFloors(List<int> aFloors)
        {
            var builder = new StringBuilder();
            for (int i = 0; i < aFloors.Count; i++)
            {
                int start = aFloors[i];
                while (i + 1 < aFloors.Count && aFloors[i + 1] == aFloors[i] + 1) i++;
                if (builder.Length > 0) builder.Append(", ");
                builder.Append(start == aFloors[i] ? $"{start}" : $"{start}〜{aFloors[i]}");
            }
            return builder.ToString();
        }
    }
}
