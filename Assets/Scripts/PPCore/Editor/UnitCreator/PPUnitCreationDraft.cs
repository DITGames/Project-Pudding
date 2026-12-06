/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPUnitCreationDraft.cs
 * @author hqrse
 * @date 2026/09/09
 * @brief ユニット作成の永続下書きと編集用アクセサー
 * =====================================*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AttributeUtility;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Serialization;

namespace PPCore
{
    public sealed class PPUnitCreationDraft : ScriptableObject
    {
        /* 定数 */

        // 成長する能力値の一覧
        public static readonly string[] StatNames = { PPUnitAbilityDefinition.NameHp, PPUnitAbilityDefinition.NameAttack };

        public static readonly string[] BaseFields = { "mBaseStatBlock.MaxHP", "mBaseStatBlock.Attack" };
        public static readonly string[] CurveFields = { "mHpGrowth", "mAttackGrowth" };
        // ボーナスコインの Lv1 の枚数(整数)と成長曲線。曲線は能力と同じ終点レベルにそろえる
        public const string BonusBaseField = "mBonusCoinCount";
        public const string BonusCurveField = "mBonusCoinGrowth";
        // 終点レベル・表示するレベルに入れられる上限。敵のレベル割り振りの上限と同じ
        public const int LevelLimit = PPWaveLevelAllocator.MaxLevel;
        // 棒グラフに載せる能力の数（HP・攻撃力）。チャート基準値（Scales）もこの数だけ持つ
        public const int ChartAxisCount = 2;

        /* インスペクタ設定 */

        [Label("下書きID")][SerializeField] private string mDraftId;
        [Label("更新番号")][SerializeField] private int mRevision;
        [Label("ユニット")][SerializeField] private PPUnitDefinition mUnit;
        [Label("アイコン")][SerializeField] private Sprite mIcon;
        [Label("保存先")][SerializeField] private string mFolder = "Assets/GameData";
        // 成長曲線を描く範囲(初期値・終点値とテンプレートの基準)。上限ではなく、これより上のレベルは最後の区間の傾きで延びる
        [Label("曲線の終点レベル")][FormerlySerializedAs("mMaxLevel")][SerializeField] private int mCurveEndLevel = 50;
        [Label("表示レベル")][SerializeField] private int mPreviewLevel = 25;
        [Label("軸基準値")][SerializeField] private float[] mScales = (float[])PPUnitCreationSettings.DefaultScales.Clone();
        [Label("ユニットカタログ")][SerializeField] private PPUnitCatalog mUnitCatalog;
        [Label("ビジュアルカタログ")][SerializeField] private PPUnitVisualCatalog mVisualCatalog;
        [Label("生成要求ID")][SerializeField] private string mRequestId;
        [Label("生成時の更新番号")][SerializeField] private int mCreatedRevision = -1;
        [Label("生成結果")][SerializeField] private string[] mCreatedPaths = Array.Empty<string>();
        [Label("生成GUID")][SerializeField] private string[] mCreatedGuids = Array.Empty<string>();
        [Label("生成ユニットID")][SerializeField] private string mCreatedUnitId;
        [Label("比較対象")][SerializeField] private PPUnitDefinition mCompareTarget;
        [Label("立ち絵")][SerializeField] private Sprite mPortrait;
        // 以下は既存ユニットの編集（編集元GUIDがある下書き＝編集モード）で使う。旧下書きは空のまま新規作成モードとして読まれる
        [Label("編集元ユニット")][SerializeField] private PPUnitDefinition mSource;
        [Label("編集元GUID")][SerializeField] private string mSourceGuid;
        [Label("編集元のハッシュ")][SerializeField] private string mSourceHash;
        [Label("編集元ビジュアル")][SerializeField] private PPUnitVisualDefinition mSourceVisual;
        [Label("編集元ビジュアルのハッシュ")][SerializeField] private string mSourceVisualHash;
        [Label("保存要求ID")][SerializeField] private string mSavedRequestId;
        [Label("保存時の更新番号")][SerializeField] private int mSavedRevision = -1;
        [Label("保存結果")][SerializeField] private string[] mSavedPaths = Array.Empty<string>();

