/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveLegacyConverter.cs
 * @author hqrse
 * @date 2026/12/07
 * @brief 段階の形のウェーブをノード形式(開始・分岐・待機・スポーンと線)へ変換する一時的な処理。全アセットを変換したら消す
 * =====================================*/

using System.Collections.Generic;
using CustomConsole;
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // 段階 1 つをスポーン 1 つ(識別子は段階のまま)にし、始まる条件があれば前に待機、層の深さ・エリート戦の行があればさらに前に分岐を置く
    // 「バトル開始から待つ」は開始からの線、行き先はスポーンの出口からの線(拠点の HP の条件があれば分岐を挟む)にする
    public static class PPWaveLegacyConverter
    {
        /* 定数 */

        private const string LogTag = "Battle";
        private const float ColumnWidth = 240f;
        private const float RowHeight = 170f;

        /* static 関数 */

        [MenuItem("Window/Project-Pudding/ウェーブを段階からノード形式へ変換(一時)")]
        private static void ConvertAllFromMenu()
        {
            string summary = ConvertAll();
            CustomConsoleLog.Log(LogTag, summary);
            EditorUtility.DisplayDialog("ウェーブの変換", summary, "OK");
        }

        /* 操作 */

        // 段階があってノードの無いバトル定義をすべて変換して保存する。結果の要約を返す
        public static string ConvertAll()
        {
            var lines = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:PPBattleDefinition"))
            {
                var battle = AssetDatabase.LoadAssetAtPath<PPBattleDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (battle == null || battle.Wave.UsesGraph) continue;
                lines.Add(Convert(battle));
            }
            AssetDatabase.SaveAssets();
            return lines.Count == 0 ? "変換するバトル定義はありません" : string.Join("\n", lines);
        }

        // バトル定義 1 つを変換し、段階を消す(Undo できる)。変換できなければ何も変えず、理由を返す
        public static string Convert(PPBattleDefinition aBattle)
        {
            var wave = aBattle.Wave;
            if (wave.Graph.HasContent) return $"{aBattle.name}: すでにノードがあるため変換しません";
            if (!TryBuild(wave, out var graph, out string error)) return $"{aBattle.name}: 変換できません({error})";
            int stageCount = wave.Stages.Count;

            var serialized = new SerializedObject(aBattle);
            serialized.FindProperty("mWave.mGraph").boxedValue = graph;
            serialized.FindProperty("mWave.mStages").ClearArray();
            serialized.ApplyModifiedProperties();
            Undo.SetCurrentGroupName("ウェーブをノード形式へ変換");
            EditorUtility.SetDirty(aBattle);
            return $"{aBattle.name}: 段階 {stageCount} → 分岐 {graph.Branches.Count}・待機 {graph.Waits.Count}・スポーン {graph.Spawns.Count}・線 {graph.Links.Count}";
        }

        // 段階の一覧からノードと線を作る。組ごとに層の深さ・エリート戦の行が違う段階があれば作らず false
        public static bool TryBuild(PPWaveDefinition aWave, out PPWaveGraph aGraph, out string aError)
        {
            aGraph = null;
            aError = null;
            var stages = aWave.Stages;
            var branches = new List<PPWaveBranchNode>();
            var waits = new List<PPWaveWaitNode>();
            var spawns = new List<PPWaveSpawnNode>();
            var links = new List<PPWaveLink>();
            // 段階の識別子 → その段階へ入るノード(分岐・待機・スポーンのうち最初のもの)
            var entries = new Dictionary<string, string>();

            for (int i = 0; i < stages.Count; i++)
            {
                var stage = stages[i];
                if (stage == null) continue;
                string name = aWave.GetStageName(stage.Id);
                float y = i * RowHeight;
                spawns.Add(new PPWaveSpawnNode(name, CopySpawns(stage.Spawns), false, new Vector2(ColumnWidth * 3f, y), stage.Id));

                if (!TrySplitStatic(stage.StartConditions, out var staticRows, out var dynamicGroups))
                {
                    aError = $"段階「{name}」の条件の組ごとに層の深さ・エリート戦の行が違います";
                    return false;
                }
                // 動く条件の無い組があれば、分岐を通ればすぐ出し始める(条件なしと同じ)
                bool hasEmptyGroup = dynamicGroups.Exists(g => g.Count == 0);
                string entry = stage.Id;
                if (stage.StartConditions.Count > 0 && !hasEmptyGroup)
                {
                    string waitId = PPWaveNode.NewId();
                    waits.Add(new PPWaveWaitNode($"{name}を待つ", JoinGroups(dynamicGroups), new Vector2(ColumnWidth * 2f, y), waitId));
                    links.Add(new PPWaveLink(waitId, PPWavePort.Out, entry));
                    entry = waitId;
                }
                if (staticRows.Count > 0)
                {
                    string branchId = PPWaveNode.NewId();
                    branches.Add(new PPWaveBranchNode($"{name}の深さ・種類", JoinGroups(new List<List<PPWaveStartCondition>> { staticRows }), new Vector2(ColumnWidth, y), branchId));
                    links.Add(new PPWaveLink(branchId, PPWavePort.Yes, entry));
                    entry = branchId;
                }
                entries[stage.Id] = entry;
                if (stage.WaitsFromBattleStart) links.Add(new PPWaveLink(PPWaveStartNode.StartId, PPWavePort.Out, entry));
            }

            for (int i = 0; i < stages.Count; i++)
            {
                var stage = stages[i];
                if (stage == null) continue;
                foreach (var next in stage.Nexts)
                {
                    if (next == null || !entries.TryGetValue(next.TargetId ?? string.Empty, out string target)) continue;
                    var port = next.Timing switch
                    {
                        PPWaveNextTiming.Finished => PPWavePort.Finished,
                        PPWaveNextTiming.Wiped => PPWavePort.Wiped,
                        _ => PPWavePort.Started,
                    };
                    if (next.Condition == PPWaveNextCondition.None)
                    {
                        links.Add(new PPWaveLink(stage.Id, port, target));
                        continue;
                    }
                    // 行き先の HP の条件は、出口と行き先の間の分岐にする。「より上なら」は「以下」の否定
                    bool isAbove = next.Condition == PPWaveNextCondition.BaseHpAbove;
                    var row = PPWaveStartCondition.BaseHp(next.Side, next.Percent).With(PPWaveConditionJoin.Or, isAbove);
                    string branchId = PPWaveNode.NewId();
                    branches.Add(new PPWaveBranchNode($"{aWave.GetStageName(next.TargetId)}へ進む HP", new[] { row }, new Vector2(ColumnWidth * 4f, i * RowHeight + 60f), branchId));
                    links.Add(new PPWaveLink(stage.Id, port, branchId));
                    links.Add(new PPWaveLink(branchId, PPWavePort.Yes, target));
                }
            }

            aGraph = new PPWaveGraph(new PPWaveStartNode(new Vector2(-ColumnWidth, 0f)), branches, waits, spawns, links);
            return true;
        }

        /* ヘルパー */

        // 条件の行を、層の深さ・エリート戦の行(どの組にも同じものがあるときだけ)と、組ごとの残りの行に分ける
        // 組によって層の深さ・エリート戦の行が違えば false
        private static bool TrySplitStatic(IReadOnlyList<PPWaveStartCondition> aRows, out List<PPWaveStartCondition> aStatic, out List<List<PPWaveStartCondition>> aDynamicGroups)
        {
            aStatic = new List<PPWaveStartCondition>();
            aDynamicGroups = new List<List<PPWaveStartCondition>>();
            List<string> firstKeys = null;
            for (int start = 0; start < aRows.Count; start = PPWaveConditionGroups.GetGroupEnd(aRows, start))
            {
                int end = PPWaveConditionGroups.GetGroupEnd(aRows, start);
                var keys = new List<string>();
                var statics = new List<PPWaveStartCondition>();
                var dynamics = new List<PPWaveStartCondition>();
                for (int i = start; i < end; i++)
                {
                    var row = aRows[i];
                    if (row == null) continue;
                    if (!row.IsStatic)
                    {
                        dynamics.Add(row);
                        continue;
                    }
                    // 「1 度だけ」の深さ・エリート戦の行は、分岐では表せない
                    if (row.IsOnce) return false;
                    keys.Add(GetStaticKey(row));
                    statics.Add(row);
                }
                keys.Sort();
                if (firstKeys == null)
                {
                    firstKeys = keys;
                    aStatic = statics;
                }
                else if (string.Join("|", firstKeys) != string.Join("|", keys)) return false;
                aDynamicGroups.Add(dynamics);
            }
            return true;
        }

        private static string GetStaticKey(PPWaveStartCondition aRow) => $"{aRow.Kind}:{aRow.DepthCompare}:{aRow.Depth}:{aRow.IsNegated}";

        // 組の一覧を、組の先頭を「または」、組の中を「かつ」でつないだ行の一覧にする。行は写しを作る
        private static List<PPWaveStartCondition> JoinGroups(List<List<PPWaveStartCondition>> aGroups)
        {
            var rows = new List<PPWaveStartCondition>();
            foreach (var group in aGroups)
            {
                for (int i = 0; i < group.Count; i++)
                {
                    var copy = JsonUtility.FromJson<PPWaveStartCondition>(JsonUtility.ToJson(group[i]));
                    rows.Add(copy.With(i == 0 ? PPWaveConditionJoin.Or : PPWaveConditionJoin.And, copy.IsNegated));
                }
            }
            return rows;
        }

        private static List<PPWaveSpawn> CopySpawns(IReadOnlyList<PPWaveSpawn> aSpawns)
        {
            var copies = new List<PPWaveSpawn>();
            foreach (var spawn in aSpawns)
            {
                // ユニットの参照は JsonUtility で写せないため、欄を指定して作り直す
                copies.Add(spawn == null ? new PPWaveSpawn() : new PPWaveSpawn(spawn.Unit, RawCount(spawn), spawn.Interval, spawn.FirstDelay));
            }
            return copies;
        }

        // 数の欄の値。無限(0)は Count でも 0
        private static int RawCount(PPWaveSpawn aSpawn) => aSpawn.IsInfinite ? 0 : aSpawn.Count;
    }
}
