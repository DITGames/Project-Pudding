/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPCoinDistributionSlotView.cs
 * @author hqrse
 * @date 2026/12/01
 * @brief コインの分配の帯に並べる枠 1 つ分(バランスかユニットのゲージ)
 * =====================================*/

using AttributeUtility;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PPCore
{
    // 分配の枠 1 つ分。ユニットの枠はアイコン・枚数・ゲージを、バランスの枠は名前だけを出す。選択中と次の分配先の印を持つ
    public class PPCoinDistributionSlotView : MonoBehaviour
    {
        /* インスペクタ設定 */

        [Header("ユニット")]
        [Label("アイコン")]
        [SerializeField] private Image mIcon;
        // 「今の枚数/生成コスト」を出す
        [Label("枚数")]
        [SerializeField] private TMP_Text mCountLabel;
        // ゲージの外側。バランスの枠では隠す
        [Label("ゲージ")]
        [SerializeField] private GameObject mGauge;
        // ゲージの外側いっぱいに置き、右端のアンカーを溜まった割合まで動かす
        [Label("ゲージの塗り")]
        [SerializeField] private RectTransform mGaugeFill;

        [Header("バランス")]
        [Label("バランスの表示")]
        [SerializeField] private GameObject mBalanceRoot;

        [Header("印")]
        [Label("選択中の枠")]
        [SerializeField] private GameObject mSelectedMark;
        // バランスのとき、次にコインが入る枠に出す
        [Label("次の分配先")]
        [SerializeField] private GameObject mNextMark;

        /* 表示 */

        // バランスの枠として出す
        public void SetupBalance()
        {
            SetActive(mBalanceRoot, true);
            SetActive(mIcon != null ? mIcon.gameObject : null, false);
            SetActive(mCountLabel != null ? mCountLabel.gameObject : null, false);
            SetActive(mGauge, false);
        }

        // ユニットの枠として出す。アイコンが無ければ隠す
        public void SetupUnit(Sprite aIcon)
        {
            SetActive(mBalanceRoot, false);
            if (mIcon != null)
            {
                mIcon.sprite = aIcon;
                mIcon.gameObject.SetActive(aIcon != null);
            }
            SetActive(mCountLabel != null ? mCountLabel.gameObject : null, true);
            SetActive(mGauge, true);
        }

        public void SetCount(int aCount, int aCost)
        {
            if (mCountLabel != null) mCountLabel.text = $"{aCount}<size=70%>/{aCost}</size>";
            if (mGaugeFill != null) mGaugeFill.anchorMax = new Vector2(aCost > 0 ? Mathf.Clamp01((float)aCount / aCost) : 0f, 1f);
        }

        public void SetMarks(bool aIsSelected, bool aIsNext)
        {
            SetActive(mSelectedMark, aIsSelected);
            SetActive(mNextMark, aIsNext);
        }

        /* ヘルパー */

        private static void SetActive(GameObject aObject, bool aIsActive)
        {
            if (aObject != null && aObject.activeSelf != aIsActive) aObject.SetActive(aIsActive);
        }
    }
}
