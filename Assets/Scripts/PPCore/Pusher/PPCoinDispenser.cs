/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPCoinDispenser.cs
 * @author hqrse
 * @date 2026/11/17
 * @brief プッシャーへのコイン投入（プレイヤーのカーソル）
 * =====================================*/

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using AttributeUtility;
using CustomConsole;

namespace PPCore
{
    // プッシャーへコインを投入する役。所持コインを消費して投入位置の線上から落とし、所持コインは一定時間ごとに回復する
    // 投入位置は左端 0〜右端 1 の割合で指定し、プレイヤーが左右の入力でカーソルを動かして投入の入力で落とす
    // ボーナスは所持コインを使わず、指定された線(投入位置の線か、動かない床の上のアイテム用の線)から落とす
    public class PPCoinDispenser : MonoBehaviour
    {
        /* 定数 */

        // 開始時に重ねて置くときの、1 段あたりの高さ
        private const float LayerHeight = 0.4f;

        /* インスペクタ設定 */

        [Header("コイン")]
        [Label("所持コインの初期値")]
        [Min(0)]
        [SerializeField] private int mStock = 10;

        [Header("所持コインの回復")]
        [Label("回復の間隔(秒)")]
        [Min(0.05f)]
        [SerializeField] private float mRecoverInterval = 1f;
        [Label("1回の回復量")]
        [Min(0)]
        [SerializeField] private int mRecoverAmount = 1;
        // 回復で増やせる上限。所持コインがこの枚数に達したら回復を止める
        [Label("所持コインの上限")]
        [Min(0)]
        [SerializeField] private int mStockMax = 10;

        [Header("投入")]
        // 投入位置の線の左端(割合 0)
        [Label("投入位置(左)")]
        [SerializeField] private Transform mLeftPoint;
        // 投入位置の線の右端(割合 1)
        [Label("投入位置(右)")]
        [SerializeField] private Transform mRightPoint;
        // キー設定では変更できず、分配先の選択との入れ替えだけできる
        [Label("カーソルを左へ動かす入力")]
        [SerializeField] private InputActionReference mDropLeftAction;
        [Label("カーソルを右へ動かす入力")]
        [SerializeField] private InputActionReference mDropRightAction;
        [Label("投入する入力")]
        [SerializeField] private InputActionReference mDropAction;
        // 投入位置から左右へずらす幅。毎回この範囲でばらつかせる
        [Label("投入位置のばらつき")]
        [Min(0f)]
        [SerializeField] private float mSpread = 5f;

        [Header("カーソル")]
        // 押し続けたときに 1 秒で動く割合(左端から右端までが 1)
        [Label("カーソルの速さ")]
        [Min(0.05f)]
        [SerializeField] private float mCursorSpeed = 0.8f;
        [Label("カーソルの初期位置(割合)")]
        [Range(0f, 1f)]
        [SerializeField] private float mCursorStart = 0.5f;

        [Header("開始時の配置")]
        [Label("並べておく枚数")]
        [Min(0)]
        [SerializeField] private int mInitialCount = 200;
        // 開始時にコインを並べる範囲。この Transform の位置と大きさ（スケール）を箱として使う
        [Label("並べる範囲")]
        [SerializeField] private Transform mInitialArea;
        // 並べるときのコイン同士の間隔。コインの直径より少し大きくして、重なって弾け飛ばないようにする
        [Label("並べる間隔")]
        [Min(0.1f)]
        [SerializeField] private float mInitialSpacing = 1.7f;

        // 敵を倒したときのボーナス。同時に多く出ても重なって弾け飛ばないよう、1 枚ずつ間隔を空けて線の上のランダムな位置から落とす
        [Header("ボーナス")]
        [Label("ボーナスを落とす間隔(秒)")]
        [Min(0.01f)]
        [SerializeField] private float mBonusInterval = 0.08f;
        // ドロップアイテムを落とす線の左端。動かない床の上(押し出し板が一番出た先端より手前)に置く。どちらかが未設定なら投入位置の線から落とす
        [Label("アイテムを落とす位置(左)")]
        [SerializeField] private Transform mItemLeftPoint;
        // ドロップアイテムを落とす線の右端
        [Label("アイテムを落とす位置(右)")]
        [SerializeField] private Transform mItemRightPoint;

