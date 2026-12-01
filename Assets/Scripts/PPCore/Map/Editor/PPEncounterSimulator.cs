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

    // 何度もマップを作って数えた結果。段の添字は、0 がスタート、1 からが階層、段数の位置がボス
    public sealed class PPEncounterReport
    {
        /* 状態 */

        public int MapCount;
        public int WalkCount;
        public float Seconds;
        // [段, マスの種類] ごとのマスの数
        public int[,] TypeCounts;
        public int[] NodeCounts;
        // 段ごとに、(種類, バトル定義) のマスの数。バトル以外はバトル定義が null
        public Dictionary<(PPMapNodeType, PPBattleDefinition), int>[] EventCounts;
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

        // 段 aFrom〜aTo のマスのうち、種類が aType だった割合(0〜1)。マスが無ければ -1
        public float GetTypeRatio(int aFrom, int aTo, PPMapNodeType aType)
        {
            int nodes = 0;
            int hits = 0;
            for (int floor = Mathf.Max(0, aFrom); floor <= aTo && floor < NodeCounts.Length; floor++)
            {
                nodes += NodeCounts[floor];
                hits += TypeCounts[floor, (int)aType];
            }
            return nodes > 0 ? (float)hits / nodes : -1f;
        }

        // 段 aFrom〜aTo のマスのうち、イベント aEvent(種類とバトル定義)になった割合(0〜1)。マスが無ければ -1
        public float GetEventRatio(int aFrom, int aTo, PPMapFloorEvent aEvent)
        {
            var key = (aEvent.Type, aEvent.IsBattle ? aEvent.Battle : null);
            int nodes = 0;
            int hits = 0;
            for (int floor = Mathf.Max(0, aFrom); floor <= aTo && floor < NodeCounts.Length; floor++)
            {
                nodes += NodeCounts[floor];
                hits += EventCounts[floor].GetValueOrDefault(key);
            }
            return nodes > 0 ? (float)hits / nodes : -1f;
        }

        // 段 aFrom〜aTo のバトルのマスの難易度ポイントの平均。バトルが無ければ -1
        public float GetDifficultyAverage(int aFrom, int aTo)
        {
            int count = 0;
            float sum = 0f;
            for (int floor = Mathf.Max(0, aFrom); floor <= aTo && floor < Difficulty.Length; floor++)
            {
                count += Difficulty[floor].Count;
                sum += Difficulty[floor].Sum;
            }
            return count > 0 ? sum / count : -1f;
        }
    }

    // マップ定義のエンカウントの出方を、ゲームと同じマップ生成で集計し、設定の気になる点を調べる
    public static class PPEncounterSimulator
    {
        /* 定数 */

        // 1 つのマップで、スタートからボスまで歩く経路の数
        public const int WalksPerMap = 8;
        // イベントの種類として選べるもの。スタート・ボスはマップが決めるため選ばせない
        public static readonly PPMapNodeType[] EventTypes = { PPMapNodeType.Battle, PPMapNodeType.Elite, PPMapNodeType.Upgrade, PPMapNodeType.Recruit };

        /* 集計 */

        // シード 0〜aMapCount-1 でマップを作り、マスの種類・イベント・経路で出会うバトルを数える
        public static PPEncounterReport Run(PPMapDefinition aDefinition, int aMapCount)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int floors = aDefinition.Height + 1;
            var report = new PPEncounterReport
            {
                MapCount = aMapCount,
                TypeCounts = new int[floors, System.Enum.GetValues(typeof(PPMapNodeType)).Length],
                NodeCounts = new int[floors],
                EventCounts = new Dictionary<(PPMapNodeType, PPBattleDefinition), int>[floors],
                Difficulty = new PPEncounterStat[floors],
            };
            for (int f = 0; f < floors; f++) report.EventCounts[f] = new Dictionary<(PPMapNodeType, PPBattleDefinition), int>();

            var unitsCache = new Dictionary<PPBattleDefinition, List<PPUnitDefinition>>();
            var pointsCache = new Dictionary<(PPBattleDefinition, int, PPMapNodeType), float>();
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
                CountNodes(aDefinition, map, report, pointsCache);

                var random = new System.Random(seed);
                for (int w = 0; w < WalksPerMap; w++) Walk(map, random, report, unitsCache, unitTotals);
            }

            int walks = report.WalkCount;
            foreach (var pair in unitTotals) report.UnitEncounters.Add((pair.Key, walks > 0 ? (float)pair.Value / walks : 0f));
            report.UnitEncounters.Sort((a, b) => b.PerWalk.CompareTo(a.PerWalk));
            report.Seconds = (float)watch.Elapsed.TotalSeconds;
            return report;
        }

        private static void CountNodes(PPMapDefinition aDefinition, PPMap aMap, PPEncounterReport aReport, Dictionary<(PPBattleDefinition, int, PPMapNodeType), float> aPointsCache)
        {
            int battles = 0;
            int elites = 0;
            foreach (var node in aMap.AllNodesWithBoss())
            {
                int floor = node.Floor;
                aReport.NodeCounts[floor]++;
                aReport.TypeCounts[floor, (int)node.Type]++;
                var key = (node.Type, node.IsBattle ? node.Battle : null);
                aReport.EventCounts[floor][key] = aReport.EventCounts[floor].GetValueOrDefault(key) + 1;
                if (!node.IsBattle || node.Battle == null) continue;
                battles++;
                if (node.Type == PPMapNodeType.Elite) elites++;
                var pointsKey = (node.Battle, floor, node.Type);
                if (!aPointsCache.TryGetValue(pointsKey, out float points))
                {
                    points = EstimateDifficulty(aDefinition, node.Battle, floor, node.Type);
                    aPointsCache[pointsKey] = points;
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

        // 階層で aEvent が引かれる確率(0〜1)。並びの制限で引き直す分は数えない
        public static float GetEventChance(PPMapFloor aFloor, PPMapFloorEvent aEvent)
        {
            float total = GetTotalWeight(aFloor);
            return total > 0f && aEvent != null && aEvent.IsAvailable ? aEvent.Weight / total : 0f;
        }

        // 階層で種類 aType のイベントが引かれる確率(0〜1)。並びの制限で引き直す分は数えない
        public static float GetTypeChance(PPMapFloor aFloor, PPMapNodeType aType)
        {
            float total = GetTotalWeight(aFloor);
            if (total <= 0f) return 0f;
            float hits = 0f;
            foreach (var floorEvent in aFloor.Events)
            {
                if (floorEvent != null && floorEvent.IsAvailable && floorEvent.Type == aType) hits += floorEvent.Weight;
            }
            return hits / total;
        }

        private static float GetTotalWeight(PPMapFloor aFloor)
        {
            if (aFloor == null) return 0f;
            float total = 0f;
            foreach (var floorEvent in aFloor.Events)
            {
                if (floorEvent != null && floorEvent.IsAvailable) total += floorEvent.Weight;
            }
            return total;
        }

        // そのマスのバトルで、敵のレベルを決めた後の難易度の目安。ボスは手で決めたレベル、ほかは目標の難易度へ割り振った値
        // 割り振りは無作為に選ぶが、目標に近い値で止まるため、決まったシードの 1 回で目安にする
        public static float EstimateDifficulty(PPMapDefinition aDefinition, PPBattleDefinition aBattle, int aFloor, PPMapNodeType aType)
        {
            if (aBattle == null) return 0f;
            var units = aBattle.Wave.CollectUnits();
            if (aType == PPMapNodeType.Boss)
            {
                var levels = aDefinition.GetBossLevels();
                float total = 0f;
                foreach (var unit in units)
                {
                    if (unit != null) total += unit.EvaluateDifficultyPoint(levels.GetValueOrDefault(unit, 1));
                }
                return total;
            }
            PPWaveLevelAllocator.Allocate(units, aDefinition.GetTargetDifficulty(aFloor, aType), new DefaultRandomProvider(0),
                PPRuntimeSettings.Current.Difficulty.AllocationDecay, out float achieved);
            return achieved;
        }

        // バトル定義の Lv1 の難易度(種類ごとの難易度ポイントの合計。丸めない)
        public static float BaseDifficulty(PPBattleDefinition aBattle)
        {
            float total = 0f;
            if (aBattle == null) return total;
            foreach (var unit in aBattle.Wave.CollectUnits())
            {
                if (unit != null) total += unit.EvaluateDifficultyPoint(1);
            }
            return total;
        }

        /* 点検 */

        // 集計しなくても分かる設定の気になる点を返す
        public static List<string> FindSettingProblems(PPMapDefinition aDefinition)
        {
            var problems = new List<string>();
            var floors = aDefinition.Floors;
            if (floors.Count == 0) problems.Add("階層がありません。1 階層以上足してください");

            var empty = new List<int>();
            var appearFloors = new Dictionary<PPBattleDefinition, List<int>>();
            for (int i = 0; i < floors.Count; i++)
            {
                int floorNumber = i + 1;
                var floor = floors[i];
                bool hasAvailable = false;
                if (floor != null)
                {
                    foreach (var floorEvent in floor.Events)
                    {
                        if (floorEvent == null) continue;
                        CheckEvent(floorEvent, floorNumber, problems);
                        if (!floorEvent.IsAvailable) continue;
                        CheckTarget(aDefinition, floorEvent, floorNumber, problems);
                        hasAvailable = true;
                        if (!floorEvent.IsBattle) continue;
                        if (!appearFloors.TryGetValue(floorEvent.Battle, out var list)) appearFloors[floorEvent.Battle] = list = new List<int>();
                        if (!list.Contains(floorNumber)) list.Add(floorNumber);
                    }
                }
                if (!hasAvailable) empty.Add(floorNumber);
            }
            if (empty.Count > 0) problems.Add($"{FormatFloors(empty)} 階層に引けるイベントがありません。ゲーム中にエラーになります");
            problems.AddRange(aDefinition.FindMismatchedBattles());

            foreach (var pair in appearFloors) CheckDepthStages(pair.Key, pair.Value, problems);
            if (aDefinition.Boss == null) problems.Add("ボスのバトル定義が未設定です");
            else CheckDepthStages(aDefinition.Boss, new List<int> { aDefinition.Height }, problems);
            return problems;
        }

        // Lv1 の時点で目標の難易度を超えるバトルは、レベルが足されないことを知らせる
        private static void CheckTarget(PPMapDefinition aDefinition, PPMapFloorEvent aEvent, int aFloor, List<string> aProblems)
        {
            if (!aEvent.IsBattle) return;
            float target = aDefinition.GetTargetDifficulty(aFloor, aEvent.Type);
            float baseDifficulty = BaseDifficulty(aEvent.Battle);
            if (baseDifficulty > target + 0.5f)
            {
                aProblems.Add($"{aFloor} 階層の{GetTypeName(aEvent.Type)} {aEvent.Battle.name} は Lv1 で難易度 {baseDifficulty:0.#} あり、目標 {target:0.#} を超えています。敵のレベルは足されません");
            }
        }

        private static void CheckEvent(PPMapFloorEvent aEvent, int aFloor, List<string> aProblems)
        {
            if (aEvent.Weight <= 0f) return;
            if (aEvent.Type is PPMapNodeType.Start or PPMapNodeType.Boss)
            {
                aProblems.Add($"{aFloor} 階層に「{GetTypeName(aEvent.Type)}」のイベントがあります。階層のイベントにはできないため引かれません");
            }
            else if (aEvent.IsBattle && aEvent.Battle == null)
            {
                aProblems.Add($"{aFloor} 階層の「{GetTypeName(aEvent.Type)}」にバトル定義がありません。引かれません");
            }
            else if (aEvent.IsBattle && !aEvent.Battle.HasEnemies)
            {
                aProblems.Add($"{aFloor} 階層の {aEvent.Battle.name} はウェーブに出す敵が無いため引かれません");
            }
        }

        // 層の深さの条件を持つ段階が、このマップで出てくる階層(= 深さ)のどれでも始まらなければ知らせる
        private static void CheckDepthStages(PPBattleDefinition aBattle, List<int> aFloors, List<string> aProblems)
        {
            aFloors.Sort();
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
                if (!canStart) aProblems.Add($"{aBattle.name} の段階「{stage.Name}」は、このマップで出てくる階層({FormatFloors(aFloors)})では層の深さの条件を満たさず始まりません");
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

        public static string GetTypeName(PPMapNodeType aType) => aType switch
        {
            PPMapNodeType.Battle => "通常戦",
            PPMapNodeType.Elite => "エリート",
            PPMapNodeType.Boss => "ボス",
            PPMapNodeType.Upgrade => "強化",
            PPMapNodeType.Recruit => "ユニット獲得",
            _ => "スタート",
        };

        // 昇順の階層の一覧を「1〜4, 7」のように縮めて書く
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
