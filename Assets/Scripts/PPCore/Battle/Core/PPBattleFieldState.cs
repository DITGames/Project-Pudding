/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPBattleFieldState.cs
 * @author hqrse
 * @date 2026/11/24
 * @brief バトル画面の道の上にいるユニットの位置・移動・攻撃の間合い・ノックバック
 * =====================================*/

using System;
using System.Collections.Generic;
using UnityEngine;

namespace PPCore
{
    // 道の上にいるユニット 1 体分。位置は味方拠点(左端)からの距離で持つ
    public class PPFieldUnit
    {
        /* プロパティ */

        public BattleUnit Unit { get; }
        public BattleSide Side { get; }
        // 生成元の定義。攻撃範囲・攻撃間隔などを引く。定義が無いユニットは null
        public PPUnitDefinition Definition { get; }
        // 味方拠点(左端 0)から敵拠点(右端 = 道の長さ)へ向かう距離
        public float Position { get; set; }
        // 道を 1 秒に進む距離
        public float MoveSpeed { get; set; }
        // 進む向き。味方は右(+1)、敵は左(-1)
        public float Direction => Side == BattleSide.Ally ? 1f : -1f;
        // 立ち位置から体の端までの距離
        public float BodyRadius => Definition != null ? Definition.BodyRadius : 0f;
        // 攻撃範囲の始まりと終わり。自分の体の端からの距離。相手の体のどこかが範囲に入れば攻撃できる
        public float AttackRangeStart => Definition != null ? Definition.AttackRangeStart : 0f;
        public float AttackRangeEnd => Definition != null ? Definition.AttackRangeEnd : 1f;
        // 攻撃範囲にいる相手すべてに当てるか
        public bool IsAreaAttack => Definition != null && Definition.IsAreaAttack;
        // 攻撃のキャスト中か。攻撃範囲に相手がいなくなるか押し戻されると取り消す
        public bool IsCasting { get; set; }
        // キャストが終わって攻撃するまでの残り秒数。キャスト中だけ意味を持つ
        public float CastRemaining { get; set; }
        // 次のキャストを始められるまでの残り秒数。歩行中・待機中・押し戻され中も減る
        public float CooldownRemaining { get; set; }
        // これから押し戻される残りの距離。0 より大きい間は動かず攻撃もしない
        public float KnockbackRemaining { get; set; }
        // HP の区切りのうち、すでに切った数。ノックバックの回数から 1 を引いた数まで増える
        public int PassedHpThresholds { get; set; }

        /* 生成 */

        public PPFieldUnit(BattleUnit aUnit, BattleSide aSide, float aPosition, float aMoveSpeed)
        {
            Unit = aUnit;
            Side = aSide;
            Definition = aUnit.SourceDefinition as PPUnitDefinition;
            Position = aPosition;
            MoveSpeed = aMoveSpeed;
        }
    }

    // 対象を外から決めて渡すリゾルバ。道の上の間合いで選んだ相手を、通常攻撃の対象にする
    public class PPFieldTargetResolver : ITargetResolver
    {
        /* 状態 */

        private readonly List<BattleUnit> mTargets = new();

        /* 操作 */

        public void SetTargets(List<BattleUnit> aTargets)
        {
            mTargets.Clear();
            mTargets.AddRange(aTargets);
        }

        // 後段のフィルタが書き換えてもよいよう、写しを返す
        public List<BattleUnit> Resolve(BattleUnit aSource, BattleContext aContext) => new(mTargets);
    }

    // バトル画面の 1 本道の状態。両端に拠点を持ち、生まれたユニットを相手の拠点へ進め、敵か拠点が攻撃範囲に入ったら止めて攻撃の時機を知らせる
    // 攻撃そのもの(ダメージ計算)は BattleManager が行う
    public class PPBattleFieldState
    {
        /* 定数 */

        // 残り秒数が 0 になったかや、距離が範囲に入ったかを比べるときの許容誤差。止まる位置の計算の丸めで範囲から外れないようにする
        private const float CompareEpsilon = 0.0001f;

        /* static 変数 */

        // 撃破されて押し戻しも終わったユニットを外す条件。毎フレームの割り当てを避けるため使い回す
        private static readonly Predicate<PPFieldUnit> sIsFinished = u => !u.Unit.IsAlive && u.KnockbackRemaining <= 0f;

        /* 状態 */

        private readonly List<PPFieldUnit> mUnits = new();
        private readonly Dictionary<BattleUnit, PPFieldUnit> mByUnit = new();
        private readonly List<BattleUnit> mTargetBuffer = new();
        private PPFieldBase mAllyBase;
        private PPFieldBase mEnemyBase;

