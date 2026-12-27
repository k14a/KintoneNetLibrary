using System.Globalization;
using System.Text.Json;
using KintoneNetLibrary.Domain.Enums;

namespace KintoneNetLibrary.Domain.Entities;

/// <summary>
/// Kintoneのフィールド値をC#の型に変換するためのユーティリティクラス
/// </summary>
public static class KintoneValueConverter {
    /// <summary>
    /// ユーザー・グループ・組織の code / name を読み込むためのオプション（kintone のキーは小文字）
    /// </summary>
    private static readonly JsonSerializerOptions _codeNameOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// Kintoneのフィールド値をC#の型に変換します。
    /// </summary>
    /// <param name="valueElement">Kintoneのフィールド値を表すJsonElement</param>
    /// <param name="fieldType">Kintoneのフィールドタイプ</param>
    /// <param name="targetType">変換先のC#の型</param>
    /// <param name="jsonOptions">JSONシリアライズオプション（省略時はデフォルト設定を使用）</param>
    /// <returns>変換されたC#のオブジェクト</returns>
    /// <exception cref="NotSupportedException">サポートされていない変換が要求された場合にスローされます</exception>
    public static object? ConvertToCSharp(JsonElement valueElement, KintoneFieldType fieldType, Type targetType, System.Text.Json.JsonSerializerOptions? jsonOptions = null) {
        if (valueElement.ValueKind == JsonValueKind.Null) {
            return null;
        }

        static bool IsStringListType(Type t) => t == typeof(IEnumerable<string>) || t == typeof(List<string>);

        string? str = valueElement.ValueKind == JsonValueKind.String ? valueElement.GetString() : null;

        // --- 日付型（DateTime / DateOnly / TimeOnly） ---
        if (fieldType is KintoneFieldType.DateTime or KintoneFieldType.Date or KintoneFieldType.Time) {
            return (targetType, fieldType) switch {
                // --- KintoneDateTime 型への変換 ---
                (Type t, KintoneFieldType.DateTime) when t == typeof(KintoneDateTime) => new KintoneDateTime(str, KintoneFieldType.DateTime),
                (Type t, KintoneFieldType.Date) when t == typeof(KintoneDateTime) => new KintoneDateTime(str, KintoneFieldType.Date),
                (Type t, KintoneFieldType.Date) when t == typeof(KintoneDateOnly) => new KintoneDateOnly(str),
                (Type t, KintoneFieldType.Time) when t == typeof(KintoneTimeOnly) => new KintoneTimeOnly(str, KintoneFieldType.Time),

                // --- DateTime 型（従来互換） ---
                (Type t, KintoneFieldType.DateTime) when t == typeof(DateTime) => DateTime.TryParse(str, out var dt) ? dt : DateTime.MinValue,
                (Type t, KintoneFieldType.DateTime) when t == typeof(DateTime?) => DateTime.TryParse(str, out var dt) ? dt : null,

                // --- DateOnly 型 ---
                (Type t, KintoneFieldType.Date) when t == typeof(DateOnly) => DateOnly.TryParse(str, out var d) ? d : DateOnly.MinValue,
                (Type t, KintoneFieldType.Date) when t == typeof(DateOnly?) => DateOnly.TryParse(str, out var d) ? d : null,

                // --- TimeOnly 型 ---
                (Type t, KintoneFieldType.Time) when t == typeof(TimeOnly) => TimeOnly.TryParse(str, out var to) ? to : TimeOnly.MinValue,
                (Type t, KintoneFieldType.Time) when t == typeof(TimeOnly?) => TimeOnly.TryParse(str, out var to) ? to : null,
                _ => throw new NotSupportedException($"{fieldType} の値を {targetType.Name} に変換することはできません。")
            };
        }

        if (fieldType == KintoneFieldType.SubTable && valueElement.ValueKind == JsonValueKind.Array) {
            if (valueElement.GetArrayLength() == 0) { return Activator.CreateInstance(targetType); }
            Type elementType = targetType.GetGenericArguments()[0];

            var list = new List<object>();

            foreach (var row in valueElement.EnumerateArray()) {
                var raw = row.GetProperty("value").GetRawText();

                var detail = JsonSerializer.Deserialize(raw, elementType, jsonOptions);
                if (detail != null) {
                    list.Add(detail);
                }
            }

            return list;
        }