        /* プロパティ */

        public string DraftId => mDraftId;
        public int Revision => mRevision;
        public PPUnitDefinition Unit => mUnit;
        public Sprite Icon { get => mIcon; set => mIcon = value; }
        public Sprite Portrait { get => mPortrait; set => mPortrait = value; }
        public string Folder { get => mFolder; set => mFolder = value; }
        public int CurveEndLevel => mCurveEndLevel;
        public int PreviewLevel { get => mPreviewLevel; set => mPreviewLevel = value; }

        // 能力の数と合わない旧下書き（4・5 要素）は、数をそろえてから返す
        public float[] Scales
        {
            get
            {
                if (mScales == null || mScales.Length != ChartAxisCount) mScales = PPUnitCreationSettings.Complete(mScales ?? Array.Empty<float>());
                return mScales;
            }
        }

        public PPUnitCatalog UnitCatalog { get => mUnitCatalog; set => mUnitCatalog = value; }
        public PPUnitVisualCatalog VisualCatalog { get => mVisualCatalog; set => mVisualCatalog = value; }
        public string RequestId => mRequestId;
        public int CreatedRevision => mCreatedRevision;
        public string[] CreatedPaths => mCreatedPaths;
        public string[] CreatedGuids => mCreatedGuids;
        public string CreatedUnitId => mCreatedUnitId;
        public bool IsCreated => mCreatedPaths.Length > 0;
        public PPUnitDefinition CompareTarget { get => mCompareTarget; set => mCompareTarget = value; }
        // 編集元の参照が切れても編集モードのまま扱い、新規作成へ切り替わらないよう GUID で判定する
        public bool IsEditing => !string.IsNullOrEmpty(mSourceGuid);
        public PPUnitDefinition Source => mSource;
        public string SourceGuid => mSourceGuid;
        public PPUnitVisualDefinition SourceVisual => mSourceVisual;
        public string SavedRequestId => mSavedRequestId;
        public int SavedRevision => mSavedRevision;
        public string[] SavedPaths => mSavedPaths;
        // 読み込み後に編集元（ユニット・ビジュアル）のファイルが変わったか
        public bool IsSourceChanged => HashOf(mSource) != (mSourceHash ?? "") || HashOf(mSourceVisual) != (mSourceVisualHash ?? "");

        /* static 関数 */

        // 初期アセットを作らず、編集専用インスタンスを組み立てる
        public static PPUnitCreationDraft Create()
        {
            var draft = CreateInstance<PPUnitCreationDraft>();
            draft.mDraftId = Guid.NewGuid().ToString("N");
            draft.mUnit = CreateInstance<PPUnitDefinition>();
            var so = new SerializedObject(draft.Unit);
            so.FindProperty("mDisplayName").stringValue = "新しいユニット";
            so.FindProperty("mBaseStatBlock.MaxHP").floatValue = 100;
            so.FindProperty("mBaseStatBlock.Attack").floatValue = 10;
            so.ApplyModifiedPropertiesWithoutUndo();
            return draft;
        }