        [Header("表示")]
        // 所持コインの枚数を出すラベル。未設定なら表示しない
        [Label("所持コインのラベル")]
        [SerializeField] private TMP_Text mStockLabel;

        /* 状態 */

        // コインを出す置き場。読み込み時に PPPusherField から渡される
        private PPCoinPool mPool;
        // 投入と回復を始めたか。Begin が呼ばれるまでは何もしない
        private bool mIsRunning;
        // 次の回復までの残り秒数
        private float mRecoverTimer;
        // 最後にメニューで止まっていたフレーム
        private int mPausedFrame = -1;
        // 落とすのを待っているボーナス。落とす線と、置き場のコインの代わりに出す物を作る処理(null なら置き場のコイン)と、落とした物を渡す先
        private readonly Queue<(PPCoinDropLine Line, Func<Vector3, Quaternion, GameObject> Create, Action<GameObject> OnSpawned)> mBonusQueue = new();
        // 次のボーナスを落とすまでの残り秒数
        private float mBonusTimer;
        // アイテム用の線が未設定の警告を出したか
        private bool mHasWarnedItemLine;
        private float mRecoverSpeedRatio = 1f;

        /* プロパティ */

        // 現在の所持コイン
        public int Stock => mStock;
        // 回復の間隔・量・上限。実行中に変えられる
        public float RecoverInterval
        {
            get => mRecoverInterval;
            set => mRecoverInterval = Mathf.Max(0.05f, value);
        }
        public int RecoverAmount
        {
            get => mRecoverAmount;
            set => mRecoverAmount = Mathf.Max(0, value);
        }
        public int StockMax
        {
            get => mStockMax;
            set => mStockMax = Mathf.Max(0, value);
        }
        // 回復の速さの倍率。2 なら間隔の半分で回復する
        public float RecoverSpeedRatio
        {
            get => mRecoverSpeedRatio;
            set => mRecoverSpeedRatio = Mathf.Max(0f, value);
        }
        // カーソルの位置。左端 0〜右端 1
        public float CursorRatio { get; private set; }
        // 投入と回復を始めたか
        public bool IsRunning => mIsRunning;
        // 落とすのを待っているボーナスの数
        public int PendingBonusCount => mBonusQueue.Count;

        /* イベント */

        // 所持コインが変わったとき(変化後の枚数)
        public event Action<int> OnStockChanged;

        /* Unity イベント */

        private void Awake()
        {
            CursorRatio = mCursorStart;
        }

        private void Start()
        {
            foreach (var action in new[] { mDropLeftAction, mDropRightAction, mDropAction })
            {
                if (action != null) action.action.Enable();
            }
            RefreshLabel();
        }

        // 開始後、所持コインを回復し、プレイヤーのカーソルでコインを投入する
        // timeScale に従う時間で数えるため、メニューを開いている間は回復も投入も止まる
        private void Update()
        {
            if (!mIsRunning) return;

            UpdateRecover();
            // メニューを開いている間は timeScale が 0 になる。メニューの左右キーでカーソルや投入が動かないよう止める
            if (Time.timeScale <= 0f)
            {
                mPausedFrame = Time.frameCount;
                return;
            }

            UpdatePlayer();
            UpdateBonus();
        }

#if UNITY_EDITOR
        // 投入位置の線(黄)とアイテムを落とす線(水色)をシーンビューに描き、位置を調整しやすくする。ばらつきの幅は両端の外へ広がる
        private void OnDrawGizmosSelected()
        {
            DrawLineGizmo(mLeftPoint, mRightPoint, Color.yellow);
            DrawLineGizmo(mItemLeftPoint, mItemRightPoint, Color.cyan);
        }

