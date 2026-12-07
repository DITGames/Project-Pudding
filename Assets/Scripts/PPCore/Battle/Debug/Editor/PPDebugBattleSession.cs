/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPDebugBattleSession.cs
 * @author hqrse
 * @date 2026/11/22
 * @brief バトルエディタのテスト・マップのプレイで、Play の開始シーンを差し替えて S_Battle などを始め、終えたら戻す
 * =====================================*/

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PPCore
{
    // バトルエディタのテスト・マップのプレイで変えた Play の開始シーンを、Play を終えたら元に戻す
    // バトルエディタを閉じていても戻すよう、Editor の読み込み時に購読しておく
    [InitializeOnLoad]
    public static class PPDebugBattleSession
    {
        /* 定数 */

        // 変える前の開始シーンのパス。開始シーンを変えて Play していなければ未設定
        private const string RestoreKey = "PPCore.DebugBattle.RestoreStartScene";
        // 変える前に開始シーンが無かったことを表す値
        private const string NoStartScene = "-";

        /* 生成 */

        static PPDebugBattleSession()
        {
            EditorApplication.playModeStateChanged += HandlePlayModeChanged;
        }

        /* 操作 */

        // 設定を S_Battle へ渡し、開始シーンを差し替えて Play に入る
        public static void Start(PPDebugBattleSettings aSettings, SceneAsset aBattleScene)
        {
            SessionState.SetString(PPDebugBattleLauncher.RequestKey, JsonUtility.ToJson(aSettings));
            EnterPlay(aBattleScene);
        }

        // 開始シーンを差し替えて Play に入る。Play を終えたら元の開始シーンへ戻す
        public static void EnterPlay(SceneAsset aScene)
        {
            var previous = EditorSceneManager.playModeStartScene;
            SessionState.SetString(RestoreKey, previous != null ? AssetDatabase.GetAssetPath(previous) : NoStartScene);
            EditorSceneManager.playModeStartScene = aScene;
            EditorApplication.EnterPlaymode();
        }

        /* イベントハンドラ */

        // Play を終えたら開始シーンを戻し、使われなかった受け渡しも消す
        private static void HandlePlayModeChanged(PlayModeStateChange aState)
        {
            if (aState != PlayModeStateChange.EnteredEditMode) return;

            SessionState.EraseString(PPDebugBattleLauncher.RequestKey);
            SessionState.EraseString(PPMapPlayLauncher.RequestKey);
            string restore = SessionState.GetString(RestoreKey, string.Empty);
            if (string.IsNullOrEmpty(restore)) return;

            SessionState.EraseString(RestoreKey);
            EditorSceneManager.playModeStartScene = restore == NoStartScene ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(restore);
        }
    }
}
