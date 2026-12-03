/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPUnitCreationValidator.cs
 * @author hqrse
 * @date 2026/09/09
 * @brief 下書きの値・参照・保存先の共通検証
 * =====================================*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PPCore
{
    public sealed class PPUnitCreationValidation
    {
        /* 状態 */

        public List<string> Errors { get; } = new();
        public List<string> Warnings { get; } = new();
        public List<string> Paths { get; } = new();
        // 編集モードで未登録のため登録するカタログのパス
        public List<string> CatalogPaths { get; } = new();
        // 編集元が読み込み後に変わっているか。ウィンドウで開き直す手段を出すのに使う
        public bool IsSourceChanged { get; set; }

        /* プロパティ */

        public bool IsValid => Errors.Count == 0;
    }

    // 編集モードの保存で書き換える・作成するアセットのパス。検証（表示）と保存で同じものを使う
    public sealed class PPUnitEditPlan
    {
        /* 状態 */

        public string UnitPath { get; set; } = "";
        public string Folder { get; set; } = "";
        // 既存のビジュアル定義、または新規作成するパス。アイコン・立ち絵がなく既存もない場合は null（作らない）
        public string VisualPath { get; set; }
        public bool NewVisual { get; set; }

        /* プロパティ */

        public IEnumerable<string> NewPaths => new[] { NewVisual ? VisualPath : null }.Where(aPath => aPath != null);
        public IEnumerable<string> AllPaths => new[] { UnitPath, VisualPath }.Where(aPath => aPath != null);
    }

    public static class PPUnitCreationValidator
    {
        /* 操作 */

        public static string OutputFolder(PPUnitCreationDraft aDraft) => aDraft.Folder + "/" + aDraft.Unit.UnitId;

        // 新規のビジュアルは元ユニットと同じフォルダーへ「<ユニットID>_Visual」の名前で作る
        public static PPUnitEditPlan EditPlan(PPUnitCreationDraft aDraft)
        {
            var plan = new PPUnitEditPlan { UnitPath = aDraft.Source != null ? AssetDatabase.GetAssetPath(aDraft.Source) : "" };
            // 編集元が見つからない場合もパスの解決で例外にせず、検証のエラーとして返す
            if (!string.IsNullOrEmpty(plan.UnitPath)) plan.Folder = Path.GetDirectoryName(plan.UnitPath)?.Replace('\\', '/') ?? "";
            var id = aDraft.Unit.UnitId;
            if (aDraft.SourceVisual != null) plan.VisualPath = AssetDatabase.GetAssetPath(aDraft.SourceVisual);
            else if (aDraft.Icon != null || aDraft.Portrait != null)
            {
                plan.VisualPath = plan.Folder + "/" + id + "_Visual.asset";
                plan.NewVisual = true;
            }
            return plan;
        }

        // サブアセットの定義もID重複の確認対象に含める
        private static IEnumerable<T> LoadAll<T>() where T : UnityEngine.Object => AssetDatabase.FindAssets("t:" + typeof(T).Name)
            .Select(AssetDatabase.GUIDToAssetPath).Distinct().SelectMany(AssetDatabase.LoadAllAssetsAtPath).OfType<T>();

        /* 評価・判定 */

        // 検証は警告とエラーを分け、UIとMCPで同じ生成予定を返す
        public static PPUnitCreationValidation Validate(PPUnitCreationDraft aDraft)
        {
            var result = new PPUnitCreationValidation();
            var unit = aDraft.Unit;
            if (aDraft.IsCreated) result.Errors.Add("この下書きは生成済みです。");
            if (!IsSafeId(unit.UnitId)) result.Errors.Add("ユニットIDは有効なファイル名として入力してください。");
            if (string.IsNullOrWhiteSpace(unit.DisplayName)) result.Errors.Add("表示名を入力してください。");
            if (aDraft.IsEditing) ValidateEdit(aDraft, result);
            else
            {
                var folderValid = (aDraft.Folder == "Assets" || aDraft.Folder.StartsWith("Assets/", StringComparison.Ordinal))
                    && !aDraft.Folder.Split('/').Any(aPart => aPart == "." || aPart == ".." || string.IsNullOrWhiteSpace(aPart))
                    && !aDraft.Folder.Contains('\\') && AssetDatabase.IsValidFolder(aDraft.Folder);
                if (!folderValid) result.Errors.Add("保存先にはAssets配下の既存フォルダーを指定してください。");
                if (folderValid && IsSafeId(unit.UnitId))
                {
                    var folder = OutputFolder(aDraft);
                    if (Directory.Exists(folder) || File.Exists(folder) || File.Exists(folder + ".meta")) result.Errors.Add("生成先が既に存在します: " + folder);
                    result.Paths.Add(folder + "/" + unit.UnitId + ".asset");
                    result.Paths.Add(folder + "/" + unit.UnitId + "_Visual.asset");
                }
            }
            // 編集モードでは元ユニット・読み込んだビジュアル自身を重複の対象から除く
            if (LoadAll<UnitDefinition>().Any(aUnit => aUnit.UnitId == unit.UnitId && (!aDraft.IsEditing || aUnit != aDraft.Source))) result.Errors.Add("既存ユニットとIDが重複しています。");
            if (LoadAll<PPUnitVisualDefinition>().Any(aVisual => aVisual.UnitId == unit.UnitId && (!aDraft.IsEditing || aVisual != aDraft.SourceVisual)))
                result.Errors.Add(aDraft.IsEditing ? "同じユニットIDのビジュアル定義が読み込み時以外にもあります。重複を解消して開き直してください。" : "既存ビジュアルとIDが重複しています。");
            if (aDraft.CurveEndLevel < 1 || aDraft.CurveEndLevel > PPUnitCreationDraft.LevelLimit || aDraft.PreviewLevel < 1 || aDraft.PreviewLevel > PPUnitCreationDraft.LevelLimit)
                result.Errors.Add("レベルの範囲が不正です（曲線の終点レベル・プレビューレベルは1〜" + PPUnitCreationDraft.LevelLimit + "）。");
            for (var i = 0; i < PPUnitCreationDraft.StatNames.Length; i++) ValidateCurve(aDraft, i, result);
            ValidateBonusCurve(aDraft, result);
            ValidateAttackRange(new SerializedObject(unit), result);
            ValidateReference(aDraft.Icon, "アイコン", result);
            if (aDraft.Icon == null) result.Warnings.Add("アイコンが未設定です。");
            ValidateReference(aDraft.Portrait, "立ち絵", result);
            if (aDraft.Portrait == null) result.Warnings.Add("立ち絵が未設定です。");
            ValidateReference(aDraft.UnitCatalog, "ユニットカタログ", result);
            ValidateReference(aDraft.VisualCatalog, "ビジュアルカタログ", result);
            if (!aDraft.IsEditing && aDraft.UnitCatalog == null) result.Warnings.Add("ユニットはカタログへ登録されません。");
            if (!aDraft.IsEditing && aDraft.VisualCatalog == null) result.Warnings.Add("ビジュアルはカタログへ登録されません。IDから表示を解決するには登録が必要です。");
            ValidateMissingReferences(new SerializedObject(aDraft), result);
            ValidateMissingReferences(new SerializedObject(unit), result);
            return result;
        }

        // 編集モード固有の検証。元アセットの有無・ID と保存先の固定・読み込み後の変更・新規作成先の衝突を確かめる
        private static void ValidateEdit(PPUnitCreationDraft aDraft, PPUnitCreationValidation aResult)
        {
            var source = aDraft.Source;
            if (source == null)
            {
                aResult.Errors.Add("編集元のユニットが見つかりません: " + AssetDatabase.GUIDToAssetPath(aDraft.SourceGuid));
                return;
            }
            var plan = EditPlan(aDraft);
            if (aDraft.Unit.UnitId != source.UnitId) aResult.Errors.Add("編集モードではユニットIDを変更できません。");
            if (aDraft.Folder != plan.Folder) aResult.Errors.Add("編集モードでは保存先を変更できません。");
            aResult.IsSourceChanged = aDraft.IsSourceChanged;
            if (aResult.IsSourceChanged) aResult.Errors.Add("編集元のユニットまたはビジュアル定義が読み込み後に変更されています。開き直すか、入力を残して続けてください。");
            if (EditorUtility.IsDirty(source) || (aDraft.SourceVisual != null && EditorUtility.IsDirty(aDraft.SourceVisual)))
                aResult.Errors.Add("編集元に未保存の変更があります。File > Save Project で保存してから開き直してください。");
            foreach (var path in plan.NewPaths)
                if (File.Exists(path) || File.Exists(path + ".meta")) aResult.Errors.Add("作成先が既に存在します: " + path);
            if (plan.VisualPath == null) aResult.Warnings.Add("アイコン・立ち絵が未設定で既存のビジュアル定義もないため、ビジュアル定義は作成しません。");
            aResult.Paths.AddRange(plan.AllPaths);
            if (aDraft.UnitCatalog != null && !IsRegistered(aDraft.UnitCatalog, source)) aResult.CatalogPaths.Add(AssetDatabase.GetAssetPath(aDraft.UnitCatalog));
            if (aDraft.VisualCatalog != null && (plan.NewVisual || (aDraft.SourceVisual != null && !IsRegistered(aDraft.VisualCatalog, aDraft.SourceVisual))))
                aResult.CatalogPaths.Add(AssetDatabase.GetAssetPath(aDraft.VisualCatalog));
        }

        private static void ValidateCurve(PPUnitCreationDraft aDraft, int aIndex, PPUnitCreationValidation aResult)
        {
            var label = PPUnitCreationDraft.StatNames[aIndex];
            var initial = aDraft.GetInitial(aIndex);
            if (!IsFinite(initial) || initial < 0) aResult.Errors.Add(label + ": 初期値は有限の0以上の値が必要です。");
            if (aIndex == 0 && initial == 0) aResult.Warnings.Add("HPが0のユニットは戦闘開始時点で戦闘不能になります。");
            if (!IsFinite(aDraft.Scales[aIndex]) || aDraft.Scales[aIndex] <= 0) aResult.Errors.Add(label + ": チャート基準値は正の有限値が必要です。");
            ValidateCurveShape(aDraft, label, initial, aDraft.GetCurve(aIndex), aResult);
        }

        // 体の大きさと攻撃範囲の値を確かめる。手前に攻撃できない範囲があり長さが短いと、1 フレームで手前に入り込むことがある
        private static void ValidateAttackRange(SerializedObject aUnit, PPUnitCreationValidation aResult)
        {
            var body = aUnit.FindProperty("mBodyRadius").floatValue;
            var start = aUnit.FindProperty("mAttackRangeStart").floatValue;
            var end = aUnit.FindProperty("mAttackRangeEnd").floatValue;
            if (!IsFinite(body) || body < 0f) aResult.Errors.Add("体の大きさは有限の0以上の値が必要です。");
            if (!IsFinite(start) || !IsFinite(end) || start < 0f || end <= start) aResult.Errors.Add("攻撃範囲は、始まりが0以上、終わりが始まりより大きい値が必要です。");
            else if (start > 0f && end - start < 1f) aResult.Warnings.Add("攻撃範囲の長さが1未満です。手前の敵に攻撃できないユニットは、間合いに入る前に近づきすぎることがあります。");
        }

        private static void ValidateBonusCurve(PPUnitCreationDraft aDraft, PPUnitCreationValidation aResult)
        {
            const string label = "ボーナスコイン";
            var initial = aDraft.GetBonusInitial();
            if (initial < 0) aResult.Errors.Add(label + ": Lv1 の枚数は0以上が必要です。");
            ValidateCurveShape(aDraft, label, initial, aDraft.GetBonusCurve(), aResult);
        }

        // 曲線が 1〜終点レベルに張られ、倍率・接線が有限かを確かめ、途中の減少・終点超え・終点より先で伸びないことを警告する
        private static void ValidateCurveShape(PPUnitCreationDraft aDraft, string aLabel, float aInitial, AnimationCurve aCurve, PPUnitCreationValidation aResult)
        {
            var endLevel = aDraft.CurveEndLevel;
            if (aCurve == null || aCurve.length < (endLevel == 1 ? 1 : 2)) { aResult.Errors.Add(aLabel + ": 曲線のキーが不足しています。"); return; }
            var keys = aCurve.keys;
            if (keys[0].time != 1 || keys[0].value != 1 || keys[keys.Length - 1].time != endLevel)
                aResult.Errors.Add(aLabel + ": 曲線の始点・終点が不正です。");
            if (keys.Any(aKey => !IsFinite(aKey.time) || !IsFinite(aKey.value) || aKey.value < 1 || float.IsNaN(aKey.inTangent) || float.IsNaN(aKey.outTangent) || !IsFinite(aKey.inWeight) || !IsFinite(aKey.outWeight) || aKey.time < 1 || aKey.time > endLevel))
                aResult.Errors.Add(aLabel + ": キーの範囲・倍率・接線が不正です。");
            var end = aInitial * Mathf.Max(1, aCurve.Evaluate(endLevel));
            var previous = aInitial;
            var decreases = false;
            var overshoots = false;
            for (var level = 1; level <= Mathf.Clamp(endLevel, 1, PPUnitCreationDraft.LevelLimit); level++)
            {
                var value = aInitial * Mathf.Max(1, aCurve.Evaluate(level));
                if (!IsFinite(value)) { aResult.Errors.Add(aLabel + ": 評価結果が有限値ではありません。"); break; }
                decreases |= value < previous - 0.0001f;
                overshoots |= value > end + 0.0001f;
                previous = value;
            }
            if (decreases) aResult.Warnings.Add(aLabel + ": 途中レベルで値が減少します。");
            if (overshoots) aResult.Warnings.Add(aLabel + ": 途中レベルで終点レベル時の値を超えます。");
            // 終点より先は最後の区間の傾きで延びる。平らな曲線(倍率がずっと 1)は意図どおりなので警告しない
            if (keys.Length >= 2 && keys[keys.Length - 1].value > 1 + 0.0001f && keys[keys.Length - 1].value <= keys[keys.Length - 2].value + 0.0001f)
                aResult.Warnings.Add(aLabel + ": 最後の区間が伸びていないため、終点レベルより上では値が増えません。");
        }

        private static void ValidateReference(UnityEngine.Object aObject, string aLabel, PPUnitCreationValidation aResult)
        {
            if (aObject != null && (!EditorUtility.IsPersistent(aObject) || string.IsNullOrEmpty(AssetDatabase.GetAssetPath(aObject))))
                aResult.Errors.Add(aLabel + ": 保存済みのアセットを選択してください。");
        }

        private static void ValidateMissingReferences(SerializedObject aObject, PPUnitCreationValidation aResult)
        {
            var property = aObject.GetIterator();
            while (property.Next(true))
            {
                if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == null && property.objectReferenceInstanceIDValue != 0)
                    aResult.Errors.Add("参照切れ: " + property.propertyPath);
                if (property.propertyType == SerializedPropertyType.Float && !IsFinite(property.floatValue))
                    aResult.Errors.Add("有限値ではありません: " + property.propertyPath);
            }
        }

        /* 問い合わせ */

        public static bool IsFinite(float aValue) => !float.IsNaN(aValue) && !float.IsInfinity(aValue);

        // ファイル名として使えないIDは置換せず、入力へ返す
        public static bool IsSafeId(string aId) => !string.IsNullOrWhiteSpace(aId)
            && aId == aId.Trim() && aId != "." && aId != ".." && !aId.EndsWith(".")
            && aId.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !aId.Contains('/') && !aId.Contains('\\')
            && !new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" }.Contains(aId.Split('.')[0].ToUpperInvariant());

        // カタログに登録済みか。登録済みなら保存時に何もしない
        public static bool IsRegistered(ScriptableObject aCatalog, UnityEngine.Object aItem)
        {
            var items = new SerializedObject(aCatalog).FindProperty("mItems");
            for (var i = 0; i < items.arraySize; i++)
                if (items.GetArrayElementAtIndex(i).objectReferenceValue == aItem) return true;
            return false;
        }
    }
}
