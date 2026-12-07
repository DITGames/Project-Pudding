/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveNodeView.cs
 * @author hqrse
 * @date 2026/12/07
 * @brief ウェーブのノード図の 1 ノードの見た目(種類ごとの色・入口と出口・中身の要約・ユニットの色の点・一度きりの印・誤りの枠・Play 中の状態・使わない流れの薄さ)
 * =====================================*/

using System.Collections.Generic;
using System.Text;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace PPCore
{
    // ノード図の 1 ノード。見出し・入口と出口・要約だけを出し、中身の編集はウィンドウの右の欄で行う
    public class PPWaveNodeView : Node
    {
        /* 定数 */

        private const float MinWidth = 180f;
        private const float MaxWidth = 260f;
        private const float ProblemBorderWidth = 2f;
        private const float DotSize = 9f;
        // 使わない流れ・使い終えた一度きりのノードの不透明度
        private const float DimmedOpacity = 0.35f;
        private static readonly Color StartColor = new(0.2f, 0.42f, 0.25f);
        private static readonly Color BranchColor = new(0.4f, 0.26f, 0.55f);
        private static readonly Color WaitColor = new(0.55f, 0.4f, 0.12f);
        private static readonly Color SpawnColor = new(0.16f, 0.36f, 0.56f);
        private static readonly Color ProblemColor = new(0.95f, 0.25f, 0.25f);

        /* 状態 */

        private readonly Dictionary<PPWavePort, Port> mOutputPorts = new();
        private readonly Label mSummaryLabel;
        private readonly VisualElement mDots;
        private readonly Label mOnceLabel;
        private readonly Label mRuntimeLabel;

        /* プロパティ */

        public string NodeId { get; }
        public PPWaveNodeKind Kind { get; }
        // 入口のポート。開始なら null
        public Port InputPort { get; }
        // ノード図の上の位置。GetPosition() は配置の計算が済むまで古い値を返すため、置いた位置そのものを読む
        public Vector2 Position => new(style.left.value.value, style.top.value.value);

        /* 生成 */

        public PPWaveNodeView(PPWaveNode aNode)
        {
            NodeId = aNode.Id;
            Kind = aNode.Kind;
            style.minWidth = MinWidth;
            style.maxWidth = MaxWidth;
            titleContainer.style.backgroundColor = GetKindColor(aNode.Kind);

            if (aNode.Kind != PPWaveNodeKind.Start)
            {
                InputPort = CreatePort(Direction.Input, "入口");
                inputContainer.Add(InputPort);
            }
            foreach (var output in PPWaveNode.GetPorts(aNode.Kind))
            {
                var port = CreatePort(Direction.Output, PPWaveNode.GetPortName(output));
                port.userData = output;
                mOutputPorts[output] = port;
                outputContainer.Add(port);
            }

            mOnceLabel = new Label("1回") { tooltip = "一度きり: 2 回目にたどり着いても出さず、出口も進みません", style = { unityFontStyleAndWeight = FontStyle.Bold, color = new Color(1f, 0.85f, 0.5f), marginRight = 4, display = DisplayStyle.None } };
            titleContainer.Insert(1, mOnceLabel);
            mDots = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, paddingLeft = 6, paddingTop = 4 } };
            extensionContainer.Add(mDots);
            mSummaryLabel = new Label { style = { whiteSpace = WhiteSpace.Normal, paddingLeft = 6, paddingRight = 6, paddingTop = 3, paddingBottom = 4, fontSize = 11 } };
            extensionContainer.Add(mSummaryLabel);
            mRuntimeLabel = new Label { style = { unityFontStyleAndWeight = FontStyle.Bold, paddingLeft = 6, paddingRight = 6, paddingBottom = 4, fontSize = 12, display = DisplayStyle.None } };
            extensionContainer.Add(mRuntimeLabel);

            SetPosition(new Rect(aNode.Position, Vector2.zero));
            expanded = true;
            RefreshExpandedState();
            RefreshPorts();
        }

        /* 問い合わせ */

        // その出口のポート。このノードに無い出口なら null
        public Port GetOutputPort(PPWavePort aPort) => mOutputPorts.TryGetValue(aPort, out var port) ? port : null;

        public static Color GetKindColor(PPWaveNodeKind aKind) => aKind switch
        {
            PPWaveNodeKind.Start => StartColor,
            PPWaveNodeKind.Branch => BranchColor,
            PPWaveNodeKind.Wait => WaitColor,
            _ => SpawnColor,
        };

        /* 表示 */

        // 見出し・要約・ユニットの色の点・一度きりの印を、今のノードの値に合わせる
        public void Refresh(PPWaveNode aNode, PPWaveGraph aGraph)
        {
            title = aGraph.GetNodeName(aNode.Id);
            mOnceLabel.style.display = aNode is PPWaveSpawnNode { IsOnce: true } ? DisplayStyle.Flex : DisplayStyle.None;
            mDots.Clear();
            if (aNode is PPWaveSpawnNode spawn)
            {
                foreach (var row in spawn.Spawns)
                {
                    var color = row?.Unit != null && ColorUtility.TryParseHtmlString(PPUnitDisplay.AttributeColorCode(row.Unit.TypeAttribute), out var c) ? c : Color.gray;
                    mDots.Add(new VisualElement { tooltip = row?.Unit != null ? row.Unit.DisplayName : "(ユニット未設定)", style = { width = DotSize, height = DotSize, marginRight = 3, marginBottom = 2, backgroundColor = color } });
                }
            }
            mDots.style.display = mDots.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            string summary = BuildSummary(aNode, aGraph);
            mSummaryLabel.text = summary;
            mSummaryLabel.style.display = string.IsNullOrEmpty(summary) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        // 誤りの文章を受け取り、あれば赤い枠と、ポインタを乗せたときの説明にする。空なら印を外す
        public void SetProblems(IReadOnlyList<string> aMessages)
        {
            bool hasProblem = aMessages != null && aMessages.Count > 0;
            float width = hasProblem ? ProblemBorderWidth : 0f;
            var color = hasProblem ? ProblemColor : Color.clear;
            mainContainer.style.borderLeftWidth = width;
            mainContainer.style.borderRightWidth = width;
            mainContainer.style.borderTopWidth = width;
            mainContainer.style.borderBottomWidth = width;
            mainContainer.style.borderLeftColor = color;
            mainContainer.style.borderRightColor = color;
            mainContainer.style.borderTopColor = color;
            mainContainer.style.borderBottomColor = color;
            tooltip = hasProblem ? string.Join("\n", aMessages) : string.Empty;
        }

        // Play 中の状態の短い言葉と色、ノードの塗り。言葉が空なら状態を外す
        public void SetRuntime(string aText, Color aTextColor, Color? aFillColor)
        {
            bool hasText = !string.IsNullOrEmpty(aText);
            mRuntimeLabel.text = aText ?? string.Empty;
            mRuntimeLabel.style.color = aTextColor;
            mRuntimeLabel.style.display = hasText ? DisplayStyle.Flex : DisplayStyle.None;
            extensionContainer.style.backgroundColor = aFillColor.HasValue ? new StyleColor(aFillColor.Value) : new StyleColor(StyleKeyword.Null);
        }

        // 使わない流れ・使い終えた一度きりのノードを薄くする
        public void SetDimmed(bool aIsDimmed) => style.opacity = aIsDimmed ? DimmedOpacity : 1f;

        /* 説明文 */

        // ノードの上に出す要約。スポーンは「敵 5 体・約 12 秒」、待機と分岐は条件の短い文
        public static string BuildSummary(PPWaveNode aNode, PPWaveGraph aGraph)
        {
            switch (aNode)
            {
                case PPWaveSpawnNode spawn:
                    if (spawn.Spawns.Count == 0) return "出す敵がありません";
                    var sb = new StringBuilder();
                    sb.Append(spawn.IsInfinite ? $"敵 {spawn.FiniteEnemyCount} 体 + 無限" : $"敵 {spawn.FiniteEnemyCount} 体・約 {Mathf.RoundToInt(spawn.SpawnDuration)} 秒");
                    return sb.ToString();
                case PPWaveWaitNode wait:
                    return wait.Conditions.Count == 0 ? "条件なし(すぐ進む)" : PPWaveConditionGroups.DescribeAll(wait.Conditions, aGraph, true);
                case PPWaveBranchNode branch:
                    return branch.Conditions.Count == 0 ? "条件なし(いつも はい)" : PPWaveConditionGroups.DescribeAll(branch.Conditions, aGraph, true);
                default:
                    return "バトル開始";
            }
        }

        /* ヘルパー */

        private static Port CreatePort(Direction aDirection, string aName)
        {
            var port = Port.Create<Edge>(Orientation.Horizontal, aDirection, Port.Capacity.Multi, typeof(bool));
            port.portName = aName;
            return port;
        }
    }
}
