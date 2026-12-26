using System.Reflection;
using System.Text.RegularExpressions;
using System.Text.Json;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Domain.Entities;

namespace KintoneNetLibrary.Infrastructure.Helpers;

/// <summary>
/// Kintone リクエストビルダー
/// </summary>
public static class KintoneRequestBuilder {
    private static readonly JsonSerializerOptions _jsonOptions = DefaultJsonOptions.Default;

    /// <summary>
    /// Kintone レコード作成の JSON を構築
    /// </summary>
    /// <typeparam name="T">検証対象のモデルの型</typeparam>
    /// <param name="records">作成対象のレコードのリスト</param>
    /// <returns>作成用の JSON 文字列</returns>
    /// <exception cref="ArgumentException">レコードが空の場合にスローされます</exception>
    public static string BuildCreateJson<T>(IEnumerable<T> records) where T : KintoneModelBase<T>, new() {
        var list = records.ToList();
        if (list.Count == 0) {
            throw new ArgumentException("レコードが空です", nameof(records));
        }

        var appId = list.First().AppId;

        var body = new {
            app = appId,
            records = list.Select(r => r.BuildKintoneRecord(includeSubTableRowIds: false))
        };

        return JsonSerializer.Serialize(body, _jsonOptions);
    }

    /// <summary>
    /// Kintone レコード更新の JSON を構築
    /// </summary>
    /// <typeparam name="T">検証対象のモデルの型</typeparam>
    /// <param name="models">更新対象のレコードのリスト</param>
    /// <returns>更新用の JSON 文字列</returns>
    /// <exception cref="ArgumentException">レコードが空の場合にスローされます</exception>
    /// <exception cref="InvalidOperationException">RecordId または IsKey 属性が見つからない場合にスローされます</exception>
    public static string BuildUpdateJson<T>(IList<T> models) where T : KintoneModelBase<T>, new() {
        if (models is null || models.Count == 0) {
            throw new ArgumentException("Models list is null or empty.", nameof(models));
        }

        var records = new List<Dictionary<string, object>>();

        foreach (var model in models) {
            var recordWrapper = new Dictionary<string, object>();

            // id または updateKey を指定
            if (!string.IsNullOrWhiteSpace(model.RecordId)) {
                recordWrapper["id"] = model.RecordId;
            } else {
                var keyProp = model.GetType()
                    .GetProperties()
                    .FirstOrDefault(p => p.GetCustomAttribute<KintoneItemAttribute>()?.IsKey == true) ?? throw new InvalidOperationException("No RecordId or IsKey attribute found for update.");
                var fieldCode = keyProp.GetCustomAttribute<KintoneItemAttribute>()!.ResolveFieldCode(keyProp);
                var value = keyProp.GetValue(model) ?? throw new InvalidOperationException($"Update key property '{fieldCode}' has null value.");
                recordWrapper["updateKey"] = new { field = fieldCode, value = value };
            }

            // 指定された場合だけリビジョンを送信する（一致しないと kintone が競合エラーにする）
            if (model.SendRevision && !model.IgnoreRevision && model.Revision >= 0) {
                recordWrapper["revision"] = model.Revision;
            }

            var recordFields = model.ToKintoneRecord();
            var keyFieldCodes = model.GetType()
                .GetProperties()
                .Where(p => p.GetCustomAttribute<KintoneItemAttribute>()?.IsKey == true)
                .Select(p => p.GetCustomAttribute<KintoneItemAttribute>()!.ResolveFieldCode(p))
                .ToHashSet();

            foreach (var key in keyFieldCodes) {
                recordFields.Remove(key);
            }

            recordWrapper["record"] = recordFields;
            records.Add(recordWrapper);
        }

        var appId = models.First().AppId;

        var body = new {
            app = appId,
            records
        };

        return JsonSerializer.Serialize(body, _jsonOptions);
    }

    /// <summary>
    /// Kintone レコード削除（複数）の JSON を構築
    /// </summary>
    /// <typeparam name="T">検証対象のモデルの型</typeparam>
    /// <param name="models">削除対象のレコードのリスト</param>
    /// <returns>削除用の JSON 文字列</returns>
    /// <exception cref="ArgumentException">レコードが空の場合にスローされます</exception>
    public static string BuildDeleteJson<T>(IEnumerable<T> models) where T : KintoneModelBase<T>, new() {
        var modelList = models.ToList();
        if (modelList.Count == 0) {
            throw new ArgumentException("Model list is empty", nameof(models));
        }

        var appId = modelList.First().AppId;
        var idList = modelList
            .Select(m => m.RecordId)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToList();

        var deleteBody = new {
            app = appId,
            ids = idList
        };

        return JsonSerializer.Serialize(deleteBody, _jsonOptions);
    }

