/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPDebugBattleWindow.cs
 * @author hqrse
 * @date 2026/11/22
 * @brief 味方パーティを組み、バトル定義を読み込んで S_Battle を始めるデバッグバトルのウィンドウ
 * =====================================*/

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PPCore
{
    // デバッグバトル・マップのプレイで変えた Play の開始シーンを、Play を終えたら元に戻す
    // ウィンドウを閉じていても戻すよう、Editor の読み込み時に購読しておく
    [InitializeOnLoad]
    public static class PPDebugBattleSession
    {
        /* 定数 */

        // 変える前の開始シーンのパス。開始シーンを変えて Play していなければ未設定
        private const string RestoreKey = "PPCore.DebugBattle.RestoreStartScene";
        // 変える前に開始シーンが無かったことを表す値
        private const string NoStartScene = "-";

        /* 生成 */

        static PPDebugBattleSession()
        {
            EditorApplication.playModeStateChanged += HandlePlayModeChanged;
        }

        /* 操作 */

        // 設定を S_Battle へ渡し、開始シーンを差し替えて Play に入る
        public static void Start(PPDebugBattleSettings aSettings, SceneAsset aBattleScene)
        {
            SessionState.SetString(PPDebugBattleLauncher.RequestKey, JsonUtility.ToJson(aSettings));
            EnterPlay(aBattleScene);
        }

        // 開始シーンを差し替えて Play に入る。Play を終えたら元の開始シーンへ戻す
        public static void EnterPlay(SceneAsset aScene)
        {
            var previous = EditorSceneManager.playModeStartScene;
            SessionState.SetString(RestoreKey, previous != null ? AssetDatabase.GetAssetPath(previous) : NoStartScene);
            EditorSceneManager.playModeStartScene = aScene;
            EditorApplication.EnterPlaymode();
        }

        /* イベントハンドラ */

        // Play を終えたら開始シーンを戻し、使われなかった受け渡しも消す
        private static void HandlePlayModeChanged(PlayModeStateChange aState)
        {
            if (aState != PlayModeStateChange.EnteredEditMode) return;

            SessionState.EraseString(PPDebugBattleLauncher.RequestKey);
            SessionState.EraseString(PPMapPlayLauncher.RequestKey);
            string restore = SessionState.GetString(RestoreKey, string.Empty);
            if (string.IsNullOrEmpty(restore)) return;

            SessionState.EraseString(RestoreKey);
            EditorSceneManager.playModeStartScene = restore == NoStartScene ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(restore);
        }
    }

    // 味方を並べ(最大 PPPartyFactory.MaxMembers 体)、バトル定義を選んで「バトル開始」でその内容の S_Battle を Play する
    // バトルの道の目盛りと拠点の判定もここで切り替える。設定は ScriptableObject ではなくこの PC だけ(EditorPrefs)に残し、Git の競合を起こさない
    public class PPDebugBattleWindow : EditorWindow
    {
        /* 定数 */

        private const string SettingsPrefKey = "PPCore.DebugBattle.Settings";
        private const string ScenePrefKey = "PPCore.DebugBattle.SceneGuid";
        private const string DefaultScenePath = "Assets/Scenes/Main/S_Battle.unity";

        /* 状態 */

        private PPDebugBattleSettings mSettings;
        private SceneAsset mBattleScene;
        private Vector2 mScroll;

        /* static 関数 */

        [MenuItem("Window/Project-Pudding/デバッグバトル")]
        public static void Open() => GetWindow<PPDebugBattleWindow>("デバッグバトル");

        /* Unity イベント */

        // 前回の設定とシーンを戻す。無ければ空の設定と S_Battle を使う
        private void OnEnable()
        {
            mSettings = LoadSettings();
            mBattleScene = LoadByGuid<SceneAsset>(EditorPrefs.GetString(GetPrefKey(ScenePrefKey), string.Empty))
                ?? AssetDatabase.LoadAssetAtPath<SceneAsset>(DefaultScenePath);
        }

        private void OnGUI()
        {
            mScroll = EditorGUILayout.BeginScrollView(mScroll);
            EditorGUI.BeginChangeCheck();
            DrawScene();
            EditorGUILayout.Space();
            DrawAllyParty();
            EditorGUILayout.Space();
            DrawStage();
            if (EditorGUI.EndChangeCheck()) SaveSettings();
            EditorGUILayout.Space();
            DrawRuler();
            EditorGUILayout.EndScrollView();

            EditorGUILayout.Space();
            DrawStartButton();
        }

        /* 描画 */

        private void DrawScene()
        {
            mBattleScene = (SceneAsset)EditorGUILayout.ObjectField("バトルのシーン", mBattleScene, typeof(SceneAsset), false);
        }

        // 味方を 1 行ずつ、ユニットとレベルで並べる。行を足す・外すボタンも出す。ユニットが空の行は使わない
        private void DrawAllyParty()
        {
            var allies = mSettings.Allies;
            EditorGUILayout.LabelField($"味方パーティ({allies.Count}/{PPPartyFactory.MaxMembers})", EditorStyles.boldLabel);
            int removeIndex = -1;
            for (int i = 0; i < allies.Count; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{i + 1}", GUILayout.Width(24f));
                    var unit = LoadByGuid<PPUnitDefinition>(allies[i].UnitGuid);
                    unit = (PPUnitDefinition)EditorGUILayout.ObjectField(unit, typeof(PPUnitDefinition), false);
                    allies[i].UnitGuid = GetGuid(unit);
                    EditorGUILayout.LabelField("Lv", GUILayout.Width(20f));
                    allies[i].Level = Mathf.Max(1, EditorGUILayout.IntField(allies[i].Level, GUILayout.Width(40f)));
                    if (GUILayout.Button("外す", GUILayout.Width(44f))) removeIndex = i;
                }
            }
            if (removeIndex >= 0) allies.RemoveAt(removeIndex);

            using (new EditorGUI.DisabledScope(allies.Count >= PPPartyFactory.MaxMembers))
            {
                if (GUILayout.Button("味方を足す")) allies.Add(new PPDebugBattleMember());
            }
        }

        // 戦うバトル定義と、マスの階層の代わりに目指す難易度・層の深さ・エリート戦か・敵拠点の HP の倍率を選ぶ
        private void DrawStage()
        {
            EditorGUILayout.LabelField("敵", EditorStyles.boldLabel);
            EditorGUI.indentLevel++;
            // 下の欄は選ぶ前の定義で出す。同じイベントの途中で定義を選んでも、Layout のときと欄の数を変えないため
            var shown = LoadByGuid<PPBattleDefinition>(mSettings.BattleGuid);
            var stage = (PPBattleDefinition)EditorGUILayout.ObjectField("バトル定義", shown, typeof(PPBattleDefinition), false);
            mSettings.BattleGuid = GetGuid(stage);
            mSettings.TargetDifficulty = Mathf.Max(0f, EditorGUILayout.FloatField(new GUIContent("目標難易度", "マップでは階層の「難易度(通常戦 / エリート)」。出てくる敵の種類へ、難易度の合計がこの値に近づくまでレベルを割り振る。0 ならレベルを足さない"), mSettings.TargetDifficulty));
            mSettings.Depth = Mathf.Max(0, EditorGUILayout.IntField(new GUIContent("層の深さ", "ウェーブの「層の深さ」の条件が比べる値。マップの開始のマスが 0 で、1 層進むごとに +1(最初のバトルのマスは 1)"), mSettings.Depth));
            mSettings.IsElite = EditorGUILayout.Toggle(new GUIContent("エリート戦として遊ぶ", "ウェーブの「エリート戦のとき」の条件と、出る敵の収集に使う。目標難易度は変えない"), mSettings.IsElite);
            if (shown != null) EditorGUILayout.LabelField(" ", $"この深さ・種類での Lv1 の難易度: {shown.GetDifficultyPoints(new PPWaveBattleTraits(mSettings.Depth, mSettings.IsElite))}", EditorStyles.miniLabel);
            mSettings.EnemyBaseScale = Mathf.Max(PPBaseHpScaleRange.MinScale, EditorGUILayout.FloatField(new GUIContent("敵拠点HPの倍率", $"マップでは階層の「拠点HP倍率」の範囲から引く。ここでは 1 つの値で、バトル定義の拠点 HP に掛けて 100 単位に丸める。1 なら掛けない({PPBaseHpScaleRange.MinScale} 以上)"), mSettings.EnemyBaseScale));
            if (shown != null)
            {
                float baseHp = shown.EnemyBase.MaxHp;
                float hp = new PPBaseHpScaleRange(mSettings.EnemyBaseScale, mSettings.EnemyBaseScale).Evaluate(baseHp, 0f);
                EditorGUILayout.LabelField(" ", $"敵拠点 HP: {baseHp:0} → {hp:0}", EditorStyles.miniLabel);
            }
            EditorGUI.indentLevel--;
        }

        // バトルの道の目盛りの表示と間隔・拠点の判定の表示。マップから始めたバトルにも効き、Play 中に変えるとすぐ反映する
        private static void DrawRuler()
        {
            EditorGUILayout.LabelField("道の目盛り(Editor だけ)", EditorStyles.boldLabel);
            EditorGUI.indentLevel++;
            EditorGUI.BeginChangeCheck();
            bool isVisible = EditorGUILayout.Toggle(new GUIContent("目盛りを出す", "Play 中のバトルの道に、自陣から敵陣までの距離を出す。ビルドには含めない"), PPBattleFieldRuler.IsVisible);
            float interval = PPBattleFieldRuler.Interval;
            using (new EditorGUI.DisabledScope(!isVisible))
            {
                interval = EditorGUILayout.DelayedFloatField(new GUIContent("間隔(道の距離)", $"{PPBattleFieldRuler.MinInterval} 以上。それより小さい値は受け付けない"), interval);
            }
            bool isBaseLineVisible = EditorGUILayout.Toggle(new GUIContent("拠点の判定を出す", "相手がその拠点への距離を測る線を出す。体の端から線までが攻撃範囲の終わり以下なら拠点へ攻撃でき、立ち位置は線を越えない"), PPBattleFieldRuler.IsBaseLineVisible);
            if (EditorGUI.EndChangeCheck())
            {
                PPBattleFieldRuler.IsBaseLineVisible = isBaseLineVisible;
                PPBattleFieldRuler.IsVisible = isVisible;
                PPBattleFieldRuler.Interval = interval;
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            }
            EditorGUI.indentLevel--;
        }

        // Play していなければ「バトル開始」、Play 中なら「停止」を出す
        private void DrawStartButton()
        {
            if (EditorApplication.isPlaying)
            {
                if (GUILayout.Button("停止", GUILayout.Height(32f))) EditorApplication.ExitPlaymode();
                return;
            }

            bool hasAlly = mSettings.Allies.Exists(m => !string.IsNullOrEmpty(m.UnitGuid));
            if (!hasAlly) EditorGUILayout.HelpBox("味方を 1 体以上置いてください", MessageType.Info);
            if (string.IsNullOrEmpty(mSettings.BattleGuid)) EditorGUILayout.HelpBox("バトル定義を選んでください", MessageType.Info);
            using (new EditorGUI.DisabledScope(!hasAlly || string.IsNullOrEmpty(mSettings.BattleGuid) || mBattleScene == null || EditorApplication.isCompiling))
            {
                if (GUILayout.Button("バトル開始", GUILayout.Height(32f)))
                {
                    SaveSettings();
                    PPDebugBattleSession.Start(mSettings, mBattleScene);
                }
            }
        }

        /* ヘルパー */

        // 別のプロジェクトの設定と混ざらないよう、キーにプロジェクトの GUID を付ける
        private static string GetPrefKey(string aKey) => aKey + "." + PlayerSettings.productGUID;

        private static PPDebugBattleSettings LoadSettings()
        {
            string json = EditorPrefs.GetString(GetPrefKey(SettingsPrefKey), string.Empty);
            var settings = string.IsNullOrEmpty(json) ? new PPDebugBattleSettings() : JsonUtility.FromJson<PPDebugBattleSettings>(json);
            settings.Normalize();
            return settings;
        }

        private void SaveSettings()
        {
            EditorPrefs.SetString(GetPrefKey(SettingsPrefKey), JsonUtility.ToJson(mSettings));
            EditorPrefs.SetString(GetPrefKey(ScenePrefKey), GetGuid(mBattleScene));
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