        /* プロパティ */

        // 道の長さ。味方拠点(0)から敵拠点まで
        public float Length { get; }
        // 相手の拠点の中心から、この距離の手前で止まる
        public float BaseFrontDistance { get; }
        // ノックバックで押し戻す距離と、押し戻される速さ(1 秒に進む距離)
        public float KnockbackDistance { get; }
        public float KnockbackSpeed { get; }
        public IReadOnlyList<PPFieldUnit> Units => mUnits;

        /* static 関数 */

        // 相手の体(手前の端 aGap から奥の端 aGap + aBodyWidth まで)のどこかが攻撃範囲に入っているか。ユニット作成ウィンドウの図も同じ判定を使う
        public static bool IsGapInRange(float aGap, float aBodyWidth, float aStart, float aEnd)
            => aGap <= aEnd + CompareEpsilon && aGap + aBodyWidth >= aStart - CompareEpsilon;

        /* 生成 */

        public PPBattleFieldState(float aLength, float aBaseFrontDistance = 4f, float aKnockbackDistance = 3f, float aKnockbackSpeed = 12f)
        {
            Length = Mathf.Max(0f, aLength);
            BaseFrontDistance = Mathf.Clamp(aBaseFrontDistance, 0f, Length * 0.5f);
            KnockbackDistance = Mathf.Max(0f, aKnockbackDistance);
            KnockbackSpeed = Mathf.Max(0.01f, aKnockbackSpeed);
        }

        /* 操作 */

        // 道の上にユニットを加える。位置は道の範囲へ収める
        public PPFieldUnit Add(BattleUnit aUnit, BattleSide aSide, float aPosition, float aMoveSpeed)
        {
            var fieldUnit = new PPFieldUnit(aUnit, aSide, Mathf.Clamp(aPosition, 0f, Length), aMoveSpeed);
            mUnits.Add(fieldUnit);
            mByUnit[aUnit] = fieldUnit;
            return fieldUnit;
        }

        // 拠点を置く。味方拠点は道の左端、敵拠点は右端。拠点は押し戻されず、道のユニットの一覧にも入らない
        public PPFieldBase SetBase(BattleUnit aUnit, BattleSide aSide)
        {
            var fieldBase = new PPFieldBase(aUnit, aSide, aSide == BattleSide.Ally ? 0f : Length);
            if (aSide == BattleSide.Ally) mAllyBase = fieldBase;
            else mEnemyBase = fieldBase;
            return fieldBase;
        }

        // aDeltaTime 秒分進める。攻撃範囲に敵か拠点があれば止まり、クールタイム → キャスト → aAttack(攻撃するユニット, 当てる相手)を繰り返す
        // 無ければ相手の拠点へ進むが、手前に敵がいる間は止まって待ち、敵をすり抜けない
        public virtual void Advance(float aDeltaTime, Action<PPFieldUnit, List<BattleUnit>> aAttack)
        {
            // 攻撃で撃破や押し戻しが起きても並びは変わらないため、数え回しで回す
            for (int i = 0; i < mUnits.Count; i++)
            {
                var fieldUnit = mUnits[i];
                // クールタイムは何をしていても減る。余った時間はキャストに回す
                float cooldownStep = Mathf.Min(fieldUnit.CooldownRemaining, aDeltaTime);
                fieldUnit.CooldownRemaining -= cooldownStep;
                if (fieldUnit.KnockbackRemaining > 0f)
                {
                    float step = Mathf.Min(fieldUnit.KnockbackRemaining, KnockbackSpeed * aDeltaTime);
                    fieldUnit.KnockbackRemaining -= step;
                    fieldUnit.Position = Mathf.Clamp(fieldUnit.Position - fieldUnit.Direction * step, 0f, Length);
                    continue;
                }
                if (!fieldUnit.Unit.IsAlive) continue;

                var nearest = FindNearestEnemyInRange(fieldUnit);
                var targetBase = FindOpposingBaseInRange(fieldUnit);
                if (nearest == null && targetBase == null)
                {
                    fieldUnit.IsCasting = false;
                    fieldUnit.Position += fieldUnit.Direction * Mathf.Min(GetAdvanceLimit(fieldUnit), fieldUnit.MoveSpeed * aDeltaTime);
                    continue;
                }

                if (fieldUnit.CooldownRemaining > CompareEpsilon) continue;
                if (!fieldUnit.IsCasting)
                {
                    fieldUnit.IsCasting = true;
                    fieldUnit.CastRemaining = fieldUnit.Definition != null ? fieldUnit.Definition.AttackCastTime : 0f;
                }
                fieldUnit.CastRemaining -= aDeltaTime - cooldownStep;
                if (fieldUnit.CastRemaining > CompareEpsilon) continue;

                CollectTargets(fieldUnit, nearest, targetBase);
                float interval = fieldUnit.Definition != null ? fieldUnit.Definition.AttackInterval : 1f;
                // キャストの終わりを過ぎた分はクールタイムから引く
                fieldUnit.IsCasting = false;
                fieldUnit.CooldownRemaining = Mathf.Max(0f, interval + Mathf.Min(0f, fieldUnit.CastRemaining));
                aAttack?.Invoke(fieldUnit, mTargetBuffer);
            }

            RemoveFinished();
        }

