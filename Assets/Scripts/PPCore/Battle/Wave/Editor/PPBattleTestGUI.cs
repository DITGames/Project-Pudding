/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPBattleTestGUI.cs
 * @author hqrse
 * @date 2026/12/07
 * @brief バトルエディタの「テスト」の帯と設定の欄(味方・深さ・エリート戦・目標難易度・敵拠点HPの倍率・シーン・道の目盛り)と、開いているバトル定義での S_Battle の開始
 * =====================================*/

using UnityEditor;
using UnityEngine;

namespace PPCore
{
    // バトルエディタのテストの帯と設定の欄を描く。設定はこの PC だけ(EditorPrefs)に残し、Git の競合を起こさない
    // 欄の数を変える操作(味方の行の足し外し)は、ウィンドウの RunAfterCommit で次の更新に回す
    public static class PPBattleTestGUI
    {
        /* 定数 */

        // 以前のデバッグバトルの窓と同じキー。前回の設定を引き継ぐ
        private const string SettingsPrefKey = "PPCore.DebugBattle.Settings";
        private const string ScenePrefKey = "PPCore.DebugBattle.SceneGuid";
        private const string DefaultScenePath = "Assets/Scenes/Main/S_Battle.unity";
        public const float PanelWidth = 270f;

        /* 状態 */

        private static PPDebugBattleSettings sSettings;
        private static SceneAsset sScene;
        private static bool sIsSceneLoaded;
        private static Vector2 sPanelScroll;
        private static GUIStyle sBar;

        /* プロパティ */

        public static PPDebugBattleSettings Settings => sSettings ??= LoadSettings();
        // テストで戦う深さとエリート戦か。流れの灰色にも使う
        public static PPWaveBattleTraits Traits => new(Settings.Depth, Settings.IsElite);
        public static SceneAsset Scene
        {
            get
            {
                if (!sIsSceneLoaded)
                {
                    sIsSceneLoaded = true;
                    sScene = LoadByGuid<SceneAsset>(EditorPrefs.GetString(GetPrefKey(ScenePrefKey), string.Empty));
                    if (sScene == null) sScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(DefaultScenePath);
                }
                return sScene;
            }
        }

        private static GUIStyle Bar => sBar ??= new GUIStyle(EditorStyles.helpBox) { padding = new RectOffset(6, 6, 3, 3), margin = new RectOffset(2, 2, 2, 2) };

        /* 操作 */

        // aTarget で S_Battle を始める。始められなければ false
        public static bool StartTest(PPBattleDefinition aTarget)
        {
            if (!CanStart(aTarget, out _)) return false;
            Settings.BattleGuid = GetGuid(aTarget);
            SaveSettings();
            PPDebugBattleSession.Start(Settings, Scene);
            return true;
        }

        // 味方の行を足す。上限なら何もしない
        public static bool AddAlly()
        {
            if (Settings.Allies.Count >= PPPartyFactory.MaxMembers) return false;
            Settings.Allies.Add(new PPDebugBattleMember());
            SaveSettings();
            return true;
        }

        public static bool RemoveAlly(int aIndex)
        {
            if (aIndex < 0 || aIndex >= Settings.Allies.Count) return false;
            Settings.Allies.RemoveAt(aIndex);
            SaveSettings();
            return true;
        }

        /* 問い合わせ */

        // aTarget でテストを始められるか。始められなければ aReason に理由
        public static bool CanStart(PPBattleDefinition aTarget, out string aReason)
        {
            aReason = null;
            if (aTarget == null) aReason = "バトル定義を開いてください";
            else if (!Settings.Allies.Exists(m => !string.IsNullOrEmpty(m.UnitGuid))) aReason = "テストの設定で味方を 1 体以上置いてください";
            else if (Scene == null) aReason = "テストの設定でバトルのシーンを選んでください";
            else if (EditorApplication.isCompiling) aReason = "コンパイル中です";
            else if (EditorApplication.isPlayingOrWillChangePlaymode) aReason = "Play 中です";
            return aReason == null;
        }

        /* 描画 */

