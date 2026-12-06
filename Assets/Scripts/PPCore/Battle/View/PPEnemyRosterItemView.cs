/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPEnemyRosterItemView.cs
 * @author hqrse
 * @date 2026/12/02
 * @brief 敵一覧の 1 行(アイコンとレベル。未閲覧はシルエット)
 * =====================================*/

using AttributeUtility;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PPCore
{
    // 敵一覧の 1 行。アイコンとレベルを出し、未閲覧ならアイコンを黒く塗ってシルエットにする。アイコンが無ければ「?」を出す
    public class PPEnemyRosterItemView : MonoBehaviour
    {
        /* 定数 */

        private static readonly Color SilhouetteColor = Color.black;

        /* インスペクタ設定 */

        [Label("アイコン")]
        [SerializeField] private Image mIcon;
        // アイコンが無いユニットのときに、アイコンの場所へ出す
        [Label("アイコンが無いときの文字")]
        [SerializeField] private GameObject mUnknownMark;
        [Label("レベル")]
        [SerializeField] private TMP_Text mLevelLabel;

        /* 表示 */

        // アイコンとレベルを出す。アイコンが無ければ「?」に替える
        public void Setup(Sprite aIcon, int aLevel)
        {
            if (mIcon != null)
            {
                mIcon.sprite = aIcon;
                mIcon.gameObject.SetActive(aIcon != null);
            }
            if (mUnknownMark != null) mUnknownMark.SetActive(aIcon == null);
            if (mLevelLabel != null) mLevelLabel.text = $"Lv{aLevel}";
        }

        // 閲覧済みならアイコンをそのままの色で、未閲覧なら黒いシルエットで出す。レベルはどちらも出す
        public void SetSeen(bool aIsSeen)
        {
            if (mIcon != null) mIcon.color = aIsSeen ? Color.white : SilhouetteColor;
        }
    }
}
