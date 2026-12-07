/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveDefinition.cs
 * @author hqrse
 * @date 2026/11/24
 * @brief ウェーブの定義(ノードと線)と、その目安(敵の数・長さ・無限)・始まる前に決まる条件で出る敵の収集・点検と誤り
 * =====================================*/

using System.Collections.Generic;
using AttributeUtility;
using UnityEngine;

namespace PPCore
{
    // ウェーブの定義の誤り 1 件。画面で印を付けられるよう、どのノードの誤りかを添える
    public class PPWaveProblem
    {
        /* プロパティ */

        public string Message { get; }
        // 誤りのあるノードの識別子。結び付かなければ null
        public string NodeId { get; }

        /* 生成 */

        public PPWaveProblem(string aMessage, string aNodeId = null)
        {
            Message = aMessage;
            NodeId = aNodeId;
        }
    }

    // バトル定義が持つウェーブ。ノード(開始・分岐・待機・スポーン)と線で組む。中身と目安・点検は PPWaveGraph に任せる
    [System.Serializable]
    public class PPWaveDefinition
    {
        /* インスペクタ設定 */

        [Label("ノード", true)]
        [SerializeField] private PPWaveGraph mGraph = new();

        /* プロパティ */

        public PPWaveGraph Graph => mGraph ??= new PPWaveGraph();

        /* 生成 */

        public PPWaveDefinition() { }

        public PPWaveDefinition(PPWaveGraph aGraph) => mGraph = aGraph ?? new PPWaveGraph();

        /* 問い合わせ */

        // すべてのスポーンに出てくるユニットの種類(条件を見ない)。同じユニットは 1 度だけ並べる
        public List<PPUnitDefinition> CollectUnits() => Graph.CollectUnits();

        // aTraits のバトルで、開始からたどり着くスポーンに出てくるユニットの種類
        public List<PPUnitDefinition> CollectUnits(PPWaveBattleTraits aTraits) => Graph.CollectUnits(aTraits);

        // 分岐・待機のどこかに、始まる前に決まる条件(層の深さ・エリート戦)の行があるか
        public bool HasStaticConditions() => Graph.HasStaticConditions();

        // 層の深さの条件の値の最大。深さの条件が無ければ -1
        public int GetMaxConditionDepth() => Graph.GetMaxConditionDepth();

        // すべてのスポーンを 1 回ずつ出したときの敵の数(無限の行は数えない。線でたどれるかは見ない)
        public int CountFiniteEnemies() => Graph.CountFiniteEnemies();

        // 数が 0(無限)の行を持つスポーンがあるか(線でたどれるかは見ない)
        public bool HasInfinite() => Graph.HasInfinite();

        // 長さの目安(秒)。時間の条件だけで進んだとして、開始からたどれる各スポーンを最初に 1 度出し終えるまで
        public float EstimateLength() => Graph.EstimateLength();

        /* 評価・判定 */

        // 定義の誤りを文章にして aProblems に足す。値は直さない
        public void Validate(List<string> aProblems)
        {
            var problems = new List<PPWaveProblem>();
            Validate(problems);
            foreach (var problem in problems) aProblems.Add(problem.Message);
        }

        // 定義の誤りを、どのノードの誤りかを添えて aProblems に足す。値は直さない
        public void Validate(List<PPWaveProblem> aProblems) => Graph.Validate(aProblems);
    }
}
