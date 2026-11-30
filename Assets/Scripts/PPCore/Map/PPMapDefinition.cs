/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPMapDefinition.cs
 * @author hqrse
 * @date 2026/11/21
 * @brief マップの定義(形・階層ごとのイベント・ボス・ユニット獲得・開始時のパーティ)
 * =====================================*/

using System;
using System.Collections.Generic;
using UnityEngine;
using AttributeUtility;
using CustomConsole;

namespace PPCore
{
    // 階層のマスの種類の決め方。アセットへ数値で保存されるため、値は明示的に振る
    public enum PPMapFloorPickMode
    {
        // 通常戦以外は、すぐ前のマス・左隣・次の階層の全マス固定と同じ種類にしない
        [InspectorName("重みで引く(並びの制限あり)")]
        Weighted = 0,
        [InspectorName("全マス固定(制限なし)")]
        Fixed = 1,
        // 全マス固定と同じ引き方で、その階層のマスを中央の列の 1 マスにして、すべての経路をそこへ集める
        [InspectorName("全マス固定(1 マスに集める)")]
        FixedMerged = 2,
    }

    // 階層で起きるイベント 1 件分。通常戦・エリートではバトル定義を持つ
    [Serializable]
    public sealed class PPMapFloorEvent
    {
        [Label("種類")] public PPMapNodeType Type = PPMapNodeType.Battle;
        [Label("バトル定義")] public PPBattleDefinition Battle;
        [Label("重み")] [Min(0f)] public float Weight = 1f;

        public bool IsBattle => Type is PPMapNodeType.Battle or PPMapNodeType.Elite;

        // 引ける設定か。バトルはバトル定義とウェーブの敵が要り、スタート・ボスは階層のイベントにしない
        public bool IsAvailable => Weight > 0f && Type switch
        {
            PPMapNodeType.Battle or PPMapNodeType.Elite => Battle != null && Battle.HasEnemies,
            PPMapNodeType.Upgrade or PPMapNodeType.Recruit => true,
            _ => false,
        };
    }

    // 1 つの階層の設定。マスの種類とバトル定義は、イベントの重みで決める
    [Serializable]
    public sealed class PPMapFloor
    {
        // この階層のバトルで、出てくる敵の種類へ割り振るレベル
        [Label("割り振るレベル")] [Min(0)] public int LevelPoints;
        [Label("決め方")] public PPMapFloorPickMode PickMode = PPMapFloorPickMode.Weighted;
        [Label("イベント", true)] public List<PPMapFloorEvent> Events = new();

        // 並びの制限なしで引く階層か
        public bool IsFixed => PickMode is PPMapFloorPickMode.Fixed or PPMapFloorPickMode.FixedMerged;
        public bool IsMerged => PickMode == PPMapFloorPickMode.FixedMerged;
    }

    // 1 つのマップの形・階層ごとのイベント・ボス・ユニット獲得・開始時のパーティをまとめた定義
    // 同じ定義と同じシードからは、いつも同じマップが作られる
    [CreateAssetMenu(fileName = "PMD_New", menuName = "Project-Pudding/Definition/PPMapDefinition")]
    public class PPMapDefinition : ScriptableObject
    {
        /* 定数 */

        private const string LogTag = "StageMap";

        /* インスペクタ設定 */

        // ステージ選択の画面に出す内容。表示名が空ならアセット名を出す
        [Header("表示")]
        [Label("表示名")]
        [SerializeField] private string mDisplayName;
        [Label("サムネイル")]
        [SerializeField] private Sprite mThumbnail;
        [Label("説明")] [TextArea(2, 5)]
        [SerializeField] private string mDescription;

        [Header("マップ形状")]
        [Label("列数")] [Min(1)]
        [SerializeField] private int mWidth = 7;
        // 最下段の始点から最上段へ引く経路の本数。多いほど枝分かれが増える
        [Label("経路の本数")] [Min(1)]
        [SerializeField] private int mPathCount = 6;

        // 階層とボスは、エンカウント調整のウィンドウで直す。添字 0 が 1 階層目で、並べた数が階層の数になる
        [Header("階層")]
        [Label("階層", true)]
        [SerializeField] private List<PPMapFloor> mFloors = new();
        [Label("ボス")]
        [SerializeField] private PPBattleDefinition mBoss;
        [Label("ボスの割り振るレベル")] [Min(0)]
        [SerializeField] private int mBossLevelPoints;

        // このマップのバトルで道の左端に置く拠点。敵の拠点はバトル定義が持つ
        [Header("拠点")]
        [Label("味方の拠点")]
        [SerializeField] private PPBaseSettings mAllyBase = new("味方の拠点", 20000f);

