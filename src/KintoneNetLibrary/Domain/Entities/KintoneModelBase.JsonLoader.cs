using System.Collections;
using System.Reflection;
using System.Text.Json;
using KintoneNetLibrary.Domain.Enums;

namespace KintoneNetLibrary.Domain.Entities;

/// <summary>
/// Kintoneのレコードモデルの基底クラス（JSON読み込み機能）
/// </summary>
public abstract partial class KintoneModelBase<TSelf> : KintoneModelHookBase where TSelf : KintoneModelBase<TSelf>, new() {
    /// <summary>
    /// 基底クラスのシステムフィールドのプロパティと、kintone の応答に含まれるフィールドの種類（type）の対応
    /// </summary>
    /// <remarks>これらの種類のフィールドは 1 つのアプリに 1 つだけ存在する。</remarks>
    private static readonly (string PropertyName, string KintoneType, KintoneFieldType FieldType)[] _systemFields = [
        (nameof(Revision), "__REVISION__", KintoneFieldType.Revision),
        (nameof(CreatedTime), "CREATED_TIME", KintoneFieldType.DateTime),
        (nameof(UpdatedTime), "UPDATED_TIME", KintoneFieldType.DateTime),
        (nameof(CreatedBy), "CREATOR", KintoneFieldType.CreatedBy),
        (nameof(UpdatedBy), "MODIFIER", KintoneFieldType.UpdatedBy),
        (nameof(Status), "STATUS", KintoneFieldType.Status),
        (nameof(Assignee), "STATUS_ASSIGNEE", KintoneFieldType.Assignee),
    ];

