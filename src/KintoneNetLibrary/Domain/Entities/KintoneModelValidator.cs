using System.Collections;
using System.Net.Mail;
using System.Reflection;
using KintoneNetLibrary.Domain.Enums;
using KintoneNetLibrary.Domain.Interfaces;

namespace KintoneNetLibrary.Domain.Entities;

/// <summary>
/// Kintone モデルのバリデーションを行うヘルパークラス
/// </summary>
public static class KintoneModelValidator {
    /// <summary>
    /// モデルの構造を検証します
    /// </summary>
    /// <typeparam name="T">検証対象のモデルの型</typeparam>
    /// <param name="model">検証対象のモデル</param>
    /// <param name="errors">検証エラーのリスト</param>
    /// <param name="bulk">一括検証対象のモデルのリスト</param>
    /// <returns>検証結果（エラーがなければtrue、エラーがあればfalse）</returns>
    public static bool TryValidateModelStructure<T>(T model, out List<string> errors, IList<T>? bulk = null)
        where T : KintoneModelBase<T>, new() {
        errors = [];

        try {
            ValidateKeyIntegrity(model);
        } catch (Exception ex) {
            errors.Add(ex.Message);
        }

        try {
            ValidateStructuredFields(model);
        } catch (Exception ex) {
            errors.Add(ex.Message);
        }

        if (bulk != null) {
            try {
                ValidateKeyValueUniqueness(bulk);
            } catch (Exception ex) {
                errors.Add(ex.Message);
            }
        }

        try {
            ValidateRequiredFields(model);
        } catch (Exception ex) {
            errors.Add(ex.Message);
        }

        return errors.Count == 0;
    }

    /// <summary>
    /// モデルのキー整合性を検証します
    /// </summary>
    /// <typeparam name="T">検証対象のモデルの型</typeparam>
    /// <param name="model">検証対象のモデル</param>
    /// <exception cref="InvalidOperationException">キー整合性が不正な場合にスローされます</exception>
    public static void ValidateKeyIntegrity<T>(T model) where T : KintoneModelBase<T>, new() {
        // 1. IsKey プロパティの重複チェック
        var keyProps = GetKeyProperties<T>();

        if (keyProps.Count > 1) {
            throw new InvalidOperationException(
                $"モデル '{typeof(T).Name}' には IsKey が複数あります（{string.Join(", ", keyProps.Select(p => p.Name))}）"
            );
        }

        if (!string.IsNullOrWhiteSpace(model.RecordId)) {
            // RecordId が指定されている場合は IsKeyは不要
            return;
        }

        if (keyProps.Count == 0) {
            throw new InvalidOperationException("IsKey 属性付きのプロパティが見つかりません。");
        }

        // 2. 値の未設定チェック
        var keyProp = keyProps[0];
        var value = keyProp.GetValue(model);
        if (value == null || (value is string s && string.IsNullOrWhiteSpace(s))) {
            throw new InvalidOperationException(
                $"'{keyProp.Name}' は更新キーですが、値が未設定です。"
            );
        }
    }

    /// <summary>
    /// モデルのキー値の一意性を検証します
    /// </summary>
    /// <typeparam name="T">検証対象のモデルの型</typeparam>
    /// <param name="models">検証対象のモデルのリスト</param>
    /// <exception cref="InvalidOperationException">キー値の重複が存在する場合にスローされます</exception>
    public static void ValidateKeyValueUniqueness<T>(IList<T> models) where T : KintoneModelBase<T>, new() {
        var keyProp = GetKeyProperties<T>().FirstOrDefault();

        if (keyProp == null) {
            return; // キーなし → チェック不要
        }

        var duplicateKeys = models
            .Where(m => keyProp.GetValue(m) != null)
            .GroupBy(m => keyProp.GetValue(m))
            .Where(g => g.Count() > 1)
            .Select(g => g.Key?.ToString())
            .ToList();

        if (duplicateKeys.Count != 0) {
            throw new InvalidOperationException($"同じキー値が複数存在します: {string.Join(", ", duplicateKeys)}");
        }
    }

