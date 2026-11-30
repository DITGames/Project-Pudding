/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPMapPlayLauncher.cs
 * @author hqrse
 * @date 2026/12/01
 * @brief Editor から S_Map へ、プレイするマップ定義とパーティを渡す
 * =====================================*/

using System;
using System.Collections.Generic;
using UnityEngine;

namespace PPCore
{
    // Editor からマップをプレイするときの設定。アセットは GUID で持ち、JSON にしてこの PC だけに保存する
    [Serializable]
    public class PPMapPlaySettings
    {
        /* 状態 */

        public string MapGuid;
        // 所持ユニットにする並び。空ならマップ定義の初期パーティで始める
        public List<PPDebugBattleMember> Members = new();

        /* 操作 */

        // 範囲外の値と空の行を直す。古い保存内容を読んだときの備え
        public void Normalize()
        {
            Members ??= new List<PPDebugBattleMember>();
            Members.RemoveAll(m => m == null);
            foreach (var member in Members) member.Level = Mathf.Max(1, member.Level);
        }
    }

    // Editor からプレイするよう頼まれたマップ。設定のアセットを読み込んだもの
    public class PPMapPlayRequest
    {
        public PPMapDefinition Definition { get; }
        // 空ならマップ定義の初期パーティを使う
        public IReadOnlyList<PPPartySaveUnitEntry> Units { get; }

        public PPMapPlayRequest(PPMapDefinition aDefinition, IReadOnlyList<PPPartySaveUnitEntry> aUnits)
        {
            Definition = aDefinition;
            Units = aUnits;
        }
    }

    // Editor のエンカウント調整のウィンドウから S_Map へ、プレイする内容を渡す
    // Play に入るときに static が消えないよう、設定の JSON を SessionState に置く
    public static class PPMapPlayLauncher
    {
        /* 定数 */

        public const string RequestKey = "PPCore.MapPlay.RequestedSettings";

        /* 操作 */

        // マップのプレイを頼まれていれば、その内容を返して頼みを消す。頼まれていないか、マップ定義が見つからなければ null
        // プレイヤービルドでは常に null
        public static PPMapPlayRequest TakeRequested()
        {
#if UNITY_EDITOR
            string json = UnityEditor.SessionState.GetString(RequestKey, string.Empty);
            if (string.IsNullOrEmpty(json)) return null;
            UnityEditor.SessionState.EraseString(RequestKey);

            var settings = JsonUtility.FromJson<PPMapPlaySettings>(json);
            settings.Normalize();
            var definition = LoadByGuid<PPMapDefinition>(settings.MapGuid);
            if (definition == null) return null;

            var units = new List<PPPartySaveUnitEntry>(settings.Members.Count);
            foreach (var member in settings.Members)
            {
                var unit = LoadByGuid<PPUnitDefinition>(member.UnitGuid);
                if (unit != null) units.Add(new PPPartySaveUnitEntry(unit, member.Level));
            }
            return new PPMapPlayRequest(definition, units);
#else
            return null;
#endif
        }

        /* ヘルパー */

#if UNITY_EDITOR
        private static T LoadByGuid<T>(string aGuid) where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(aGuid)) return null;
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(UnityEditor.AssetDatabase.GUIDToAssetPath(aGuid));
            return asset == null ? null : asset;
        }
#endif
    }
}