        private void DrawLineGizmo(Transform aLeft, Transform aRight, Color aColor)
        {
            if (aLeft == null || aRight == null) return;

            Gizmos.color = aColor;
            Gizmos.DrawLine(aLeft.position, aRight.position);
            Gizmos.DrawWireSphere(aLeft.position, 0.4f);
            Gizmos.DrawWireSphere(aRight.position, 0.4f);
            var spread = aLeft.right * mSpread;
            Gizmos.DrawLine(aLeft.position - spread, aLeft.position + spread);
            Gizmos.DrawLine(aRight.position - spread, aRight.position + spread);
        }
#endif

        /* 初期化・接続 */

        // コインを出す置き場を設定する
        public void Bind(PPCoinPool aPool) => mPool = aPool;

        // 投入と回復を始める
        public void Begin()
        {
            mIsRunning = true;
            mRecoverTimer = mRecoverInterval;
        }

        /* 操作 */

        // 投入位置の線上の割合(左端 0〜右端 1)からコインを 1 枚落とす。所持コインが無い、または開始前なら何もせず false を返す
        public bool TryDropAt(float aRatio)
        {
            if (!mIsRunning || mStock <= 0 || mLeftPoint == null || mRightPoint == null || mPool == null) return false;

            var position = GetDropPoint(aRatio) + mLeftPoint.right * UnityEngine.Random.Range(-mSpread, mSpread);
            if (mPool.Spawn(position, CreateDropRotation()) == null) return false;

            ChangeStock(-1);
            return true;
        }

        // ボーナスのコインを 1 枚、aLine の線から落とす順番に並べる。所持コインは使わない。落としたら aOnSpawned にそのコインを渡す
        public void QueueBonus(Action<GameObject> aOnSpawned = null, PPCoinDropLine aLine = PPCoinDropLine.InsertLine) =>
            mBonusQueue.Enqueue((aLine, null, aOnSpawned));

        // 置き場のコインではない物(バフアイテムなど)を、ボーナスと同じ順番と間隔で aLine の線から落とす。aCreate は位置と向きを受けて物を作る
        public void QueueItem(Func<Vector3, Quaternion, GameObject> aCreate, PPCoinDropLine aLine) =>
            mBonusQueue.Enqueue((aLine, aCreate, null));

        // 投入位置の線上の割合(左端 0〜右端 1)にあたる位置。ばらつきを加える前の位置で、投入位置の表示にも使う
        public Vector3 GetDropPoint(float aRatio)
        {
            if (mLeftPoint == null || mRightPoint == null) return transform.position;
            return Vector3.Lerp(mLeftPoint.position, mRightPoint.position, Mathf.Clamp01(aRatio));
        }

        // 開始時のコインを、並べる範囲の中へ格子状に置く。1 段に収まらない分は上の段へ重ねる
        // 重ねて生成すると物理で弾け飛んで落ちてしまうため、間隔を空けて水平に置く
        public void SpawnInitialCoins()
        {
            if (mInitialArea == null || mPool == null || mInitialCount <= 0) return;

            var size = mInitialArea.lossyScale;
            int columns = Mathf.Max(1, Mathf.FloorToInt(size.x / mInitialSpacing));
            int rows = Mathf.Max(1, Mathf.FloorToInt(size.z / mInitialSpacing));
            var origin = new Vector3(-(columns - 1) * 0.5f, 0f, -(rows - 1) * 0.5f) * mInitialSpacing;

            for (int i = 0; i < mInitialCount; i++)
            {
                int layer = i / (columns * rows);
                int index = i % (columns * rows);
                var local = origin + new Vector3(index % columns, 0f, index / columns) * mInitialSpacing;
                local.y = -size.y * 0.5f + LayerHeight * (layer + 0.5f);
                // 段ごとに半分ずらして、下の段の隙間へ載るようにする
                if (layer % 2 == 1) local.x += mInitialSpacing * 0.5f;

                var rotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                mPool.Spawn(mInitialArea.position + mInitialArea.rotation * local, rotation);
            }
        }

