/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPWaveGraphView.cs
 * @author hqrse
 * @date 2026/12/07
 * @brief バトル定義のウェーブをノード図で表示し、ノードの追加・削除・移動・複製と線の編集をバトル定義へ書き込む。使わない流れを薄くする
 * =====================================*/

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace PPCore
{
    // ウェーブのノード図。編集は SerializedObject 経由で書き、Undo と変更済みの印を通常のアセット編集と同じにする
    // 編集できない間(Play 中)は、ノード図の変更をすべて捨てる。ノードの中身(条件・出す敵の表)はウィンドウの右の欄で編集する
    public class PPWaveGraphView : GraphView
    {
        /* 定数 */

        private const float PositionEpsilon = 0.01f;
        private const float DimmedEdgeOpacity = 0.25f;
        // コピーした内容の頭に付ける印。同じバトル定義の中でだけ貼り付ける
        private const string ClipboardPrefix = "PPWaveNodes:";
        private static readonly Vector2 DuplicateOffset = new(40f, 40f);
        // ノード図から足せるノードの種類(開始は 1 つだけのため足せない)
        private static readonly PPWaveNodeKind[] AddableKinds = { PPWaveNodeKind.Branch, PPWaveNodeKind.Wait, PPWaveNodeKind.Spawn };

        /* 状態 */

        private readonly SerializedObject mSerializedObject;
        private readonly PPBattleDefinition mDefinition;
        private readonly Dictionary<string, PPWaveNodeView> mNodeViews = new();
        private bool mIsEditable = true;
        private bool mIsRebuilding;
        // 最後に知らせた、選んでいるノードの識別子。1 つだけ選んでいなければ null
        private string mNotifiedNodeId;
        // Space のメニューの位置に使う、最後のポインタの位置(パネルの座標)
        private Vector2 mLastMousePosition;
        // 開始からたどり着くノード。null なら全部を濃く出す
        private HashSet<string> mReachable;
        // Play 中に薄くする、一度きりを使い終えたノード
        private readonly HashSet<string> mUsedNodes = new();
        // 1 回の入力の間の書き込みを 1 回の Undo にまとめるための、開いている Undo のグループ。無ければ -1
        private int mUndoGroup = -1;

        /* プロパティ */

        public bool IsEditable => mIsEditable;
        public IReadOnlyDictionary<string, PPWaveNodeView> NodeViews => mNodeViews;

        /* イベント */

        // 1 つだけ選んでいるノードが変わったとき(ノードの識別子。1 つだけ選んでいなければ null)
        public event Action<string> OnNodeSelected;
        // ノード図での編集をバトル定義へ書き込んだとき
        public event Action OnEdited;

        /* 生成 */

        public PPWaveGraphView(SerializedObject aSerializedObject, PPBattleDefinition aDefinition)
        {
            mSerializedObject = aSerializedObject;
            mDefinition = aDefinition;

            SetupZoom(ContentZoomer.DefaultMinScale, ContentZoomer.DefaultMaxScale);
            this.AddManipulator(new ContentDragger());
            this.AddManipulator(new SelectionDragger());
            this.AddManipulator(new RectangleSelector());
            var grid = new GridBackground();
            Insert(0, grid);
            grid.StretchToParentSize();

            graphViewChanged = HandleGraphViewChanged;
            serializeGraphElements = SerializeElements;
            canPasteSerializedData = aData => mIsEditable && aData != null && aData.StartsWith(ClipboardPrefix);
            unserializeAndPaste = (_, aData) => Paste(aData);
            nodeCreationRequest = _ => ShowAddNodeMenu(mLastMousePosition);
            RegisterCallback<MouseMoveEvent>(e => mLastMousePosition = e.mousePosition);
            RegisterCallback<GeometryChangedEvent>(HandleFirstGeometryChanged);

            Rebuild();
        }

        /* 操作 */

        // 編集できるかを切り替える。編集できない間はノードを動かせず、線もつなげない
        public void SetEditable(bool aIsEditable)
        {
            mIsEditable = aIsEditable;
            foreach (var view in mNodeViews.Values) ApplyCapabilities(view);
            foreach (var edge in edges.ToList()) ApplyCapabilities(edge);
        }

        // バトル定義の今の内容からノード図を組み直す。選んでいたノードと表示の位置は保つ
        public void Rebuild()
        {
            var selectedIds = new List<string>();
            foreach (var selectable in selection)
            {
                if (selectable is PPWaveNodeView selectedView) selectedIds.Add(selectedView.NodeId);
            }

            mIsRebuilding = true;
            ClearSelection();
            foreach (var element in graphElements.ToList()) RemoveElement(element);
            mNodeViews.Clear();

            foreach (var node in CollectDisplayedNodes())
            {
                var view = new PPWaveNodeView(node);
                ApplyCapabilities(view);
                mNodeViews[node.Id] = view;
                AddElement(view);
            }
            foreach (var link in mDefinition.Wave.Graph.Links)
            {
                if (!TryGetPorts(link, out var output, out var input)) continue;
                var edge = new Edge { output = output, input = input };
                output.Connect(edge);
                input.Connect(edge);
                ApplyCapabilities(edge);
                AddElement(edge);
            }
            RefreshAllNodes();
            ApplyDimming();

            foreach (string id in selectedIds)
            {
                if (mNodeViews.TryGetValue(id, out var view)) AddToSelection(view);
            }
            mIsRebuilding = false;
            NotifySelection();
        }

        // 各ノードの見出しと要約を、今の値に合わせる
        public void RefreshAllNodes()
        {
            var graph = mDefinition.Wave.Graph;
            foreach (var pair in mNodeViews)
            {
                var node = graph.FindNode(pair.Key);
                if (node != null) pair.Value.Refresh(node, graph);
            }
        }

        // 点検の誤りを、ノードの赤い枠にする
        public void SetProblems(IReadOnlyList<PPWaveProblem> aProblems)
        {
            var messagesByNode = new Dictionary<string, List<string>>();
            foreach (var problem in aProblems)
            {
                if (string.IsNullOrEmpty(problem.NodeId)) continue;
                if (!messagesByNode.TryGetValue(problem.NodeId, out var messages)) messagesByNode[problem.NodeId] = messages = new List<string>();
                messages.Add(problem.Message);
            }
            foreach (var pair in mNodeViews) pair.Value.SetProblems(messagesByNode.GetValueOrDefault(pair.Key));
        }

        // 開始からたどり着くノードを受け取り、それ以外のノードと、その端につながる線を薄くする。null なら全部を濃く出す
        // aUsedNodes(Play 中に一度きりを使い終えたノード)も薄くする。後から足した線にも合わせるため、毎回すべてに当て直す
        public void SetReachable(HashSet<string> aReachable, IEnumerable<string> aUsedNodes = null)
        {
            mReachable = aReachable != null ? new HashSet<string>(aReachable) : null;
            mUsedNodes.Clear();
            if (aUsedNodes != null) mUsedNodes.UnionWith(aUsedNodes);
            ApplyDimming();
        }

        // 識別子のノードを選ぶ。aIsFramed なら画面の中央へ寄せる
        public void SelectNode(string aId, bool aIsFramed)
        {
            if (string.IsNullOrEmpty(aId) || !mNodeViews.TryGetValue(aId, out var view)) return;
            ClearSelection();
            AddToSelection(view);
            if (aIsFramed) FrameSelection();
        }

        // ノードを足し、足したノードの識別子を返す。編集できないか開始なら null
        public string AddNode(PPWaveNodeKind aKind, Vector2 aPosition)
        {
            if (!mIsEditable || aKind == PPWaveNodeKind.Start) return null;
            EndUndoGroup();
            mSerializedObject.Update();
            string id = PPWaveGraphEditing.AddNode(mSerializedObject, aKind, aPosition);
            Commit("ノードを追加");
            Rebuild();
            SelectNode(id, false);
            OnEdited?.Invoke();
            return id;
        }

        // 識別子のノードを、つながった線ごと消す。開始は消さない。編集できなければ false
        public bool RemoveNodes(IEnumerable<string> aIds)
        {
            if (!mIsEditable) return false;
            var views = new List<GraphElement>();
            foreach (string id in aIds)
            {
                if (mNodeViews.TryGetValue(id ?? string.Empty, out var view) && view.Kind != PPWaveNodeKind.Start) views.Add(view);
            }
            if (views.Count == 0) return false;
            EndUndoGroup();
            DeleteElements(views);
            return true;
        }

        // 出口から入口へ線をつなぐ。編集できないか、つなげない組み合わせ・同じ線があれば false
        public bool Connect(string aFromId, PPWavePort aPort, string aToId)
        {
            if (!mIsEditable || !mNodeViews.TryGetValue(aFromId ?? string.Empty, out var from) || !mNodeViews.TryGetValue(aToId ?? string.Empty, out var to)) return false;
            var output = from.GetOutputPort(aPort);
            if (output == null || to.InputPort == null) return false;

            EndUndoGroup();
            var edge = new Edge { output = output, input = to.InputPort };
            var created = HandleGraphViewChanged(new GraphViewChange { edgesToCreate = new List<Edge> { edge } }).edgesToCreate;
            if (created == null || !created.Contains(edge)) return false;
            output.Connect(edge);
            to.InputPort.Connect(edge);
            AddElement(edge);
            return true;
        }

        // 出口から入口への線を外す。編集できないか、その線が無ければ false
        public bool Disconnect(string aFromId, PPWavePort aPort, string aToId)
        {
            if (!mIsEditable) return false;
            string key = GetLinkKey(aFromId, aPort, aToId);
            foreach (var edge in edges.ToList())
            {
                if (!TryGetEdgeKey(edge, out string edgeKey) || edgeKey != key) continue;
                EndUndoGroup();
                DeleteElements(new GraphElement[] { edge });
                return true;
            }
            return false;
        }

        // 線の付け替え。古い線を外して新しい線をつなぐのを、1 回の Undo にまとめる
        public bool Reconnect(string aFromId, PPWavePort aPort, string aOldToId, string aNewToId)
        {
            if (!mIsEditable || !mNodeViews.TryGetValue(aFromId ?? string.Empty, out var from) || !mNodeViews.TryGetValue(aNewToId ?? string.Empty, out var to)) return false;
            Edge oldEdge = null;
            string key = GetLinkKey(aFromId, aPort, aOldToId);
            foreach (var edge in edges.ToList())
            {
                if (TryGetEdgeKey(edge, out string edgeKey) && edgeKey == key) oldEdge = edge;
            }
            var output = from.GetOutputPort(aPort);
            if (oldEdge == null || output == null || to.InputPort == null) return false;
            EndUndoGroup();
            var newEdge = new Edge { output = output, input = to.InputPort };
            var change = HandleGraphViewChanged(new GraphViewChange { elementsToRemove = new List<GraphElement> { oldEdge }, edgesToCreate = new List<Edge> { newEdge } });
            oldEdge.output?.Disconnect(oldEdge);
            oldEdge.input?.Disconnect(oldEdge);
            RemoveElement(oldEdge);
            if (change.edgesToCreate == null || !change.edgesToCreate.Contains(newEdge)) return true;
            output.Connect(newEdge);
            to.InputPort.Connect(newEdge);
            AddElement(newEdge);
            return true;
        }

        // ノードを指定した位置へ動かす。編集できなければ false
        public bool MoveNode(string aId, Vector2 aPosition)
        {
            if (!mIsEditable || !mNodeViews.TryGetValue(aId ?? string.Empty, out var view)) return false;
            EndUndoGroup();
            view.SetPosition(new Rect(aPosition, view.GetPosition().size));
            HandleGraphViewChanged(new GraphViewChange { movedElements = new List<GraphElement> { view } });
            return true;
        }

        // 識別子のノードを複製し、複製したノードの識別子を返す。選んだノードどうしの線も写し、複製したノードを選ぶ
        public List<string> DuplicateNodes(IEnumerable<string> aIds)
        {
            var result = new List<string>();
            if (!mIsEditable) return result;
            EndUndoGroup();
            mSerializedObject.Update();
            var map = PPWaveGraphEditing.DuplicateNodes(mSerializedObject, aIds, DuplicateOffset);
            if (map.Count == 0) return result;
            Commit("ノードを複製");
            Rebuild();
            ClearSelection();
            foreach (string id in map.Values)
            {
                result.Add(id);
                if (mNodeViews.TryGetValue(id, out var view)) AddToSelection(view);
            }
            OnEdited?.Invoke();
            return result;
        }

        /* 問い合わせ */

        // 薄く出しているノードか
        public bool IsDimmed(string aId) => (mReachable != null && !mReachable.Contains(aId)) || mUsedNodes.Contains(aId);

        // ノード図が、バトル定義の今のノード(種類と位置)と線に合っているか
        public bool IsInSync()
        {
            var nodes = CollectDisplayedNodes();
            if (nodes.Count != mNodeViews.Count) return false;
            foreach (var node in nodes)
            {
                if (!mNodeViews.TryGetValue(node.Id, out var view) || view.Kind != node.Kind) return false;
                if (Vector2.Distance(view.Position, node.Position) > PositionEpsilon) return false;
            }

            var expected = new List<string>();
            foreach (var link in mDefinition.Wave.Graph.Links)
            {
                if (TryGetPorts(link, out _, out _)) expected.Add(GetLinkKey(link.FromId, link.Port, link.ToId));
            }
            var actual = new List<string>();
            foreach (var edge in edges.ToList())
            {
                if (TryGetEdgeKey(edge, out string key)) actual.Add(key);
            }
            if (expected.Count != actual.Count) return false;
            expected.Sort(StringComparer.Ordinal);
            actual.Sort(StringComparer.Ordinal);
            for (int i = 0; i < expected.Count; i++)
            {
                if (expected[i] != actual[i]) return false;
            }
            return true;
        }

        // 出口と入口がつなげる相手。向きが逆のポートだけで、編集できない間は無い
        public override List<Port> GetCompatiblePorts(Port aStartPort, NodeAdapter aNodeAdapter)
        {
            var result = new List<Port>();
            if (!mIsEditable) return result;
            ports.ForEach(port =>
            {
                if (port != aStartPort && port.direction != aStartPort.direction) result.Add(port);
            });
            return result;
        }

        /* 表示 */

        // 背景の右クリックに「ノードを追加」と「全体を表示」を出す。編集できない間は「全体を表示」だけ
        public override void BuildContextualMenu(ContextualMenuPopulateEvent aEvent)
        {
            if (aEvent.target == this)
            {
                if (mIsEditable)
                {
                    Vector2 position = contentViewContainer.WorldToLocal(aEvent.mousePosition);
                    foreach (var kind in AddableKinds)
                    {
                        aEvent.menu.AppendAction($"ノードを追加/{PPWaveNode.GetKindName(kind)}", _ => AddNode(kind, position));
                    }
                    aEvent.menu.AppendSeparator();
                }
                aEvent.menu.AppendAction("全体を表示", _ => FrameAll());
            }
            if (mIsEditable) base.BuildContextualMenu(aEvent);
        }

        // ノードを足すメニューを、ポインタの位置に出す(Space キー)
        private void ShowAddNodeMenu(Vector2 aPanelPosition)
        {
            if (!mIsEditable) return;
            Vector2 position = contentViewContainer.WorldToLocal(aPanelPosition);
            var menu = new GenericMenu();
            foreach (var kind in AddableKinds)
            {
                menu.AddItem(new GUIContent($"ノードを追加/{PPWaveNode.GetKindName(kind)}"), false, () => AddNode(kind, position));
            }
            menu.ShowAsContext();
        }

        /* 選択 */

        public override void AddToSelection(ISelectable aSelectable)
        {
            base.AddToSelection(aSelectable);
            NotifySelection();
        }

        public override void RemoveFromSelection(ISelectable aSelectable)
        {
            base.RemoveFromSelection(aSelectable);
            NotifySelection();
        }

        public override void ClearSelection()
        {
            base.ClearSelection();
            NotifySelection();
        }

        // 1 つだけ選んでいるノードが変わっていたら知らせる。組み直している間は、終わってから 1 度だけ知らせる
        private void NotifySelection()
        {
            if (mIsRebuilding) return;
            string id = selection.Count == 1 && selection[0] is PPWaveNodeView view ? view.NodeId : null;
            if (id == mNotifiedNodeId) return;
            mNotifiedNodeId = id;
            if (id != null) OnNodeSelected?.Invoke(id);
        }

        /* イベントハンドラ */

        // ノード図の変更(削除・線の作成・移動)をバトル定義へ書き込み、1 回の Undo にまとめる。編集できない間は変更を捨てる
        private GraphViewChange HandleGraphViewChanged(GraphViewChange aChange)
        {
            if (!mIsEditable)
            {
                bool hasChange = aChange.elementsToRemove?.Count > 0 || aChange.edgesToCreate?.Count > 0 || aChange.movedElements?.Count > 0;
                aChange.elementsToRemove?.Clear();
                aChange.edgesToCreate?.Clear();
                aChange.movedElements?.Clear();
                // 線の端のドラッグなどで見た目だけが変わっていることがあるため、データの通りに描き直す
                if (hasChange) schedule.Execute(() => Rebuild());
                return aChange;
            }

            mSerializedObject.Update();
            string undoName = null;

            if (aChange.elementsToRemove != null && aChange.elementsToRemove.Count > 0)
            {
                // 開始は消さない
                aChange.elementsToRemove.RemoveAll(e => e is PPWaveNodeView { Kind: PPWaveNodeKind.Start });
                var removedIds = new HashSet<string>();
                foreach (var element in aChange.elementsToRemove)
                {
                    if (element is PPWaveNodeView view) removedIds.Add(view.NodeId);
                }
                // 消すノードにつながった線も、ノード図から一緒に外す
                var removing = new HashSet<GraphElement>(aChange.elementsToRemove);
                foreach (string id in removedIds)
                {
                    foreach (var edge in CollectConnectedEdges(mNodeViews[id]))
                    {
                        if (removing.Add(edge)) aChange.elementsToRemove.Add(edge);
                    }
                }
                foreach (var element in aChange.elementsToRemove)
                {
                    if (element is not Edge edge || !TryGetEdgeEnds(edge, out string fromId, out var port, out string toId)) continue;
                    if (removedIds.Contains(fromId) || removedIds.Contains(toId)) continue;
                    PPWaveGraphEditing.RemoveLink(mSerializedObject, fromId, port, toId);
                    undoName ??= "線を外す";
                }
                foreach (string id in removedIds)
                {
                    PPWaveGraphEditing.RemoveNode(mSerializedObject, id);
                    mNodeViews.Remove(id);
                }
                if (removedIds.Count > 0) undoName = "ノードを削除";
            }

            if (aChange.edgesToCreate != null)
            {
                for (int i = aChange.edgesToCreate.Count - 1; i >= 0; i--)
                {
                    var edge = aChange.edgesToCreate[i];
                    // 同じ線が既にあるか、つなげない組み合わせなら作らない
                    if (!TryGetEdgeEnds(edge, out string fromId, out var port, out string toId) || !PPWaveGraphEditing.AddLink(mSerializedObject, fromId, port, toId))
                    {
                        aChange.edgesToCreate.RemoveAt(i);
                        continue;
                    }
                    ApplyCapabilities(edge);
                    undoName = undoName == "線を外す" ? "線を付け替える" : undoName ?? "線をつなぐ";
                }
            }

            if (aChange.movedElements != null)
            {
                foreach (var element in aChange.movedElements)
                {
                    if (element is not PPWaveNodeView view) continue;
                    PPWaveGraphEditing.SetPosition(mSerializedObject, view.NodeId, view.Position);
                    undoName ??= "ノードを移動";
                }
            }

            if (undoName != null)
            {
                Commit(undoName);
                OnEdited?.Invoke();
            }
            return aChange;
        }

        // 最初に大きさが決まったときに、全体が収まるように表示を合わせる
        private void HandleFirstGeometryChanged(GeometryChangedEvent aEvent)
        {
            UnregisterCallback<GeometryChangedEvent>(HandleFirstGeometryChanged);
            schedule.Execute(() => FrameAll());
        }

        /* コピー */

        // 選んだノードの識別子を文字列にする。貼り付けは同じバトル定義の中での複製になる
        private string SerializeElements(IEnumerable<GraphElement> aElements)
        {
            var ids = new List<string>();
            foreach (var element in aElements)
            {
                if (element is PPWaveNodeView view && view.Kind != PPWaveNodeKind.Start) ids.Add(view.NodeId);
            }
            return ClipboardPrefix + string.Join(",", ids);
        }

        private void Paste(string aData)
        {
            if (aData == null || !aData.StartsWith(ClipboardPrefix)) return;
            DuplicateNodes(aData.Substring(ClipboardPrefix.Length).Split(','));
        }

        /* ヘルパー */

        // ノード図に出すノード。識別子が空か前のノードと重なっているものは出さない(点検の一覧で知らせる)
        private List<PPWaveNode> CollectDisplayedNodes()
        {
            var result = new List<PPWaveNode>();
            var ids = new HashSet<string>();
            foreach (var node in mDefinition.Wave.Graph.AllNodes)
            {
                if (!string.IsNullOrEmpty(node.Id) && ids.Add(node.Id)) result.Add(node);
            }
            return result;
        }

        // たどり着かないノードと、たどり着かないノードにつながる線を薄くする
        private void ApplyDimming()
        {
            foreach (var pair in mNodeViews) pair.Value.SetDimmed(IsDimmed(pair.Key));
            foreach (var edge in edges.ToList())
            {
                bool isDimmed = TryGetEdgeEnds(edge, out string fromId, out _, out string toId) && (IsDimmed(fromId) || IsDimmed(toId));
                edge.style.opacity = isDimmed ? DimmedEdgeOpacity : 1f;
            }
        }

        // 編集できるかに合わせて、ノードを動かす・消す・写す能力を付け外しする。開始は消せない・写せない
        private void ApplyCapabilities(PPWaveNodeView aView)
        {
            var editing = aView.Kind == PPWaveNodeKind.Start ? Capabilities.Movable : Capabilities.Movable | Capabilities.Deletable | Capabilities.Copiable;
            aView.capabilities &= ~(Capabilities.Movable | Capabilities.Deletable | Capabilities.Copiable);
            if (mIsEditable) aView.capabilities |= editing;
        }

        // 編集できない間は、線を選べず、端をつかめないようにする
        private void ApplyCapabilities(Edge aEdge)
        {
            const Capabilities editing = Capabilities.Selectable | Capabilities.Deletable;
            if (mIsEditable) aEdge.capabilities |= editing;
            else aEdge.capabilities &= ~editing;
            aEdge.pickingMode = mIsEditable ? PickingMode.Position : PickingMode.Ignore;
        }

        // 線の両端のポート。ノード図に出ていないノードか、出口・入口の無い線なら false
        private bool TryGetPorts(PPWaveLink aLink, out Port aOutput, out Port aInput)
        {
            aOutput = null;
            aInput = null;
            if (aLink == null || !mNodeViews.TryGetValue(aLink.FromId ?? string.Empty, out var from) || !mNodeViews.TryGetValue(aLink.ToId ?? string.Empty, out var to)) return false;
            aOutput = from.GetOutputPort(aLink.Port);
            aInput = to.InputPort;
            return aOutput != null && aInput != null;
        }

        private static bool TryGetEdgeEnds(Edge aEdge, out string aFromId, out PPWavePort aPort, out string aToId)
        {
            aFromId = (aEdge.output?.node as PPWaveNodeView)?.NodeId;
            aToId = (aEdge.input?.node as PPWaveNodeView)?.NodeId;
            aPort = aEdge.output?.userData is PPWavePort port ? port : default;
            return aFromId != null && aToId != null && aEdge.output.userData is PPWavePort;
        }

        private static bool TryGetEdgeKey(Edge aEdge, out string aKey)
        {
            bool isValid = TryGetEdgeEnds(aEdge, out string fromId, out var port, out string toId);
            aKey = isValid ? GetLinkKey(fromId, port, toId) : null;
            return isValid;
        }

        private static string GetLinkKey(string aFromId, PPWavePort aPort, string aToId) => $"{aFromId}|{(int)aPort}|{aToId}";

        private static List<Edge> CollectConnectedEdges(PPWaveNodeView aView)
        {
            var result = new List<Edge>();
            if (aView.InputPort != null) result.AddRange(aView.InputPort.connections);
            foreach (var output in aView.outputContainer.Query<Port>().ToList()) result.AddRange(output.connections);
            return result;
        }

        // 書き込んだ変更をバトル定義へ反映する。同じ入力の間の書き込み(線のつなぎ替えの、古い線の削除と新しい線の作成など)は 1 回の Undo にまとめる
        private void Commit(string aUndoName)
        {
            if (mUndoGroup < 0)
            {
                Undo.IncrementCurrentGroup();
                mUndoGroup = Undo.GetCurrentGroup();
                // 次の更新で閉じる。それまでの書き込みは同じ Undo にまとまる
                schedule.Execute(() => EndUndoGroup());
            }
            mSerializedObject.ApplyModifiedProperties();
            Undo.CollapseUndoOperations(mUndoGroup);
            Undo.SetCurrentGroupName(aUndoName);
        }

        // 開いている Undo のグループを閉じる。public の操作は、それぞれを 1 回の Undo にするため最初に呼ぶ
        private void EndUndoGroup() => mUndoGroup = -1;
    }
}
