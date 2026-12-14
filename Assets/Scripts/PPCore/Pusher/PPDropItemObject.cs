/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPDropItemObject.cs
 * @author hqrse
 * @date 2026/12/10
 * @brief 台の上に出したドロップアイテム(ドロップ定義の見た目と物理で作る物体)
 * =====================================*/

using CustomConsole;
using UnityEngine;

namespace PPCore
{
    // 台の上に出したドロップアイテム。ドロップ定義の見た目と物理で作り、コインと同じく落下口で拾われる
    // 置き場では使い回さず、落下口や台の外の領域に入ったら破棄される
    public class PPDropItemObject : MonoBehaviour
    {
        /* 定数 */

        // 落下口がコインとして拾うタグ
        private const string CoinTag = "Coin";

        /* プロパティ */

        public PPDropItemDefinition Definition { get; private set; }

        /* static 関数 */

        // ドロップ定義の見た目と物理でアイテムを作り、指定の位置と向きに置く。メッシュが無ければ作らずに null を返す
        public static PPDropItemObject Create(PPDropItemDefinition aDefinition, Vector3 aPosition, Quaternion aRotation)
        {
            var body = aDefinition.Body;
            if (body.Mesh == null)
            {
                CustomConsoleLog.Warning("Pusher", $"{aDefinition.name}: 見た目と物理のメッシュが未設定のため、台に出せません。ドロップ定義で設定してください", aDefinition);
                return null;
            }

            var target = new GameObject(aDefinition.name) { tag = CoinTag };
            target.transform.SetPositionAndRotation(aPosition, aRotation);
            target.transform.localScale = body.Scale;
            target.AddComponent<MeshFilter>().sharedMesh = body.Mesh;
            target.AddComponent<MeshRenderer>().sharedMaterial = body.Material;

            var collider = target.AddComponent<MeshCollider>();
            collider.sharedMesh = body.ColliderMesh;
            collider.convex = true;
            collider.sharedMaterial = body.PhysicsMaterial;

            // 止まったときの微小な揺れを大きく見せないよう、コインと同じく前後の位置で補間する
            var rigidbody = target.AddComponent<Rigidbody>();
            rigidbody.mass = body.Mass;
            rigidbody.linearDamping = body.LinearDamping;
            rigidbody.angularDamping = body.AngularDamping;
            rigidbody.maxLinearVelocity = body.MaxSpeed;
            rigidbody.collisionDetectionMode = body.CollisionDetection;
            rigidbody.interpolation = RigidbodyInterpolation.Interpolate;

            var item = target.AddComponent<PPDropItemObject>();
            item.Definition = aDefinition;
            return item;
        }
    }
}
