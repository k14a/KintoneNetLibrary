using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using KintoneNetLibrary.Application.Interfaces;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Infrastructure.Helpers;
using KintoneNetLibrary.Infrastructure.Internal;
using static KintoneNetLibrary.Domain.Common.KintoneConstants;

namespace KintoneNetLibrary.Infrastructure.Api;

/// <summary>
/// レコード取得（Raw）
/// </summary>
public partial class KintoneApi : IKintoneApi {

    /// <summary>
    /// Idで単一レコードを取得（Raw）
    /// </summary>
    /// <param name="id">取得するレコードのId</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    /// <exception cref="ArgumentNullException">id が null または空白の場合にスローされます</exception>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    public async Task<string?> RawFindByIdAsync(string id) {
        if (string.IsNullOrWhiteSpace(id)) { throw new ArgumentNullException(nameof(id)); }

        return await this.SendForJsonAsync(
            this.CreateRequest(HttpMethod.Get, KintoneApiEndpoints.GetSingleRecord, $"app={this._appId}&id={id}"),
            (logger, json) => _logTrace(logger, json, null));
    }

    /// <summary>
    /// Idで単一レコードを取得（Raw）
    /// </summary>
    /// <param name="output">取得したレコードのJSON文字列を書き込むストリーム</param>
    /// <param name="id">取得するレコードのId</param>
    /// <returns></returns>
    /// <exception cref="ArgumentNullException">id が null または空白の場合にスローされます</exception>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    public async Task RawFindByIdAsStreamAsync(
        Stream output,
        string id) {
        var json = await this.RawFindByIdAsync(id);
        await output.WriteAsync(Encoding.UTF8.GetBytes(json!));
    }

    /// <summary>
    /// Idリストで複数レコードを取得（Raw）
    /// </summary>
    /// <param name="ids">取得するレコードのIdリスト</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    /// <exception cref="ArgumentNullException">ids が null または空の場合にスローされます</exception>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    public async Task<string?> RawFindByIdsAsync(IList<string> ids, IList<string>? fieldCodes = null) {
        if (ids == null || ids.Count == 0) { throw new ArgumentNullException(nameof(ids)); }

        if (ids.Count <= KintoneLimit) {
            return await this.RawFindByIdChunkAsync(ids, fieldCodes);
        }

        using var ms = new MemoryStream();
        await this.RawWriteRecordsByIdChunksAsync(ms, ids, fieldCodes);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>
    /// Idリストで複数レコードを取得（Raw）
    /// </summary>
    /// <param name="output">取得したレコードのJSON文字列を書き込むストリーム</param>
    /// <param name="ids">取得するレコードのIdリスト</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns></returns>
    /// <exception cref="ArgumentNullException">ids が null または空の場合にスローされます</exception>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    public async Task RawFindByIdsAsStreamAsync(
        Stream output,
        IList<string> ids,
        IList<string>? fieldCodes = null) {
        if (ids == null || ids.Count == 0) {
            throw new ArgumentNullException(nameof(ids));
        }

        if (ids.Count <= KintoneLimit) {
            // 通常 API で取得してそのまま Stream に書き込む
            var json = await this.RawFindByIdChunkAsync(ids, fieldCodes);
            var bytes = Encoding.UTF8.GetBytes(json);
            await output.WriteAsync(bytes);
        } else {
            await this.RawWriteRecordsByIdChunksAsync(output, ids, fieldCodes);
        }
    }

    /// <summary>
    /// Idリスト（<see cref="KintoneLimit"/> 件以下）でレコードを取得（Raw）
    /// </summary>
    /// <param name="ids">取得するレコードのIdリスト</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    private async Task<string> RawFindByIdChunkAsync(IList<string> ids, IList<string>? fieldCodes) {
        var query = string.Join(" or ", ids.Select(id => $"$id={KintoneQueryValue.Quote(id)}"));
        return await this.FetchRecordsAsync(query, fieldCodes);
    }

    /// <summary>
    /// Idリストを <see cref="KintoneLimit"/> 件ずつに分割して取得し、{"records":[...]} 形式で書き込みます（Raw）
    /// </summary>
    /// <remarks>
    /// Id をすべて 1 つのクエリに入れると GET リクエストの URL 長上限を超えるため、分割して取得します。
    /// </remarks>
    /// <param name="output">取得したレコードのJSON文字列を書き込むストリーム</param>
    /// <param name="ids">取得するレコードのIdリスト</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    private Task RawWriteRecordsByIdChunksAsync(Stream output, IList<string> ids, IList<string>? fieldCodes) {
        return this.WriteRecordsAsync(output, this.StreamRecordsByIdChunksAsync(ids, fieldCodes));
    }

    /// <summary>
    /// Idリストを <see cref="KintoneLimit"/> 件ずつに分割して取得し、応答を順に返します
    /// </summary>
    /// <param name="ids">取得するレコードのIdリスト</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>分割して取得した応答のストリーム</returns>
    private async IAsyncEnumerable<Stream> StreamRecordsByIdChunksAsync(IList<string> ids, IList<string>? fieldCodes) {
        foreach (var chunk in ids.Chunk(KintoneLimit)) {
            yield return new MemoryStream(Encoding.UTF8.GetBytes(await this.RawFindByIdChunkAsync(chunk, fieldCodes)));
        }
    }

    /// <summary>
    /// 全レコード取得（条件なし・Raw）
    /// </summary>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    public async Task<string?> RawFindAllAsync(IList<string>? fieldCodes = null) {
        return await this.FindRecordsAsync(string.Empty, fieldCodes);
    }

    /// <summary>
    /// 全レコード取得（条件なし・Raw）
    /// </summary>
    /// <param name="output">取得したレコードのJSON文字列を書き込むストリーム</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    public async Task RawFindAllAsStreamAsync(Stream output, IList<string>? fieldCodes = null) {
        await this.FindRecordsAsStreamAsync(output, string.Empty, fieldCodes);
    }

    /// <summary>
    /// 指定フィールド＝値 で検索（Raw）
    /// </summary>
    /// <param name="field">検索するフィールドコード</param>
    /// <param name="value">検索する値</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    public async Task<string?> RawFindByFieldAsync(string field, string value) {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);

        var query = $"{field} = {KintoneQueryValue.Quote(value)}";
        return await this.FindRecordsAsync(query);
    }

    /// <summary>
    /// 指定フィールド＝値 で検索（Raw）
    /// </summary>
    /// <param name="output">取得したレコードのJSON文字列を書き込むストリーム</param>
    /// <param name="field">検索するフィールドコード</param>
    /// <param name="value">検索する値</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns></returns>
    public async Task RawFindByFieldAsStreamAsync(Stream output, string field, string value, IList<string>? fieldCodes = null) {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);

        var query = $"{field} = {KintoneQueryValue.Quote(value)}";
        await this.FindRecordsAsStreamAsync(output, query, fieldCodes);
    }

    /// <summary>
    /// クエリ文字列で検索（Raw）
    /// </summary>
    /// <param name="queryStr">検索するクエリ文字列</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    public async Task<string?> RawFindByQueryAsync(string queryStr, IList<string>? fieldCodes = null) {
        // LIKE 句のバリデーションは Raw でも同じ
        this.ValidateLikeClause(queryStr);

        try {
            return await this.FindRecordsAsync(queryStr, fieldCodes);
        } catch (OutOfMemoryException oom) {
            throw new KintoneException(
                "大量データを string として取得したため、メモリ不足 (OutOfMemoryException) が発生しました。" +
                "大規模データを扱う場合は、RawFindByQueryAsStreamAsync を使用することで" +
                "メモリ使用量を抑えて安全に処理できます。",
                oom);
        }
    }

    /// <summary>
    /// クエリ文字列で検索（Raw）
    /// </summary>
    /// <param name="output">取得したレコードのJSON文字列を書き込むストリーム</param>
    /// <param name="queryStr">検索するクエリ文字列</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns></returns>
    public async Task RawFindByQueryAsStreamAsync(Stream output, string queryStr, IList<string>? fieldCodes = null) {
        this.ValidateLikeClause(queryStr);

        await this.FindRecordsAsStreamAsync(output, queryStr, fieldCodes);
    }

    /// <summary>
    /// クエリに一致するレコードをすべて取得し、JSON文字列で返します（FindXxx / RawFindXxx の共通処理）
    /// </summary>
    /// <param name="query">検索するクエリ文字列（空の場合は条件なし）</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    private async Task<string> FindRecordsAsync(string query, IList<string>? fieldCodes = null) {
        if (!await this.RequiresCursorAsync(query, fieldCodes)) {
            return await this.FetchRecordsAsync(query, fieldCodes);
        }

        using var ms = new MemoryStream();
        await this.WriteRecordsByCursorAsync(ms, query, fieldCodes);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>
    /// クエリに一致するレコードをすべて取得し、ストリームに書き込みます
    /// </summary>
    /// <param name="output">取得したレコードのJSON文字列を書き込むストリーム</param>
    /// <param name="query">検索するクエリ文字列（空の場合は条件なし）</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    private async Task FindRecordsAsStreamAsync(Stream output, string query, IList<string>? fieldCodes = null) {
        if (await this.RequiresCursorAsync(query, fieldCodes)) {
            await this.WriteRecordsByCursorAsync(output, query, fieldCodes);
            return;
        }

        var json = await this.FetchRecordsAsync(query, fieldCodes);
        await output.WriteAsync(Encoding.UTF8.GetBytes(json));
    }

    /// <summary>
    /// クエリに一致する件数が <see cref="KintoneLimit"/> を超え、カーソルでの取得が必要かどうかを確認します
    /// </summary>
    /// <remarks>
    /// カーソルの作成では limit / offset を指定できません。limit がある場合は取得する件数が決まっているため、
    /// 件数を確認せず、records.json で取得します。
    /// </remarks>
    /// <param name="query">検索するクエリ文字列</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>カーソルでの取得が必要な場合は true</returns>
    /// <exception cref="KintoneException">
    /// Kintone API からのエラーが発生した場合と、offset だけを指定したクエリで、残りの件数が <see cref="KintoneLimit"/> を超える場合にスローされます
    /// </exception>
    private async Task<bool> RequiresCursorAsync(string query, IList<string>? fieldCodes) {
        if (KintoneQueryClause.HasLimit(query)) { return false; }

        // クエリに limit 1 を付け、totalCount だけを得る
        var json = await this.FetchRecordsAsync(
            KintoneRequestBuilder.BuildCountQuery(query),
            fieldCodes,
            new Dictionary<string, string> { { "totalCount", "true" } });

        var result = JsonSerializer.Deserialize<RecordCountResponse>(json, this._jsonOptions) ?? new RecordCountResponse();
        if (!KintoneQueryClause.HasOffset(query)) { return result.TotalCount > KintoneLimit; }

        // limit を省略すると kintone は 100 件までしか返さないため、黙って欠けないように例外にする
        if (result.TotalCount - KintoneQueryClause.GetOffset(query) > KintoneLimit) {
            throw new KintoneException(
                $"offset だけを指定したクエリでは、{KintoneLimit} 件を超えるレコードを取得できません。limit も指定してください（例: limit 500 offset 100）。");
        }
        return false;
    }

    /// <summary>
    /// records.json を 1 回呼び出してレコードを取得します
    /// </summary>
    /// <param name="query">検索するクエリ文字列</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <param name="additionalParams">追加のパラメーター</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    private async Task<string> FetchRecordsAsync(string query, IList<string>? fieldCodes, IDictionary<string, string>? additionalParams = null) {
        var requestUri = KintoneRequestBuilder.BuildRequestUri(
            this.GetBaseUri(),
            KintoneApiEndpoints.GetRecords,
            this._appId,
            query,
            fieldCodes,
            additionalParams);

        return await this.SendForJsonAsync(this.CreateGetRecordsRequest(requestUri));
    }

    /// <summary>
    /// カーソルで全レコードを取得し、{"records":[...]} 形式で書き込みます
    /// </summary>
    /// <param name="output">取得したレコードのJSON文字列を書き込むストリーム</param>
    /// <param name="query">検索するクエリ文字列</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    private async Task WriteRecordsByCursorAsync(Stream output, string query, IList<string>? fieldCodes) {
        var cursorRequest = new Dictionary<string, object> {
            ["app"] = this._appId,
            ["size"] = this.CursorPageSize,
        };

        // フィールドの指定がない場合は省略し、100 件以下の取得と同じく全フィールドを取得する
        // （属性のフィールドコードだけに絞ると、作成者やステータスなどのシステムフィールドが含まれないため）
        if (KintoneRequestBuilder.EnsureMinimumFields(fieldCodes) is { } effectiveFields) {
            cursorRequest["fields"] = effectiveFields;
        }

        if (!string.IsNullOrEmpty(query)) {
            cursorRequest["query"] = query;
        }

        var cursor = await this.CreateCursorAsync(cursorRequest);

        // 1 ページ（最大 500 件）ずつ読み込んで書き込む。途中で失敗した場合のカーソルの削除は StreamCursorAsync で行う
        await this.WriteRecordsAsync(output, this.StreamCursorAsync(cursor));
    }

    /// <summary>
    /// 分割して取得した応答の records を結合し、{"records":[...]} 形式で書き込みます
    /// </summary>
    /// <param name="output">結合したレコードのJSON文字列を書き込むストリーム</param>
    /// <param name="pages">records を含む応答のストリーム</param>
    private async Task WriteRecordsAsync(Stream output, IAsyncEnumerable<Stream> pages) {
        using var writer = new Utf8JsonWriter(output, new JsonWriterOptions {
            Encoder = this._jsonOptions.Encoder,
            Indented = this._jsonOptions.WriteIndented,
        });

        writer.WriteStartObject();
        writer.WritePropertyName("records");
        writer.WriteStartArray();

        await foreach (var page in pages) {
            using var doc = await JsonDocument.ParseAsync(page);
            if (!doc.RootElement.TryGetProperty("records", out var records) || records.ValueKind != JsonValueKind.Array) { continue; }

            foreach (var record in records.EnumerateArray()) {
                record.WriteTo(writer);
            }
            await writer.FlushAsync();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        await writer.FlushAsync();
    }

    /// <summary>
    /// クエリの like 句を検証し、問題がある場合は警告を記録します
    /// </summary>
    /// <param name="query">検証するクエリ文字列</param>
    private void ValidateLikeClause(string query) {
        KintoneQueryValidator.ValidateLikeClause(query, msg => { if (this._logger != null) { _logWarn(this._logger, msg, null); } });
    }

    /// <summary>
    /// レコード件数レスポンス
    /// </summary>
    private sealed class RecordCountResponse {
        /// <summary>
        /// 総件数
        /// </summary>
        [JsonPropertyName("totalCount")]
        public string TotalCountRaw { get; set; } = string.Empty;
        /// <summary>
        /// 総件数（整数型）
        /// </summary>
        [JsonIgnore()]
        public int TotalCount => Convert.ToInt32(this.TotalCountRaw);
    }

    /// <summary>
    /// カーソルをストリームで取得します
    /// </summary>
    /// <param name="cursorId">カーソルId</param>
    /// <returns>取得したレコードのJSON文字列を書き込むストリーム</returns>
    /// <remarks>
    /// <see cref="StreamCursorAsync(string)"/> と同じ処理のため、そちらを呼び出します。
    /// 以前は HTTP のレスポンスのストリームを巻き戻していたため、実際の通信では <see cref="NotSupportedException"/> になっていました。
    /// </remarks>
    public IAsyncEnumerable<Stream> StreamCursorStreamAsync(string cursorId) {
        return this.StreamCursorAsync(cursorId);
    }

    /// <summary>
    /// カーソルページをストリームで取得します
    /// </summary>
    /// <param name="query">クエリ文字列</param>
    /// <param name="fields">取得するフィールドのリスト</param>
    /// <param name="size">1ページあたりの取得件数</param>
    /// <returns>取得したレコードのJSON文字列を書き込むストリーム</returns>
    /// <exception cref="KintoneException">クエリに limit または offset が含まれる場合と、Kintone API からのエラーが発生した場合にスローされます</exception>
    public async IAsyncEnumerable<Stream> StreamCursorPagesAsync(string query, IList<string>? fields = null, int? size = null) {
        var cursorId = await this.CreateCursorAsync(query, fields, size);

        await foreach (var page in this.StreamCursorAsync(cursorId)) {
            yield return page;
        }
    }

    /// <summary>
    /// レコードをストリームで取得します
    /// </summary>
    /// <param name="query">クエリ文字列</param>
    /// <param name="fields">取得するフィールドのリスト</param>
    /// <param name="size">1ページあたりの取得件数</param>
    /// <returns>取得したレコードの JSON 要素の列挙</returns>
    /// <exception cref="KintoneException">クエリに limit または offset が含まれる場合と、Kintone API からのエラーが発生した場合にスローされます</exception>
    public async IAsyncEnumerable<JsonElement> StreamRecordsAsync(string query, IList<string>? fields = null, int? size = null) {
        await foreach (var pageStream in this.StreamCursorPagesAsync(query, fields, size)) {
            // ページ JSON を Utf8JsonReader でパース
            using var doc = await JsonDocument.ParseAsync(pageStream);

            if (!doc.RootElement.TryGetProperty("records", out var recordsElement)) { continue; }

            foreach (var record in recordsElement.EnumerateArray()) {
                // JsonElement は使い捨てなので Clone() して返す
                yield return record.Clone();
            }
        }
    }

}