        // ダメージを受けたユニットが HP の区切りを切っていれば押し戻す。区切りをまとめて切っても押し戻しは 1 回
        public void NotifyDamaged(BattleUnit aUnit)
        {
            if (!mByUnit.TryGetValue(aUnit, out var fieldUnit) || !aUnit.IsAlive) return;

            int count = fieldUnit.Definition != null ? fieldUnit.Definition.KnockbackCount : 1;
            float hpRate = aUnit.Parameters.Hp.Ratio;
            bool passed = false;
            // 区切りは HP の (回数 - k) / 回数。最後の 1 回は撃破時に回す
            while (fieldUnit.PassedHpThresholds < count - 1
                && hpRate <= (float)(count - 1 - fieldUnit.PassedHpThresholds) / count)
            {
                fieldUnit.PassedHpThresholds++;
                passed = true;
            }
            if (passed) Knockback(aUnit);
        }

        // 撃破されたユニットを押し戻す。押し戻しが終わったら道から外す
        public void NotifyDefeated(BattleUnit aUnit) => Knockback(aUnit);

        // ユニットを後ろへ押し戻す。押し戻されている間は動かず攻撃もしない。キャストは取り消す
        public void Knockback(BattleUnit aUnit)
        {
            if (!mByUnit.TryGetValue(aUnit, out var fieldUnit)) return;
            fieldUnit.KnockbackRemaining = KnockbackDistance;
            fieldUnit.IsCasting = false;
        }

        /* 問い合わせ */

        public PPFieldUnit Find(BattleUnit aUnit) => aUnit != null ? mByUnit.GetValueOrDefault(aUnit) : null;

        // その陣営の拠点。置いていなければ null
        public PPFieldBase GetBase(BattleSide aSide) => aSide == BattleSide.Ally ? mAllyBase : mEnemyBase;

        // 拠点のユニットから拠点を探す。拠点でなければ null を返す
        public PPFieldBase FindBase(BattleUnit aUnit)
        {
            if (aUnit == null) return null;
            if (mAllyBase != null && mAllyBase.Unit == aUnit) return mAllyBase;
            if (mEnemyBase != null && mEnemyBase.Unit == aUnit) return mEnemyBase;
            return null;
        }

        // その陣営のユニットが進んで止まる位置。相手の拠点の手前
        public float GetStopLine(BattleSide aSide) => aSide == BattleSide.Ally ? Length - BaseFrontDistance : BaseFrontDistance;

        // 体が攻撃範囲に入っている最も近い生きた敵を返す。すき間が同じなら立ち位置が近い方。いなければ null
        private PPFieldUnit FindNearestEnemyInRange(PPFieldUnit aSelf)
        {
            PPFieldUnit nearest = null;
            float nearestGap = float.MaxValue;
            float nearestOffset = float.MaxValue;
            foreach (var other in mUnits)
            {
                if (!TryGetGapInRange(aSelf, other, out float gap)) continue;
                float offset = GetOffset(aSelf, other);
                if (gap > nearestGap || (gap == nearestGap && offset >= nearestOffset)) continue;
                nearest = other;
                nearestGap = gap;
                nearestOffset = offset;
            }
            return nearest;
        }

        // 相手の生きた拠点。無いか壊れていれば null
        private PPFieldBase FindOpposingBase(PPFieldUnit aSelf)
        {
            var opposing = GetBase(aSelf.Side == BattleSide.Ally ? BattleSide.Enemy : BattleSide.Ally);
            return opposing != null && opposing.IsAlive ? opposing : null;
        }

