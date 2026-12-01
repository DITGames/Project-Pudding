/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPMapMenuView.cs
 * @author hqrse
 * @date 2026/11/21
 * @brief ステージマップのメニュー
 * =====================================*/

using UnityEngine;
using AttributeUtility;
using CustomConsole;

namespace PPCore
{
    // マップで開くメニュー。つづける・設定・リタイア・タイトルへ・ゲーム終了を選ぶ。編成は専用の入力(Tab / パッドの North)で開くため、ここには載せない
    // 設定やダイアログを開いている間は、メニューの入力を止める
    public class PPMapMenuView : PPMenuListBase
    {
        /* 定数 */

        private const string LogTag = "StageMap";
        private const int ResumeRow = 0;
        private const int ConfigRow = 1;
        private const int RetireRow = 2;
        private const int TitleRow = 3;
        private const int QuitRow = 4;
        private static readonly string[] Texts = { "つづける", "設定", "リタイア", "タイトルへ", "ゲーム終了" };
        private const string RetireMessage = "リタイアしますか？\n今回のステージの進捗は失われます";
        private const string TitleMessage = "タイトルへ戻りますか？\n保存していない進捗は失われます";
        private const string QuitMessage = "ゲームを終了しますか？\n保存していない進捗は失われます";

        /* インスペクタ設定 */

        [Header("項目")]
        [Label("行のプレハブ")]
        [SerializeField] private PPMenuListItem mItemPrefab;
        [Label("設定画面")]
        [SerializeField] private PPInputConfigMenuView mConfigMenu;
        // 未設定なら確かめずにリタイア・タイトルへ・終了する
        [Label("確認のダイアログ")]
        [SerializeField] private PPConfirmDialogView mConfirmDialog;
        // 設定を開いている間にメニューを見えなくするのに使う。未設定なら隠さない
        [Label("メニュー全体の透明度")]
        [SerializeField] private CanvasGroup mCanvasGroup;

        // Build Profiles に登録したシーンの名前
        [Header("シーン")]
        [Label("リタイア・タイトルへで戻るシーン名")]
        [SerializeField] private string mTitleSceneName = "S_Title";

        /* 状態 */

        // タイトルへシーンを切り替え始めたか
        private bool mIsLeaving;

        /* Unity イベント */

        // 設定やダイアログを開いている間と、それらを閉じたフレームはメニューの入力を受け付けない
        protected override void Update()
        {
            if (mIsLeaving) return;

            bool isConfigOpen = mConfigMenu != null && mConfigMenu.IsOpen;
            if (mCanvasGroup != null) mCanvasGroup.alpha = isConfigOpen ? 0f : 1f;

            int frame = Time.frameCount;
            if (mConfigMenu != null && (mConfigMenu.IsOpen || mConfigMenu.ClosedFrame == frame)) return;
            SetContentHidden(mConfirmDialog != null && mConfirmDialog.IsOpen);
            if (mConfirmDialog != null && (mConfirmDialog.IsOpen || mConfirmDialog.ClosedFrame == frame)) return;
            base.Update();
        }

        /* 操作 */

        public void Open()
        {
            if (IsOpen) return;
            OpenPanel();
            var items = PrepareItems(0, mItemPrefab, Texts.Length);
            for (int i = 0; i < items.Count; i++) items[i].SetText(Texts[i]);
            Focus(0, ResumeRow);
        }

        // 項目を選ぶ。決定の入力と同じ処理で、検証から直接呼ぶこともできる
        public void Select(int aIndex)
        {
            switch (aIndex)
            {
                case ResumeRow:
                    Close();
                    break;
                case ConfigRow:
                    if (mConfigMenu != null) mConfigMenu.Open();
                    break;
                case RetireRow:
                    Confirm(RetireMessage, Retire);
                    break;
                case TitleRow:
                    Confirm(TitleMessage, ReturnToTitle);
                    break;
                case QuitRow:
                    Confirm(QuitMessage, Quit);
                    break;
            }
        }

        protected override void OnSubmit(int aGroup, int aIndex) => Select(aIndex);

        // ダイアログで確かめてから行う。ダイアログが未設定ならすぐ行う
        private void Confirm(string aMessage, System.Action aOnYes)
        {
            if (mConfirmDialog != null) mConfirmDialog.Open(aMessage, aOnYes, null);
            else aOnYes();
        }

        // ステージの進行を捨ててタイトルへ戻る
        private void Retire()
        {
            CustomConsoleLog.Log(LogTag, $"リタイア: {mTitleSceneName} へ戻る");
            PPMapProgress.Clear();
            PPMapStartSelection.Clear();
            LoadTitle();
        }

        // ステージの進行は捨てずにタイトルへ戻る(セーブの仕組みができたら、つづきから再開する前提)
        private void ReturnToTitle()
        {
            CustomConsoleLog.Log(LogTag, $"タイトルへ: {mTitleSceneName} へ戻る");
            LoadTitle();
        }

        // 切り替わるまでメニューは開いたままにして、マップの入力を止めておく
        private void LoadTitle()
        {
            mIsLeaving = true;
            Time.timeScale = 1f;
            PPSceneTransition.Load(mTitleSceneName);
        }

        // アプリを終了する。Editor では Play を止める
        private static void Quit()
        {
            CustomConsoleLog.Log(LogTag, "ゲーム終了");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
