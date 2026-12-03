/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPBattleFieldRuler.cs
 * @author hqrse
 * @date 2026/12/04
 * @brief バトルの道に、味方拠点からの距離の目盛りを Play 中だけ重ねて出す(Editor 専用)
 * =====================================*/

#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // バトルの道の目盛り。Game ビューと Scene ビューに線と数字を重ねて描き、シーンには何も置かない
    // 間隔と表示の有無はデバッグバトルのウィンドウで変え、この PC だけ(EditorPrefs)に残す
    public class PPBattleFieldRuler : MonoBehaviour
    {
        /* 定数 */

        public const float DefaultInterval = 10f;
        public const float MinInterval = 0.1f;
        private const string IntervalPrefKey = "PPCore.BattleFieldRuler.Interval";
        private const string VisiblePrefKey = "PPCore.BattleFieldRuler.Visible";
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
        private static readonly Color LabelBackColor = new(0f, 0f, 0f, 0.65f);

        /* 状態 */

        private PPBattleField mField;
        private PPBattleCameraController mCameraController;
        private float mNextSearchTime;
        private GUIStyle mStyle;

        /* プロパティ */

        // 目盛りの間隔(道の距離)。短すぎる値・0 以下の値は受け付けず、今の値のままにする
        public static float Interval
        {
            get
            {
                float value = EditorPrefs.GetFloat(GetPrefKey(IntervalPrefKey), DefaultInterval);
                return IsValidInterval(value) ? value : DefaultInterval;
            }
            set
            {
                if (IsValidInterval(value)) EditorPrefs.SetFloat(GetPrefKey(IntervalPrefKey), value);
            }
        }

        public static bool IsVisible
        {
            get => EditorPrefs.GetBool(GetPrefKey(VisiblePrefKey), true);
            set => EditorPrefs.SetBool(GetPrefKey(VisiblePrefKey), value);
        }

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
            if (mField != null && mCameraController != null || Time.unscaledTime < mNextSearchTime) return;
            mNextSearchTime = Time.unscaledTime + SearchInterval;
            if (mField == null) mField = FindFirstObjectByType<PPBattleField>();
            if (mCameraController == null) mCameraController = FindFirstObjectByType<PPBattleCameraController>();
        }

        // Game ビューに描く
        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || !IsVisible || mField == null || mCameraController == null) return;
            var fieldCamera = mCameraController.Camera;
            if (fieldCamera == null || !fieldCamera.isActiveAndEnabled) return;

            mStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, padding = new RectOffset(), wordWrap = false, normal = { textColor = Color.white } };
            mStyle.fontSize = Mathf.Max(11, Screen.height / 55);
            float textHeight = mStyle.fontSize * 1.3f;
            float length = mField.Length;
            float interval = Interval;
            float pixels = Mathf.Max(0.001f, ToScreen(fieldCamera, interval).x - ToScreen(fieldCamera, 0f).x);
            int lineStep = Mathf.Max(1, Mathf.CeilToInt(MinLinePixels / pixels));
            int labelStep = Mathf.Max(1, Mathf.CeilToInt(textHeight * MinLabelRatio / pixels));
            for (int i = 1; i * interval < length - 0.001f; i++)
            {
                if (i % lineStep != 0) continue;
                DrawTick(fieldCamera, i * interval, LineHeight, 2f, LineColor, i % labelStep == 0 ? (i * interval).ToString("0.##") : null, 0f, textHeight);
            }
            // 端数で終わる道でも長さが分かるよう、両端は間隔に関わらず出す。数字はとなりの目盛りと重ならないよう 1 段下げる
            DrawTick(fieldCamera, 0f, EndLineHeight, 4f, EndColor, "自陣 0", textHeight, textHeight);
            DrawTick(fieldCamera, length, EndLineHeight, 4f, EndColor, "敵陣 " + length.ToString("0.##"), textHeight, textHeight);
        }

        /* 描画 */

        // 道の線と、地面の下の数字を描く。バトル画面の外にある目盛りは出さない
        private void DrawTick(Camera aCamera, float aDistance, float aHeight, float aWidth, Color aColor, string aLabel, float aLabelOffset, float aTextHeight)
        {
            var bottom = ToScreen(aCamera, aDistance);
            var view = aCamera.pixelRect;
            if (bottom.x < view.xMin || bottom.x > view.xMax) return;

            float top = aCamera.WorldToScreenPoint(mField.GetPointAtDistance(aDistance) + Vector3.up * aHeight).y;
            GUI.DrawTexture(new Rect(bottom.x - aWidth * 0.5f, Screen.height - top, aWidth, top - bottom.y), Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0f, aColor, 0f, 0f);
            if (aLabel == null) return;
            var content = new GUIContent(aLabel);
            float width = mStyle.CalcSize(content).x + 6f;
            // 端の数字が画面の外で切れないようにする
            float x = Mathf.Clamp(bottom.x - width * 0.5f, view.xMin, Mathf.Max(view.xMin, view.xMax - width));
            var rect = new Rect(x, Screen.height - bottom.y + 1f + aLabelOffset, width, aTextHeight);
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, LabelBackColor, 0f, 0f);
            GUI.Label(rect, content, mStyle);
        }

        // Scene ビューに描く
        private void DrawScene(SceneView aView)
        {
            if (Event.current.type != EventType.Repaint || !IsVisible || mField == null) return;
            float length = mField.Length;
            float interval = Interval;
            // 線と数字が多すぎて描画が重くならないよう間引く
            int step = Mathf.Max(1, Mathf.CeilToInt(length / interval / 200f));
            for (int i = step; i * interval < length - 0.001f; i += step) DrawSceneTick(i * interval, LineHeight, LineColor, (i * interval).ToString("0.##"));
            DrawSceneTick(0f, EndLineHeight, EndColor, "自陣 0");
            DrawSceneTick(length, EndLineHeight, EndColor, "敵陣 " + length.ToString("0.##"));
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
