/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPBattleFieldRuler.cs
 * @author hqrse
 * @date 2026/12/04
 * @brief バトルの道に、味方拠点からの距離の目盛りと拠点の判定の線を Play 中だけ重ねて出す(Editor 専用)
 * =====================================*/

#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // バトルの道の目盛りと拠点の判定。Game ビューと Scene ビューに線と数字を重ねて描き、シーンには何も置かない
    // 間隔と表示の有無はバトルエディタのテストの設定で変え、この PC だけ(EditorPrefs)に残す
    public class PPBattleFieldRuler : MonoBehaviour
    {
        /* 定数 */

        public const float DefaultInterval = 10f;
        public const float MinInterval = 0.1f;
        private const string IntervalPrefKey = "PPCore.BattleFieldRuler.Interval";
        private const string VisiblePrefKey = "PPCore.BattleFieldRuler.Visible";
        private const string BaseLineVisiblePrefKey = "PPCore.BattleFieldRuler.BaseLineVisible";
        // 道やカメラが無い間に、探し直す間隔(秒)
        private const float SearchInterval = 0.5f;
        // 線どうし・数字どうしをこれより詰めない(ピクセル。数字は文字の高さに対する倍率)
        private const float MinLinePixels = 4f;
        private const float MinLabelRatio = 2.5f;
        // 目盛りの線の高さ(道の距離)
        private const float LineHeight = 1f;
        private const float EndLineHeight = 2f;
        private static readonly Color LineColor = new(0.1f, 0.1f, 0.1f, 0.9f);
        private static readonly Color EndColor = new(0.85f, 0.2f, 0.1f, 1f);
        // 拠点の判定の線の高さ(道の距離)。数字は線の上端に出し、ユニットの絵と目盛りの数字を避ける
        private const float BaseLineHeight = 3.6f;
        private const float BaseBandAlpha = 0.25f;
        private static readonly Color AllyBaseColor = new(0f, 0.55f, 1f, 1f);
        private static readonly Color EnemyBaseColor = new(1f, 0.25f, 0.85f, 1f);
        // 壊れて判定が無くなった拠点
        private static readonly Color BrokenBaseColor = new(0.5f, 0.5f, 0.5f, 1f);
        private static readonly Color LabelBackColor = new(0f, 0f, 0f, 0.65f);

        /* static 変数 */

        // EditorPrefs の値の控え。毎フレーム読まないよう最初の 1 回だけ読み、プロパティで変えたときは両方へ書く
        // ほかの手段で EditorPrefs を書き換えたときは、スクリプトを読み込み直すまで反映しない
        private static float? sInterval;
        private static bool? sIsVisible;
        private static bool? sIsBaseLineVisible;

        /* 状態 */

        private PPBattleField mField;
        private PPBattleCameraController mCameraController;
        private PPBattleRunner mRunner;
        private float mNextSearchTime;
        private GUIStyle mStyle;

        /* プロパティ */

        // 目盛りの間隔(道の距離)。短すぎる値・0 以下の値は受け付けず、今の値のままにする
        public static float Interval
        {
            get
            {
                if (sInterval == null)
                {
                    float value = EditorPrefs.GetFloat(GetPrefKey(IntervalPrefKey), DefaultInterval);
                    sInterval = IsValidInterval(value) ? value : DefaultInterval;
                }
                return sInterval.Value;
            }
            set
            {
                if (!IsValidInterval(value)) return;
                sInterval = value;
                EditorPrefs.SetFloat(GetPrefKey(IntervalPrefKey), value);
            }
        }

        public static bool IsVisible
        {
            get => sIsVisible ??= EditorPrefs.GetBool(GetPrefKey(VisiblePrefKey), true);
            set
            {
                sIsVisible = value;
                EditorPrefs.SetBool(GetPrefKey(VisiblePrefKey), value);
            }
        }

        // 拠点の判定の線を出すか。目盛りとは別に切り替える
        public static bool IsBaseLineVisible
        {
            get => sIsBaseLineVisible ??= EditorPrefs.GetBool(GetPrefKey(BaseLineVisiblePrefKey), true);
            set
            {
                sIsBaseLineVisible = value;
                EditorPrefs.SetBool(GetPrefKey(BaseLineVisiblePrefKey), value);
            }
        }

        // 進行中のバトルの道の状態。バトルを組み立てる前は null
        private PPBattleFieldState FieldState => mRunner != null ? mRunner.BattleManager?.Context?.Field : null;

        /* static 関数 */

        // Play を始めたら作る。Play を終えると消える
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            var host = new GameObject(nameof(PPBattleFieldRuler)) { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(host);
            host.AddComponent<PPBattleFieldRuler>();
        }

        /* Unity イベント */

        // 入力を受け取らないため、レイアウトのイベントを省く
        private void Awake() => useGUILayout = false;

        private void OnEnable() => SceneView.duringSceneGui += DrawScene;

        private void OnDisable() => SceneView.duringSceneGui -= DrawScene;

        private void Update()
        {
            if (mField != null && mCameraController != null && mRunner != null || Time.unscaledTime < mNextSearchTime) return;
            mNextSearchTime = Time.unscaledTime + SearchInterval;
            if (mField == null) mField = FindFirstObjectByType<PPBattleField>();
            if (mCameraController == null) mCameraController = FindFirstObjectByType<PPBattleCameraController>();
            if (mRunner == null) mRunner = FindFirstObjectByType<PPBattleRunner>();
        }

        // Game ビューに描く
        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || mField == null || mCameraController == null) return;
            var fieldCamera = mCameraController.Camera;
            if (fieldCamera == null || !fieldCamera.isActiveAndEnabled) return;

            mStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, padding = new RectOffset(), wordWrap = false, normal = { textColor = Color.white } };
            mStyle.fontSize = Mathf.Max(11, Screen.height / 55);
            float textHeight = mStyle.fontSize * 1.3f;
            if (IsBaseLineVisible)
            {
                DrawBaseLine(fieldCamera, BattleSide.Ally, textHeight);
                DrawBaseLine(fieldCamera, BattleSide.Enemy, textHeight);
            }
            if (IsVisible) DrawTicks(fieldCamera, textHeight);
        }

        /* 描画 */

        private void DrawTicks(Camera aCamera, float aTextHeight)
        {
            float length = mField.Length;
            float interval = Interval;
            float pixels = Mathf.Max(0.001f, ToScreen(aCamera, interval).x - ToScreen(aCamera, 0f).x);
            int lineStep = Mathf.Max(1, Mathf.CeilToInt(MinLinePixels / pixels));
            int labelStep = Mathf.Max(1, Mathf.CeilToInt(aTextHeight * MinLabelRatio / pixels));
            for (int i = 1; i * interval < length - 0.001f; i++)
            {
                if (i % lineStep != 0) continue;
                DrawTick(aCamera, i * interval, LineHeight, 2f, LineColor, i % labelStep == 0 ? (i * interval).ToString("0.##") : null, 0f, aTextHeight);
            }
            // 端数で終わる道でも長さが分かるよう、両端は間隔に関わらず出す。数字はとなりの目盛りと重ならないよう 1 段下げる
            DrawTick(aCamera, 0f, EndLineHeight, 4f, EndColor, "自陣 0", aTextHeight, aTextHeight);
            DrawTick(aCamera, length, EndLineHeight, 4f, EndColor, "敵陣 " + length.ToString("0.##"), aTextHeight, aTextHeight);
        }

        // 道の線と、地面の下の数字を描く。バトル画面の外にある目盛りは出さない
        private void DrawTick(Camera aCamera, float aDistance, float aHeight, float aWidth, Color aColor, string aLabel, float aLabelOffset, float aTextHeight)
        {
            var bottom = ToScreen(aCamera, aDistance);
            var view = aCamera.pixelRect;
            if (bottom.x < view.xMin || bottom.x > view.xMax) return;

            float top = aCamera.WorldToScreenPoint(mField.GetPointAtDistance(aDistance) + Vector3.up * aHeight).y;
            GUI.DrawTexture(new Rect(bottom.x - aWidth * 0.5f, Screen.height - top, aWidth, top - bottom.y), Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0f, aColor, 0f, 0f);
            if (aLabel == null) return;
            DrawLabel(aLabel, bottom.x, Screen.height - bottom.y + 1f + aLabelOffset, aTextHeight, view);
        }

        // 拠点から判定の線までの帯と、線と、線の距離を描く
        private void DrawBaseLine(Camera aCamera, BattleSide aSide, float aTextHeight)
        {
            if (!TryGetBaseLine(aSide, out float basePosition, out float line, out var color, out string label)) return;

            var view = aCamera.pixelRect;
            var foot = ToScreen(aCamera, line);
            float baseX = ToScreen(aCamera, basePosition).x;
            float topY = Screen.height - aCamera.WorldToScreenPoint(mField.GetPointAtDistance(line) + Vector3.up * BaseLineHeight).y;
            float footY = Screen.height - foot.y;
            float left = Mathf.Clamp(Mathf.Min(foot.x, baseX), view.xMin, view.xMax);
            float right = Mathf.Clamp(Mathf.Max(foot.x, baseX), view.xMin, view.xMax);
            var band = color;
            band.a = BaseBandAlpha;
            GUI.DrawTexture(new Rect(left, topY, right - left, footY - topY), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, band, 0f, 0f);
            if (foot.x < view.xMin || foot.x > view.xMax) return;

            GUI.DrawTexture(new Rect(foot.x - 1.5f, topY, 3f, footY - topY), Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0f, color, 0f, 0f);
            DrawLabel(label, foot.x, Mathf.Max(Screen.height - view.yMax, topY - aTextHeight), aTextHeight, view);
        }

        // 中央を aX に合わせ、画面の外で切れないように数字を描く
        private void DrawLabel(string aLabel, float aX, float aY, float aTextHeight, Rect aView)
        {
            var content = new GUIContent(aLabel);
            float width = mStyle.CalcSize(content).x + 6f;
            float x = Mathf.Clamp(aX - width * 0.5f, aView.xMin, Mathf.Max(aView.xMin, aView.xMax - width));
            var rect = new Rect(x, aY, width, aTextHeight);
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, LabelBackColor, 0f, 0f);
            GUI.Label(rect, content, mStyle);
        }

        // 拠点の位置と、相手が攻撃の距離を測る(相手の立ち位置が止まる)線を、進行中のバトルの道の状態から取る
        // 壊れた拠点は灰色にする。拠点が無ければ false
        private bool TryGetBaseLine(BattleSide aSide, out float aBasePosition, out float aLine, out Color aColor, out string aLabel)
        {
            aBasePosition = 0f;
            aLine = 0f;
            aColor = default;
            aLabel = null;
            var state = FieldState;
            var fieldBase = state?.GetBase(aSide);
            if (fieldBase == null) return false;

            bool isAlly = aSide == BattleSide.Ally;
            aBasePosition = fieldBase.Position;
            aLine = state.GetStopLine(isAlly ? BattleSide.Enemy : BattleSide.Ally);
            aColor = !fieldBase.IsAlive ? BrokenBaseColor : isAlly ? AllyBaseColor : EnemyBaseColor;
            aLabel = (isAlly ? "味方拠点 判定 " : "敵拠点 判定 ") + aLine.ToString("0.##")
                + (fieldBase.IsAlive ? "(拠点から " + Mathf.Abs(aLine - aBasePosition).ToString("0.##") + ")" : "(破壊済み)");
            return true;
        }

        // Scene ビューに描く
        private void DrawScene(SceneView aView)
        {
            if (Event.current.type != EventType.Repaint || mField == null) return;
            if (IsBaseLineVisible)
            {
                DrawSceneBaseLine(BattleSide.Ally);
                DrawSceneBaseLine(BattleSide.Enemy);
            }
            if (!IsVisible) return;

            float length = mField.Length;
            float interval = Interval;
            // 線と数字が多すぎて描画が重くならないよう間引く
            int step = Mathf.Max(1, Mathf.CeilToInt(length / interval / 200f));
            for (int i = step; i * interval < length - 0.001f; i += step) DrawSceneTick(i * interval, LineHeight, LineColor, (i * interval).ToString("0.##"));
            DrawSceneTick(0f, EndLineHeight, EndColor, "自陣 0");
            DrawSceneTick(length, EndLineHeight, EndColor, "敵陣 " + length.ToString("0.##"));
        }

        private void DrawSceneBaseLine(BattleSide aSide)
        {
            if (!TryGetBaseLine(aSide, out float basePosition, out float line, out var color, out string label)) return;

            var foot = mField.GetPointAtDistance(line);
            var baseFoot = mField.GetPointAtDistance(basePosition);
            var up = Vector3.up * BaseLineHeight;
            var band = color;
            band.a = BaseBandAlpha;
            Handles.color = Color.white;
            Handles.DrawSolidRectangleWithOutline(new[] { baseFoot, baseFoot + up, foot + up, foot }, band, Color.clear);
            Handles.color = color;
            Handles.DrawLine(foot, foot + up, 2f);
            Handles.Label(foot + up, label);
        }

        private void DrawSceneTick(float aDistance, float aHeight, Color aColor, string aLabel)
        {
            var point = mField.GetPointAtDistance(aDistance);
            Handles.color = aColor;
            Handles.DrawLine(point, point + Vector3.up * aHeight);
            Handles.Label(point, aLabel);
        }

        /* ヘルパー */

        private Vector3 ToScreen(Camera aCamera, float aDistance) => aCamera.WorldToScreenPoint(mField.GetPointAtDistance(aDistance));

        private static bool IsValidInterval(float aValue) => aValue >= MinInterval && !float.IsInfinity(aValue);

        // 別のプロジェクトの設定と混ざらないよう、キーにプロジェクトの GUID を付ける
        private static string GetPrefKey(string aKey) => aKey + "." + PlayerSettings.productGUID;
    }
}
#endif
