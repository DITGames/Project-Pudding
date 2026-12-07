/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveRuntimeGUI.cs
 * @author hqrse
 * @date 2026/11/29
 * @brief バトルエディタの Play 中の表示(戦っているバトルへのつなぎ・バトルの帯・ノードの状態の色と短い言葉・条件の今の値・表の今の回・履歴)
 * =====================================*/

using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // Play 中のノードの状態。表示の色と言葉を決める(待機中と実行中が重なるときは実行中)
    public enum PPWaveNodeRunState
    {
        // まだたどり着いていない
        NotReached,
        Waiting,
        Running,
        // たどり着いて進んだ(待機は条件が成り立った、分岐は判定した、スポーンは出し始めた)ことがあり、今は待機も実行もしていない
        Done,
        // 一度きりのスポーンを使い終えた
        Used,
    }

    // Play 中に、シーンの PPBattleRunner とそのウェーブの進行を探してつなぐ。シーンが替わったら探し直す
    public class PPWaveRuntimeLink
    {
        /* 状態 */

        private PPBattleRunner mBattleRunner;
        private PPWaveRunner mRunner;

        /* プロパティ */

        // つないでいる PPBattleRunner。破棄されていれば null
        public PPBattleRunner BattleRunner => mBattleRunner != null ? mBattleRunner : null;
        // つないでいるウェーブの進行。バトルの準備中・バトル定義が無いバトル・Play していないときは null
        public PPWaveRunner Runner => EditorApplication.isPlaying && BattleRunner != null ? mRunner : null;

        /* 操作 */

        // 探し直す。新しいウェーブの進行につないだら true
        public bool Refresh()
        {
            if (!EditorApplication.isPlaying)
            {
                Clear();
                return false;
            }
            if (mBattleRunner == null) mBattleRunner = UnityEngine.Object.FindFirstObjectByType<PPBattleRunner>();
            var runner = mBattleRunner != null ? mBattleRunner.WaveRunner : null;
            if (runner == mRunner) return false;
            mRunner = runner;
            return runner != null;
        }

        public void Clear()
        {
            mBattleRunner = null;
            mRunner = null;
        }

        /* 問い合わせ */

        // aTarget のバトルを戦っていて、その様子を出せるか
        public bool IsShowing(PPBattleDefinition aTarget) => Runner != null && aTarget != null && mBattleRunner.Battle == aTarget && mRunner.Definition == aTarget.Wave;
    }

    // バトルエディタの Play 中の表示を描く。読み取りはランナーの読み取りの口だけを使い、進み方には影響しない
    // Play 中の右の欄は編集できない(灰色)ため、ここで描く文字は ForceEnabled で灰色にしない
    public static class PPWaveRuntimeGUI
    {
        /* 内部型 */

        // GUI.enabled を一時的に切り替える。編集できない欄の中で、読むだけの文字を灰色にしないために使う
        public readonly struct ForceEnabled : IDisposable
        {
            private readonly bool mWasEnabled;

            public ForceEnabled(bool aIsEnabled)
            {
                mWasEnabled = GUI.enabled;
                GUI.enabled = aIsEnabled;
            }

            public void Dispose() => GUI.enabled = mWasEnabled;
        }

        /* 定数 */

        public const float HistoryWidth = 420f;
        private const float HistoryRowHeight = 18f;

        /* 状態 */

        private static readonly StringBuilder sBuilder = new();
        private static GUIStyle sBar;
        private static GUIStyle sStatusBox;
        private static GUIStyle sHistoryRow;
        private static GUIStyle sProgress;

        /* プロパティ */

        private static GUIStyle Bar => sBar ??= new GUIStyle(EditorStyles.label) { fontSize = 11, wordWrap = false, clipping = TextClipping.Clip, richText = true };
        private static GUIStyle StatusBox => sStatusBox ??= new GUIStyle(EditorStyles.helpBox) { fontSize = 12, wordWrap = true, richText = true, padding = new RectOffset(8, 8, 5, 5) };
        private static GUIStyle HistoryRow => sHistoryRow ??= new GUIStyle(EditorStyles.label) { fontSize = 11, clipping = TextClipping.Clip, richText = true, padding = new RectOffset(4, 4, 1, 1) };
        private static GUIStyle Progress => sProgress ??= new GUIStyle(EditorStyles.miniLabel) { fontSize = 11, wordWrap = true, padding = new RectOffset(28, 0, 0, 0) };

        /* 問い合わせ */

        public static PPWaveNodeRunState GetRunState(PPWaveRunner aRunner, string aNodeId)
        {
            var status = aRunner.GetStatus(aNodeId);
            if (!status.IsValid || status.ReachCount == 0) return PPWaveNodeRunState.NotReached;
            if (status.IsOnceUsed && status.RunningCount == 0) return PPWaveNodeRunState.Used;
            if (status.RunningCount > 0 || (status.Kind == PPWaveNodeKind.Spawn && status.IsWaiting)) return PPWaveNodeRunState.Running;
            if (status.IsWaiting) return PPWaveNodeRunState.Waiting;
            return status.StartCount + status.NoCount > 0 ? PPWaveNodeRunState.Done : PPWaveNodeRunState.NotReached;
        }

        // 状態の文字の色
        public static Color GetStateColor(PPWaveNodeRunState aState) => aState switch
        {
            PPWaveNodeRunState.Waiting => PPWaveEditorStyles.WaitingColor,
            PPWaveNodeRunState.Running => PPWaveEditorStyles.RunningColor,
            PPWaveNodeRunState.Done => PPWaveEditorStyles.DoneColor,
            _ => PPWaveEditorStyles.NotArmedColor,
        };

        // ノード図のノードの塗りの色。まだ・使い終えたは塗らない(使い終えたはノードを薄くする)
        public static Color? GetFillColor(PPWaveNodeRunState aState) => aState switch
        {
            PPWaveNodeRunState.Waiting => PPWaveEditorStyles.WaitingFillColor,
            PPWaveNodeRunState.Running => PPWaveEditorStyles.RunningFillColor,
            PPWaveNodeRunState.Done => PPWaveEditorStyles.DoneFillColor,
            _ => null,
        };

        // ノードの状態の短い言葉(「待機中 12.3s」「実行中 2/5」「完了 ×1」「はい 1・いいえ 0」)。まだなら「まだ」
        public static string GetShortStatus(PPWaveRunner aRunner, PPWaveNode aNode)
        {
            var status = aRunner.GetStatus(aNode.Id);
            var state = GetRunState(aRunner, aNode.Id);
            if (aNode.Kind == PPWaveNodeKind.Start) return "開始済み";
            if (state == PPWaveNodeRunState.NotReached) return "まだ";
            switch (aNode)
            {
                case PPWaveBranchNode:
                    return $"はい {status.StartCount}・いいえ {status.NoCount}";
                case PPWaveWaitNode:
                    return status.IsWaiting ? $"待機中 {aRunner.Now - status.ArmedTime:F1}s" : $"通過 ×{status.StartCount}";
                case PPWaveSpawnNode spawn:
                    if (state == PPWaveNodeRunState.Used) return "一度きり 使用済み";
                    if (status.RunningCount > 0)
                    {
                        string running = $"実行中 {aRunner.GetLatestRun(spawn.Id).SpawnedCount}/{GetPlannedText(spawn)}";
                        return status.RunningCount > 1 ? $"{running}(並んで {status.RunningCount} 回)" : running;
                    }
                    return status.IsWaiting ? "出し始め待ち" : $"完了 ×{status.StartCount}";
                default:
                    return string.Empty;
            }
        }

        /* 描画 */

        // 色の見方
        public static void DrawLegend()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("色:", EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
                DrawLegendItem("まだ", PPWaveNodeRunState.NotReached);
                DrawLegendItem("待機中", PPWaveNodeRunState.Waiting);
                DrawLegendItem("実行中", PPWaveNodeRunState.Running);
                DrawLegendItem("完了済み", PPWaveNodeRunState.Done);
                GUILayout.Label("・薄い = 使わない流れ / 一度きりを使い終えた", EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
                GUILayout.FlexibleSpace();
            }
        }

        private static void DrawLegendItem(string aText, PPWaveNodeRunState aState)
        {
            var rect = GUILayoutUtility.GetRect(10f, 14f, GUILayout.Width(10f));
            if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(new Rect(rect.x, rect.y + 3f, 9f, 9f), GetFillColor(aState) ?? GetStateColor(aState));
            GUILayout.Label(aText, EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
        }

        // Play 中の帯。戦っているバトルの情報を 2 行で出す。対象と違うバトルなら、開くボタンを出す
        public static void DrawBattleBar(PPBattleEditorWindow aWindow, PPWaveRuntimeLink aLink)
        {
            using (var scope = new EditorGUILayout.VerticalScope(PPWaveEditorStyles.RuntimeBar))
            {
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(scope.rect, PPWaveEditorStyles.RuntimeBarColor);
                var battleRunner = aLink.BattleRunner;
                var runner = aLink.Runner;
                if (battleRunner == null)
                {
                    GUILayout.Label("▶ Play 中(表示だけ)。このシーンにはバトルがありません(バトルのシーンに入ると様子を出します)", Bar);
                    return;
                }
                if (runner == null)
                {
                    string reason = battleRunner.BattleManager.Context == null ? "バトルの準備中です(プッシャーの読み込みを待っています)" : "このバトルにはバトル定義が無いため、ウェーブがありません";
                    GUILayout.Label($"▶ Play 中(表示だけ)。{reason}", Bar);
                    return;
                }
                var battle = battleRunner.Battle;
                if (!aLink.IsShowing(aWindow.Target))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label($"▶ Play 中(表示だけ)。戦っているのは「{(battle != null ? battle.name : "なし")}」です。今の対象の様子は出せません", Bar);
                        GUILayout.FlexibleSpace();
                        if (battle != null && GUILayout.Button("戦っているバトル定義を開く", EditorStyles.miniButton, GUILayout.Width(160f))) aWindow.RunAfterCommit(() => aWindow.SetTarget(battle));
                    }
                    return;
                }
                GUILayout.Label(BuildBarFirstLine(battleRunner), Bar);
                GUILayout.Label(BuildBarSecondLine(battleRunner, runner), Bar);
                DrawLegend();
            }
        }

        // 右の欄の「実行の様子」の枠。状態・たどり着いた回数・最後のきっかけ・最新の回の進み具合
        public static void DrawNodeStatus(PPWaveRunner aRunner, PPWaveGraph aGraph, PPWaveNode aNode)
        {
            using (new ForceEnabled(true))
            {
                var status = aRunner.GetStatus(aNode.Id);
                var state = GetRunState(aRunner, aNode.Id);
                var sb = sBuilder.Clear();
                sb.Append($"<color=#{ColorUtility.ToHtmlStringRGB(GetStateColor(state))}><b>{GetShortStatus(aRunner, aNode)}</b></color>");
                if (aNode.Kind != PPWaveNodeKind.Start) sb.Append($"・たどり着いた {status.ReachCount} 回");
                switch (aNode)
                {
                    case PPWaveWaitNode wait:
                        if (status.IsWaiting) sb.Append($"\n{status.ArmedTime:F1} 秒から待っている({DescribeReachSource(aRunner, aGraph, aNode.Id)})");
                        if (status.StartCount > 0) sb.Append($"\n最後のきっかけ: {DescribeGroup(wait.Conditions, aGraph, status.LastGroupIndex)}");
                        break;
                    case PPWaveBranchNode branch:
                        if (status.ReachCount > 0) sb.Append($"\n最後: {(status.LastGroupIndex >= 0 ? $"はい({DescribeGroup(branch.Conditions, aGraph, status.LastGroupIndex)})" : "いいえ")}");
                        break;
                    case PPWaveSpawnNode spawn:
                        sb.Append($"・出し始めた {status.StartCount} 回");
                        var run = aRunner.GetLatestRun(spawn.Id);
                        if (run.Number > 0) sb.Append($"\n最新の回({run.Number} 回目, {run.StartTime:F1} 秒に始まり): 出した {run.SpawnedCount} / {GetPlannedText(spawn)}・生存 {run.AliveCount}・全滅 {(run.IsWiped ? "済み" : "まだ")}");
                        break;
                }
                GUILayout.Label(sb.ToString(), StatusBox);
            }
        }

        // 出す敵の表の「今の回」の欄。出した数 / 予定数と、次に出るまでの秒
        public static void DrawSpawnRowProgress(Rect aRect, PPWaveRunner aRunner, string aSpawnId, int aRow)
        {
            using (new ForceEnabled(true))
            {
                var row = aRunner.GetLatestRunRow(aSpawnId, aRow);
                string text;
                if (!row.IsValid) text = "—";
                else
                {
                    string planned = row.IsInfinite ? "∞" : row.PlannedCount.ToString();
                    text = row.IsFinished ? $"{row.SpawnedCount}/{planned} 済" : $"{row.SpawnedCount}/{planned} 次 {row.SecondsToNext:F1}s";
                }
                var style = PPWaveEditorStyles.RuntimeCell;
                style.normal.textColor = row.IsValid && !row.IsFinished ? PPWaveEditorStyles.RunningColor : PPWaveEditorStyles.SummaryColor;
                GUI.Label(aRect, text, style);
            }
        }

        // 条件の組の見出しに足す文。待機中の待機・分岐なら成り立ちを、最後に進んだ組・1 度だけを使った組なら、その印を出す
        public static void DrawGroupStatus(PPWaveRunner aRunner, PPWaveNode aNode, int aStart, int aEnd, int aGroup)
        {
            using (new ForceEnabled(true))
            {
                var status = aRunner.GetStatus(aNode.Id);
                bool isJudged = aNode.Kind == PPWaveNodeKind.Branch || status.IsWaiting;
                if (isJudged)
                {
                    bool isMet = aRunner.IsGroupSatisfied(aNode.Id, aGroup);
                    var style = PPWaveEditorStyles.RuntimeMark;
                    style.normal.textColor = isMet ? PPWaveEditorStyles.OkColor : PPWaveEditorStyles.ErrorColor;
                    GUILayout.Label(isMet ? "✓ 成り立っている" : "✗ 成り立っていない", style, GUILayout.ExpandWidth(false));
                }
                var notes = sBuilder.Clear();
                if (status.StartCount > 0 && status.LastGroupIndex == aGroup) notes.Append("・最後に進んだ組");
                for (int i = aStart; i < aEnd; i++)
                {
                    if (!aRunner.GetConditionProgress(aNode.Id, i).IsUsed) continue;
                    notes.Append("・1 度だけ使用済み");
                    break;
                }
                if (notes.Length > 0) GUILayout.Label(notes.ToString(), PPWaveEditorStyles.SubLabel, GUILayout.ExpandWidth(false));
            }
        }

        // 条件の行の 2 行目。今の値と、成り立っているか
        public static void DrawConditionProgress(PPWaveRunner aRunner, PPWaveGraph aGraph, PPWaveNode aNode, IReadOnlyList<PPWaveStartCondition> aRows, int aIndex)
        {
            using (new ForceEnabled(true))
            {
                var progress = aRunner.GetConditionProgress(aNode.Id, aIndex);
                bool isJudged = aNode.Kind == PPWaveNodeKind.Branch || aRunner.GetStatus(aNode.Id).IsWaiting;
                string text = DescribeProgress(aRunner, aGraph, aRows, aIndex, progress, isJudged);
                bool isMarked = progress.IsValid && isJudged && !progress.IsUsed;
                Progress.normal.textColor = !isMarked ? PPWaveEditorStyles.SubTextColor : progress.IsMet ? PPWaveEditorStyles.OkColor : PPWaveEditorStyles.ErrorColor;
                GUILayout.Label(isMarked ? $"{text} {(progress.IsMet ? "✓" : "✗")}" : text, Progress);
            }
        }

        // 履歴の欄。新しい順に並べ、押された行のノードの識別子を返す。押されなければ null
        public static string DrawHistory(Rect aRect, PPWaveRunner aRunner, PPWaveGraph aGraph, ref Vector2 aScroll)
        {
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(aRect, PPWaveEditorStyles.FlowBackColor);
                EditorGUI.DrawRect(new Rect(aRect.x, aRect.y, 1f, aRect.height), PPWaveEditorStyles.BorderColor);
            }
            GUI.Label(new Rect(aRect.x + 8f, aRect.y + 2f, aRect.width - 16f, 18f), "履歴(新しい順。押すとそのノードを選ぶ)", PPWaveEditorStyles.Section);
            var history = aRunner.History;
            var view = new Rect(aRect.x + 1f, aRect.y + 20f, aRect.width - 2f, aRect.height - 21f);
            var content = new Rect(0f, 0f, view.width - 16f, history.Count * HistoryRowHeight);
            string clicked = null;
            aScroll = GUI.BeginScrollView(view, aScroll, content);
            // 見えている行だけを描く
            int first = Mathf.Max(0, Mathf.FloorToInt(aScroll.y / HistoryRowHeight));
            int last = Mathf.Min(history.Count - 1, first + Mathf.CeilToInt(view.height / HistoryRowHeight) + 1);
            for (int i = first; i <= last; i++)
            {
                var entry = history[history.Count - 1 - i];
                var rowRect = new Rect(0f, i * HistoryRowHeight, content.width, HistoryRowHeight);
                if (i % 2 == 1 && Event.current.type == EventType.Repaint) EditorGUI.DrawRect(rowRect, PPWaveEditorStyles.HistoryStripeColor);
                if (GUI.Button(rowRect, DescribeHistory(aGraph, entry), HistoryRow)) clicked = entry.NodeId;
            }
            GUI.EndScrollView();
            return clicked;
        }

        /* 説明文 */

        // 履歴 1 件の文。「63.2  出し始め  繰り返し(1 回目) ← 待機 2」の形
        public static string DescribeHistory(PPWaveGraph aGraph, PPWaveHistoryEntry aEntry)
        {
            string node = aGraph.GetNodeName(aEntry.NodeId);
            string head = $"<color=#{ColorUtility.ToHtmlStringRGB(PPWaveEditorStyles.SubTextColor)}>{aEntry.Time,6:F1}</color>  ";
            string source = aEntry.OtherNodeId == null ? string.Empty : $" ← {aGraph.GetNodeName(aEntry.OtherNodeId)}";
            switch (aEntry.Kind)
            {
                case PPWaveHistoryKind.Armed:
                    return $"{head}{Colored("待ち始め", PPWaveEditorStyles.WaitingColor)}  {node}{source}";
                case PPWaveHistoryKind.WaitFired:
                    var wait = aGraph.FindNode(aEntry.NodeId) as PPWaveWaitNode;
                    return $"{head}{Colored("待ち終え", PPWaveEditorStyles.WaitingColor)}  {node} {(wait != null ? DescribeGroup(wait.Conditions, aGraph, aEntry.GroupIndex) : string.Empty)}";
                case PPWaveHistoryKind.BranchYes:
                    return $"{head}{Colored("はい", PPWaveEditorStyles.OkColor)}  {node}{source}";
                case PPWaveHistoryKind.BranchNo:
                    return $"{head}{Colored("いいえ", PPWaveEditorStyles.ErrorColor)}  {node}{source}";
                case PPWaveHistoryKind.Started:
                    return $"{head}{Colored("出し始め", PPWaveEditorStyles.RunningColor)}  {node}({aEntry.RunNumber} 回目){source}";
                case PPWaveHistoryKind.Finished:
                    return $"{head}{Colored("出し終え", PPWaveEditorStyles.DoneColor)}  {node}({aEntry.RunNumber} 回目)";
                case PPWaveHistoryKind.Wiped:
                    return $"{head}{Colored("全滅", PPWaveEditorStyles.DoneColor)}  {node}({aEntry.RunNumber} 回目)";
                case PPWaveHistoryKind.OnceSkipped:
                    return $"{head}{Colored("出さず", PPWaveEditorStyles.ErrorColor)}  {node}(一度きりを使い終えた){source}";
                default:
                    return $"{head}{aEntry.Kind} {node}";
            }
        }

        // 条件の行の今の値の文(成り立ちの印は付けない)
        public static string DescribeProgress(PPWaveRunner aRunner, PPWaveGraph aGraph, IReadOnlyList<PPWaveStartCondition> aRows, int aIndex, PPWaveConditionProgress aProgress, bool aIsJudged)
        {
            if (!aProgress.IsValid || aIndex < 0 || aIndex >= aRows.Count) return "今: 読めない(Play 中に条件が変わった)";
            if (aProgress.IsUsed) return "今: 使用済み(1 度だけ)";
            if (!aIsJudged) return "今: 待機していない(待ち始めると数え始める)";
            var row = aRows[aIndex];
            bool no = row.IsNegated;
            switch (row.Kind)
            {
                case PPWaveStartKind.Elapsed:
                    string seconds = PPWaveStartCondition.FormatNumber(row.Seconds);
                    return no ? $"今: {aProgress.Value:F1} 秒({seconds} 秒以内なら成り立つ)" : $"今: {aProgress.Value:F1} / {seconds} 秒";
                case PPWaveStartKind.StageWiped:
                    return $"今: {DescribeWipeTarget(aRunner, aGraph, row.StageId, aProgress)}";
                case PPWaveStartKind.BaseDamaged:
                    return $"今: 待ち始めてから {PPWaveStartCondition.GetBaseName(row.Side)}の被弾 {Mathf.RoundToInt(aProgress.Value)} 回";
                case PPWaveStartKind.BaseHp:
                    string percent = PPWaveStartCondition.FormatNumber(row.Percent);
                    return $"今: {PPWaveStartCondition.GetBaseName(row.Side)} {aProgress.Value:F0}%({percent}% {(no ? "より上" : "以下")}で成り立つ)";
                case PPWaveStartKind.Depth:
                    return $"今: 層の深さ {Mathf.RoundToInt(aProgress.Value)}";
                case PPWaveStartKind.Elite:
                    return aProgress.Value > 0.5f ? "今: エリート戦" : "今: 通常戦・ボス";
                case PPWaveStartKind.SpawnedCount:
                    string origin = row.CountOrigin == PPWaveCountOrigin.Armed ? "待ち始めてから" : "バトル開始から";
                    return $"今: {PPWaveStartCondition.GetScopeName(row.UnitScope)} {Mathf.RoundToInt(aProgress.Value)} / {row.UnitCount} 体({origin})";
                default:
                    return "今: —";
            }
        }

        // 全滅の条件の対象のスポーンの様子
        private static string DescribeWipeTarget(PPWaveRunner aRunner, PPWaveGraph aGraph, string aTargetId, PPWaveConditionProgress aProgress)
        {
            string name = aGraph.GetNodeName(aTargetId);
            var run = aRunner.GetLatestRun(aTargetId);
            if (run.Number == 0) return $"{name} はまだ出し始めていない";
            if (run.IsWiped) return aProgress.IsSeenWipe ? $"{name} の {run.Number} 回目の全滅は使った(次の全滅を待つ)" : $"{name} は全滅({run.Number} 回目)";
            return run.IsFinished ? $"{name} は出し終えた(残り {run.AliveCount} 体)" : $"{name} は実行中(残り {run.AliveCount} 体)";
        }

        // 最後にたどり着いたきっかけ(線の元のノード)
        private static string DescribeReachSource(PPWaveRunner aRunner, PPWaveGraph aGraph, string aNodeId)
        {
            var history = aRunner.History;
            for (int i = history.Count - 1; i >= 0; i--)
            {
                var entry = history[i];
                if (entry.Kind != PPWaveHistoryKind.Armed || entry.NodeId != aNodeId) continue;
                return entry.OtherNodeId == null ? "きっかけ不明" : $"「{aGraph.GetNodeName(entry.OtherNodeId)}」から";
            }
            return "きっかけは履歴の外";
        }

        // 進んだきっかけの組の文。組が 2 つ以上なら「組 N: 」を付ける
        private static string DescribeGroup(IReadOnlyList<PPWaveStartCondition> aRows, PPWaveGraph aGraph, int aGroupIndex)
        {
            if (aGroupIndex < 0) return "条件なし";
            int start = PPWaveConditionGroups.GetGroupStart(aRows, aGroupIndex);
            if (start < 0) return $"組 {aGroupIndex + 1}";
            string text = PPWaveConditionGroups.DescribeGroup(aRows, aGraph, start, PPWaveConditionGroups.GetGroupEnd(aRows, start), true);
            return PPWaveConditionGroups.CountGroups(aRows) > 1 ? $"組 {aGroupIndex + 1}: {text}" : text;
        }

        private static string BuildBarFirstLine(PPBattleRunner aBattleRunner)
        {
            var manager = aBattleRunner.BattleManager;
            var clock = manager.Context.Clock;
            string source = aBattleRunner.StartSource switch
            {
                PPBattleStartSource.Map => "マップのマス",
                PPBattleStartSource.DebugBattle => "デバッグバトル",
                _ => "単体の Play",
            };
            string time = Colored($"{clock.Now:F1}", PPWaveEditorStyles.SummaryColor);
            return $"<b>▶ Play 中(表示だけ)</b>  {aBattleRunner.Battle.name}・{source}・時刻 {time} 秒{(clock.IsPaused ? "(止まっている)" : string.Empty)}・決着: {DescribeResult(manager)}";
        }

        private static string BuildBarSecondLine(PPBattleRunner aBattleRunner, PPWaveRunner aRunner)
        {
            var field = aBattleRunner.BattleManager.Context.Field;
            var sb = sBuilder.Clear();
            string target = aBattleRunner.TargetDifficulty >= 0f ? $"目標 {aBattleRunner.TargetDifficulty:0.#}" : "手で決めたレベル";
            sb.Append($"道 {(field != null ? PPWaveStartCondition.FormatNumber(field.Length) : "—")}・層の深さ {aRunner.Depth}・{(aRunner.IsElite ? "エリート戦" : "通常戦・ボス")}・難易度 {aBattleRunner.Difficulty:0.#}({target})");
            if (aRunner.Levels.Count > 0)
            {
                sb.Append("(");
                bool isFirst = true;
                foreach (var pair in aRunner.Levels)
                {
                    if (!isFirst) sb.Append(" / ");
                    isFirst = false;
                    sb.Append($"{(pair.Key != null ? pair.Key.DisplayName : "?")} Lv{pair.Value}");
                }
                sb.Append(")");
            }
            var manager = aBattleRunner.BattleManager;
            sb.Append($"・敵拠点 HP {DescribeBaseHp(manager, BattleSide.Enemy)}");
            // 階層の拠点HP倍率を掛けたときだけ、掛けた倍率を添える
            if (!Mathf.Approximately(aBattleRunner.EnemyBaseScale, 1f)) sb.Append($"(×{aBattleRunner.EnemyBaseScale:0.###})");
            sb.Append($"・味方拠点 HP {DescribeBaseHp(manager, BattleSide.Ally)}");
            return sb.ToString();
        }

        // 拠点の HP の「今 / 最大(割合%)」。拠点が無ければ「—」
        private static string DescribeBaseHp(BattleManager aManager, BattleSide aSide)
        {
            var fieldBase = aManager.Context.Field?.GetBase(aSide);
            if (fieldBase == null) return "—";
            var hp = fieldBase.Unit.Parameters.Hp;
            return $"{hp.Current:F0} / {hp.Max.CurrentValue:F0}({hp.Ratio * 100f:F0}%)";
        }

        // 決着の言い方。拠点の生き死にで勝ち負けを見る
        private static string DescribeResult(BattleManager aManager)
        {
            if (aManager.StateMachine.Current != BattleState.BattleEnd) return "まだ";
            var field = aManager.Context.Field;
            if (field?.GetBase(BattleSide.Enemy) != null && !field.GetBase(BattleSide.Enemy).IsAlive) return "勝ち";
            if (field?.GetBase(BattleSide.Ally) != null && !field.GetBase(BattleSide.Ally).IsAlive) return "負け";
            return "済み";
        }

        /* ヘルパー */

        // 1 回で出す予定の数。無限の行があれば ∞
        private static string GetPlannedText(PPWaveSpawnNode aSpawn) => aSpawn.IsInfinite ? "∞" : aSpawn.FiniteEnemyCount.ToString();

        private static string Colored(string aText, Color aColor) => $"<color=#{ColorUtility.ToHtmlStringRGB(aColor)}>{aText}</color>";
    }
}