        // 既存ユニットを編集用の下書きへ読み込む。元アセットには触れず、保存（PPUnitCreationService）まで変更しない
        // 終点レベルは能力の成長曲線の最後のキーから決めてボーナスコインの曲線もそろえ、基準値は作成設定サブアセットがあればそれを使う
        public static PPUnitCreationDraft CreateFrom(PPUnitDefinition aSource)
        {
            var path = aSource == null ? "" : AssetDatabase.GetAssetPath(aSource);
            if (string.IsNullOrEmpty(path) || !EditorUtility.IsPersistent(aSource)) throw new ArgumentException("保存済みのユニット定義を選択してください。");
            var visuals = string.IsNullOrEmpty(aSource.UnitId) ? new List<PPUnitVisualDefinition>() : FindVisuals(aSource.UnitId);
            if (visuals.Count > 1) throw new InvalidOperationException("同じユニットIDのビジュアル定義が複数あります: " + string.Join(", ", visuals.Select(AssetDatabase.GetAssetPath)));
            var draft = CreateInstance<PPUnitCreationDraft>();
            draft.mDraftId = Guid.NewGuid().ToString("N");
            draft.mUnit = Instantiate(aSource);
            draft.mUnit.name = aSource.name;
            draft.mSource = aSource;
            draft.mSourceGuid = AssetDatabase.AssetPathToGUID(path);
            draft.mSourceHash = HashOf(aSource);
            draft.mFolder = Path.GetDirectoryName(path)?.Replace('\\', '/') ?? "";
            var visual = visuals.FirstOrDefault();
            if (visual != null)
            {
                draft.mSourceVisual = visual;
                draft.mSourceVisualHash = HashOf(visual);
                draft.mIcon = visual.UnitIcon;
                draft.mPortrait = visual.UnitPortrait;
            }
            var settings = AssetDatabase.LoadAllAssetsAtPath(path).OfType<PPUnitCreationSettings>().FirstOrDefault();
            draft.mScales = settings?.Scales ?? (float[])PPUnitCreationSettings.DefaultScales.Clone();
            var so = new SerializedObject(draft.mUnit);
            var last = CurveFields.Select(aField => so.FindProperty(aField).animationCurveValue).Where(aCurve => aCurve != null && aCurve.length > 0)
                .Select(aCurve => aCurve.keys[aCurve.length - 1].time).DefaultIfEmpty(1).Max();
            draft.mCurveEndLevel = Mathf.Clamp(Mathf.RoundToInt(last), 1, LevelLimit);
            draft.AlignBonusCurve();
            draft.mPreviewLevel = Mathf.Clamp(draft.mCurveEndLevel / 2, 1, draft.mCurveEndLevel);
            return draft;
        }

        // 競合検出用のファイル内容のハッシュ。アセットがなければ空文字
        public static string HashOf(UnityEngine.Object aAsset)
        {
            var path = aAsset == null ? "" : AssetDatabase.GetAssetPath(aAsset);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
        }

        // ユニットIDが一致するビジュアル定義。サブアセットも対象にする
        public static List<PPUnitVisualDefinition> FindVisuals(string aUnitId) => AssetDatabase.FindAssets("t:" + nameof(PPUnitVisualDefinition))
            .Select(AssetDatabase.GUIDToAssetPath).Distinct().SelectMany(AssetDatabase.LoadAllAssetsAtPath).OfType<PPUnitVisualDefinition>()
            .Where(aVisual => aVisual.UnitId == aUnitId).ToList();

        /* 生成 */

        // 変更要求は独立したコピーへ適用し、全項目の解釈に成功してから置き換える
        public PPUnitCreationDraft CreateWorkingCopy()
        {
            var copy = Instantiate(this);
            copy.mUnit = Instantiate(Unit);
            return copy;
        }

        /* 操作 */

        // 編集用に読み込んだ下書きを、別のユニットとして新しく作る下書きに変える。ユニットIDは空にし、表示名に「のコピー」を付ける
        public PPUnitCreationDraft AsNewCopy()
        {
            mSource = null;
            mSourceGuid = null;
            mSourceHash = null;
            mSourceVisual = null;
            mSourceVisualHash = null;
            var so = new SerializedObject(mUnit);
            so.FindProperty("mUnitId").stringValue = "";
            so.FindProperty("mDisplayName").stringValue = so.FindProperty("mDisplayName").stringValue + "のコピー";
            so.ApplyModifiedPropertiesWithoutUndo();
            mUnit.name = "";
            return this;
        }

        // 編集モードの保存後に、下書きを保存済みの状態へそろえる。ハッシュを取り直して続けて編集・再保存できるようにする
        public void RecordSave(string aRequestId, int aRevision, string[] aPaths, PPUnitVisualDefinition aVisual)
        {
            mSourceVisual = aVisual;
            mSourceHash = HashOf(mSource);
            mSourceVisualHash = HashOf(aVisual);
            mSavedRequestId = aRequestId;
            mSavedRevision = aRevision;
            mSavedPaths = aPaths;
            Commit();
        }