    /// <summary>
    /// リンクフィールドの値を検証します
    /// </summary>
    /// <typeparam name="T">検証対象のモデルの型</typeparam>
    /// <param name="model">検証対象のモデル</param>
    /// <exception cref="InvalidOperationException">リンクフィールドの値が不正な場合にスローされます</exception>
    public static void ValidateLinkFields<T>(T model) where T : KintoneModelBase<T>, new() {
        var props = typeof(T).GetProperties();

        foreach (var prop in props) {
            var attr = prop.GetCustomAttribute<KintoneItemAttribute>();
            if (attr == null) {
                continue;
            }

            var value = prop.GetValue(model) as string;
            if (string.IsNullOrWhiteSpace(value)) {
                continue; // 空は許容（必要なら Required チェックと組み合わせ）
            }

            switch (attr.FieldType) {
                case KintoneFieldType.LinkUrl:
                    if (!value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                        !value.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) {
                        throw new InvalidOperationException($"'{prop.Name}' は URL として無効です: {value}");
                    }
                    break;

                case KintoneFieldType.LinkTelephone:
                    if (!System.Text.RegularExpressions.Regex.IsMatch(value, @"^\+?[0-9\-() ]+$")) {
                        throw new InvalidOperationException($"'{prop.Name}' は電話番号として無効です: {value}");
                    }
                    break;

                case KintoneFieldType.LinkEmail:
                    try {
                        var addr = new MailAddress(value);
                    } catch {
                        throw new InvalidOperationException($"'{prop.Name}' はメールアドレスとして無効です: {value}");
                    }
                    break;
            }
        }
    }

    /// <summary>
    /// モデルの構造化フィールドを検証します
    /// </summary>
    /// <typeparam name="T">検証対象のモデルの型</typeparam>
    /// <param name="model">検証対象のモデル</param>
    /// <exception cref="InvalidOperationException">構造化フィールドの値が不正な場合にスローされます</exception>
    public static void ValidateStructuredFields<T>(T model) where T : KintoneModelBase<T>, new() {
        var props = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance);

