/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPUserDataStore.cs
 * @author hqrse
 * @date 2026/12/02
 * @brief ユーザーデータ(閲覧済みのユニットなど)のファイルへの保存・読み込みと、使うセーブの決定
 * =====================================*/

using System;
using System.Collections.Generic;
using System.IO;
using CustomConsole;
using UnityEngine;

namespace PPCore
{
    // ユーザーデータのファイルを読んだ結果
    public enum PPUserDataReadStatus
    {
        // 読めた
        Loaded,
        // ファイルが無い(空のデータを返す)
        Missing,
        // 中身を解釈できない(壊れている)
        Corrupt,
        // ファイルを開けない(ほかのアプリが使っている・権限が無いなど)。ファイルは壊れていないかもしれない
        IoError,
        // このビルドより新しい版で書かれている。読めた項目だけ使い、書き戻さない
        Newer,
    }

    // ユーザーデータの窓口。<persistentDataPath>/Save/<セーブ名>/user.json を最初に使われたときに読み、記録が増えたら書く
    // ビルドは常に Default のセーブを使う。Editor の Play は、セーブデータのウィンドウで選んだセーブ(既定は Editor)を使う
    public static class PPUserDataStore
    {
        /* 定数 */

        public const string LogTag = "Save";
        // ビルドで遊ぶときのセーブ
        public const string DefaultSaveName = "Default";
        // Editor の Play が既定で使うセーブ。ビルドのセーブを汚さないよう分ける
        public const string EditorSaveName = "Editor";
        public const string UserDataFileName = "user.json";
        // 読み込めなかったファイルを残すときの名前の後ろに付ける
        public const string BrokenSuffix = ".broken";
        private const string SaveFolderName = "Save";
        private const string TempSuffix = ".tmp";
#if UNITY_EDITOR
        private const string EditorSaveNamePrefKey = "PPCore.Save.EditorSaveName";
        private const string EditorReadOnlyPrefKey = "PPCore.Save.EditorReadOnly";
#endif

        /* static 変数 */

        // 読み込んだユーザーデータ。null なら未読み込み
        private static PPUserData sData;
        private static string sSaveName;
        // true ならファイルへ書かず、メモリ上だけで記録する。書き込まない設定のほか、ファイルを安全に書き戻せないと分かったときも true
        private static bool sIsReadOnly;

        /* プロパティ */

        // 使っているセーブの名前と、ファイルへ書かないか(書き込まない設定か、安全に書き戻せないファイルだった)。最初に使われたときに決まる
        public static string SaveName
        {
            get
            {
                EnsureLoaded();
                return sSaveName;
            }
        }

        public static bool IsReadOnly
        {
            get
            {
                EnsureLoaded();
                return sIsReadOnly;
            }
        }

        // セーブを並べるフォルダ
        public static string RootFolder => Path.Combine(Application.persistentDataPath, SaveFolderName);

#if UNITY_EDITOR
        // Editor の Play で使うセーブ。この PC のこのプロジェクトだけ(EditorPrefs)に残す。次の Play から効く
        public static string EditorPlaySaveName
        {
            get
            {
                string name = UnityEditor.EditorPrefs.GetString(GetEditorPrefKey(EditorSaveNamePrefKey), EditorSaveName);
                return IsValidSaveName(name) ? name : EditorSaveName;
            }
            set => UnityEditor.EditorPrefs.SetString(GetEditorPrefKey(EditorSaveNamePrefKey), IsValidSaveName(value) ? value : EditorSaveName);
        }

        // Editor の Play で、ユーザーデータをファイルへ書かないか。次の Play から効く
        public static bool EditorReadOnly
        {
            get => UnityEditor.EditorPrefs.GetBool(GetEditorPrefKey(EditorReadOnlyPrefKey), false);
            set => UnityEditor.EditorPrefs.SetBool(GetEditorPrefKey(EditorReadOnlyPrefKey), value);
        }
#endif

        /* イベント */

        // 記録が変わったとき
        public static event Action OnChanged;

        // 読み込んだユーザーデータ。強化の元として読むだけで、書き換えは記録用の関数を通す
        public static PPUserData Current
        {
            get
            {
                EnsureLoaded();
                return sData;
            }
        }

        /* 問い合わせ */

