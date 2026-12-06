/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveRuntimeGUI.cs
 * @author hqrse
 * @date 2026/11/29
 * @brief バトルエディタの Play 中の表示(戦っているバトルへのつなぎ・バトルの帯・段階の状態・条件の今の値・履歴)
 * =====================================*/

using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // Play 中の段階の状態。表示の色と言葉を決める(待機中と実行中が重なるときは実行中)
    public enum PPWaveStageRunState
    {
        // まだ待機を始めていない
        NotArmed,
        Waiting,
        Running,
        // 始まった回があり、今は待機も実行もしていない
        Done,
    }

    // Play 中に、シーンの PPBattleRunner とそのウェーブの進行を探してつなぐ。シーンが替わったら探し直す
    public class PPWaveRuntimeLink
    {
        /* 状態 */

        private PPBattleRunner mBattleRunner;
        private PPWaveLegacyRunner mRunner;

        /* プロパティ */

        // つないでいる PPBattleRunner。破棄されていれば null
        public PPBattleRunner BattleRunner => mBattleRunner != null ? mBattleRunner : null;
        // つないでいるウェーブの進行。バトルの準備中・バトル定義が無いバトル・Play していないときは null
        public PPWaveLegacyRunner Runner => EditorApplication.isPlaying && BattleRunner != null ? mRunner : null;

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
            var runner = mBattleRunner != null ? mBattleRunner.LegacyWaveRunner : null;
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
    // Play 中の中央の欄は編集できない(灰色)ため、ここで描く文字は ForceEnabled で灰色にしない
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

        public const float HistoryWidth = 320f;
        private const float HistoryRowHeight = 18f;
        private const float StripeWidth = 4f;

        /* 状態 */

        private static readonly StringBuilder sBuilder = new();
        private static GUIStyle sBar;
        private static GUIStyle sStatusBox;
        private static GUIStyle sHistoryRow;
        private static GUIStyle sBadge;
        private static GUIStyle sProgress;

        /* プロパティ */

        private static GUIStyle Bar => sBar ??= new GUIStyle(EditorStyles.label) { fontSize = 11, wordWrap = false, clipping = TextClipping.Clip, richText = true };
        private static GUIStyle StatusBox => sStatusBox ??= new GUIStyle(EditorStyles.helpBox) { fontSize = 12, wordWrap = true, richText = true, padding = new RectOffset(8, 8, 5, 5) };
        private static GUIStyle HistoryRow => sHistoryRow ??= new GUIStyle(EditorStyles.label) { fontSize = 11, clipping = TextClipping.Clip, richText = true, padding = new RectOffset(4, 4, 1, 1) };
        private static GUIStyle Badge => sBadge ??= new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleRight, clipping = TextClipping.Clip };
        private static GUIStyle Progress => sProgress ??= new GUIStyle(EditorStyles.miniLabel) { fontSize = 11, wordWrap = true, padding = new RectOffset(28, 0, 0, 0) };

        /* 問い合わせ */

        public static PPWaveStageRunState GetRunState(PPWaveLegacyRunner aRunner, string aStageId)
        {
            var status = aRunner.GetStatus(aStageId);
            if (status.RunningCount > 0) return PPWaveStageRunState.Running;
            if (status.IsWaiting) return PPWaveStageRunState.Waiting;
            return status.StartCount > 0 ? PPWaveStageRunState.Done : PPWaveStageRunState.NotArmed;
        }

        public static Color GetStateColor(PPWaveStageRunState aState) => aState switch
        {
            PPWaveStageRunState.Waiting => PPWaveEditorStyles.WaitingColor,
            PPWaveStageRunState.Running => PPWaveEditorStyles.RunningColor,
            PPWaveStageRunState.Done => PPWaveEditorStyles.DoneColor,
            _ => PPWaveEditorStyles.NotArmedColor,
        };

        // 段階の状態の短い言葉(「待機中 22.2s」「実行中 1/4」「完了済み ×1」)。まだ待機していなければ空
        public static string GetShortStatus(PPWaveLegacyRunner aRunner, PPWaveStage aStage)
        {
            var status = aRunner.GetStatus(aStage.Id);
            bool isRunning = status.RunningCount > 0;
            if (isRunning && status.IsWaiting) return "実行中 + 待機中";
            if (isRunning) return $"実行中 {aRunner.GetLatestRun(aStage.Id).SpawnedCount}/{GetPlannedText(aStage)}";
            if (status.IsWaiting) return $"待機中 {aRunner.Now - status.ArmedTime:F1}s";
            return status.StartCount > 0 ? $"完了済み ×{status.StartCount}" : string.Empty;
        }

        /* 描画 */

        // 段階の一覧の行に、左端の状態の色の帯と、右上の短い言葉を描く
        public static void DrawStageRowOverlay(Rect aRow, PPWaveLegacyRunner aRunner, PPWaveStage aStage)
        {
            var state = GetRunState(aRunner, aStage.Id);
            if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(new Rect(aRow.x - 2f, aRow.y, StripeWidth, aRow.height - 1f), GetStateColor(state));
            string text = GetShortStatus(aRunner, aStage);
            if (text.Length == 0) return;
            Badge.normal.textColor = GetStateColor(state);
            GUI.Label(new Rect(aRow.xMax - 126f, aRow.y + 3f, 106f, 18f), text, Badge);
        }

        // 段階の一覧の下の、色の帯の見方
        public static void DrawLegend()
        {
            GUILayout.Label("左の色の帯:", EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawLegendItem("まだ", PPWaveStageRunState.NotArmed);
                DrawLegendItem("待機中", PPWaveStageRunState.Waiting);
                DrawLegendItem("実行中", PPWaveStageRunState.Running);
                DrawLegendItem("完了済み", PPWaveStageRunState.Done);
                GUILayout.FlexibleSpace();
            }
        }

        private static void DrawLegendItem(string aText, PPWaveStageRunState aState)
        {
            var rect = GUILayoutUtility.GetRect(10f, 14f, GUILayout.Width(10f));
            if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(new Rect(rect.x, rect.y + 3f, 9f, 9f), GetStateColor(aState));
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
                GUILayout.Label(BuildBarFirstLine(battleRunner, runner), Bar);
                GUILayout.Label(BuildBarSecondLine(battleRunner, runner), Bar);
            }
        }

        // 中央の欄の「実行の様子」の枠。状態・待機を始めた時刻と行き先にした段階・始まった回数・最新の回の進み具合
        public static void DrawStageStatus(PPWaveLegacyRunner aRunner, PPWaveDefinition aWave, PPWaveStage aStage)
        {
            using (new ForceEnabled(true))
            {
                var status = aRunner.GetStatus(aStage.Id);
                var state = GetRunState(aRunner, aStage.Id);
                var sb = sBuilder.Clear();
                sb.Append($"<color=#{ColorUtility.ToHtmlStringRGB(GetStateColor(state))}><b>");
                if (state == PPWaveStageRunState.NotArmed) sb.Append("まだ待機していない</b></color>(行き先にされるか、バトル開始から待つ段階なら待機を始めます)");
                else
                {
                    if (status.RunningCount > 0) sb.Append(status.IsWaiting ? "実行中 + 待機中" : "実行中");
                    else if (status.IsWaiting) sb.Append("待機中");
                    else sb.Append("完了済み");
                    sb.Append("</b></color>");
                    if (status.IsWaiting) sb.Append($"({status.ArmedTime:F1} 秒から。{DescribeArmSource(aRunner, aWave, aStage.Id)})");
                    sb.Append($"・始まった {status.StartCount} 回");
                    if (status.StartCount > 0) sb.Append($"・最後のきっかけ: {DescribeGroup(aWave, aStage, status.LastGroupIndex)}");
                }
                var run = aRunner.GetLatestRun(aStage.Id);
                if (run.Number > 0)
                {
                    sb.Append($"\n最新の回({run.Number} 回目, {run.StartTime:F1} 秒に始まり): 出した {run.SpawnedCount} / {GetPlannedText(aStage)}・生存 {run.AliveCount}・全滅 {(run.IsWiped ? "済み" : "まだ")}");
                }
                GUILayout.Label(sb.ToString(), StatusBox);
            }
        }

        // 出す敵の表の「今の回」の欄。出した数 / 予定数と、次に出るまでの秒
        public static void DrawSpawnRowProgress(Rect aRect, PPWaveLegacyRunner aRunner, PPWaveStage aStage, int aRow)
        {
            using (new ForceEnabled(true))
            {
                var row = aRunner.GetLatestRunRow(aStage.Id, aRow);
                string text;
                if (!row.IsValid) text = "—";
                else
                {
                    string planned = row.IsInfinite ? "∞" : row.PlannedCount.ToString();
                    text = row.IsFinished ? $"{row.SpawnedCount} / {planned} 済" : $"{row.SpawnedCount} / {planned} 次 {row.SecondsToNext:F1}s";
                }
                var style = PPWaveEditorStyles.RuntimeCell;
                style.normal.textColor = row.IsValid && !row.IsFinished ? PPWaveEditorStyles.RunningColor : PPWaveEditorStyles.SummaryColor;
                GUI.Label(aRect, text, style);
            }
        }

        // 条件の組の見出しに足す文。待機中なら成り立ちを、最後に始まった組・1 度だけを使った組なら、その印を出す
        public static void DrawGroupStatus(PPWaveLegacyRunner aRunner, PPWaveStage aStage, int aStart, int aEnd, int aGroup)
        {
            using (new ForceEnabled(true))
            {
                var status = aRunner.GetStatus(aStage.Id);
                if (status.IsWaiting)
                {
                    bool isMet = aRunner.IsGroupSatisfied(aStage.Id, aGroup);
                    var style = PPWaveEditorStyles.RuntimeMark;
                    style.normal.textColor = isMet ? PPWaveEditorStyles.OkColor : PPWaveEditorStyles.ErrorColor;
                    GUILayout.Label(isMet ? "✓ 成り立っている" : "✗ 成り立っていない", style, GUILayout.ExpandWidth(false));
                }
                var notes = sBuilder.Clear();
                if (status.StartCount > 0 && status.LastGroupIndex == aGroup) notes.Append("・最後に始まった組");
                for (int i = aStart; i < aEnd; i++)
                {
                    if (!aRunner.GetConditionProgress(aStage.Id, i).IsUsed) continue;
                    notes.Append("・1 度だけ使用済み");
                    break;
                }
                if (notes.Length > 0) GUILayout.Label(notes.ToString(), PPWaveEditorStyles.SubLabel, GUILayout.ExpandWidth(false));
            }
        }

        // 条件の行の 2 行目。今の値と、成り立っているか
        public static void DrawConditionProgress(PPWaveLegacyRunner aRunner, PPWaveDefinition aWave, PPWaveStage aStage, int aIndex)
        {
            using (new ForceEnabled(true))
            {
                var progress = aRunner.GetConditionProgress(aStage.Id, aIndex);
                bool isWaiting = aRunner.GetStatus(aStage.Id).IsWaiting;
                string text = DescribeProgress(aRunner, aWave, aStage, aIndex, progress, isWaiting);
                bool isJudged = progress.IsValid && isWaiting && !progress.IsUsed;
                Progress.normal.textColor = !isJudged ? PPWaveEditorStyles.SubTextColor : progress.IsMet ? PPWaveEditorStyles.OkColor : PPWaveEditorStyles.ErrorColor;
                GUILayout.Label(isJudged ? $"{text} {(progress.IsMet ? "✓" : "✗")}" : text, Progress);
            }
        }

        // 履歴の欄。新しい順に並べ、押された行の段階の識別子を返す。押されなければ null
        public static string DrawHistory(Rect aRect, PPWaveLegacyRunner aRunner, PPWaveDefinition aWave, ref Vector2 aScroll)
        {
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(aRect, PPWaveEditorStyles.FlowBackColor);
                EditorGUI.DrawRect(new Rect(aRect.x, aRect.y, 1f, aRect.height), PPWaveEditorStyles.BorderColor);
                EditorGUI.DrawRect(new Rect(aRect.x, aRect.y, aRect.width, 1f), PPWaveEditorStyles.BorderColor);
            }
            GUI.Label(new Rect(aRect.x + 8f, aRect.y + 4f, aRect.width - 16f, 18f), "履歴(新しい順。押すとその段階を選ぶ)", PPWaveEditorStyles.Section);
            var history = aRunner.History;
            var view = new Rect(aRect.x + 1f, aRect.y + 22f, aRect.width - 2f, aRect.height - 23f);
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
                if (GUI.Button(rowRect, DescribeHistory(aWave, entry), HistoryRow)) clicked = entry.NodeId;
            }
            GUI.EndScrollView();
            return clicked;
        }

        /* 説明文 */

        // 履歴 1 件の文。「63.2  実行開始  4 繰り返し(1 回目) きっかけ …」の形
        public static string DescribeHistory(PPWaveDefinition aWave, PPWaveHistoryEntry aEntry)
        {
            string stage = aWave.GetStageLabel(aEntry.NodeId);
            string head = $"<color=#{ColorUtility.ToHtmlStringRGB(PPWaveEditorStyles.SubTextColor)}>{aEntry.Time,6:F1}</color>  ";
            switch (aEntry.Kind)
            {
                case PPWaveHistoryKind.Armed:
                    string source = aEntry.OtherNodeId == null ? "(バトル開始)" : $"← {aWave.GetStageLabel(aEntry.OtherNodeId)}";
                    return $"{head}{Colored("待機開始", PPWaveEditorStyles.WaitingColor)}  {stage} {source}";
                case PPWaveHistoryKind.Started:
                    var owner = aWave.FindStage(aEntry.NodeId);
                    string cause = owner != null ? DescribeGroup(aWave, owner, aEntry.GroupIndex) : string.Empty;
                    return $"{head}{Colored("実行開始", PPWaveEditorStyles.RunningColor)}  {stage}({aEntry.RunNumber} 回目) {cause}";
                case PPWaveHistoryKind.Finished:
                    return $"{head}{Colored("完了", PPWaveEditorStyles.DoneColor)}  {stage}({aEntry.RunNumber} 回目)";
                case PPWaveHistoryKind.Wiped:
                    return $"{head}{Colored("全滅", PPWaveEditorStyles.DoneColor)}  {stage}({aEntry.RunNumber} 回目)";
                case PPWaveHistoryKind.NextSkipped:
                    return $"{head}{Colored("進まず", PPWaveEditorStyles.ErrorColor)}  {stage} → {aWave.GetStageLabel(aEntry.OtherNodeId)}(進む条件が成り立たない)";
                default:
                    return $"{head}{aEntry.Kind} {stage}";
            }
        }

        // 条件の行の今の値の文(成り立ちの印は付けない)
        public static string DescribeProgress(PPWaveLegacyRunner aRunner, PPWaveDefinition aWave, PPWaveStage aStage, int aIndex, PPWaveConditionProgress aProgress, bool aIsWaiting)
        {
            if (!aProgress.IsValid) return "今: 読めない(Play 中に条件が変わった)";
            if (aProgress.IsUsed) return "今: 使用済み(1 度だけ)";
            if (!aIsWaiting) return "今: 待機していない(待機を始めると数え始める)";
            var row = aStage.StartConditions[aIndex];
            bool no = row.IsNegated;
            switch (row.Kind)
            {
                case PPWaveStartKind.Elapsed:
                    string seconds = PPWaveStartCondition.FormatNumber(row.Seconds);
                    return no ? $"今: {aProgress.Value:F1} 秒({seconds} 秒以内なら成り立つ)" : $"今: {aProgress.Value:F1} / {seconds} 秒";
                case PPWaveStartKind.StageWiped:
                    return $"今: {DescribeWipeTarget(aRunner, aWave, row.StageId, aProgress)}";
                case PPWaveStartKind.BaseDamaged:
                    return $"今: 待機を始めてから {PPWaveStartCondition.GetBaseName(row.Side)}の被弾 {Mathf.RoundToInt(aProgress.Value)} 回";
                case PPWaveStartKind.BaseHp:
                    string percent = PPWaveStartCondition.FormatNumber(row.Percent);
                    return $"今: {PPWaveStartCondition.GetBaseName(row.Side)} {aProgress.Value:F0}%({percent}% {(no ? "より上" : "以下")}で成り立つ)";
                case PPWaveStartKind.Depth:
                    return $"今: 層の深さ {Mathf.RoundToInt(aProgress.Value)}";
                case PPWaveStartKind.Elite:
                    return aProgress.Value > 0.5f ? "今: エリート戦" : "今: 通常戦・ボス";
                case PPWaveStartKind.SpawnedCount:
                    string origin = row.CountOrigin == PPWaveCountOrigin.Armed ? "待機を始めてから" : "バトル開始から";
                    return $"今: {PPWaveStartCondition.GetScopeName(row.UnitScope)} {Mathf.RoundToInt(aProgress.Value)} / {row.UnitCount} 体({origin})";
                default:
                    return "今: —";
            }
        }

        // 全滅の条件の対象の段階の様子
        private static string DescribeWipeTarget(PPWaveLegacyRunner aRunner, PPWaveDefinition aWave, string aTargetId, PPWaveConditionProgress aProgress)
        {
            string name = aWave.GetStageLabel(aTargetId);
            var run = aRunner.GetLatestRun(aTargetId);
            if (run.Number == 0) return $"{name} はまだ始まっていない";
            if (run.IsWiped) return aProgress.IsSeenWipe ? $"{name} の {run.Number} 回目の全滅は使った(次の全滅を待つ)" : $"{name} は全滅({run.Number} 回目)";
            return run.IsFinished ? $"{name} は完了済み(残り {run.AliveCount} 体)" : $"{name} は実行中(残り {run.AliveCount} 体)";
        }

        // 最後に待機を始めたきっかけ(行き先にした段階か、バトル開始)
        private static string DescribeArmSource(PPWaveLegacyRunner aRunner, PPWaveDefinition aWave, string aStageId)
        {
            var history = aRunner.History;
            for (int i = history.Count - 1; i >= 0; i--)
            {
                var entry = history[i];
                if (entry.Kind != PPWaveHistoryKind.Armed || entry.NodeId != aStageId) continue;
                return entry.OtherNodeId == null ? "バトル開始から" : $"「{aWave.GetStageLabel(entry.OtherNodeId)}」が行き先にした";
            }
            return "きっかけは履歴の外";
        }

        // 始まったきっかけの組の文。組が 2 つ以上なら「組 N: 」を付ける
        private static string DescribeGroup(PPWaveDefinition aWave, PPWaveStage aStage, int aGroupIndex)
        {
            if (aGroupIndex < 0) return "条件なし";
            var rows = aStage.StartConditions;
            int start = PPWaveConditionGroups.GetGroupStart(rows, aGroupIndex);
            if (start < 0) return $"組 {aGroupIndex + 1}";
            string text = PPWaveConditionGroups.DescribeGroup(aWave, aStage, start, PPWaveConditionGroups.GetGroupEnd(rows, start), true);
            return PPWaveConditionGroups.CountGroups(rows) > 1 ? $"組 {aGroupIndex + 1}: {text}" : text;
        }

        private static string BuildBarFirstLine(PPBattleRunner aBattleRunner, PPWaveLegacyRunner aRunner)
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

        private static string BuildBarSecondLine(PPBattleRunner aBattleRunner, PPWaveLegacyRunner aRunner)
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
        private static string GetPlannedText(PPWaveStage aStage) => aStage.IsInfinite ? "∞" : aStage.FiniteEnemyCount.ToString();

        private static string Colored(string aText, Color aColor) => $"<color=#{ColorUtility.ToHtmlStringRGB(aColor)}>{aText}</color>";
    }
}
