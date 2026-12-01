/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPCoinUnitBridge.cs
 * @author hqrse
 * @date 2026/11/24
 * @brief プッシャーのコインとバトルの橋渡し(落ちたコインの分配と、生成コスト分溜まったユニットの生成)
 * =====================================*/

using System;
using System.Collections.Generic;
using AttributeUtility;
using CustomConsole;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PPCore
{
    // 落ちたコインの分配。パーティの枠ごとにゲージを持ち、選んだ枠か「バランス」(左の枠から順番)へ 1 枚ずつ入れる
    public class PPCoinDistribution
    {
        /* 内部型 */

        // 分配先の枠 1 つ分。Count は今溜まっている枚数
        public sealed class Slot
        {
            public readonly PPUnitDefinition Unit;
            public readonly int Level;
            public int Count;

            public Slot(PPUnitDefinition aUnit, int aLevel)
            {
                Unit = aUnit;
                Level = aLevel;
            }

            public int Cost => Mathf.Max(1, Unit.SpawnCost);
        }

        /* 定数 */

        // 選択が「バランス」であることを表す番号
        public const int BalanceIndex = -1;

        /* 状態 */

        private readonly List<Slot> mSlots = new();
        // バランスで次にコインを入れる枠。ユニットを選んでいる間も進めずに残し、バランスへ戻したら続きから入れる
        private int mBalanceNext;

        /* プロパティ */

        public IReadOnlyList<Slot> Slots => mSlots;
        // 選んでいる枠の番号。BalanceIndex ならバランス
        public int Selected { get; private set; } = BalanceIndex;
        public bool IsBalance => Selected == BalanceIndex;
        // 次にコインが入る枠の番号。枠が無ければ -1
        public int NextTarget => mSlots.Count == 0 ? -1 : IsBalance ? mBalanceNext : Selected;

        /* イベント */

        // 選択・枚数が変わったとき
        public event Action OnChanged;

        /* 生成 */

        // 定義を持つメンバーをパーティの順に枠にする。aInitialSelected が枠の範囲外ならバランスで始める
        public PPCoinDistribution(IEnumerable<BattleUnit> aMembers, int aInitialSelected)
        {
            foreach (var member in aMembers)
            {
                if (member?.SourceDefinition is PPUnitDefinition definition) mSlots.Add(new Slot(definition, member.Level));
            }
            Selected = aInitialSelected >= 0 && aInitialSelected < mSlots.Count ? aInitialSelected : BalanceIndex;
        }

        /* 操作 */

        // 選択を左右へ 1 つ動かす(左端がバランス)。端では反対側へ回らない。動いたら true
        public bool MoveSelection(int aDirection)
        {
            int next = Mathf.Clamp(Selected + aDirection, BalanceIndex, mSlots.Count - 1);
            if (next == Selected) return false;

            Selected = next;
            OnChanged?.Invoke();
            return true;
        }

        // コイン 1 枚を次の枠へ入れる。生成コストに達したら枠を 0 に戻し、その枠を返す。達しなければ null
        public Slot AddCoin()
        {
            int target = NextTarget;
            if (target < 0) return null;
            if (IsBalance) mBalanceNext = (mBalanceNext + 1) % mSlots.Count;

            var slot = mSlots[target];
            slot.Count++;
            bool isFull = slot.Count >= slot.Cost;
            if (isFull) slot.Count = 0;
            OnChanged?.Invoke();
            return isFull ? slot : null;
        }
    }

    // プッシャーのコインとバトルの橋渡し。落下口に落ちたコインを分配し、生成コスト分溜まったユニットを
    // バトル画面の味方拠点の近くに生み出す。分配先は左右の入力で選ぶ
    public class PPCoinUnitBridge : MonoBehaviour
    {
        /* インスペクタ設定 */

        [Header("プッシャー")]
        // ここに落ちたコインを分配する。台の外へ飛び出したものを消すだけの領域は入れない
        [Label("分配する落下口", true)]
        [SerializeField] private PPPusherDropZone[] mDropZones = new PPPusherDropZone[0];

        // キー設定では変更できず、投入位置の左右との入れ替えだけできる
        [Header("入力")]
        [Label("分配先を左へ動かす入力")]
        [SerializeField] private InputActionReference mSelectLeftAction;
        [Label("分配先を右へ動かす入力")]
        [SerializeField] private InputActionReference mSelectRightAction;

        [Header("表示")]
        // 未設定なら分配の様子を出さない
        [Label("分配の表示")]
        [SerializeField] private PPCoinDistributionView mView;

        [Header("生成")]
        // 味方拠点(道の左端)からの距離
        [Label("生まれる位置")]
        [Min(0f)]
        [SerializeField] private float mSpawnDistance = 2f;

        /* 状態 */

        private BattleManager mManager;
        private PPCoinDistribution mDistribution;

        /* プロパティ */

        // バトルを組み立てる前は null
        public PPCoinDistribution Distribution => mDistribution;

        /* Unity イベント */

        // メニューを開いている間(timeScale が 0)は、メニューの左右で分配先が動かないよう受け付けない
        private void Update()
        {
            if (mDistribution == null || Time.timeScale <= 0f) return;

            if (WasPressed(mSelectLeftAction)) mDistribution.MoveSelection(-1);
            else if (WasPressed(mSelectRightAction)) mDistribution.MoveSelection(1);
        }

        private void OnDestroy()
        {
            foreach (var zone in mDropZones)
            {
                if (zone != null) zone.OnCoinDropped -= HandleDropped;
            }
        }

        /* 初期化・接続 */

        // 味方パーティの枠で分配を始め、落下口に落ちたコインを受け取るようにする
        // aInitialSlot はパーティの何番目(0 から。空き枠は数えない)を最初の分配先にするか。範囲外ならバランス
        public void Bind(BattleManager aManager, BattleParty aAllyParty, int aInitialSlot)
        {
            mManager = aManager;
            mDistribution = new PPCoinDistribution(aAllyParty.ActiveMembers, aInitialSlot);
            if (mDistribution.Slots.Count == 0)
            {
                CustomConsoleLog.Warning("Battle", "味方パーティにユニットがいないため、落ちたコインからユニットが生まれません", this);
            }
            foreach (var action in new[] { mSelectLeftAction, mSelectRightAction })
            {
                if (action != null) action.action.Enable();
            }
            foreach (var zone in mDropZones)
            {
                if (zone == null) continue;
                zone.OnCoinDropped -= HandleDropped;
                zone.OnCoinDropped += HandleDropped;
            }
            if (mView != null) mView.Bind(mDistribution);
        }

        /* イベントハンドラ */

        // 落ちたコインを 1 枚分配し、生成コストに達した枠のユニットをパーティのレベルで生み出す
        private void HandleDropped(GameObject aCoin)
        {
            var full = mDistribution?.AddCoin();
            if (full == null) return;
            mManager?.SpawnFieldUnit(full.Unit.CreateRuntimeUnit(full.Level), BattleSide.Ally, mSpawnDistance);
        }

        /* ヘルパー */

        private static bool WasPressed(InputActionReference aAction) => aAction != null && aAction.action.WasPressedThisFrame();
    }
}
