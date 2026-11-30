/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPMapDefinitionEditor.cs
 * @author hqrse
 * @date 2026/11/30
 * @brief マップ定義のインスペクタ。段ごとの候補の重みと割り振るレベルはエンカウント調整のウィンドウで直すため、要約と開くボタンだけを出す
 * =====================================*/

using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // PPMapDefinition のインスペクタ。段の表(候補の重み・割り振るレベル)の生の一覧は出さず、エンカウント調整のウィンドウへ案内する
    [CustomEditor(typeof(PPMapDefinition), true)]
    public class PPMapDefinitionEditor : UnityEditor.Editor
    {
        /* Unity イベント */

        public override void OnInspectorGUI()
        {
            var definition = (PPMapDefinition)target;
            if (GUILayout.Button("エンカウント調整で開く")) PPEncounterTuningWindow.Open(definition);
            int problems = PPEncounterSimulator.FindSettingProblems(definition).Count;
            EditorGUILayout.LabelField("敵の候補", $"通常敵 {definition.NormalBattles.Count}・エリート {definition.EliteBattles.Count}・気になる点 {problems}");
            EditorGUILayout.Space();

            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "mNormalBattles", "mEliteBattles", "mFloorLevels");
            serializedObject.ApplyModifiedProperties();
        }
    }
}
