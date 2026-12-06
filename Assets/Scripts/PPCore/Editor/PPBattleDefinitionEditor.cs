/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPBattleDefinitionEditor.cs
 * @author hqrse
 * @date 2026/11/23
 * @brief バトル定義のインスペクタ。バトルエディタを開くボタンとウェーブの要約、出てくるユニットから合計した難易度ポイント(層の深さ・エリート戦で変わるなら表)を出す
 * =====================================*/

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // PPBattleDefinition のインスペクタ。ウェーブはバトルエディタで編集するため、ここでは開くボタンと要約だけを出す
    // 既定の項目の下に、難易度ポイントの合計と内訳を編集不可で出す
    [CustomEditor(typeof(PPBattleDefinition), true)]
    public class PPBattleDefinitionEditor : UnityEditor.Editor
    {
        /* static 関数 */

        // 難易度ポイント(Lv1)の札の文。層の深さ・エリート戦の条件で変わるなら「最小〜最大」
        public static string DescribeDifficultyRange(PPBattleDefinition aDefinition)
        {
            if (!aDefinition.Wave.HasStaticConditions()) return $"難易度 Lv1 {aDefinition.DifficultyPoints}";
            int min = int.MaxValue;
            int max = int.MinValue;
            foreach (var (_, normal, elite) in CollectDifficultyRows(aDefinition))
            {
                min = Mathf.Min(min, Mathf.Min(normal, elite));
                max = Mathf.Max(max, Mathf.Max(normal, elite));
            }
            return min == max ? $"難易度 Lv1 {min}" : $"難易度 Lv1 {min}〜{max}";
        }

        // 難易度ポイント(Lv1)の説明。層の深さ・エリート戦の条件で変わるなら、深さの範囲ごとの通常戦・エリート戦の値を行に並べる
        public static string DescribeDifficultyTable(PPBattleDefinition aDefinition)
        {
            const string summary = "出てくる敵の種類ごとの難易度ポイント(Lv1)の合計";
            if (!aDefinition.Wave.HasStaticConditions()) return summary;
            var lines = new List<string> { $"{summary}。層の深さ・エリート戦の条件で出る敵が変わります" };
            foreach (var (label, normal, elite) in CollectDifficultyRows(aDefinition)) lines.Add($"{label}: 通常戦 {normal} / エリート戦 {elite}");
            return string.Join("\n", lines);
        }

        // 深さ 0 〜(条件の最大の深さ + 1)を調べ、通常戦・エリート戦の難易度ポイントが同じ深さを 1 行にまとめる。最後の行はそれより深いところも含む
        private static List<(string Label, int Normal, int Elite)> CollectDifficultyRows(PPBattleDefinition aDefinition)
        {
            var rows = new List<(string, int, int)>();
            int last = Mathf.Max(0, aDefinition.Wave.GetMaxConditionDepth() + 1);
            int start = 0;
            int normal = aDefinition.GetDifficultyPoints(new PPWaveBattleTraits(0, false));
            int elite = aDefinition.GetDifficultyPoints(new PPWaveBattleTraits(0, true));
            for (int depth = 1; depth <= last + 1; depth++)
            {
                bool isEnd = depth > last;
                int nextNormal = isEnd ? normal : aDefinition.GetDifficultyPoints(new PPWaveBattleTraits(depth, false));
                int nextElite = isEnd ? elite : aDefinition.GetDifficultyPoints(new PPWaveBattleTraits(depth, true));
                if (!isEnd && nextNormal == normal && nextElite == elite) continue;
                string label = isEnd ? (start == 0 ? "どの深さでも" : $"深さ {start}〜") : (start == depth - 1 ? $"深さ {start}" : $"深さ {start}〜{depth - 1}");
                rows.Add((label, normal, elite));
                start = depth;
                normal = nextNormal;
                elite = nextElite;
            }
            return rows;
        }

        /* Unity イベント */

        public override void OnInspectorGUI()
        {
            var definition = (PPBattleDefinition)target;
            var wave = definition.Wave;
            if (GUILayout.Button("バトルエディタで開く")) PPBattleEditorWindow.Open(definition);
            var problems = new List<string>();
            wave.Validate(problems);
            string infinite = wave.HasInfinite() ? "・無限あり" : string.Empty;
            string nodes = wave.UsesGraph ? $"スポーン {wave.Graph.Spawns.Count}" : $"段階 {wave.Stages.Count}";
            EditorGUILayout.LabelField("ウェーブ", $"{nodes}・敵 {wave.CountFiniteEnemies()} 体{infinite}・誤り {problems.Count}");
            EditorGUILayout.Space();

            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "mWave");
            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("難易度", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.IntField("難易度ポイント", definition.DifficultyPoints);
                EditorGUI.indentLevel++;
                if (wave.HasStaticConditions())
                {
                    EditorGUILayout.LabelField("層の深さ・エリート戦の条件で出る敵が変わります(上はすべてのスポーンの合計)", EditorStyles.wordWrappedMiniLabel);
                    foreach (var (label, normal, elite) in CollectDifficultyRows(definition)) EditorGUILayout.TextField(label, $"通常戦 {normal} / エリート戦 {elite}");
                }
                var units = wave.CollectUnits();
                if (units.Count == 0) EditorGUILayout.LabelField("ウェーブに出す敵がありません");
                foreach (var unit in units) EditorGUILayout.TextField(unit.DisplayName, $"Lv1 : {unit.EvaluateDifficultyPoint(1):0.0}");
                EditorGUI.indentLevel--;
            }
        }
    }
}