        foreach (var prop in props) {
            var attr = prop.GetCustomAttribute<KintoneItemAttribute>();
            if (attr == null) { continue; }

            var value = prop.GetValue(model);

            switch (attr.FieldType) {
                case KintoneFieldType.File:
                    if (value == null) {
                        throw new InvalidOperationException($"File型フィールド '{prop.Name}' の値が null です。空でも IList<KintoneFile> として初期化してください。");
                    }

                    if (value is not IList<KintoneFile>) {
                        throw new InvalidOperationException($"File型フィールド '{prop.Name}' は IList<KintoneFile> 型として定義してください。現在の型: {value.GetType().FullName}");
                    }
                    break;

                case KintoneFieldType.CheckBox:
                case KintoneFieldType.MultiSelect:
                case KintoneFieldType.Category:
                    if (value == null) {
                        throw new InvalidOperationException($"複数選択型フィールド '{prop.Name}' の値が null です。空でも IList<string> として初期化してください。");
                    }

                    if (value is not IList<string>) {
                        throw new InvalidOperationException($"フィールド '{prop.Name}' は IList<string> 型として定義してください。現在の型: {value.GetType().FullName}");
                    }
                    break;

                case KintoneFieldType.UserSelect:
                case KintoneFieldType.OrganizationSelect:
                case KintoneFieldType.GroupSelect:
                    if (value == null) {
                        throw new InvalidOperationException($"ユーザー・組織・グループ選択型フィールド '{prop.Name}' の値が null です。空でも IList<KintoneUser> として初期化してください。");
                    }

                    // List<KintoneGroup> と List<KintoneOrganization> も許容する
                    if (value is not IEnumerable<KintoneUser>) {
                        throw new InvalidOperationException($"フィールド '{prop.Name}' は IList<KintoneUser> 型として定義してください。現在の型: {value.GetType().FullName}");
                    }
                    break;

                case KintoneFieldType.SubTable:
                    if (!IsValidSubTableType(prop.PropertyType)) {
                        throw new InvalidOperationException(
                            $"サブテーブル '{prop.Name}' は List<T> 型で定義する必要があります。現在の型: {prop.PropertyType.FullName}");
                    }

                    // Row 型を取得
                    var rowType = prop.PropertyType.GetGenericArguments()[0];

                    // Row 型が KintoneSubTableBase を継承しているかチェック
                    if (!typeof(KintoneSubTableBase).IsAssignableFrom(rowType)) {
                        throw new InvalidOperationException($"サブテーブル '{prop.Name}' の行型 '{rowType.Name}' は KintoneSubTableBase を継承していません。");
                    }

                    // Row 内のフィールドを検証
                    ValidateSubTableRowStructure(rowType);
                    break;
            }
        }
    }

    /// <summary>
    /// モデルの必須フィールドが適切に設定されているか検証します
    /// </summary>
    /// <typeparam name="T">検証対象のモデルの型</typeparam>
    /// <param name="model">検証対象のモデル</param>
    /// <exception cref="InvalidOperationException">必須フィールドの値が未設定の場合にスローされます</exception>
    public static void ValidateRequiredFields<T>(T model) where T : KintoneModelBase<T>, new() {
        var props = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance);

        foreach (var prop in props) {
            var attr = prop.GetCustomAttribute<KintoneItemAttribute>();
            if (attr == null || !attr.IsRequired) { continue; }

            var value = prop.GetValue(model);

            if (value == null || (value is string s && string.IsNullOrWhiteSpace(s))) {
                throw new InvalidOperationException($"必須フィールド '{prop.Name}' の値が未設定です。");
            }
        }
    }

    /// <summary>
    /// 送信する値が未設定の必須フィールドを、サブテーブルの行の中も含めてすべて取得します
    /// </summary>
    /// <remarks>
    /// 公開している <see cref="ValidateRequiredFields{T}(T)"/> は、利用者への影響を避けるため判定を変えず、このメソッドと分けている
    /// </remarks>
    /// <param name="model">検証対象のモデル</param>
    /// <param name="isUpdate">更新かどうか。更新では null を「値を変更しない」とみなし、未設定として扱わない</param>
    /// <returns>未設定のフィールドを表す文字列のリスト</returns>
    internal static List<string> FindMissingRequiredFields(object model, bool isUpdate) {
        var missing = new List<string>();

        foreach (var prop in model.GetType().GetProperties()) {
            var attr = prop.GetCustomAttribute<KintoneItemAttribute>();
            // 送信しないフィールドは対象外
            if (attr == null || !attr.IsUpload) { continue; }

            var fieldCode = attr.ResolveFieldCode(prop);
            var value = prop.GetValue(model);

            if (attr.IsRequired && IsMissingValue(value, allowNull: isUpdate)) {
                missing.Add($"'{fieldCode}'");
            }

            if (attr.FieldType == KintoneFieldType.SubTable && value is IEnumerable<KintoneSubTableBase> rows) {
                foreach (var (row, index) in rows.Select((row, index) => (row, index))) {
                    // 行 Id がない行は新しい行として追加されるため、更新でも登録と同じ判定にする
                    var isExistingRow = isUpdate && !string.IsNullOrEmpty(row.Id);
                    missing.AddRange(FindMissingRequiredFields(row, isExistingRow).Select(field => $"'{fieldCode}' の {index + 1} 行目の {field}"));
                }
            }
        }

        return missing;
    }

    /// <summary>
    /// 必須フィールドの値が未設定かどうかを、送信する値で判定します
    /// </summary>
    /// <param name="value">プロパティの値</param>
    /// <param name="allowNull">null を許可するかどうか</param>
    /// <returns>未設定の場合はtrue、それ以外はfalse</returns>
    private static bool IsMissingValue(object? value, bool allowNull) {
        // 値のない KintoneDateTime などは null として送信される
        var sendValue = value is IKintoneFieldConverter converter ? converter.ToJson() : value;

        return sendValue switch {
            null => !allowNull,
            string s => string.IsNullOrWhiteSpace(s),
            IEnumerable items => !items.Cast<object?>().Any(),
            _ => false
        };
    }

    /// <summary>
    /// サブテーブル型のプロパティかどうかを判定します
    /// </summary>
    /// <param name="type">判定対象の型</param>
    /// <returns>サブテーブル型の場合はtrue、それ以外はfalse</returns>
    private static bool IsValidSubTableType(Type type) {
        return type.IsGenericType &&
               type.GetGenericTypeDefinition() == typeof(List<>);
    }

    /// <summary>
    /// モデルのキー属性付きプロパティを取得します
    /// </summary>
    /// <typeparam name="T">検証対象のモデルの型</typeparam>
    /// <returns>キー属性付きプロパティのリスト</returns>
    private static List<PropertyInfo> GetKeyProperties<T>() {
        return [.. typeof(T)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetCustomAttribute<KintoneItemAttribute>()?.IsKey == true)];
    }

    /// <summary>
    /// サブテーブルの行の構造を検証します
    /// </summary>
    /// <param name="rowType">サブテーブルの行の型</param>
    /// <exception cref="InvalidOperationException">構造が不正な場合にスローされます</exception>
    private static void ValidateSubTableRowStructure(Type rowType) {
        var props = rowType.GetProperties(BindingFlags.Public | BindingFlags.Instance);

        foreach (var prop in props) {
            var attr = prop.GetCustomAttribute<KintoneItemAttribute>();
            if (attr == null) {
                continue;
            }

            // SubTable 内の構造化フィールドも再帰的にチェック
            switch (attr.FieldType) {
                case KintoneFieldType.File:
                    if (!typeof(IList<KintoneFile>).IsAssignableFrom(prop.PropertyType)) {
                        throw new InvalidOperationException(
                            $"サブテーブル行 '{rowType.Name}' の File フィールド '{prop.Name}' は IList<KintoneFile> 型である必要があります。");
                    }
                    break;

                case KintoneFieldType.CheckBox:
                case KintoneFieldType.MultiSelect:
                case KintoneFieldType.Category:
                    if (!typeof(IList<string>).IsAssignableFrom(prop.PropertyType)) {
                        throw new InvalidOperationException(
                            $"サブテーブル行 '{rowType.Name}' の複数選択フィールド '{prop.Name}' は IList<string> 型である必要があります。");
                    }
                    break;

                case KintoneFieldType.UserSelect:
                    if (!typeof(IList<KintoneUser>).IsAssignableFrom(prop.PropertyType)) {
                        throw new InvalidOperationException(
                            $"サブテーブル行 '{rowType.Name}' のユーザー選択フィールド '{prop.Name}' は IList<KintoneUser> 型である必要があります。");
                    }
                    break;

                case KintoneFieldType.OrganizationSelect:
                    if (!typeof(IList<KintoneOrganization>).IsAssignableFrom(prop.PropertyType)) {
                        throw new InvalidOperationException(
                            $"サブテーブル行 '{rowType.Name}' の組織選択フィールド '{prop.Name}' は IList<KintoneOrganization> 型である必要があります。");
                    }
                    break;

                case KintoneFieldType.GroupSelect:
                    if (!typeof(IList<KintoneGroup>).IsAssignableFrom(prop.PropertyType)) {
                        throw new InvalidOperationException(
                            $"サブテーブル行 '{rowType.Name}' のグループ選択フィールド '{prop.Name}' は IList<KintoneGroup> 型である必要があります。");
                    }
                    break;

                case KintoneFieldType.SubTable:
                    throw new InvalidOperationException(
                        $"サブテーブルの中にサブテーブル '{prop.Name}' は定義できません。");
            }
        }
    }
}