        public static bool IsUnitSeen(PPUnitDefinition aUnit) => aUnit != null && IsUnitSeen(aUnit.UnitId);

        public static bool IsUnitSeen(string aUnitId)
        {
            if (string.IsNullOrEmpty(aUnitId)) return false;
            EnsureLoaded();
            return sData.FindUnit(aUnitId)?.IsSeen ?? false;
        }

        // セーブ名に使えるか。フォルダ名にするため、英数字と _ - だけを受け付ける
        public static bool IsValidSaveName(string aSaveName)
        {
            if (string.IsNullOrEmpty(aSaveName)) return false;
            foreach (char c in aSaveName)
            {
                bool isAllowed = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
                if (!isAllowed) return false;
            }
            return true;
        }

        public static string GetSaveFolder(string aSaveName) => Path.Combine(RootFolder, aSaveName);

        public static string GetUserDataPath(string aSaveName) => Path.Combine(GetSaveFolder(aSaveName), UserDataFileName);

        // セーブのユーザーデータをファイルから読む。使っているセーブの記録には触らない
        // ファイルが無ければ空のデータ、壊れているか開けなければ null を返す。新しい版なら読めた項目だけのデータを返す
        public static PPUserData ReadFile(string aSaveName, out PPUserDataReadStatus aStatus)
        {
            string path = GetUserDataPath(aSaveName);
            if (!File.Exists(path))
            {
                aStatus = PPUserDataReadStatus.Missing;
                return new PPUserData();
            }
            string json;
            try
            {
                json = File.ReadAllText(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // 開けないだけでファイルは無事かもしれないため、壊れたものとは分けて返す
                aStatus = PPUserDataReadStatus.IoError;
                return null;
            }
            PPUserData data;
            try
            {
                data = JsonUtility.FromJson<PPUserData>(json);
            }
            catch (ArgumentException)
            {
                // 解釈できない中身は「壊れている」と返し、扱いは呼び出し元に任せる
                data = null;
            }
            if (data == null)
            {
                aStatus = PPUserDataReadStatus.Corrupt;
                return null;
            }
            aStatus = data.IsNewerThanSupported ? PPUserDataReadStatus.Newer : PPUserDataReadStatus.Loaded;
            data.Normalize();
            return data;
        }

        /* 操作 */

        // ユニットを閲覧済みにする。初めて見たユニットがあれば保存して通知し、増えた数を返す
        public static int MarkUnitsSeen(IEnumerable<PPUnitDefinition> aUnits)
        {
            EnsureLoaded();
            int added = 0;
            foreach (var unit in aUnits)
            {
                if (unit == null || string.IsNullOrEmpty(unit.UnitId)) continue;
                var record = sData.GetOrAddUnit(unit.UnitId);
                if (record.IsSeen) continue;
                record.IsSeen = true;
                added++;
            }
            if (added == 0) return 0;

            Save();
            OnChanged?.Invoke();
            return added;
        }

        // セーブの閲覧済みをすべて消して書く。使っているセーブなら、メモリ上の記録も消して通知する。ファイルを書けたら true
        // 開発用。書き込まない設定でも、指定したセーブのファイルは書き換える。読めたファイル(新しい版を除く)のときだけファイルに触る
        public static bool ClearSeen(string aSaveName)
        {
            var data = ReadFile(aSaveName, out var status);
            bool isWritten = false;
            if (status == PPUserDataReadStatus.Loaded)
            {
                foreach (var unit in data.Units) unit.IsSeen = false;
                isWritten = WriteFile(aSaveName, data);
            }
            if (sData == null || sSaveName != aSaveName) return isWritten;

            foreach (var unit in sData.Units) unit.IsSeen = false;
            OnChanged?.Invoke();
            return isWritten;
        }

        // ユーザーデータをファイルに書く。一時ファイルに書いてから置き換え、途中で止まっても元のファイルを壊さない。書けたら true
        public static bool WriteFile(string aSaveName, PPUserData aData)
        {
            string path = GetUserDataPath(aSaveName);
            string temp = path + TempSuffix;
            try
            {
                Directory.CreateDirectory(GetSaveFolder(aSaveName));
                File.WriteAllText(temp, JsonUtility.ToJson(aData, true));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                return true;
            }
            catch (Exception e)
            {
                // 保存できなくてもゲームは続けられるため、警告にとどめる
                CustomConsoleLog.Warning(LogTag, $"ユーザーデータを保存できませんでした({path})。フォルダの書き込み権限と空き容量を確かめてください。{e.Message}");
                return false;
            }
        }

        /* 読み込み */

        // まだ読んでいなければ、使うセーブを決めて読み込む
        // 壊れたファイルは名前の後ろに .broken を付けて残し、空のデータで続ける。開けない・新しい版・退避できないときは、その Play(ビルドはその起動)の間は書かない
        private static void EnsureLoaded()
        {
            if (sData != null) return;

            sSaveName = ResolveSaveName(out sIsReadOnly);
            sData = ReadFile(sSaveName, out var status);
            string path = GetUserDataPath(sSaveName);
            switch (status)
            {
                case PPUserDataReadStatus.Newer:
                    sIsReadOnly = true;
                    CustomConsoleLog.Warning(LogTag, $"ユーザーデータがこのビルドより新しい版(版 {sData.Version})で書かれているため、読めた項目だけを使い、書き戻しません({path})。新しいビルドで遊んでください");
                    break;
                case PPUserDataReadStatus.IoError:
                    sData = new PPUserData();
                    sIsReadOnly = true;
                    CustomConsoleLog.Warning(LogTag, $"ユーザーデータのファイルを開けなかったため、空のデータで続け、上書きしないよう書き込みもしません({path})。ほかのアプリが開いていないか、権限を確かめてください");
                    break;
                case PPUserDataReadStatus.Corrupt:
                    sData = new PPUserData();
                    MoveBrokenFile(path);
                    break;
            }
        }

        // 壊れたファイルを .broken に退避する。書き込まない設定のときと、退避できなかったときは、元のファイルを残して書き込みもしない
        private static void MoveBrokenFile(string aPath)
        {
            if (sIsReadOnly)
            {
                CustomConsoleLog.Warning(LogTag, $"ユーザーデータを読み込めなかったため、空のデータで続けます({aPath})。書き込まない設定のため、ファイルはそのまま残します");
                return;
            }
            try
            {
                string broken = aPath + BrokenSuffix;
                if (File.Exists(broken)) File.Delete(broken);
                File.Move(aPath, broken);
                CustomConsoleLog.Warning(LogTag, $"ユーザーデータを読み込めなかったため、空のデータで続けます。読めなかったファイルは {broken} に残しました");
            }
            catch (Exception e)
            {
                // 元のファイルを空のデータで上書きしないよう、書き込みをやめて続ける
                sIsReadOnly = true;
                CustomConsoleLog.Warning(LogTag, $"ユーザーデータを読み込めず、退避もできなかったため、空のデータで続け、書き込みもしません({aPath})。{e.Message}");
            }
        }

        // 記録をファイルへ書く。書き込まない設定なら何もしない
        private static void Save()
        {
            if (sIsReadOnly) return;
            WriteFile(sSaveName, sData);
        }

        // 使うセーブを決める。ビルドは常に Default、Editor はウィンドウで選んだもの
        private static string ResolveSaveName(out bool aIsReadOnly)
        {
#if UNITY_EDITOR
            aIsReadOnly = EditorReadOnly;
            return EditorPlaySaveName;
#else
            aIsReadOnly = false;
            return DefaultSaveName;
#endif
        }

        /* ヘルパー */

#if UNITY_EDITOR
        private static string GetEditorPrefKey(string aKey) => aKey + "." + UnityEditor.PlayerSettings.productGUID;
#endif

        // Play を始めるたびに読み込み直す。ドメインの再読み込みを切っているため、前回の Play の記録と購読が残るのを防ぐ
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => ResetLoaded();

        private static void ResetLoaded()
        {
            sData = null;
            OnChanged = null;
        }

#if UNITY_EDITOR
        // Play を終えたときにも記録と購読を消す。Edit モードでウィンドウから操作したとき、破棄済みの購読者を呼ばないようにする
        [UnityEditor.InitializeOnLoadMethod]
        private static void WatchPlayModeEnd()
        {
            UnityEditor.EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
            UnityEditor.EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
        }

        private static void HandlePlayModeStateChanged(UnityEditor.PlayModeStateChange aState)
        {
            if (aState == UnityEditor.PlayModeStateChange.EnteredEditMode) ResetLoaded();
        }
#endif
    }
}
