/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPMapDefinitionEditor.cs
 * @author hqrse
 * @date 2026/11/30
 * @brief マップ定義のインスペクタ。既定の項目の上に、エンカウント表を開くボタンを出す
 * =====================================*/

using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // PPMapDefinition のインスペクタ。項目は既定のまま描き、上にエンカウント表を開くボタンを足す
    [CustomEditor(typeof(PPMapDefinition), true)]
    public class PPMapDefinitionEditor : UnityEditor.Editor
    {
        /* Unity イベント */

        public override void OnInspectorGUI()
        {
            if (GUILayout.Button("エンカウント表で開く")) PPMapEncounterWindow.Open((PPMapDefinition)target);
            EditorGUILayout.Space();
            DrawDefaultInspector();
        }
    }
}
