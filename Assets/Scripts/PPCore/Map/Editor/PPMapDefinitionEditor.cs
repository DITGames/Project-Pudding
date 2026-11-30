/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPMapDefinitionEditor.cs
 * @author hqrse
 * @date 2026/11/30
 * @brief マップ定義のインスペクタ。階層とボスはエンカウント調整のウィンドウで直すため、要約と開くボタンだけを出す
 * =====================================*/

using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // PPMapDefinition のインスペクタ。階層・ボスの生の一覧は出さず、エンカウント調整のウィンドウへ案内する
    [CustomEditor(typeof(PPMapDefinition), true)]
    public class PPMapDefinitionEditor : UnityEditor.Editor
    {
        /* Unity イベント */

        public override void OnInspectorGUI()
        {
            var definition = (PPMapDefinition)target;
            if (GUILayout.Button("エンカウント調整で開く")) PPEncounterTuningWindow.Open(definition);
            int problems = PPEncounterSimulator.FindSettingProblems(definition).Count;
            string boss = definition.Boss != null ? definition.Boss.name : "未設定";
            EditorGUILayout.LabelField("階層", $"{definition.Floors.Count} 階層・ボス {boss}・気になる点 {problems}");
            EditorGUILayout.Space();

            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "mFloors", "mBoss", "mBossLevelPoints");
            serializedObject.ApplyModifiedProperties();
        }
    }
}