        // 体の端から、相手の拠点の手前の線(自分が止まる線)までの距離。線を越えていれば負
        private float GetBaseGap(PPFieldUnit aSelf) => (GetStopLine(aSelf.Side) - aSelf.Position) * aSelf.Direction - aSelf.BodyRadius;

        // 相手の拠点が攻撃範囲の終わりまでに入っていれば、その拠点を返す。近づきすぎて攻撃できなくならないよう、始まりは見ない
        private PPFieldBase FindOpposingBaseInRange(PPFieldUnit aSelf)
            => GetBaseGap(aSelf) <= aSelf.AttackRangeEnd + CompareEpsilon ? FindOpposingBase(aSelf) : null;

        // 今進んでよい距離。相手の拠点か前方の生きた敵が攻撃範囲の終わりに入る位置(拠点が無ければ止まる線)まで進め、1 回で範囲を飛び越えない
        // 敵の体がまるごと攻撃範囲の始まりより手前にいる間は 0。止まる線の先(拠点の中)で生まれたユニットは、線まで進んでから止まる
        private float GetAdvanceLimit(PPFieldUnit aSelf)
        {
            float limit = (GetStopLine(aSelf.Side) - aSelf.Position) * aSelf.Direction;
            if (FindOpposingBase(aSelf) != null) limit = Mathf.Min(limit, GetBaseGap(aSelf) - aSelf.AttackRangeEnd);
            foreach (var other in mUnits)
            {
                if (!IsLivingEnemy(aSelf, other) || !TryGetGap(aSelf, other, out float gap)) continue;
                // 相手の体がまるごと範囲の始まりより内側にいれば、懐に入られている
                if (gap + other.BodyRadius * 2f < aSelf.AttackRangeStart - CompareEpsilon) return 0f;
                // ここに来る敵はすき間が攻撃範囲の終わりより遠いため、負にならず、敵の体の端も越えない
                limit = Mathf.Min(limit, gap - aSelf.AttackRangeEnd);
            }
            return Mathf.Max(0f, limit);
        }

        // 当てる相手を集める。単体なら最も近い敵だけ(いなければ拠点)、範囲なら攻撃範囲の敵すべてと拠点
        // 拠点が壊れるとバトルが決着するため、拠点は最後に当てる
        private void CollectTargets(PPFieldUnit aSelf, PPFieldUnit aNearest, PPFieldBase aBase)
        {
            mTargetBuffer.Clear();
            if (!aSelf.IsAreaAttack)
            {
                mTargetBuffer.Add(aNearest != null ? aNearest.Unit : aBase.Unit);
                return;
            }

            foreach (var other in mUnits)
            {
                if (TryGetGapInRange(aSelf, other, out _)) mTargetBuffer.Add(other.Unit);
            }
            if (aBase != null) mTargetBuffer.Add(aBase.Unit);
        }

        /* ヘルパー */

        private void RemoveFinished()
        {
            for (int i = mUnits.Count - 1; i >= 0; i--)
            {
                if (!sIsFinished(mUnits[i])) continue;
                mByUnit.Remove(mUnits[i].Unit);
                mUnits.RemoveAt(i);
            }
        }

        // 生きた敵の体が攻撃範囲に少しでも入っていれば、そのすき間(手前の端まで)と true を返す
        private static bool TryGetGapInRange(PPFieldUnit aSelf, PPFieldUnit aOther, out float aGap)
        {
            aGap = 0f;
            return IsLivingEnemy(aSelf, aOther) && TryGetGap(aSelf, aOther, out aGap)
                && IsGapInRange(aGap, aOther.BodyRadius * 2f, aSelf.AttackRangeStart, aSelf.AttackRangeEnd);
        }

        private static bool IsLivingEnemy(PPFieldUnit aSelf, PPFieldUnit aOther) => aOther.Side != aSelf.Side && aOther.Unit.IsAlive;

        // 進む向きに測った、相手の立ち位置までの距離。相手が後ろにいれば負
        private static float GetOffset(PPFieldUnit aSelf, PPFieldUnit aOther) => (aOther.Position - aSelf.Position) * aSelf.Direction;

        // 進む向きの前方にいる相手との、お互いの体の端のすき間。体が重なっていれば 0。相手が後ろにいれば false
        private static bool TryGetGap(PPFieldUnit aSelf, PPFieldUnit aOther, out float aGap)
        {
            float offset = GetOffset(aSelf, aOther);
            aGap = Mathf.Max(0f, offset - aSelf.BodyRadius - aOther.BodyRadius);
            return offset >= -CompareEpsilon;
        }
    }
}
