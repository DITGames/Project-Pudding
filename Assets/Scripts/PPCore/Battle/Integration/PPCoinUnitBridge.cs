/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPCoinUnitBridge.cs
 * @author hqrse
 * @date 2026/11/24
 * @brief プッシャーのコインとバトルの橋渡し(落ちたコインの分配と生成、敵の撃破ボーナスのドロップ)
 * =====================================*/

using System;
using System.Collections.Generic;
using AttributeUtility;
using CustomConsole;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PPCore
{
    // 落ちたコインの分配。パーティの枠ごとにゲージを持ち、選んだ枠か「バランス」(先頭の枠から順番)へ 1 枚ずつ入れる
    // 選べる枠はバランスから順に左の列を上から埋め、残りを右の列に並べる(左の列の一番下は所持コインの欄。1 列なら右の列は空)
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
        // 2 列で並べるときの 1 列の段数。バランスと最大の編成と所持コインの欄が 2 列に収まる数
        public const int TwoColumnRows = (PPPartyFactory.MaxMembers + 3) / 2;
        // 1 列で並べるときの段数。バランスと最大の編成と所持コインの欄がすべて入る数
        public const int SingleColumnRows = PPPartyFactory.MaxMembers + 2;

        /* 状態 */

        private readonly List<Slot> mSlots = new();
        // バランスで次にコインを入れる枠。ユニットを選んでいる間も進めずに残し、バランスへ戻したら続きから入れる
        private int mBalanceNext;

        /* プロパティ */

        public IReadOnlyList<Slot> Slots => mSlots;
        // 1 列に並べる段数(TwoColumnRows か SingleColumnRows)
        public int ColumnRows { get; }
        // 選んでいる枠の番号。BalanceIndex ならバランス
        public int Selected { get; private set; } = BalanceIndex;
        public bool IsBalance => Selected == BalanceIndex;
        // 次にコインが入る枠の番号。枠が無ければ -1
        public int NextTarget => mSlots.Count == 0 ? -1 : IsBalance ? mBalanceNext : Selected;
        // 選べる枠(バランスとユニット)の数
        public int SelectableCount => mSlots.Count + 1;
        // 左の列に並べる選べる枠の数。左の列の一番下に所持コインの欄を置くため、段数より 1 つ少ない
        public int LeftColumnCount => Mathf.Min(SelectableCount, ColumnRows - 1);

        /* イベント */

        // 選択・枚数が変わったとき
        public event Action OnChanged;

        /* 生成 */

        // 定義を持つメンバーをパーティの順に枠にする。aInitialSelected が枠の範囲外ならバランスで始める
        // aIsSingleColumn なら全部を左の列に並べ、右の列は使わない
        public PPCoinDistribution(IEnumerable<BattleUnit> aMembers, int aInitialSelected, bool aIsSingleColumn = false)
        {
            ColumnRows = aIsSingleColumn ? SingleColumnRows : TwoColumnRows;
            foreach (var member in aMembers)
            {
                if (member?.SourceDefinition is PPUnitDefinition definition) mSlots.Add(new Slot(definition, member.Level));
            }
            Selected = aInitialSelected >= 0 && aInitialSelected < mSlots.Count ? aInitialSelected : BalanceIndex;
        }

        /* 操作 */

        // 選択を列の中で上(-1)か下(+1)へ 1 つ動かす。端では同じ列の反対の端へ回る。動いたら true
        public bool MoveVertical(int aDirection)
        {
            int position = Selected + 1;
            bool isLeft = position < LeftColumnCount;
            int start = isLeft ? 0 : LeftColumnCount;
            int count = isLeft ? LeftColumnCount : SelectableCount - LeftColumnCount;
            int row = ((position - start + aDirection) % count + count) % count;
            return Select(start + row - 1);
        }

        // 選択をもう一方の列の同じ段へ動かす。その列が短ければ一番下の枠へ、空なら動かない。動いたら true
        public bool MoveColumn()
        {
            int position = Selected + 1;
            int left = LeftColumnCount;
            int right = SelectableCount - left;
            if (position < left)
            {
                if (right == 0) return false;
                return Select(left + Mathf.Min(position, right - 1) - 1);
            }
            return Select(Mathf.Min(position - left, left - 1) - 1);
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

        // 選択を変える。変わったら通知して true
        private bool Select(int aIndex)
        {
            if (aIndex == Selected) return false;

            Selected = aIndex;
            OnChanged?.Invoke();
            return true;
        }

        /* 問い合わせ */

        // ユニットアイテムの絵にする枠を選ぶ。生成コストの逆数の比で選ぶ(安いほど出やすい)。枠が無ければ null
        public Slot PickByInverseCost(IRandomProvider aRandom)
        {
            float total = 0f;
            foreach (var slot in mSlots) total += 1f / slot.Cost;
            if (total <= 0f) return null;

            float roll = aRandom.NextFloat() * total;
            foreach (var slot in mSlots)
            {
                roll -= 1f / slot.Cost;
                if (roll < 0f) return slot;
            }
            // 合計が丸めでわずかに届かないときは、最後の枠にする
            return mSlots[^1];
        }
    }

    // プッシャーのコインとバトルの橋渡し。落下口に落ちたコインを分配し、生成コスト分溜まったユニットを味方拠点の近くに生む
    // 敵を倒したら撃破ボーナス(ボーナスコイン・ユニットアイテム)を抽選して台へ落とす。分配先は上下(列の中)と左右(列の切り替え)の入力で選ぶ
    public class PPCoinUnitBridge : MonoBehaviour
    {
        /* 定数 */

        // 分配先を動かす入力の向き。mSelectActions の添字で、2 と 3 は左右(列の切り替え)
        private const int DirectionUp = 0;
        private const int DirectionDown = 1;
        // 押し続けている向きが無いことを表す
        private const int DirectionNone = -1;

        /* インスペクタ設定 */

        [Header("プッシャー")]
        // ここに落ちたコインを分配する。台の外へ飛び出したものを消すだけの領域は入れない
        [Label("分配する落下口", true)]
        [SerializeField] private PPPusherDropZone[] mDropZones = new PPPusherDropZone[0];

        // キー設定では変更できず、キーボードだけ投入位置の左右との入れ替えができる
        [Header("入力")]
        [Label("分配先を上へ動かす入力")]
        [SerializeField] private InputActionReference mSelectUpAction;
        [Label("分配先を下へ動かす入力")]
        [SerializeField] private InputActionReference mSelectDownAction;
        [Label("分配先を左の列へ動かす入力")]
        [SerializeField] private InputActionReference mSelectLeftAction;
        [Label("分配先を右の列へ動かす入力")]
        [SerializeField] private InputActionReference mSelectRightAction;
        // 押し続けたとき、押してから連続で動き始めるまでの秒数
        [Label("連続移動を始めるまで(秒)")]
        [Min(0.05f)]
        [SerializeField] private float mRepeatDelay = 0.35f;
        [Label("連続移動の間隔(秒)")]
        [Min(0.02f)]
        [SerializeField] private float mRepeatInterval = 0.1f;

        [Header("表示")]
        // 未設定なら分配の様子を出さない
        [Label("分配の表示")]
        [SerializeField] private PPCoinDistributionView mView;
        // オンなら分配先を左の列だけに並べる。左右の入力では動かない
        [Label("1 列で並べる")]
        [SerializeField] private bool mIsSingleColumn;

        // 未設定なら撃破ボーナスを落とさない
        [Header("撃破ボーナス")]
        [Label("コインの投入")]
        [SerializeField] private PPCoinDispenser mDispenser;
        // ユニットアイテムの絵を引く
        [Label("ユニットの見た目カタログ")]
        [SerializeField] private PPUnitVisualCatalog mUnitVisualCatalog;

        [Header("生成")]
        // 味方拠点(道の左端)からの距離
        [Label("生まれる位置")]
        [Min(0f)]
        [SerializeField] private float mSpawnDistance = 2f;

        /* 状態 */

        private BattleManager mManager;
        private PPCoinDistribution mDistribution;
        // 上・下・左・右の順の入力。Bind で作る
        private InputActionReference[] mSelectActions;
        // 押し続けている上下の向き(DirectionUp か DirectionDown)と、次に連続で動かす時刻(timeScale の影響を受けない時計)
        private int mHeldDirection = DirectionNone;
        private float mNextRepeatTime;

        /* プロパティ */

        // バトルを組み立てる前は null
        public PPCoinDistribution Distribution => mDistribution;

        /* Unity イベント */

        // 押した向きへ分配先を 1 つ動かす。上下は押し続けている間、一定の間隔で動かし続ける
        // 左右は 2 列を行き来するだけになるため、押すたびに 1 回だけ列を移る
        // メニューを開いている間(timeScale が 0)は、メニューの上下左右で分配先が動かないよう受け付けない
        private void Update()
        {
            if (mDistribution == null || mSelectActions == null || Time.timeScale <= 0f)
            {
                mHeldDirection = DirectionNone;
                return;
            }

            for (int direction = 0; direction < mSelectActions.Length; direction++)
            {
                if (!WasPressed(mSelectActions[direction])) continue;
                MoveSelection(direction);
                bool isVertical = direction == DirectionUp || direction == DirectionDown;
                mHeldDirection = isVertical ? direction : DirectionNone;
                mNextRepeatTime = Time.unscaledTime + mRepeatDelay;
                return;
            }
            if (mHeldDirection == DirectionNone) return;
            if (!IsPressed(mSelectActions[mHeldDirection]))
            {
                mHeldDirection = DirectionNone;
                return;
            }
            if (Time.unscaledTime < mNextRepeatTime) return;
            MoveSelection(mHeldDirection);
            mNextRepeatTime = Time.unscaledTime + mRepeatInterval;
        }

        private void OnDestroy()
        {
            if (mManager != null) mManager.OnUnitDefeated -= HandleDefeated;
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
            mDistribution = new PPCoinDistribution(aAllyParty.ActiveMembers, aInitialSlot, mIsSingleColumn);
            if (mDistribution.Slots.Count == 0)
            {
                CustomConsoleLog.Warning("Battle", "味方パーティにユニットがいないため、落ちたコインからユニットが生まれません", this);
            }
            mSelectActions = new[] { mSelectUpAction, mSelectDownAction, mSelectLeftAction, mSelectRightAction };
            mHeldDirection = DirectionNone;
            foreach (var action in mSelectActions)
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
            mManager.OnUnitDefeated -= HandleDefeated;
            mManager.OnUnitDefeated += HandleDefeated;
        }

        /* イベントハンドラ */

        // 落ちたコインを 1 枚分配し、生成コストに達した枠のユニットをパーティのレベルで生み出す
        // ユニットアイテムはゲージに数えず、絵のユニットをそのまま生む
        private void HandleDropped(GameObject aCoin)
        {
            if (aCoin.TryGetComponent<PPCoinItem>(out var item) && item.HasUnit)
            {
                mManager?.SpawnFieldUnit(item.Unit.CreateRuntimeUnit(item.Level), BattleSide.Ally, mSpawnDistance);
                return;
            }
            var full = mDistribution?.AddCoin();
            if (full == null) return;
            mManager?.SpawnFieldUnit(full.Unit.CreateRuntimeUnit(full.Level), BattleSide.Ally, mSpawnDistance);
        }

        // 敵ユニットを倒したら、そのレベルのボーナスコインを必ず、ドロップの一覧を行ごとに確率で台へ落とす
        // 味方・拠点の撃破と、決着の後は出さない
        private void HandleDefeated(BattleUnit aUnit)
        {
            if (mDispenser == null || mManager?.Context == null || mManager.StateMachine.Current == BattleState.BattleEnd) return;
            if (aUnit is not PPBattleUnit unit || unit.Side != BattleSide.Enemy) return;
            if (mManager.Context.Field?.FindBase(aUnit) != null || aUnit.SourceDefinition is not PPUnitDefinition definition) return;

            int bonusCoins = definition.EvaluateBonusCoinCount(unit.Level);
            for (int i = 0; i < bonusCoins; i++) mDispenser.QueueBonus();
            var random = mManager.Context.Rules.RandomProvider;
            foreach (var drop in definition.Drops)
            {
                if (drop.Item == null || random.NextFloat() >= drop.Chance) continue;
                QueueDrop(drop.Item, random);
            }
        }

        // ドロップの種類ごとに、台へ落とすコインを用意する
        private void QueueDrop(PPDropItemDefinition aItem, IRandomProvider aRandom)
        {
            switch (aItem.Kind)
            {
                case PPDropItemKind.UnitItem:
                    var slot = mDistribution?.PickByInverseCost(aRandom);
                    if (slot == null) return;
                    var icon = PPUnitDisplay.ResolveIcon(mUnitVisualCatalog, slot.Unit);
                    mDispenser.QueueBonus(aCoin =>
                    {
                        if (aCoin.TryGetComponent<PPCoinItem>(out var item)) item.Set(slot.Unit, slot.Level, icon);
                    }, ResolveDropLine(aItem));
                    break;
            }
        }

        /* ヘルパー */

        // 向きに応じて、列の中を上下へ、または列を切り替えて分配先を動かす
        private void MoveSelection(int aDirection)
        {
            if (aDirection == DirectionUp) mDistribution.MoveVertical(-1);
            else if (aDirection == DirectionDown) mDistribution.MoveVertical(1);
            else mDistribution.MoveColumn();
        }

        // ドロップアイテムを落とす線を決める。種類にかかわらず動かない床の上へ落とし、アイテムが押し出し板に運ばれないようにする
        private static PPCoinDropLine ResolveDropLine(PPDropItemDefinition aItem) => PPCoinDropLine.ItemFloor;

        private static bool WasPressed(InputActionReference aAction) => aAction != null && aAction.action.WasPressedThisFrame();

        private static bool IsPressed(InputActionReference aAction) => aAction != null && aAction.action.IsPressed();
    }
}
