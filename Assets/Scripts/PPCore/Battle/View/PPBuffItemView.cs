/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPBuffItemView.cs
 * @author hqrse
 * @date 2026/12/10
 * @brief 効果中のバフの表示の 1 行(アイコンと残り秒数)
 * =====================================*/

using AttributeUtility;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PPCore
{
    // 効果中のバフの 1 行。アイコンと残り秒数だけを出す
    public class PPBuffItemView : MonoBehaviour
    {
        /* インスペクタ設定 */

        // アイテムにアイコンが無ければ隠す
        [Label("アイコン")]
        [SerializeField] private Image mIcon;
        [Label("残り秒数")]
        [SerializeField] private TMP_Text mTimeLabel;

        /* 状態 */

        // 今出している残り秒数(切り上げ)。変わったときだけ文字を書き換える
        private int mShownSeconds = -1;

        /* 表示 */

        // 効果中のバフのアイコンと残り秒数を出す
        public void Setup(PPBuffEffects.Entry aEntry)
        {
            var icon = aEntry.Item != null ? aEntry.Item.Icon : null;
            if (mIcon != null)
            {
                mIcon.sprite = icon;
                mIcon.gameObject.SetActive(icon != null);
            }
            mShownSeconds = -1;
            SetRemaining(aEntry.Remaining);
        }

        // 残り秒数を切り上げて出す
        public void SetRemaining(float aRemaining)
        {
            int seconds = Mathf.Max(0, Mathf.CeilToInt(aRemaining));
            if (seconds == mShownSeconds) return;

            mShownSeconds = seconds;
            if (mTimeLabel != null) mTimeLabel.text = $"{seconds}秒";
        }
    }
}