    /// <summary>
    /// JSONからフィールドマップを読み込み、モデルのプロパティに値をセットします。
    /// このメソッドは、Kintone APIから取得したJSONレスポンスをモデルに変換するために使用されます。
    /// フィールドマップは、フィールドコードをキー、JsonElementを値とする辞書形式で提供されます。
    /// 特殊フィールド '$id' はRecordIdプロパティにマッピングされます。
    /// リビジョン・作成者・作成日時・更新者・更新日時・ステータス・作業者は、ConvertDictionary のフィールドコードまたはフィールドの種類から読み込みます。
    /// サブテーブルフィールドは、サブテーブルアイテムのリストとして処理されます。
    /// その他のフィールドは、KintoneValueConverterを使用して適切なC#型に変換されます。
    /// </summary>
    /// <param name="fieldMap"></param>
    public void LoadFromJsonDictionary(Dictionary<string, JsonElement> fieldMap) {
        // 特殊フィールド '$id' → RecordId にセット
        if (fieldMap.TryGetValue("$id", out var idElement)) {
            if (idElement.TryGetProperty("value", out var idValue)) {
                this.RecordId = idValue.GetString();
            }
        }

        // 属性やプロパティ名で対応するフィールドがある場合は、後続の処理でそちらの値を優先する
        this.LoadSystemFields(fieldMap);

        foreach (var prop in this.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)) {
            var attr = prop.GetCustomAttribute<KintoneItemAttribute>();

            if (attr?.IsDownload == false) {
                continue;
            }

            var fieldCode = attr?.ResolveFieldCode(prop) ?? prop.Name;
            if (!fieldMap.TryGetValue(fieldCode, out var fieldElement)) {
                continue;
            }

            bool isSubTable = IsSubTableProperty(prop, attr);
            if (isSubTable) {
                if (!fieldElement.TryGetProperty("value", out var subTableArray)) {
                    continue;
                }

                var listInstance = (IList)Activator.CreateInstance(prop.PropertyType)!;
                var itemType = prop.PropertyType.GetGenericArguments().First();

                foreach (var row in subTableArray.EnumerateArray()) {
                    if (!row.TryGetProperty("value", out var rowValue)) {
                        continue;
                    }

                    var subItem = (KintoneSubTableBase)Activator.CreateInstance(itemType)!;
                    var rowDict = new Dictionary<string, JsonElement>();

                    foreach (var field in rowValue.EnumerateObject()) {
                        rowDict[field.Name] = field.Value;
                    }

                    subItem.LoadFromJsonDictionary(rowDict);

                    // 更新時に既存の行として送信できるよう、行 Id を保持する
                    if (row.TryGetProperty("id", out var rowId) && rowId.ValueKind == JsonValueKind.String) {
                        subItem.Id = rowId.GetString()!;
                    }

                    listInstance.Add(subItem);
                }

                prop.SetValue(this, listInstance);
                continue;
            }

            // 通常フィールド
            if (!fieldElement.TryGetProperty("value", out var valueElement)) {
                continue;
            }

            var fieldType = attr?.FieldType ?? KintoneFieldType.Unknown;
            var value = KintoneValueConverter.ConvertToCSharp(valueElement, fieldType, prop.PropertyType);

            if (value != null) {
                prop.SetValue(this, value);
            }
        }
    }

    /// <summary>
    /// システムフィールドの値を、基底クラスのプロパティに読み込みます。
    /// </summary>
    /// <param name="fieldMap">フィールドコードをキー、JsonElementを値とする辞書</param>
    private void LoadSystemFields(Dictionary<string, JsonElement> fieldMap) {
        foreach (var (propertyName, kintoneType, fieldType) in _systemFields) {
            // 派生クラスでオーバーライドされている場合は、その属性の指定に従う
            var baseProp = typeof(KintoneModelBase<TSelf>).GetProperty(propertyName)!;
            var overrideProp = this.GetType()
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(p => p.Name == propertyName && p.GetMethod?.GetBaseDefinition() == baseProp.GetMethod?.GetBaseDefinition());
            if (overrideProp?.GetCustomAttribute<KintoneItemAttribute>()?.IsDownload == false) {
                continue;
            }

            if (!this.TryFindSystemField(fieldMap, propertyName, kintoneType, out var fieldElement) ||
                !fieldElement.TryGetProperty("value", out var valueElement)) {
                continue;
            }

            var value = KintoneValueConverter.ConvertToCSharp(valueElement, fieldType, baseProp.PropertyType);
            if (value != null) {
                baseProp.SetValue(this, value);
            }
        }
    }

    /// <summary>
    /// システムフィールドを、ConvertDictionary のフィールドコード、フィールドの種類の順に探します。
    /// </summary>
    /// <param name="fieldMap">フィールドコードをキー、JsonElementを値とする辞書</param>
    /// <param name="propertyName">対応するプロパティ名</param>
    /// <param name="kintoneType">kintone のフィールドの種類</param>
    /// <param name="fieldElement">見つかったフィールド</param>
    /// <returns>見つかった場合はtrue、それ以外はfalse</returns>
    private bool TryFindSystemField(Dictionary<string, JsonElement> fieldMap, string propertyName, string kintoneType, out JsonElement fieldElement) {
        foreach (var converter in this.ConvertDictionary) {
            if (converter.PropertyName != propertyName || converter.ConvertDirection == NameConverter.Direction.Send) {
                continue;
            }

            // 同じフィールドコードを別の種類のフィールドに使っている場合は対象にしない
            if (fieldMap.TryGetValue(converter.ItemName, out fieldElement) &&
                (GetKintoneType(fieldElement) is not { } actualType || actualType == kintoneType)) {
                return true;
            }
        }

        // フィールドコードは変更でき、既定値も言語によって異なるため、種類でも探す
        foreach (var element in fieldMap.Values) {
            if (GetKintoneType(element) == kintoneType) {
                fieldElement = element;
                return true;
            }
        }

        fieldElement = default;
        return false;
    }

    /// <summary>
    /// kintone の応答に含まれるフィールドの種類（type）を取得します。
    /// </summary>
    /// <param name="fieldElement">フィールドのJSON</param>
    /// <returns>フィールドの種類。含まれない場合はnull</returns>
    private static string? GetKintoneType(JsonElement fieldElement) {
        return fieldElement.ValueKind == JsonValueKind.Object &&
            fieldElement.TryGetProperty("type", out var type) &&
            type.ValueKind == JsonValueKind.String ? type.GetString() : null;
    }

    /// <summary>
    /// プロパティがサブテーブルかどうかを判定するヘルパーメソッド
    /// </summary>
    /// <param name="prop">判定対象のプロパティ情報</param>
    /// <param name="attr">プロパティに付与されたKintoneItemAttribute</param>
    /// <returns>サブテーブルであればtrue、それ以外はfalse</returns>
    private static bool IsSubTableProperty(PropertyInfo prop, KintoneItemAttribute? attr) {
        if (attr != null && attr.FieldType == KintoneFieldType.SubTable) { return true; }

        if ((attr == null || attr.FieldType == KintoneFieldType.Unknown) &&
            prop.PropertyType.IsGenericType &&
            prop.PropertyType.GetGenericTypeDefinition() == typeof(IList<>)) {

            var itemType = prop.PropertyType.GetGenericArguments().First();
            return typeof(KintoneSubTableBase).IsAssignableFrom(itemType);
        }

        return false;
    }

}