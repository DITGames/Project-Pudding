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

            var unitsCache = new Dictionary<(PPBattleDefinition, int, PPMapNodeType), List<PPUnitDefinition>>();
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

        // スタートから次のマスを等しい確率で選んでボスまで進み、戦うバトルの数・同じバトル定義の続き・出会うユニット(その階層・種類で出るもの)を数える
        private static void Walk(PPMap aMap, System.Random aRandom, PPEncounterReport aReport,
            Dictionary<(PPBattleDefinition, int, PPMapNodeType), List<PPUnitDefinition>> aUnitsCache, Dictionary<PPUnitDefinition, int> aUnitTotals)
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
                    var unitsKey = (node.Battle, node.Floor, node.Type);
                    if (!aUnitsCache.TryGetValue(unitsKey, out var units))
                    {
                        units = node.Battle.Wave.CollectUnits(GetTraits(node.Floor, node.Type));
                        aUnitsCache[unitsKey] = units;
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

        // 階層 aFloor(= 層の深さ)・種類 aType のマスのバトルで、ウェーブの始まる条件が比べる性質。ボスはエリートではない
        public static PPWaveBattleTraits GetTraits(int aFloor, PPMapNodeType aType) => new(aFloor, aType == PPMapNodeType.Elite);

        // そのマスのバトルで、敵のレベルを決めた後の難易度の目安。ボスは手で決めたレベル、ほかは目標の難易度へ割り振った値
        // 敵はその階層・種類で出るものだけを数える。割り振りは無作為に選ぶが、目標に近い値で止まるため、決まったシードの 1 回で目安にする
        public static float EstimateDifficulty(PPMapDefinition aDefinition, PPBattleDefinition aBattle, int aFloor, PPMapNodeType aType)
        {
            if (aBattle == null) return 0f;
            var units = aBattle.Wave.CollectUnits(GetTraits(aFloor, aType));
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

        // 階層 aFloor・種類 aType のマスでのバトル定義の Lv1 の難易度(そこで出る種類ごとの難易度ポイントの合計。丸めない)
        public static float BaseDifficulty(PPBattleDefinition aBattle, int aFloor, PPMapNodeType aType)
        {
            float total = 0f;
            if (aBattle == null) return total;
            foreach (var unit in aBattle.Wave.CollectUnits(GetTraits(aFloor, aType)))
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
            var appearances = new Dictionary<PPBattleDefinition, List<(int Floor, PPMapNodeType Type)>>();
            for (int i = 0; i < floors.Count; i++)
            {
                int floorNumber = i + 1;
                var floor = floors[i];
                bool hasAvailable = false;
                if (floor != null)
                {
                    CheckBaseScale(floor, floorNumber, problems);
                    foreach (var floorEvent in floor.Events)
                    {
                        if (floorEvent == null) continue;
                        CheckEvent(floorEvent, floorNumber, problems);
                        if (!floorEvent.IsAvailable) continue;
                        CheckTarget(aDefinition, floorEvent, floorNumber, problems);
                        CheckBaseHp(floor, floorEvent, floorNumber, problems);
                        hasAvailable = true;
                        if (!floorEvent.IsBattle) continue;
                        if (!appearances.TryGetValue(floorEvent.Battle, out var list)) appearances[floorEvent.Battle] = list = new List<(int, PPMapNodeType)>();
                        if (!list.Contains((floorNumber, floorEvent.Type))) list.Add((floorNumber, floorEvent.Type));
                    }
                }
                if (!hasAvailable) empty.Add(floorNumber);
            }
            if (empty.Count > 0) problems.Add($"{FormatFloors(empty)} 階層に引けるイベントがありません。ゲーム中にエラーになります");

            foreach (var pair in appearances) CheckStaticStages(pair.Key, pair.Value, problems);
            if (aDefinition.Boss == null) problems.Add("ボスのバトル定義が未設定です");
            else CheckStaticStages(aDefinition.Boss, new List<(int, PPMapNodeType)> { (aDefinition.Height, PPMapNodeType.Boss) }, problems);
            return problems;
        }

        // Lv1 の時点で目標の難易度を超えるバトルは、レベルが足されないことを知らせる
        private static void CheckTarget(PPMapDefinition aDefinition, PPMapFloorEvent aEvent, int aFloor, List<string> aProblems)
        {
            if (!aEvent.IsBattle) return;
            float target = aDefinition.GetTargetDifficulty(aFloor, aEvent.Type);
            float baseDifficulty = BaseDifficulty(aEvent.Battle, aFloor, aEvent.Type);
            if (baseDifficulty > target + 0.5f)
            {
                aProblems.Add($"{aFloor} 階層の{GetTypeName(aEvent.Type)} {aEvent.Battle.name} は Lv1 で難易度 {baseDifficulty:0.#} あり、目標 {target:0.#} を超えています。敵のレベルは足されません");
            }
        }

        // 拠点HP倍率の最小が最大を超えている・下限より小さい値を知らせる。どちらもゲームでは直して使う
        private static void CheckBaseScale(PPMapFloor aFloor, int aFloorNumber, List<string> aProblems)
        {
            CheckBaseScalePair(aFloor.NormalBaseScaleMin, aFloor.NormalBaseScaleMax, aFloorNumber, PPMapNodeType.Battle, aProblems);
            CheckBaseScalePair(aFloor.EliteBaseScaleMin, aFloor.EliteBaseScaleMax, aFloorNumber, PPMapNodeType.Elite, aProblems);
        }

        private static void CheckBaseScalePair(float aMin, float aMax, int aFloor, PPMapNodeType aType, List<string> aProblems)
        {
            string name = $"{aFloor} 階層の拠点HP倍率({GetTypeName(aType)})";
            if (aMin < PPBaseHpScaleRange.MinScale || aMax < PPBaseHpScaleRange.MinScale)
            {
                aProblems.Add($"{name}に {PPBaseHpScaleRange.MinScale} より小さい値があります。{PPBaseHpScaleRange.MinScale} として使います");
            }
            if (aMin > aMax) aProblems.Add($"{name}の最小 {aMin:0.###} が最大 {aMax:0.###} を超えています。入れ替えて使います");
        }

        // 倍率の最小で、敵拠点の HP が丸めの下限に張り付くバトルを知らせる
        private static void CheckBaseHp(PPMapFloor aFloor, PPMapFloorEvent aEvent, int aFloorNumber, List<string> aProblems)
        {
            if (!aEvent.IsBattle) return;
            var range = aFloor.GetBaseScale(aEvent.Type);
            if (range.IsOne) return;
            float baseHp = aEvent.Battle.EnemyBase.MaxHp;
            double raw = (double)baseHp * range.Min;
            if (raw >= PPBaseHpScaleRange.RoundUnit * 0.5d) return;
            aProblems.Add($"{aFloorNumber} 階層の{GetTypeName(aEvent.Type)} {aEvent.Battle.name} の拠点HPは、倍率の最小 {range.Min:0.###} で {PPBaseHpScaleRange.RoundUnit:0} 未満になります。{PPBaseHpScaleRange.RoundUnit:0} にします");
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

        // 層の深さ・エリート戦の条件を持つ段階が、このマップで出てくる階層 × 種類のどれでも始まらなければ知らせる
        // 階層 × 種類によっては出る敵がいないバトルも知らせる
        private static void CheckStaticStages(PPBattleDefinition aBattle, List<(int Floor, PPMapNodeType Type)> aAppearances, List<string> aProblems)
        {
            aAppearances.Sort();
            var wave = aBattle.Wave;
            var noEnemies = new List<string>();
            foreach (var (floor, type) in aAppearances)
            {
                if (wave.CollectUnits().Count > 0 && wave.CollectUnits(GetTraits(floor, type)).Count == 0) noEnemies.Add($"{floor} 階層の{GetTypeName(type)}");
            }
            if (noEnemies.Count > 0) aProblems.Add($"{aBattle.name} は {string.Join("・", noEnemies)}では、層の深さ・エリート戦の条件で始まる段階に敵がいないため、敵が出ません");

            if (wave.UsesGraph)
            {
                CheckStaticSpawns(aBattle, aAppearances, aProblems);
                return;
            }
            foreach (var stage in wave.Stages)
            {
                if (stage == null || !HasStaticRow(stage.StartConditions)) continue;
                bool canStart = false;
                foreach (var (floor, type) in aAppearances)
                {
                    if (PPWaveConditionGroups.CanStart(stage.StartConditions, GetTraits(floor, type)))
                    {
                        canStart = true;
                        break;
                    }
                }
                if (!canStart) aProblems.Add($"{aBattle.name} の段階「{stage.Name}」は、このマップで出てくる階層・種類({FormatAppearances(aAppearances)})では層の深さ・エリート戦の条件を満たさず始まりません");
            }
        }

        // ノード形式のウェーブで、層の深さ・エリート戦の分岐の先にあるスポーンが、このマップで出てくる階層 × 種類のどれでもたどり着かなければ知らせる
        private static void CheckStaticSpawns(PPBattleDefinition aBattle, List<(int Floor, PPMapNodeType Type)> aAppearances, List<string> aProblems)
        {
            var graph = aBattle.Wave.Graph;
            var reachable = graph.CollectReachable();
            var reachedHere = new HashSet<string>();
            foreach (var (floor, type) in aAppearances) reachedHere.UnionWith(graph.CollectReachable(GetTraits(floor, type)));
            foreach (var spawn in graph.Spawns)
            {
                if (spawn == null || !reachable.Contains(spawn.Id) || reachedHere.Contains(spawn.Id)) continue;
                aProblems.Add($"{aBattle.name} のスポーン「{graph.GetNodeName(spawn.Id)}」は、このマップで出てくる階層・種類({FormatAppearances(aAppearances)})では層の深さ・エリート戦の分岐でたどり着きません");
            }
        }

        private static bool HasStaticRow(IReadOnlyList<PPWaveStartCondition> aRows)
        {
            foreach (var row in aRows)
            {
                if (row != null && row.IsStatic) return true;
            }
            return false;
        }

        // 「1 通常戦・2 エリート」の形
        private static string FormatAppearances(List<(int Floor, PPMapNodeType Type)> aAppearances)
        {
            var parts = new List<string>();
            foreach (var (floor, type) in aAppearances) parts.Add($"{floor} {GetTypeName(type)}");
            return string.Join("・", parts);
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