        // テストの帯 1 行。深さ・エリート戦・目標難易度・敵拠点HPの倍率と開始のボタン。Play 中は停止のボタンだけ押せる
        // aIsPanelOpen は設定の欄を出しているか。aTogglePanel で出し入れする(欄の数が変わるため、呼び出し側が次の更新に回す)
        public static void DrawBar(PPBattleDefinition aTarget, bool aIsPanelOpen, System.Action aTogglePanel)
        {
            var settings = Settings;
            bool isPlaying = EditorApplication.isPlaying;
            using (new EditorGUILayout.HorizontalScope(Bar))
            {
                GUILayout.Label(new GUIContent("テスト", "開いているバトル定義を、この設定の S_Battle で遊びます(この PC だけに保存)"), PPWaveEditorStyles.SettingsHead, GUILayout.Width(40f));
                using (new EditorGUI.DisabledScope(isPlaying))
                {
                    EditorGUI.BeginChangeCheck();
                    GUILayout.Label(new GUIContent("深さ", "ウェーブの「層の深さ」の条件が比べる値。マップの開始のマスが 0 で、1 層進むごとに +1(最初のバトルのマスは 1)"), GUILayout.ExpandWidth(false));
                    settings.Depth = Mathf.Max(0, EditorGUILayout.IntField(settings.Depth, GUILayout.Width(32f)));
                    settings.IsElite = GUILayout.Toggle(settings.IsElite, new GUIContent("エリート戦", "ウェーブの「エリート戦のとき」の条件と、出る敵の収集に使う。目標難易度は変えない"), GUILayout.ExpandWidth(false));
                    GUILayout.Label(new GUIContent("目標難易度", "マップでは階層の「難易度(通常戦 / エリート)」。出てくる敵の種類へ、難易度の合計がこの値に近づくまでレベルを割り振る。0 ならレベルを足さない"), GUILayout.ExpandWidth(false));
                    settings.TargetDifficulty = Mathf.Max(0f, EditorGUILayout.FloatField(settings.TargetDifficulty, GUILayout.Width(40f)));
                    GUILayout.Label(new GUIContent("拠点HP倍率", $"マップでは階層の「拠点HP倍率」の範囲から引く。ここでは 1 つの値で、バトル定義の敵拠点の HP に掛けて 100 単位に丸める。1 なら掛けない({PPBaseHpScaleRange.MinScale} 以上)"), GUILayout.ExpandWidth(false));
                    settings.EnemyBaseScale = Mathf.Max(PPBaseHpScaleRange.MinScale, EditorGUILayout.FloatField(settings.EnemyBaseScale, GUILayout.Width(40f)));
                    if (EditorGUI.EndChangeCheck()) SaveSettings();
                }
                // 欄の数を状態で変えないよう、対象が無くても文字の欄は描く
                GUILayout.Label(DescribeTarget(aTarget, settings), PPWaveEditorStyles.SubLabel, GUILayout.ExpandWidth(false));
                GUILayout.FlexibleSpace();
                GUILayout.Label($"味方 {CountAllies(settings)} 体", GUILayout.ExpandWidth(false));
                if (GUILayout.Button(aIsPanelOpen ? "設定 ◂" : "設定 ▸", EditorStyles.miniButton, GUILayout.Width(52f))) aTogglePanel?.Invoke();
                if (isPlaying)
                {
                    if (GUILayout.Button("■ 停止", GUILayout.Width(96f))) EditorApplication.ExitPlaymode();
                }
                else
                {
                    bool canStart = CanStart(aTarget, out string reason);
                    using (new EditorGUI.DisabledScope(!canStart))
                    {
                        if (GUILayout.Button(new GUIContent("▶ テスト開始", canStart ? "開いているバトル定義をこの設定で遊びます" : reason), GUILayout.Width(96f))) StartTest(aTarget);
                    }
                }
            }
        }

        // 設定の欄。味方(ユニットと Lv)・バトルのシーン・道の目盛り。味方の行の足し外しは aRunAfterCommit で次の更新に回す
        public static void DrawPanel(System.Action<System.Action> aRunAfterCommit)
        {
            var settings = Settings;
            sPanelScroll = EditorGUILayout.BeginScrollView(sPanelScroll);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
            {
                GUILayout.Label($"味方パーティ({settings.Allies.Count}/{PPPartyFactory.MaxMembers})", EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                for (int i = 0; i < settings.Allies.Count; i++)
                {
                    int index = i;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label($"{i + 1}", GUILayout.Width(18f));
                        var unit = LoadByGuid<PPUnitDefinition>(settings.Allies[i].UnitGuid);
                        unit = (PPUnitDefinition)EditorGUILayout.ObjectField(unit, typeof(PPUnitDefinition), false);
                        settings.Allies[i].UnitGuid = GetGuid(unit);
                        GUILayout.Label("Lv", GUILayout.ExpandWidth(false));
                        settings.Allies[i].Level = Mathf.Max(1, EditorGUILayout.IntField(settings.Allies[i].Level, GUILayout.Width(32f)));
                        if (GUILayout.Button(new GUIContent("×", "この味方を外す"), EditorStyles.miniButton, GUILayout.Width(PPWaveStageEditorGUI.RemoveWidth))) aRunAfterCommit(() => RemoveAlly(index));
                    }
                }
                if (EditorGUI.EndChangeCheck()) SaveSettings();
                using (new EditorGUI.DisabledScope(settings.Allies.Count >= PPPartyFactory.MaxMembers))
                {
                    if (GUILayout.Button("味方を足す")) aRunAfterCommit(() => AddAlly());
                }

                EditorGUILayout.Space(6f);
                GUILayout.Label("バトルのシーン", EditorStyles.boldLabel);
                var scene = (SceneAsset)EditorGUILayout.ObjectField(Scene, typeof(SceneAsset), false);
                if (scene != Scene)
                {
                    sScene = scene;
                    SaveSettings();
                }
            }

            EditorGUILayout.Space(6f);
            DrawRuler();
            EditorGUILayout.EndScrollView();
        }

