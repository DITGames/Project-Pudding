/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPCoinItem.cs
 * @author hqrse
 * @date 2026/12/02
 * @brief コインに入れたアイテム(ユニットアイテム)と、その見た目
 * =====================================*/

using AttributeUtility;
using UnityEngine;

namespace PPCore
{
    // コインに入れたユニットアイテム。表と裏にユニットの絵を出し、コインの色を変える。中身が無ければ通常のコイン
    // 中身を決めるのはバトル側の橋渡し(PPCoinUnitBridge)で、このコンポーネントは持つだけ
    public class PPCoinItem : MonoBehaviour
    {
        /* 定数 */

        // URP の Lit / Simple Lit の色の名前
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /* インスペクタ設定 */

        [Label("表の絵")]
        [SerializeField] private SpriteRenderer mFrontFace;
        [Label("裏の絵")]
        [SerializeField] private SpriteRenderer mBackFace;
        // コインの面に収まるよう、絵の長い辺をこの大きさに合わせる
        [Label("絵の大きさ")]
        [Min(0.01f)]
        [SerializeField] private float mFaceSize = 1.1f;
        // 中身があるときに色を変える、コインのメッシュ
        [Label("色を変えるメッシュ", true)]
        [SerializeField] private Renderer[] mBodies = new Renderer[0];
        [Label("アイテムの色")]
        [SerializeField] private Color mItemColor = new(1f, 0.78f, 0.25f, 1f);

        /* 状態 */

        private MaterialPropertyBlock mBlock;

        /* プロパティ */

        // 入っているユニット。null なら中身の無い通常のコイン
        public PPUnitDefinition Unit { get; private set; }
        public int Level { get; private set; }
        public bool HasUnit => Unit != null;

        /* Unity イベント */

        // 落下口や台の外で置き場へ戻る(非表示になる)ときに外し、使い回したコインに絵と中身を残さない
        private void OnDisable() => Clear();

        /* 操作 */

        // ユニットを入れ、絵を出してコインの色を変える
        public void Set(PPUnitDefinition aUnit, int aLevel, Sprite aIcon)
        {
            Unit = aUnit;
            Level = aLevel;
            SetFace(mFrontFace, aIcon);
            SetFace(mBackFace, aIcon);
            SetTint(true);
        }

        // 中身を外し、絵を消して色を戻す
        public void Clear()
        {
            Unit = null;
            Level = 0;
            SetFace(mFrontFace, null);
            SetFace(mBackFace, null);
            SetTint(false);
        }

        /* 表示 */

        // 絵を差し替え、長い辺が絵の大きさになるよう拡大率を合わせる。絵が無ければ隠す
        private void SetFace(SpriteRenderer aFace, Sprite aIcon)
        {
            if (aFace == null) return;
            aFace.sprite = aIcon;
            aFace.enabled = aIcon != null;
            if (aIcon == null) return;
            var size = aIcon.bounds.size;
            float longest = Mathf.Max(0.0001f, Mathf.Max(size.x, size.y));
            aFace.transform.localScale = Vector3.one * (mFaceSize / longest);
        }

        // マテリアルを複製しないよう、プロパティブロックで色だけを上書きする。外すとマテリアルの色に戻る
        private void SetTint(bool aIsItem)
        {
            mBlock ??= new MaterialPropertyBlock();
            foreach (var body in mBodies)
            {
                if (body == null) continue;
                if (!aIsItem)
                {
                    body.SetPropertyBlock(null);
                    continue;
                }
                body.GetPropertyBlock(mBlock);
                mBlock.SetColor(BaseColorId, mItemColor);
                body.SetPropertyBlock(mBlock);
            }
        }
    }
}