        // --- 通常型 ---
        return (targetType, valueElement.ValueKind) switch {
            (Type t, JsonValueKind.String) when t == typeof(string) => str,
            (Type t, JsonValueKind.String) when t == typeof(int) => int.TryParse(str, out var i) ? i : 0,
            (Type t, JsonValueKind.String) when t == typeof(int?) => int.TryParse(str, out var i) ? i : null,
            (Type t, JsonValueKind.Number) when t == typeof(int) => valueElement.TryGetInt32(out var i) ? i : 0,
            (Type t, JsonValueKind.Number) when t == typeof(int?) => valueElement.TryGetInt32(out var i) ? i : null,
            (Type t, JsonValueKind.String) when t == typeof(decimal) => TryParseDecimal(str, out var d) ? d : 0m,
            (Type t, JsonValueKind.String) when t == typeof(decimal?) => TryParseDecimal(str, out var d) ? d : null,
            (Type t, JsonValueKind.Number) when t == typeof(decimal) => valueElement.TryGetDecimal(out var d) ? d : 0m,
            (Type t, JsonValueKind.Number) when t == typeof(decimal?) => valueElement.TryGetDecimal(out var d) ? d : null,
            (Type t, JsonValueKind.Object) when t == typeof(KintoneUser) => JsonSerializer.Deserialize<KintoneUser>(valueElement.GetRawText(), _codeNameOptions),
            // 作業者のように配列で返るフィールドを単一のユーザーで受け取る場合は、先頭のユーザーを使う
            (Type t, JsonValueKind.Array) when t == typeof(KintoneUser) => valueElement.EnumerateArray()
                .Select(u => JsonSerializer.Deserialize<KintoneUser>(u.GetRawText(), _codeNameOptions))
                .FirstOrDefault(),
            (Type t, JsonValueKind.Object) when t == typeof(KintoneGroup) => JsonSerializer.Deserialize<KintoneGroup>(valueElement.GetRawText(), _codeNameOptions),
            (Type t, JsonValueKind.Object) when t == typeof(KintoneOrganization) => JsonSerializer.Deserialize<KintoneOrganization>(valueElement.GetRawText(), _codeNameOptions),
            (Type t, JsonValueKind.Array) when IsStringListType(t) => valueElement.EnumerateArray().Select(e => e.GetString()!).ToList(),
            (Type t, JsonValueKind.Array) when typeof(IList<KintoneFile>).IsAssignableFrom(t) =>
                valueElement.EnumerateArray()
                    .Select(f => new KintoneFile {
                        ContentType = f.GetProperty("contentType").GetString() ?? "",
                        FileKey = f.GetProperty("fileKey").GetString() ?? "",
                        Name = f.GetProperty("name").GetString() ?? "",
                        Size = long.TryParse(f.GetProperty("size").GetString(), out var size) ? size : 0
                    }).ToList(),
            (Type t, JsonValueKind.Array) when t == typeof(List<Dictionary<string, JsonElement>>) =>
                valueElement.EnumerateArray()
                    .Select(row => row.GetProperty("value").EnumerateObject().ToDictionary(p => p.Name, p => p.Value))
                    .ToList(),
            // グループと組織は KintoneUser の派生クラスで、List<KintoneGroup> なども IEnumerable<KintoneUser> に代入できるため、先に判定する
            (Type t, JsonValueKind.Array) when typeof(IEnumerable<KintoneGroup>).IsAssignableFrom(t) =>
                valueElement.EnumerateArray()
                    .Select(u => new KintoneGroup {
                        Code = u.GetProperty("code").GetString() ?? "",
                        Name = u.GetProperty("name").GetString() ?? ""
                    }).ToList(),
            (Type t, JsonValueKind.Array) when typeof(IEnumerable<KintoneOrganization>).IsAssignableFrom(t) =>
                valueElement.EnumerateArray()
                    .Select(u => new KintoneOrganization {
                        Code = u.GetProperty("code").GetString() ?? "",
                        Name = u.GetProperty("name").GetString() ?? ""
                    }).ToList(),
            (Type t, JsonValueKind.Array) when typeof(IEnumerable<KintoneUser>).IsAssignableFrom(t) =>
                valueElement.EnumerateArray()
                    .Select(u => new KintoneUser {
                        Code = u.GetProperty("code").GetString() ?? "",
                        Name = u.GetProperty("name").GetString() ?? ""
                    }).ToList(),
            _ => throw new NotSupportedException($"JSON の {valueElement.ValueKind} を {targetType.Name} に変換することはできません。")
        };
    }

    /// <summary>
    /// kintone の数値の文字列を、実行環境のカルチャに関係なく decimal に変換します。
    /// </summary>
    /// <param name="str">変換する文字列</param>
    /// <param name="value">変換後の値</param>
    /// <returns>変換できた場合は true</returns>
    private static bool TryParseDecimal(string? str, out decimal value) {
        return decimal.TryParse(str, NumberStyles.Number | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// 文字列からNullableな整数をパースします。
    /// </summary>
    /// <param name="str">パースする文字列</param>
    /// <returns>パースされたNullableな整数</returns>
    /// <exception cref="JsonException">文字列が整数に変換できない場合にスローされます</exception>
    private static int? ParseIntFromString(string? str) {
        if (string.IsNullOrWhiteSpace(str)) { return null; }
        if (int.TryParse(str, out var result)) { return result; }
        throw new JsonException($"文字列 '{str}' を整数に変換できませんでした。");
    }
}