        // バトルの道の目盛りの表示と間隔・拠点の判定の表示。マップから始めたバトルにも効き、Play 中に変えるとすぐ反映する
        private static void DrawRuler()
        {
            GUILayout.Label("道の目盛り(Editor だけ)", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            bool isVisible = EditorGUILayout.ToggleLeft(new GUIContent("目盛りを出す", "Play 中のバトルの道に、自陣から敵陣までの距離を出す。ビルドには含めない"), PPBattleFieldRuler.IsVisible);
            float interval = PPBattleFieldRuler.Interval;
            using (new EditorGUI.DisabledScope(!isVisible))
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("間隔(道の距離)", $"{PPBattleFieldRuler.MinInterval} 以上。それより小さい値は受け付けない"), GUILayout.ExpandWidth(false));
                interval = EditorGUILayout.DelayedFloatField(interval, GUILayout.Width(48f));
            }
            bool isBaseLineVisible = EditorGUILayout.ToggleLeft(new GUIContent("拠点の判定を出す", "相手がその拠点への距離を測る線を出す。体の端から線までが攻撃範囲の終わり以下なら拠点へ攻撃でき、立ち位置は線を越えない"), PPBattleFieldRuler.IsBaseLineVisible);
            if (EditorGUI.EndChangeCheck())
            {
                PPBattleFieldRuler.IsBaseLineVisible = isBaseLineVisible;
                PPBattleFieldRuler.IsVisible = isVisible;
                PPBattleFieldRuler.Interval = interval;
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            }
        }

        /* 説明文 */

        // 「敵拠点 1000→1200・Lv1 難易度 6」の形。対象が無ければ空
        private static string DescribeTarget(PPBattleDefinition aTarget, PPDebugBattleSettings aSettings)
        {
            if (aTarget == null) return string.Empty;
            float baseHp = aTarget.EnemyBase.MaxHp;
            float hp = new PPBaseHpScaleRange(aSettings.EnemyBaseScale, aSettings.EnemyBaseScale).Evaluate(baseHp, 0f);
            return $"敵拠点 {baseHp:0}→{hp:0}・Lv1 難易度 {aTarget.GetDifficultyPoints(new PPWaveBattleTraits(aSettings.Depth, aSettings.IsElite))}";
        }

        /* ヘルパー */

        private static int CountAllies(PPDebugBattleSettings aSettings) => aSettings.Allies.FindAll(m => !string.IsNullOrEmpty(m.UnitGuid)).Count;

        // 別のプロジェクトの設定と混ざらないよう、キーにプロジェクトの GUID を付ける
        private static string GetPrefKey(string aKey) => aKey + "." + PlayerSettings.productGUID;

        private static PPDebugBattleSettings LoadSettings()
        {
            string json = EditorPrefs.GetString(GetPrefKey(SettingsPrefKey), string.Empty);
            var settings = string.IsNullOrEmpty(json) ? new PPDebugBattleSettings() : JsonUtility.FromJson<PPDebugBattleSettings>(json);
            settings.Normalize();
            return settings;
        }

        private static void SaveSettings()
        {
            EditorPrefs.SetString(GetPrefKey(SettingsPrefKey), JsonUtility.ToJson(Settings));
            EditorPrefs.SetString(GetPrefKey(ScenePrefKey), GetGuid(Scene));
        }

        private static T LoadByGuid<T>(string aGuid) where T : Object
        {
            if (string.IsNullOrEmpty(aGuid)) return null;
            var asset = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(aGuid));
            // UnityEngine.Object は見つからなくても ?? で null 扱いにならないため、== で判定してから返す
            return asset == null ? null : asset;
        }

        private static string GetGuid(Object aAsset) => aAsset != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(aAsset)) : string.Empty;
    }
}