    /// <summary>
    /// Kintone リクエスト URI を構築
    /// </summary>
    /// <param name="baseUri">ベースとなる URI</param>
    /// <param name="path">リクエストパス</param>
    /// <param name="appId">アプリId</param>
    /// <param name="query">検索クエリ</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <param name="additionalParams">追加のクエリパラメータ</param>
    /// <returns>構築された URI</returns>
    public static Uri BuildRequestUri(
        Uri baseUri,
        string path,
        int appId,
        string? query = null,
        IList<string>? fieldCodes = null,
        IDictionary<string, string>? additionalParams = null
        ) {

        var builder = new UriBuilder(new Uri(baseUri, path));
        var parameters = new List<string> {
            $"app={appId}"
        };

        if (!string.IsNullOrWhiteSpace(query)) {
            parameters.Add($"query={Uri.EscapeDataString(query)}");
        }

        if (fieldCodes is { Count: > 0 }) {
            var effectiveFields = EnsureMinimumFields(fieldCodes)!;
            for (int i = 0; i < effectiveFields.Count; i++) {
                parameters.Add($"fields[{i}]={Uri.EscapeDataString(effectiveFields[i])}");
            }
        }
        if (additionalParams != null) {
            foreach (var kvp in additionalParams) {
                parameters.Add($"{kvp.Key}={Uri.EscapeDataString(kvp.Value)}");
            }
        }

        builder.Query = string.Join("&", parameters);
        return builder.Uri;
    }

    /// <summary>
    /// Kintone 検索リクエスト URI を構築
    /// </summary>
    /// <param name="baseUri">ベースとなる URI</param>
    /// <param name="path">リクエストパス</param>
    /// <param name="appId">アプリId</param>
    /// <param name="query">検索クエリ</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>構築された URI</returns>
    public static Uri BuildFindRequestUri(Uri baseUri, string path, int appId, string? query = null, IList<string>? fieldCodes = null) {
        var effectiveFields = EnsureMinimumFields(fieldCodes);

        var builder = new UriBuilder(new Uri(baseUri, path));
        var parameters = new List<string> { $"app={appId}" };

        if (!string.IsNullOrWhiteSpace(query)) {
            parameters.Add($"query={Uri.EscapeDataString(query)}");
        }

        // フィールドを指定する場合も、$id / $revision は必ず取得する
        if (effectiveFields is { Count: > 0 }) {
            for (int i = 0; i < effectiveFields.Count; i++) {
                parameters.Add($"fields[{i}]={Uri.EscapeDataString(effectiveFields[i])}");
            }
        }

        builder.Query = string.Join("&", parameters);
        return builder.Uri;
    }
    /// <summary>
    /// 件数取得（totalCount）用のクエリを作成します。レコード本体は不要なため、クエリに limit 1 を付けます。
    /// </summary>
    /// <remarks>
    /// records.json に limit パラメーターはなく、取得件数はクエリ内の limit で指定します（省略時は 100 件）。
    /// totalCount は limit / offset に関係なく条件に一致する全件数を返すため、limit 1 を付けても件数は変わりません。
    /// クエリにすでに limit または offset が含まれる場合は、句の順序や重複による構文エラーを避けるため、そのまま返します。
    /// </remarks>
    /// <param name="query">元のクエリ（null または空の場合は条件なし）</param>
    /// <returns>件数取得用のクエリ</returns>
    public static string BuildCountQuery(string? query) {
        if (string.IsNullOrWhiteSpace(query)) {
            return "limit 1";
        }

        if (LimitOrOffsetPattern.IsMatch(query)) {
            return query;
        }

        return $"{query.TrimEnd()} limit 1";
    }

    /// <summary>
    /// クエリ中の limit 句・offset 句を検出する正規表現
    /// </summary>
    private static readonly Regex LimitOrOffsetPattern = new(@"\b(limit|offset)\s+\d+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// レコード取得（records.json）の URI のクエリ文字列を、POST（X-HTTP-Method-Override: GET）用の JSON ボディに変換します。
    /// </summary>
    /// <remarks>
    /// records.json のパラメーター（app / query / fields / totalCount）のみを変換します。
    /// それ以外のパラメーター（例: limit）は records.json に定義されていないため送信しません。
    /// </remarks>
    /// <param name="uriQuery">URI のクエリ文字列（先頭の ? は有無を問わない）</param>
    /// <returns>JSON 文字列</returns>
    public static string BuildGetRecordsBody(string uriQuery) {
        var body = new Dictionary<string, object>();
        var fields = new SortedDictionary<int, string>();

        foreach (var pair in uriQuery.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)) {
            var separator = pair.IndexOf('=', StringComparison.Ordinal);
            var key = Uri.UnescapeDataString(separator < 0 ? pair : pair[..separator]);
            var value = separator < 0 ? string.Empty : Uri.UnescapeDataString(pair[(separator + 1)..]);

            if (key == "app") {
                body["app"] = int.TryParse(value, out var appId) ? appId : value;
            } else if (key == "query") {
                body["query"] = value;
            } else if (key == "totalCount") {
                body["totalCount"] = string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
            } else if (key.StartsWith("fields[", StringComparison.Ordinal) && key.EndsWith(']') &&
                       int.TryParse(key["fields[".Length..^1], out var index)) {
                fields[index] = value;
            }
        }

        if (fields.Count > 0) {
            body["fields"] = fields.Values.ToList();
        }

        return JsonSerializer.Serialize(body);
    }

    /// <summary>
    /// 最低限必要なフィールドコードを確保
    /// </summary>
    /// <param name="fieldCodes">フィールドコードのリスト</param>
    /// <returns>最低限必要なフィールドコードを含むリスト</returns>
    internal static IList<string>? EnsureMinimumFields(IList<string>? fieldCodes) {
        var required = new[] { "$id", "$revision" };
        return fieldCodes != null && fieldCodes.Count > 0 ? required.Union(fieldCodes).Distinct().ToArray() : null;
    }
}
