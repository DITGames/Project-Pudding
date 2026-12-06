/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPBattleLayout.cs
 * @author hqrse
 * @date 2026/12/06
 * @brief バトル画面の左右に UI の帯を確保し、プッシャーとバトルのカメラを帯の間に収める
 * =====================================*/

using AttributeUtility;
using UnityEngine;

namespace PPCore
{
    // バトル画面の左右の帯と中央の配置。帯の幅を 1 か所で持ち、2 つのカメラの描く範囲・プッシャーの縦の視野角・
    // 帯のパネル・帯に置く UI の横位置へ当てる
    public class PPBattleLayout : MonoBehaviour
    {
        /* インスペクタ設定 */

        // 画面の横幅を 1 とした片側の幅。左右とも同じ幅にする
        [Header("帯")]
        [Label("帯の幅(画面の横の割合)")]
        [Range(0f, 0.3f)]
        [SerializeField] private float mBandRatio = 0.1175f;
        [Label("左の帯のパネル")]
        [SerializeField] private RectTransform mLeftBand;
        [Label("右の帯のパネル")]
        [SerializeField] private RectTransform mRightBand;
        // 帯の内側の端を中央へ重ねる量(Canvas の単位)。境目に隙間が出ないようにする
        [Label("中央へ重ねる量")]
        [Min(0f)]
        [SerializeField] private float mBandOverlap = 1f;
        // アンカーの横位置を帯の中央に合わせる。縦の位置・ピボット・大きさはそれぞれの設定のまま
        [Label("左の帯に置く UI", true)]
        [SerializeField] private RectTransform[] mLeftContents = new RectTransform[0];
        [Label("右の帯に置く UI", true)]
        [SerializeField] private RectTransform[] mRightContents = new RectTransform[0];

        // 描く範囲の横を帯の間にする。縦の範囲はシーンの値のまま
        [Header("カメラ")]
        [Label("プッシャーのカメラ")]
        [SerializeField] private Camera mPusherCamera;
        [Label("バトルのカメラ")]
        [SerializeField] private Camera mBattleCamera;

        // 「必ず映す点」がすべて映る最小の縦の視野角にする。ただしこの値より狭くはしない(点が無ければこの値)
        [Header("プッシャーの視野角")]
        [Label("縦の視野角の下限")]
        [Range(1f, 179f)]
        [SerializeField] private float mMinFieldOfView = 60f;
        // ワールド座標。既定は台の床の手前の左右の角
        [Label("必ず映す点", true)]
        [SerializeField] private Vector3[] mFitPoints = { new(-17f, -4.86f, -6f), new(17f, -4.86f, -6f) };
        // 描く範囲の幅と高さを 1 とした、点と端の間に空ける割合。負の値なら点が端より外へ出る
        [Label("点の外側の余白")]
        [Range(-0.3f, 0.3f)]
        [SerializeField] private float mFitMargin = 0.03f;

        /* 状態 */

        // 最後に当てたときの画面の大きさ(ピクセル)
        private int mAppliedWidth;
        private int mAppliedHeight;
        // インスペクタの値が変わり、当て直す必要があるか
        private bool mIsDirty = true;

        /* Unity イベント */

        private void Awake() => Apply();

        // 画面の大きさ・インスペクタの値・プッシャーのカメラの位置か向きが変わったフレームだけ当て直す
        private void LateUpdate()
        {
            bool isCameraMoved = mPusherCamera != null && mPusherCamera.transform.hasChanged;
            if (!mIsDirty && !isCameraMoved && Screen.width == mAppliedWidth && Screen.height == mAppliedHeight) return;
            Apply();
        }

        private void OnValidate() => mIsDirty = true;

        /* 操作 */

        // 帯とカメラを今の画面の大きさに合わせる
        public void Apply()
        {
            mIsDirty = false;
            mAppliedWidth = Screen.width;
            mAppliedHeight = Screen.height;

            float centerWidth = 1f - mBandRatio * 2f;
            ApplyBand(mLeftBand, 0f, mBandRatio, 0f, mBandOverlap);
            ApplyBand(mRightBand, 1f - mBandRatio, 1f, -mBandOverlap, 0f);
            ApplyContents(mLeftContents, mBandRatio * 0.5f);
            ApplyContents(mRightContents, 1f - mBandRatio * 0.5f);
            ApplyCameraRect(mBattleCamera, centerWidth);
            if (mPusherCamera == null) return;

            ApplyCameraRect(mPusherCamera, centerWidth);
            var rect = mPusherCamera.rect;
            float aspect = Screen.width * rect.width / Mathf.Max(1f, Screen.height * rect.height);
            mPusherCamera.fieldOfView = ResolveFieldOfView(aspect);
            mPusherCamera.transform.hasChanged = false;
        }

        // 縦横比 aAspect の描く範囲に、必ず映す点がすべて余白つきで入る最小の縦の視野角(度)を返す
        private float ResolveFieldOfView(float aAspect)
        {
            float scale = Mathf.Max(0.01f, 1f - mFitMargin);
            float needTan = Mathf.Tan(mMinFieldOfView * 0.5f * Mathf.Deg2Rad);
            var cameraTransform = mPusherCamera.transform;
            foreach (var point in mFitPoints)
            {
                var local = cameraTransform.InverseTransformPoint(point);
                // カメラの後ろの点は、視野角を広げても映らないため数えない
                if (local.z <= 0.01f) continue;
                needTan = Mathf.Max(needTan, Mathf.Abs(local.x) / local.z / (aAspect * scale));
                needTan = Mathf.Max(needTan, Mathf.Abs(local.y) / local.z / scale);
            }
            return Mathf.Min(179f, Mathf.Atan(needTan) * 2f * Mathf.Rad2Deg);
        }

        /* ヘルパー */

        // 帯のパネルを横 aMin〜aMax・全高に広げ、内側の端を中央へ重ねる
        private static void ApplyBand(RectTransform aBand, float aMin, float aMax, float aLeftOffset, float aRightOffset)
        {
            if (aBand == null) return;
            aBand.anchorMin = new Vector2(aMin, 0f);
            aBand.anchorMax = new Vector2(aMax, 1f);
            aBand.offsetMin = new Vector2(aLeftOffset, 0f);
            aBand.offsetMax = new Vector2(aRightOffset, 0f);
        }

        private static void ApplyContents(RectTransform[] aContents, float aAnchorX)
        {
            foreach (var content in aContents)
            {
                if (content == null) continue;
                content.anchorMin = new Vector2(aAnchorX, content.anchorMin.y);
                content.anchorMax = new Vector2(aAnchorX, content.anchorMax.y);
            }
        }

        // 縦の範囲はそのままに、横を中央 aWidth の幅にする
        private static void ApplyCameraRect(Camera aCamera, float aWidth)
        {
            if (aCamera == null) return;
            var rect = aCamera.rect;
            rect.x = (1f - aWidth) * 0.5f;
            rect.width = aWidth;
            aCamera.rect = rect;
        }
    }
}
