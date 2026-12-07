/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPDebugBattleLauncher.cs
 * @author hqrse
 * @date 2026/11/24
 * @brief デバッグバトルの設定と、Editor から S_Battle への受け渡し
 * =====================================*/

using System;
using System.Collections.Generic;
using UnityEngine;

namespace PPCore
{
    // デバッグバトルの味方 1 体分。ユニット定義は GUID で持つ
    [Serializable]
    public class PPDebugBattleMember
    {
        public string UnitGuid;
        public int Level = 1;
    }

    // デバッグバトルの設定。味方の並び(最大 PPPartyFactory.MaxMembers 体)、読み込むバトル定義、敵のレベルを割り振って近づける難易度、層の深さ、エリート戦か、敵拠点の HP の倍率を持つ
    // アセットを指す値は GUID で持ち、JSON にしてこの PC だけに保存する(Git に入れず、競合させない)
    [Serializable]
    public class PPDebugBattleSettings
    {
        /* 状態 */

        public List<PPDebugBattleMember> Allies = new();
        public string BattleGuid;
        // 0 ならレベルを足さない。この欄が無い古い保存内容は 0 で読む
        public float TargetDifficulty;
        // ウェーブの「層の深さ」の条件が比べる値(開始のマスが 0)。この欄が無い古い保存内容は 1(マップの最初のバトル)で読む
        public int Depth = 1;
        // ウェーブの「エリート戦のとき」の条件と、出る敵の収集に使う。目標難易度は変えない。この欄が無い古い保存内容は false で読む
        public bool IsElite;
        // 敵拠点の HP(バトル定義の値)に掛ける倍率。1 なら掛けない。この欄が無い古い保存内容は 1 で読む
        public float EnemyBaseScale = 1f;
        // 改名前の保存内容にある、バトル定義の GUID。読み込んだら BattleGuid へ移す
        public string StageGuid;

        /* 操作 */

        // 範囲外の値を直し、上限より後ろの味方を外す。古い保存内容を読んだときの備え
        public void Normalize()
        {
            if (string.IsNullOrEmpty(BattleGuid) && !string.IsNullOrEmpty(StageGuid)) BattleGuid = StageGuid;
            StageGuid = null;
            Allies ??= new List<PPDebugBattleMember>();
            Allies.RemoveAll(m => m == null);
            if (Allies.Count > PPPartyFactory.MaxMembers) Allies.RemoveRange(PPPartyFactory.MaxMembers, Allies.Count - PPPartyFactory.MaxMembers);
            foreach (var member in Allies) member.Level = Mathf.Max(1, member.Level);
            TargetDifficulty = Mathf.Max(0f, TargetDifficulty);
            Depth = Mathf.Max(0, Depth);
            EnemyBaseScale = Mathf.Max(PPBaseHpScaleRange.MinScale, EnemyBaseScale);
        }
    }

    // デバッグバトルで戦う内容。設定のアセットを読み込んだもの
    public class PPDebugBattleRequest
    {
        /* 状態 */

        private readonly PPPartyMemberEntry[] mAllyMembers;

        /* プロパティ */

        public PPBattleDefinition Battle { get; }
        public float TargetDifficulty { get; }
        public int Depth { get; }
        public bool IsElite { get; }
        public float EnemyBaseScale { get; }

        /* 生成 */

        public PPDebugBattleRequest(PPPartyMemberEntry[] aAllyMembers, PPBattleDefinition aBattle, float aTargetDifficulty, int aDepth, bool aIsElite, float aEnemyBaseScale)
        {
            mAllyMembers = aAllyMembers;
            Battle = aBattle;
            TargetDifficulty = aTargetDifficulty;
            Depth = aDepth;
            IsElite = aIsElite;
            EnemyBaseScale = aEnemyBaseScale;
        }

        /* 操作 */

        public PPBattleParty CreateAllyParty() => PPPartyFactory.CreateFromMembers(mAllyMembers, BattleSide.Ally, PPUnitBuildSource.Current);
    }

    // バトルエディタのテストから S_Battle へ、戦う内容を渡す
    // Play に入るときに static が消えないよう、設定の JSON を SessionState に置く
    public static class PPDebugBattleLauncher
    {
        /* 定数 */

        public const string RequestKey = "PPCore.DebugBattle.RequestedSettings";

        /* 操作 */

        // デバッグバトルとして始めるよう頼まれていれば、その内容を返して頼みを消す。頼まれていなければ null
        // プレイヤービルドでは常に null
        public static PPDebugBattleRequest TakeRequested()
        {
#if UNITY_EDITOR
            string json = UnityEditor.SessionState.GetString(RequestKey, string.Empty);
            if (string.IsNullOrEmpty(json)) return null;
            UnityEditor.SessionState.EraseString(RequestKey);

            var settings = JsonUtility.FromJson<PPDebugBattleSettings>(json);
            settings.Normalize();
            var members = new PPPartyMemberEntry[settings.Allies.Count];
            for (int i = 0; i < members.Length; i++)
            {
                members[i] = new PPPartyMemberEntry { Unit = LoadByGuid<PPUnitDefinition>(settings.Allies[i].UnitGuid), Level = settings.Allies[i].Level };
            }
            return new PPDebugBattleRequest(members, LoadByGuid<PPBattleDefinition>(settings.BattleGuid), settings.TargetDifficulty, settings.Depth, settings.IsElite, settings.EnemyBaseScale);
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
