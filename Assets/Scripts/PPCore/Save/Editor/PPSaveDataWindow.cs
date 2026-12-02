/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPSaveDataWindow.cs
 * @author hqrse
 * @date 2026/12/02
 * @brief Editor の Play で使うセーブを選び、セーブの作成・複製・削除と閲覧済みの消去を行うウィンドウ
 * =====================================*/

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // セーブの一覧と中身を見て、Editor の Play で使うセーブと書き込まない設定を選ぶ。開発用に閲覧済みを消せる
    public class PPSaveDataWindow : EditorWindow
    {
        /* 状態 */

        // 中身を見ているセーブ
        private string mViewing;
        private string mNewName = string.Empty;
        // UnitId から表示名を引く表。開いたときに作る
        private readonly Dictionary<string, string> mUnitNames = new();
        private Vector2 mScroll;

        /* static 関数 */

        [MenuItem("Window/Project-Pudding/セーブデータ")]
        public static void Open() => GetWindow<PPSaveDataWindow>("セーブデータ");

        /* Unity イベント */

        private void OnEnable()
        {
            mViewing = PPUserDataStore.EditorPlaySaveName;
            mUnitNames.Clear();
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(PPUnitDefinition)))
            {
                var unit = AssetDatabase.LoadAssetAtPath<PPUnitDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (unit != null && !string.IsNullOrEmpty(unit.UnitId)) mUnitNames[unit.UnitId] = unit.DisplayName;
            }
        }

        private void OnGUI()
        {
            DrawPlaySettings();
            EditorGUILayout.Space();
            var names = CollectSaveNames();
            DrawSaveList(names);
            EditorGUILayout.Space();
            DrawCreate();
            EditorGUILayout.Space();
            mScroll = EditorGUILayout.BeginScrollView(mScroll);
            DrawViewing();
            EditorGUILayout.EndScrollView();
        }

        /* 描画 */

        // Play で使うセーブと書き込まない設定。Play 中なら、今の Play が使っているセーブも出す
        private void DrawPlaySettings()
        {
            EditorGUILayout.LabelField("Editor の Play", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("使うセーブ", PPUserDataStore.EditorPlaySaveName);
            bool readOnly = EditorGUILayout.Toggle(new GUIContent("書き込まない", "オンにすると読み込みだけ行い、記録はその Play の間だけメモリ上に残します"), PPUserDataStore.EditorReadOnly);
            if (readOnly != PPUserDataStore.EditorReadOnly) PPUserDataStore.EditorReadOnly = readOnly;
            EditorGUILayout.HelpBox($"選んだセーブと書き込まない設定は、次の Play から効きます。ビルドは常に「{PPUserDataStore.DefaultSaveName}」を使います", MessageType.None);
            if (Application.isPlaying)
            {
                EditorGUILayout.LabelField("今の Play", $"{PPUserDataStore.SaveName}{(PPUserDataStore.IsReadOnly ? "(書き込まない)" : string.Empty)}");
            }
        }

        // セーブの一覧。押すとそのセーブの中身を見る
        private void DrawSaveList(List<string> aNames)
        {
            EditorGUILayout.LabelField("セーブ", EditorStyles.boldLabel);
            foreach (var name in aNames)
            {
                string label = name;
                if (name == PPUserDataStore.EditorPlaySaveName) label += "  [Play で使う]";
                if (name == PPUserDataStore.DefaultSaveName) label += "  (ビルド用)";
                if (!Directory.Exists(PPUserDataStore.GetSaveFolder(name))) label += "  (まだ無い)";
                if (GUILayout.Toggle(name == mViewing, label, EditorStyles.miniButton)) mViewing = name;
            }
        }

        // 名前を入れて、新しい空のセーブを作るか、見ているセーブを複製する
        private void DrawCreate()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                mNewName = EditorGUILayout.TextField("新しい名前", mNewName);
                bool isValid = PPUserDataStore.IsValidSaveName(mNewName) && !Directory.Exists(PPUserDataStore.GetSaveFolder(mNewName));
                using (new EditorGUI.DisabledScope(!isValid))
                {
                    if (GUILayout.Button("空で作成", GUILayout.Width(72f))) CreateEmpty(mNewName);
                    if (GUILayout.Button("複製", GUILayout.Width(48f))) Duplicate(mViewing, mNewName);
                }
            }
            EditorGUILayout.HelpBox("名前は英数字と _ - だけです。「複製」は見ているセーブを丸ごと写します", MessageType.None);
        }

        // 見ているセーブの場所・中身と、そのセーブへの操作
        private void DrawViewing()
        {
            if (string.IsNullOrEmpty(mViewing)) return;
            EditorGUILayout.LabelField($"「{mViewing}」の中身", EditorStyles.boldLabel);
            string path = PPUserDataStore.GetUserDataPath(mViewing);
            EditorGUILayout.SelectableLabel(path, EditorStyles.miniLabel, GUILayout.Height(EditorGUIUtility.singleLineHeight));

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(mViewing == PPUserDataStore.EditorPlaySaveName))
                {
                    if (GUILayout.Button("Play で使う")) PPUserDataStore.EditorPlaySaveName = mViewing;
                }
                if (GUILayout.Button("フォルダを開く")) RevealFolder(mViewing);
                if (GUILayout.Button("閲覧済みを消す")) ConfirmClearSeen(mViewing);
                if (GUILayout.Button("削除")) ConfirmDelete(mViewing);
            }

            if (!File.Exists(path))
            {
                EditorGUILayout.HelpBox("ユーザーデータのファイルはまだありません(記録されると作られます)", MessageType.Info);
                return;
            }
            var data = PPUserDataStore.ReadFile(mViewing);
            if (data == null)
            {
                EditorGUILayout.HelpBox("ファイルを読み込めません。次にこのセーブで Play すると、.broken を付けて残し、空のデータで始めます", MessageType.Warning);
                return;
            }
            EditorGUILayout.LabelField("閲覧済みのユニット", $"{data.CountSeen()} 種類");
            using (new EditorGUI.IndentLevelScope())
            {
                foreach (var unit in data.Units)
                {
                    if (!unit.IsSeen) continue;
                    EditorGUILayout.LabelField(mUnitNames.TryGetValue(unit.UnitId, out var display) ? display : "(定義が見つからない)", unit.UnitId);
                }
            }
        }

        /* 操作 */

        private void CreateEmpty(string aName)
        {
            if (!PPUserDataStore.WriteFile(aName, new PPUserData())) return;
            mViewing = aName;
            mNewName = string.Empty;
        }

        // セーブのフォルダを丸ごと写す。元のフォルダが無ければ空で作る
        private void Duplicate(string aSource, string aName)
        {
            string source = PPUserDataStore.GetSaveFolder(aSource);
            if (!Directory.Exists(source))
            {
                CreateEmpty(aName);
                return;
            }
            string destination = PPUserDataStore.GetSaveFolder(aName);
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.GetFiles(source))
            {
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
            }
            mViewing = aName;
            mNewName = string.Empty;
        }

        private void ConfirmClearSeen(string aName)
        {
            if (!EditorUtility.DisplayDialog("閲覧済みを消す", $"「{aName}」の閲覧済みのユニットをすべて未閲覧に戻します。元に戻せません", "消す", "やめる")) return;
            PPUserDataStore.ClearSeen(aName);
        }

        // セーブのフォルダを消す。ビルド用のセーブは、消してよいか念を押す
        private void ConfirmDelete(string aName)
        {
            string folder = PPUserDataStore.GetSaveFolder(aName);
            if (!Directory.Exists(folder)) return;
            string message = aName == PPUserDataStore.DefaultSaveName
                ? $"「{aName}」はこの PC のビルドで遊んだときのセーブです。フォルダごと消します。元に戻せません"
                : $"「{aName}」のフォルダごと消します。元に戻せません";
            if (!EditorUtility.DisplayDialog("セーブを削除", message, "削除", "やめる")) return;
            Directory.Delete(folder, true);
        }

        private static void RevealFolder(string aName)
        {
            string folder = PPUserDataStore.GetSaveFolder(aName);
            EditorUtility.RevealInFinder(Directory.Exists(folder) ? folder : PPUserDataStore.RootFolder);
        }

        /* ヘルパー */

        // Save フォルダの中のセーブに、ビルド用・Editor の既定・Play で使うセーブを足して並べる(まだフォルダが無くても出す)
        private static List<string> CollectSaveNames()
        {
            var names = new List<string> { PPUserDataStore.DefaultSaveName, PPUserDataStore.EditorSaveName };
            if (Directory.Exists(PPUserDataStore.RootFolder))
            {
                foreach (var folder in Directory.GetDirectories(PPUserDataStore.RootFolder))
                {
                    string name = Path.GetFileName(folder);
                    if (PPUserDataStore.IsValidSaveName(name) && !names.Contains(name)) names.Add(name);
                }
            }
            if (!names.Contains(PPUserDataStore.EditorPlaySaveName)) names.Add(PPUserDataStore.EditorPlaySaveName);
            return names;
        }
    }
}