        [Header("ユニット獲得")]
        [Label("候補", true)]
        [SerializeField] private List<PPUnitDefinition> mRecruitCandidates = new();
        [Label("画面に出す数")] [Min(1)]
        [SerializeField] private int mRecruitOfferCount = 3;
        [Label("加わるときのレベル")] [Min(1)]
        [SerializeField] private int mRecruitLevel = 1;

        [Header("開始")]
        // タイトルで選んだ内容が無いときは、ここに並べたユニットを所持ユニットとし、この順に編成へ入れる
        [Label("初期パーティ", true)]
        [SerializeField] private List<PPPartyMemberEntry> mInitialMembers = new();
        [Label("シードを固定する")]
        [SerializeField] private bool mIsFixedSeed = false;
        [Label("シード")]
        [EditCondition(nameof(mIsFixedSeed), true, false)]
        [SerializeField] private int mSeed = 12345;

        /* プロパティ */

        public string DisplayName => string.IsNullOrEmpty(mDisplayName) ? name : mDisplayName;
        public Sprite Thumbnail => mThumbnail;
        public string Description => mDescription;
        public int Width => mWidth;
        // スタートの段を含み、ボスの段を含まない段数。最下段(0)がスタートで、1 段目から階層を並べる
        public int Height => Mathf.Max(2, mFloors.Count + 1);
        public int PathCount => mPathCount;
        public IReadOnlyList<PPMapFloor> Floors => mFloors;
        public PPBattleDefinition Boss => mBoss;
        public int BossLevelPoints => Mathf.Max(0, mBossLevelPoints);
        public PPBaseSettings AllyBase => mAllyBase;
        public IReadOnlyList<PPUnitDefinition> RecruitCandidates => mRecruitCandidates;
        public int RecruitOfferCount => mRecruitOfferCount;
        public int RecruitLevel => mRecruitLevel;
        public IReadOnlyList<PPPartyMemberEntry> InitialParty => mInitialMembers;

        /* Unity イベント */

#if UNITY_EDITOR
        // インスペクタで編集した時点で、イベントの種類とバトル定義の「エリート」の食い違いを警告する
        void OnValidate()
        {
            foreach (var message in FindMismatchedBattles())
            {
                CustomConsoleLog.Warning(LogTag, message, this);
            }
            if (mInitialMembers.Count > PPPartyFactory.MaxMembers)
            {
                CustomConsoleLog.Warning(LogTag, $"マップ定義 {name} の初期パーティが {mInitialMembers.Count} 体あります。{PPPartyFactory.MaxMembers + 1} 体目からは控えになります", this);
            }
        }
#endif

        /* 問い合わせ */

        // 段 aFloor(1 から)の階層の設定。スタート・ボスの段と、並べた数を越える段は null
        public PPMapFloor GetFloor(int aFloor) => aFloor >= 1 && aFloor <= mFloors.Count ? mFloors[aFloor - 1] : null;

        // 深さ aDepth(= 段)のマスで、出てくる敵の種類へ割り振るレベル。ボスの段はボスの値
        public int GetLevelPoints(int aDepth)
        {
            if (aDepth >= Height) return BossLevelPoints;
            var floor = GetFloor(aDepth);
            return floor != null ? Mathf.Max(0, floor.LevelPoints) : 0;
        }

        // 新しく始めるときのシードを返す。固定しない場合は毎回違う値になる
        public int ResolveSeed() => mIsFixedSeed ? mSeed : new System.Random().Next();

        // 通常戦のイベントにエリートのバトル定義が、エリートのイベントにエリートでないバトル定義が置かれていれば、その警告文を返す。無ければ空
        public List<string> FindMismatchedBattles()
        {
            var messages = new List<string>();
            for (int i = 0; i < mFloors.Count; i++)
            {
                if (mFloors[i] == null) continue;
                foreach (var floorEvent in mFloors[i].Events)
                {
                    if (floorEvent == null || !floorEvent.IsBattle || floorEvent.Battle == null) continue;
                    bool isElite = floorEvent.Type == PPMapNodeType.Elite;
                    if (floorEvent.Battle.IsElite == isElite) continue;
                    messages.Add($"マップ定義 {name} の {i + 1} 階層の「{(isElite ? "エリート" : "通常戦")}」にあるバトル定義 {floorEvent.Battle.name} は、エリートの設定が{(isElite ? "オフ" : "オン")}です。バトル定義の「エリート」か、イベントの種類を直してください");
                }
            }
            return messages;
        }
    }
}