        // 読み込み後に編集元のファイルが変わったとき、下書きの値を残したまま編集元を今の内容とみなし、保存できるようにする
        public void AcceptSourceChange()
        {
            mSourceHash = HashOf(mSource);
            mSourceVisualHash = HashOf(mSourceVisual);
            Commit();
        }

        // UIとMCPの両方で古い更新を拒否する
        public void RequireRevision(int aRevision)
        {
            if (aRevision != mRevision) throw new InvalidOperationException($"更新競合: 期待 {aRevision} / 現在 {mRevision}");
            if (IsCreated) throw new InvalidOperationException("この下書きは生成済みです。新しい下書きを作成してください。");
        }

        // 編集確定後だけ番号を進め、再コンパイルに備えて保存する
        public void Commit()
        {
            mRevision++;
            PPUnitDraftStore.Save(this);
        }

        // 生成結果は同じ要求の再送へ返すために保持する
        public void RecordCreation(string aRequestId, string[] aPaths)
        {
            mRequestId = aRequestId;
            mCreatedRevision = mRevision;
            mCreatedPaths = aPaths;
            mCreatedGuids = aPaths.Select(AssetDatabase.AssetPathToGUID).ToArray();
            mCreatedUnitId = Unit.UnitId;
            try { PPUnitDraftStore.Save(this); }
            catch
            {
                mRequestId = null;
                mCreatedRevision = -1;
                mCreatedPaths = Array.Empty<string>();
                mCreatedGuids = Array.Empty<string>();
                mCreatedUnitId = null;
                throw;
            }
        }

