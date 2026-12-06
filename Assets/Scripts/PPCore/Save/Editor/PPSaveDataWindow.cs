/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPSaveDataWindow.cs
 * @author hqrse
 * @date 2026/12/02
 * @brief Editor の Play で使うセーブを選び、セーブの作成・複製・削除と閲覧済みの消去を行うウィンドウ
 * =====================================*/

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // セーブの一覧と中身を見て、Editor の Play で使うセーブと書き込まない設定を選ぶ。開発用に閲覧済みを消せる
    // 欄の数が変わる操作をしたら GUIUtility.ExitGUI でそのイベントを打ち切り、次の描画で描き直す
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
                if (GUILayout.Toggle(name == mViewing, label, EditorStyles.miniButton) && name != mViewing)
                {
                    mViewing = name;
                    GUIUtility.ExitGUI();
                }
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
                    if (GUILayout.Button("空で作成", GUILayout.Width(72f)))
                    {
                        CreateEmpty(mNewName);
                        GUIUtility.ExitGUI();
                    }
                    if (GUILayout.Button("複製", GUILayout.Width(48f)))
                    {
                        Duplicate(mViewing, mNewName);
                        GUIUtility.ExitGUI();
                    }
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
                    if (GUILayout.Button("Play で使う"))
                    {
                        PPUserDataStore.EditorPlaySaveName = mViewing;
                        GUIUtility.ExitGUI();
                    }
                }
                if (GUILayout.Button("フォルダを開く")) RevealFolder(mViewing);
                if (GUILayout.Button("閲覧済みを消す"))
                {
                    ConfirmClearSeen(mViewing);
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button("削除"))
                {
                    ConfirmDelete(mViewing);
                    GUIUtility.ExitGUI();
                }
            }

            if (!File.Exists(path))
            {
                EditorGUILayout.HelpBox("ユーザーデータのファイルはまだありません(記録されると作られます)", MessageType.Info);
                return;
            }
            var data = PPUserDataStore.ReadFile(mViewing, out var status);
            switch (status)
            {
                case PPUserDataReadStatus.IoError:
                    EditorGUILayout.HelpBox("ファイルを開けません(ほかのアプリが使っている・権限が無いなど)。開けないまま Play すると、空のデータで始め、ファイルには書きません", MessageType.Warning);
                    return;
                case PPUserDataReadStatus.Corrupt:
                    EditorGUILayout.HelpBox("ファイルを読み込めません。次にこのセーブで Play すると、.broken を付けて残し、空のデータで始めます", MessageType.Warning);
                    return;
                case PPUserDataReadStatus.Newer:
                    EditorGUILayout.HelpBox($"このビルドより新しい版(版 {data.Version})のファイルです。Play では読めた項目だけを使い、書き戻しません。「閲覧済みを消す」もファイルには効きません", MessageType.Warning);
                    break;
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
            if (!PPUserDataStore.WriteFile(aName, new PPUserData()))
            {
                ShowFailure("セーブを作成できません", $"「{aName}」を作れませんでした。詳しくはコンソールの警告を見てください");
                return;
            }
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
            try
            {
                Directory.CreateDirectory(destination);
                foreach (var file in Directory.GetFiles(source))
                {
                    File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // 途中まで写したフォルダは残す。消すかどうかは、フォルダを見て決めてもらう
                ShowFailure("セーブを複製できません", $"「{aSource}」を「{aName}」へ写せませんでした。途中まで写したフォルダが残っていることがあります。\n{e.Message}");
                return;
            }
            mViewing = aName;
            mNewName = string.Empty;
        }

        private void ConfirmClearSeen(string aName)
        {
            if (!EditorUtility.DisplayDialog("閲覧済みを消す", $"「{aName}」の閲覧済みのユニットをすべて未閲覧に戻します。元に戻せません", "消す", "やめる")) return;
            if (File.Exists(PPUserDataStore.GetUserDataPath(aName)) && !PPUserDataStore.ClearSeen(aName))
            {
                ShowFailure("閲覧済みを消せません", $"「{aName}」のファイルを書き換えられませんでした(開けない・壊れている・新しい版のどれか)。中身の欄の案内を見てください");
            }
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
            try
            {
                Directory.Delete(folder, true);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                ShowFailure("セーブを削除できません", $"「{aName}」のフォルダを消せませんでした。ほかのアプリがフォルダの中を開いていないか確かめてください。一部だけ消えていることがあります。\n{e.Message}");
            }
        }

        private static void RevealFolder(string aName)
        {
            string folder = PPUserDataStore.GetSaveFolder(aName);
            EditorUtility.RevealInFinder(Directory.Exists(folder) ? folder : PPUserDataStore.RootFolder);
        }

        /* ヘルパー */

        private static void ShowFailure(string aTitle, string aMessage) => EditorUtility.DisplayDialog(aTitle, aMessage, "閉じる");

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
