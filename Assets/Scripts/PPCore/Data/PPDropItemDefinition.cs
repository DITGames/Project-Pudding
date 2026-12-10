/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPDropItemDefinition.cs
 * @author hqrse
 * @date 2026/12/02
 * @brief 敵を倒したときにプッシャーの台へ落ちてくるアイテムの定義(ユニットアイテム・バフアイテム)
 * =====================================*/

using System;
using AttributeUtility;
using UnityEngine;

namespace PPCore
{
    // ドロップするアイテムの種類
    public enum PPDropItemKind
    {
        // ユニットの絵が描かれたコイン。落とすと絵のユニットが生まれる。絵のユニットは出るときに編成から選ぶ
        [InspectorName("ユニットアイテム")]
        UnitItem = 0,
        // 落下口に落とすと、一定時間プッシャーやコインの効果が強くなる
        [InspectorName("バフアイテム")]
        BuffItem = 1,
    }

    // バフアイテムの効果の種類
    public enum PPBuffKind
    {
        [InspectorName("押し出し板の速度")]
        PusherSpeed = 0,
        // 所持コインの回復の速さ。間隔は 100 ÷ 強さ(%) 倍になる
        [InspectorName("コインの回復")]
        CoinRecover = 1,
        // 落ちたコイン 1 枚で分配先のゲージが増える量
        [InspectorName("ゲージの加算")]
        GaugeGain = 2,
        // 敵を倒したときに降るボーナスコインの枚数
        [InspectorName("撃破ボーナスコイン")]
        BonusCoin = 3,
    }

    // ユニット定義のドロップの一覧の 1 行。行ごとに別々に確率で判定する
    [Serializable]
    public struct PPDropEntry
    {
        [Label("ドロップ定義")]
        public PPDropItemDefinition Item;
        // 0〜1。1 なら必ず出る
        [Label("確率")]
        [Range(0f, 1f)]
        public float Chance;
    }

    // 台へ落とすアイテムの見た目と物理。台の上ではコインと同じく物理で動き、落下口に落ちると拾われる
    [Serializable]
    public class PPDropItemBody
    {
        /* インスペクタ設定 */

        [Header("見た目")]
        [Label("メッシュ")]
        [SerializeField] private Mesh mMesh;
        [Label("マテリアル")]
        [SerializeField] private Material mMaterial;
        // メッシュに掛ける拡大率。コインと同じ円柱なら (1.5, 0.08, 1.5) でコインと同じ大きさ
        [Label("大きさ")]
        [SerializeField] private Vector3 mScale = new(1.5f, 0.08f, 1.5f);

        [Header("物理")]
        // 凸形状の当たり判定にする。空なら見た目のメッシュを使う
        [Label("当たり判定のメッシュ")]
        [SerializeField] private Mesh mColliderMesh;
        // 摩擦と弾みの設定。空なら Unity の既定
        [Label("物理素材")]
        [SerializeField] private PhysicsMaterial mPhysicsMaterial;
        [Label("質量")]
        [Min(0.01f)]
        [SerializeField] private float mMass = 2f;
        // 動きの減衰。大きいほど滑りにくい
        [Label("移動の減衰")]
        [Min(0f)]
        [SerializeField] private float mLinearDamping;
        [Label("回転の減衰")]
        [Min(0f)]
        [SerializeField] private float mAngularDamping = 0.05f;
        // 挟まれて弾かれたときに台の外まで飛び出さないよう抑える
        [Label("最高速度")]
        [Min(0.1f)]
        [SerializeField] private float mMaxSpeed = 12f;
        [Label("衝突の検出")]
        [SerializeField] private CollisionDetectionMode mCollisionDetection = CollisionDetectionMode.Discrete;

        /* プロパティ */

        public Mesh Mesh => mMesh;
        public Material Material => mMaterial;
        public Vector3 Scale => mScale;
        public Mesh ColliderMesh => mColliderMesh != null ? mColliderMesh : mMesh;
        public PhysicsMaterial PhysicsMaterial => mPhysicsMaterial;
        public float Mass => mMass;
        public float LinearDamping => mLinearDamping;
        public float AngularDamping => mAngularDamping;
        public float MaxSpeed => mMaxSpeed;
        public CollisionDetectionMode CollisionDetection => mCollisionDetection;
    }

    // 敵を倒したときに台へ落ちてくるアイテムの定義。1 アセットが 1 つのアイテムで、効果の値はここで調整する
    [CreateAssetMenu(fileName = "PDI_DropItem", menuName = "Project-Pudding/Definition/PPDropItemDefinition")]
    public class PPDropItemDefinition : ScriptableObject
    {
        /* インスペクタ設定 */

        [Label("種類")]
        [SerializeField] private PPDropItemKind mKind = PPDropItemKind.UnitItem;

        [Label("効果")]
        [EditCondition(nameof(IsBuffItem), true)]
        [SerializeField] private PPBuffKind mBuffKind = PPBuffKind.PusherSpeed;
        // 下限 0.1 秒
        [Label("効果の秒数")]
        [EditCondition(nameof(IsBuffItem), true)]
        [SerializeField] private float mBuffDuration = 10f;
        // 100 で変化なし、200 で 2 倍(下限 1)。押し出し板は速さ、回復は回復の速さ、ゲージは 1 枚で増える量、ボーナスは枚数に掛ける
        [Label("強さ(%)")]
        [EditCondition(nameof(IsBuffItem), true)]
        [SerializeField] private int mBuffPercent = 200;
        // 効果中のバフの表示に出す
        [Label("アイコン")]
        [EditCondition(nameof(IsBuffItem), true)]
        [SerializeField] private Sprite mIcon;
        [Label("見た目と物理")]
        [EditCondition(nameof(IsBuffItem), true)]
        [SerializeField] private PPDropItemBody mBody = new();

        /* プロパティ */

        public PPDropItemKind Kind => mKind;
        public bool IsBuffItem => mKind == PPDropItemKind.BuffItem;
        public PPBuffKind BuffKind => mBuffKind;
        public float BuffDuration => Mathf.Max(0.1f, mBuffDuration);
        public int BuffPercent => Mathf.Max(1, mBuffPercent);
        public Sprite Icon => mIcon;
        public PPDropItemBody Body => mBody;

        /* static 関数 */

        // 効果の種類の表示名
        public static string GetBuffName(PPBuffKind aKind) => aKind switch
        {
            PPBuffKind.PusherSpeed => "押し出し板の速度",
            PPBuffKind.CoinRecover => "コインの回復",
            PPBuffKind.GaugeGain => "ゲージの加算",
            PPBuffKind.BonusCoin => "撃破ボーナスコイン",
            _ => aKind.ToString(),
        };
    }
}