        // 基礎値と終端実値を変更し、途中の曲線形状を維持する
        public void SetStat(int aIndex, float aInitial, float aFinal)
        {
            var so = new SerializedObject(Unit);
            var curve = GetCurve(aIndex);
            var oldEnd = curve.Evaluate(CurveEndLevel);
            var ratio = aInitial > 0 ? aFinal / aInitial : 1;
            curve = PPUnitGrowthTemplate.Rescale(curve, CurveEndLevel, CurveEndLevel, oldEnd, ratio);
            so.FindProperty(BaseFields[aIndex]).floatValue = aInitial;
            so.FindProperty(CurveFields[aIndex]).animationCurveValue = curve;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 曲線の終点レベルを変える。能力とボーナスコインの曲線の時間軸だけを伸縮し、実数値と接線形状を保つ
        public void SetCurveEndLevel(int aLevel)
        {
            if (aLevel < 1 || aLevel > LevelLimit) throw new ArgumentOutOfRangeException(nameof(aLevel), "曲線の終点レベルは1〜" + LevelLimit + "です。");
            var so = new SerializedObject(Unit);
            foreach (var field in CurveFields.Append(BonusCurveField))
            {
                var property = so.FindProperty(field);
                var curve = property.animationCurveValue;
                property.animationCurveValue = PPUnitGrowthTemplate.Rescale(curve, mCurveEndLevel, aLevel, curve.Evaluate(mCurveEndLevel), curve.Evaluate(mCurveEndLevel));
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            mCurveEndLevel = aLevel;
        }

        // カスタム曲線の始点と終点の時刻を固定する
        public void SetCurve(int aIndex, AnimationCurve aCurve)
        {
            var curve = PPUnitGrowthTemplate.Anchor(aCurve, CurveEndLevel);
            var so = new SerializedObject(Unit);
            so.FindProperty(CurveFields[aIndex]).animationCurveValue = curve;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ボーナスコインの Lv1 の枚数と終点レベルでの枚数を変更し、途中の曲線形状を維持する
        public void SetBonusCoins(int aInitial, float aFinal)
        {
            var so = new SerializedObject(Unit);
            var curve = GetBonusCurve();
            var ratio = aInitial > 0 ? aFinal / aInitial : 1;
            so.FindProperty(BonusBaseField).intValue = aInitial;
            so.FindProperty(BonusCurveField).animationCurveValue = PPUnitGrowthTemplate.Rescale(curve, CurveEndLevel, CurveEndLevel, curve.Evaluate(CurveEndLevel), ratio);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ボーナスコインの曲線の始点と終点の時刻を固定する
        public void SetBonusCurve(AnimationCurve aCurve)
        {
            var so = new SerializedObject(Unit);
            so.FindProperty(BonusCurveField).animationCurveValue = PPUnitGrowthTemplate.Anchor(aCurve, CurveEndLevel);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ボーナスコインの曲線の終点を終点レベルへそろえる。曲線が無いか空なら倍率 1 の平らな曲線にする
        internal void AlignBonusCurve()
        {
            var so = new SerializedObject(Unit);
            var property = so.FindProperty(BonusCurveField);
            var curve = property.animationCurveValue;
            if (curve == null || curve.length == 0)
                curve = mCurveEndLevel == 1 ? new AnimationCurve(new Keyframe(1, 1)) : AnimationCurve.Linear(1, 1, mCurveEndLevel, 1);
            else
            {
                if (curve[curve.length - 1].time == mCurveEndLevel) return;
                var oldLevel = Mathf.Max(1, Mathf.RoundToInt(curve[curve.length - 1].time));
                curve = PPUnitGrowthTemplate.Rescale(curve, oldLevel, mCurveEndLevel, curve.Evaluate(oldLevel), curve.Evaluate(oldLevel));
            }
            property.animationCurveValue = curve;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /* 問い合わせ */

        // 保存すると編集元から変わる項目(見た目の定義と作成設定を含む)を「項目名: 編集元の値 → 下書きの値」で並べる
        public List<string> DescribeSourceDifferences()
        {
            var lines = new List<string>();
            var source = new SerializedObject(mSource);
            var property = new SerializedObject(mUnit).GetIterator();
            for (var enter = true; property.NextVisible(enter); enter = false)
            {
                if (property.name == "m_Script") continue;
                var before = source.FindProperty(property.propertyPath);
                if (before == null || SerializedProperty.DataEquals(property, before)) continue;
                lines.Add(LabelOf(property) + ": " + ValueText(before) + " → " + ValueText(property));
            }
            if (mSourceVisual != null && mSourceVisual.UnitIcon != mIcon) lines.Add("アイコン: " + NameOf(mSourceVisual.UnitIcon) + " → " + NameOf(mIcon));
            if (mSourceVisual != null && mSourceVisual.UnitPortrait != mPortrait) lines.Add("立ち絵: " + NameOf(mSourceVisual.UnitPortrait) + " → " + NameOf(mPortrait));
            // 作成設定は編集元と同じファイルに入り、保存で上書きされる。無ければ既定値と比べる
            var settings = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(mSource)).OfType<PPUnitCreationSettings>().FirstOrDefault();
            var sourceScales = PPUnitCreationSettings.Complete(settings != null ? settings.Scales : PPUnitCreationSettings.DefaultScales);
            for (var i = 0; i < ChartAxisCount; i++)
            {
                if (!Mathf.Approximately(sourceScales[i], Scales[i])) lines.Add("基準値(" + StatNames[i] + "): " + sourceScales[i].ToString("0.##") + " → " + Scales[i].ToString("0.##"));
            }
            return lines;
        }

        public AnimationCurve GetCurve(int aIndex) => new SerializedObject(Unit).FindProperty(CurveFields[aIndex]).animationCurveValue;

        public float GetInitial(int aIndex) => new SerializedObject(Unit).FindProperty(BaseFields[aIndex]).floatValue;

        public float GetFinal(int aIndex) => GetInitial(aIndex) * Mathf.Max(1, GetCurve(aIndex).Evaluate(CurveEndLevel));

        public AnimationCurve GetBonusCurve() => new SerializedObject(Unit).FindProperty(BonusCurveField).animationCurveValue;

        public int GetBonusInitial() => new SerializedObject(Unit).FindProperty(BonusBaseField).intValue;

        // 終点レベルでのボーナスコインの枚数(丸める前)
        public float GetBonusFinal() => GetBonusInitial() * Mathf.Max(1, GetBonusCurve().Evaluate(CurveEndLevel));

        /* ヘルパー */

        // インスペクタに出す日本語の項目名。無ければ Unity の表示名
        private static string LabelOf(SerializedProperty aProperty)
        {
            for (var type = typeof(PPUnitDefinition); type != null; type = type.BaseType)
            {
                var label = type.GetField(aProperty.name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)?.GetCustomAttribute<LabelAttribute>();
                if (label != null) return label.Text;
            }
            return aProperty.displayName;
        }

        private static string ValueText(SerializedProperty aProperty) => aProperty.propertyType switch
        {
            SerializedPropertyType.Float => aProperty.floatValue.ToString("0.####"),
            SerializedPropertyType.Integer => aProperty.intValue.ToString(),
            SerializedPropertyType.Boolean => aProperty.boolValue ? "オン" : "オフ",
            SerializedPropertyType.String => aProperty.stringValue,
            SerializedPropertyType.Enum => aProperty.enumDisplayNames.ElementAtOrDefault(aProperty.enumValueIndex) ?? aProperty.intValue.ToString(),
            _ => "(内容が違う)",
        };

        private static string NameOf(UnityEngine.Object aObject) => aObject != null ? aObject.name : "なし";
    }

    public static class PPUnitDraftStore
    {
        /* 定数 */

        private const string DirectoryPath = "UserSettings/UnitCreator";

        /* 状態 */

        private static readonly Dictionary<string, PPUnitCreationDraft> mLoaded = new();

        /* プロパティ */

        public static string LastId => EditorPrefs.GetString(Application.dataPath + "/UnitCreator/LastId", "");

        /* 操作 */

        // 内部シリアライザーに所有オブジェクトを渡し、既存アセット参照は外部参照として残す
        public static void Save(PPUnitCreationDraft aDraft)
        {
            Directory.CreateDirectory(DirectoryPath);
            var objects = new List<UnityEngine.Object> { aDraft, aDraft.Unit };
            var path = GetPath(aDraft.DraftId);
            var temporary = path + ".tmp";
            InternalEditorUtility.SaveToSerializedFileAndForget(objects.ToArray(), temporary, true);
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
            if (mLoaded.TryGetValue(aDraft.DraftId, out var previous) && previous != null && previous != aDraft)
            {
                if (previous.Unit != null) UnityEngine.Object.DestroyImmediate(previous.Unit);
                UnityEngine.Object.DestroyImmediate(previous);
            }
            mLoaded[aDraft.DraftId] = aDraft;
            EditorPrefs.SetString(Application.dataPath + "/UnitCreator/LastId", aDraft.DraftId);
        }

        // ウィンドウが閉じていてもIDから復元できる
        public static PPUnitCreationDraft Load(string aId)
        {
            if (mLoaded.TryGetValue(aId, out var draft) && draft != null) return draft;
            var path = GetPath(aId);
            if (!File.Exists(path)) throw new InvalidOperationException("下書きが見つかりません: " + aId);
            var objects = InternalEditorUtility.LoadSerializedFileAndForget(path);
            draft = objects.OfType<PPUnitCreationDraft>().FirstOrDefault();
            if (draft == null || draft.Unit == null) throw new InvalidOperationException("下書きを復元できません: " + path);
            // ボーナスコインの曲線が無かったころの下書きは既定の曲線で読まれるため、終点レベルへそろえる
            draft.AlignBonusCurve();
            mLoaded[aId] = draft;
            return draft;
        }

        /* 問い合わせ */

        private static string GetPath(string aId)
        {
            if (!Guid.TryParseExact(aId, "N", out _)) throw new ArgumentException("不正な下書きIDです。");
            return DirectoryPath + "/" + aId + ".asset";
        }
    }
}