        // 左右の入力を押している間カーソルを動かし、投入の入力で落とす
        private void UpdatePlayer()
        {
            float move = 0f;
            if (IsPressed(mDropLeftAction)) move -= 1f;
            if (IsPressed(mDropRightAction)) move += 1f;
            if (move != 0f) CursorRatio = Mathf.Clamp01(CursorRatio + move * mCursorSpeed * Time.deltaTime);
            // 投入はメニューの決定と同じボタンのため、メニューを閉じた決定でコインを落とさないよう、止まっていた直後のフレームは見送る
            bool isJustResumed = Time.frameCount - mPausedFrame <= 1;
            if (!isJustResumed && mDropAction != null && mDropAction.action.WasPressedThisFrame()) TryDropAt(CursorRatio);
        }

        // 待っているボーナスを、間隔ごとに 1 枚ずつ指定された線の上のランダムな位置から落とす
        private void UpdateBonus()
        {
            if (mBonusQueue.Count == 0)
            {
                mBonusTimer = 0f;
                return;
            }
            mBonusTimer -= Time.deltaTime;
            if (mBonusTimer > 0f || mPool == null || mLeftPoint == null || mRightPoint == null) return;

            mBonusTimer += mBonusInterval;
            var (line, create, onSpawned) = mBonusQueue.Dequeue();
            ResolveLine(line, out var left, out var right);
            var position = Vector3.Lerp(left.position, right.position, UnityEngine.Random.value) + left.right * UnityEngine.Random.Range(-mSpread, mSpread);
            var coin = create != null ? create(position, CreateDropRotation()) : mPool.Spawn(position, CreateDropRotation());
            if (coin != null) onSpawned?.Invoke(coin);
        }

        // 落とす線の左右の点を返す。アイテム用の点が未設定なら投入位置の線へ戻し、警告を 1 回だけ出す
        private void ResolveLine(PPCoinDropLine aLine, out Transform aLeft, out Transform aRight)
        {
            if (aLine == PPCoinDropLine.ItemFloor)
            {
                if (mItemLeftPoint != null && mItemRightPoint != null)
                {
                    aLeft = mItemLeftPoint;
                    aRight = mItemRightPoint;
                    return;
                }
                if (!mHasWarnedItemLine)
                {
                    mHasWarnedItemLine = true;
                    CustomConsoleLog.Warning("Pusher", "アイテムを落とす位置が未設定のため、投入位置の線から落とします", this);
                }
            }
            aLeft = mLeftPoint;
            aRight = mRightPoint;
        }

        // 間隔ごとに所持コインを回復する。上限に達している間は回復を止め、減ってから間隔分待って回復する
        // 回復の速さの倍率は残り秒数の減り方に掛け、途中で倍率が変わっても進んだ分を保つ
        private void UpdateRecover()
        {
            if (mStock >= mStockMax)
            {
                mRecoverTimer = mRecoverInterval;
                return;
            }

            mRecoverTimer -= Time.deltaTime * mRecoverSpeedRatio;
            if (mRecoverTimer > 0f) return;

            mRecoverTimer += mRecoverInterval;
            ChangeStock(Mathf.Min(mRecoverAmount, mStockMax - mStock));
        }

        // 所持コインを増減し、表示と購読側へ反映する
        private void ChangeStock(int aDelta)
        {
            if (aDelta == 0) return;

            mStock = Mathf.Max(0, mStock + aDelta);
            RefreshLabel();
            OnStockChanged?.Invoke(mStock);
        }

        /* 表示 */

        // 所持コインの表示を更新する
        private void RefreshLabel()
        {
            if (mStockLabel != null) mStockLabel.text = mStock.ToString();
        }

        /* ヘルパー */

        // ほぼ水平にして、積み重なりやすくする
        private static Quaternion CreateDropRotation() => Quaternion.Euler(
            UnityEngine.Random.Range(-10f, 10f),
            UnityEngine.Random.Range(0f, 360f),
            UnityEngine.Random.Range(-10f, 10f));

        private static bool IsPressed(InputActionReference aAction) => aAction != null && aAction.action.IsPressed();
    }
}
