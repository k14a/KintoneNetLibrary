using System.Text;
using System.Text.Json;
using KintoneNetLibrary.Application.Interfaces;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Infrastructure.Converters;
using KintoneNetLibrary.Infrastructure.Helpers;
using KintoneNetLibrary.Infrastructure.Internal;
using Microsoft.Extensions.Logging;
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

        var requestUri = this.BuildRequestUri(KintoneApiEndpoints.GetSingleRecord, $"app={this._appId}&id={id}");

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        this.SetHeaders(request);

        using var response = await this._httpClient.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();
        if (this._logger != null) {
            _logTraceException(this._logger, json, null);
        }

        if (!response.IsSuccessStatusCode) {
            throw new KintoneException(KintoneErrorConverter.Parse(json));
        }

        return json;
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
        if (string.IsNullOrWhiteSpace(id)) {
            throw new ArgumentNullException(nameof(id));
        }

        var requestUri = this.BuildRequestUri(KintoneApiEndpoints.GetSingleRecord, $"app={this._appId}&id={id}");

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        this.SetHeaders(request);

        using var response = await this._httpClient.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();
        if (this._logger != null) {
            _logTraceException(this._logger, json, null);
        }

        if (!response.IsSuccessStatusCode) {
            throw new KintoneException(KintoneErrorConverter.Parse(json));
        }

        var bytes = Encoding.UTF8.GetBytes(json);
        await output.WriteAsync(bytes);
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
        var idList = string.Join(",", ids.Select(KintoneQueryValue.Quote));
        var query = $"id in ({idList})";

        var requestUri = KintoneRequestBuilder.BuildFindRequestUri(
            this.GetBaseUri(),
            KintoneApiEndpoints.GetRecords,
            this._appId,
            query,
            fieldCodes
        );

        using var request = this.CreateGetRecordsRequest(requestUri);

        using var response = await this._httpClient.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode) {
            throw new KintoneException(KintoneErrorConverter.Parse(json));
        }

        return json;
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
        return WriteMergedRecordsAsync(output, ids.Chunk(KintoneLimit), chunk => this.RawFindByIdChunkAsync(chunk, fieldCodes));
    }

    /// <summary>
    /// チャンクごとに取得したレコードの records を結合し、{"records":[...]} 形式で書き込みます
    /// </summary>
    /// <param name="output">結合したレコードのJSON文字列を書き込むストリーム</param>
    /// <param name="chunks">取得単位に分割したIdリスト</param>
    /// <param name="fetchChunk">1 チャンク分のレコードを取得し、JSON文字列を返す関数</param>
    private static async Task WriteMergedRecordsAsync(Stream output, IEnumerable<string[]> chunks, Func<string[], Task<string>> fetchChunk) {
        using var writer = new Utf8JsonWriter(output);

        writer.WriteStartObject();
        writer.WritePropertyName("records");
        writer.WriteStartArray();

        foreach (var chunk in chunks) {
            var json = await fetchChunk(chunk);

            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("records", out var records) && records.ValueKind == JsonValueKind.Array) {
                foreach (var record in records.EnumerateArray()) {
                    record.WriteTo(writer);
                }
            }
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        await writer.FlushAsync();
    }

    /// <summary>
    /// 全レコード取得（条件なし・Raw）
    /// </summary>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    public async Task<string?> RawFindAllAsync(IList<string>? fieldCodes = null) {
        return await this.RawFindBaseJsonAsync(string.Empty, fieldCodes: fieldCodes);
    }

    /// <summary>
    /// 全レコード取得（条件なし・Raw）
    /// </summary>
    /// <param name="output">取得したレコードのJSON文字列を書き込むストリーム</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    public async Task RawFindAllAsStreamAsync(Stream output, IList<string>? fieldCodes = null) {
        await this.RawFindBaseJsonAsStreamAsync(output, string.Empty, fieldCodes);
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
        return await this.RawFindBaseJsonAsync(query);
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
        await this.RawFindBaseJsonAsStreamAsync(output, query, fieldCodes);
    }

    /// <summary>
    /// クエリ文字列で検索（Raw）
    /// </summary>
    /// <param name="queryStr">検索するクエリ文字列</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    public async Task<string?> RawFindByQueryAsync(string queryStr, IList<string>? fieldCodes = null) {
        // LIKE 句のバリデーションは Raw でも同じ
        KintoneQueryValidator.ValidateLikeClause(queryStr, msg => { if (this._logger != null) { _logWarningException(this._logger, msg, null); } });

        try {
            return await this.RawFindBaseJsonAsync(queryStr, fieldCodes: fieldCodes);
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
        KintoneQueryValidator.ValidateLikeClause(queryStr, msg => { if (this._logger != null) { _logWarningException(this._logger, msg, null); } });

        await this.RawFindBaseJsonAsStreamAsync(output, queryStr, fieldCodes: fieldCodes);
    }

    /// <summary>
    /// 基本のレコード取得（Raw）
    /// </summary>
    /// <param name="query">検索するクエリ文字列</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <param name="forceCursor">カーソルを強制的に使用するかどうか</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    /// <exception cref="KintoneException"></exception>
    private async Task<string?> RawFindBaseJsonAsync(
        string query,
        IList<string>? fieldCodes = null,
        bool forceCursor = false) {
        if (!forceCursor) {
            // 件数取得（クエリに limit 1 を付け、totalCount だけを得る）
            var countUri = KintoneRequestBuilder.BuildRequestUri(
                this.GetBaseUri(),
                KintoneApiEndpoints.GetRecords,
                this._appId,
                KintoneRequestBuilder.BuildCountQuery(query),
                fieldCodes,
                new Dictionary<string, string> {
                    { "totalCount", "true" },
                });

            using var countReq = this.CreateGetRecordsRequest(countUri);

            using var countResp = await this._httpClient.SendAsync(countReq);
            var countJson = await countResp.Content.ReadAsStringAsync();

            if (!countResp.IsSuccessStatusCode) {
                throw new KintoneException(KintoneErrorConverter.Parse(countJson));
            }

            var countResult = JsonSerializer.Deserialize<RecordCountResponse>(countJson, this._jsonOptions)
                ?? new RecordCountResponse();

            if (countResult.TotalCount > KintoneLimit) {
                using var ms = new MemoryStream();
                await this.RawCursorFetchAllJsonAsStreamAsync(ms, query, fieldCodes);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        // 通常取得
        var requestUri = KintoneRequestBuilder.BuildRequestUri(
            this.GetBaseUri(),
            KintoneApiEndpoints.GetRecords,
            this._appId,
            query,
            fieldCodes);

        using var request = this.CreateGetRecordsRequest(requestUri);

        using var response = await this._httpClient.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode) {
            throw new KintoneException(KintoneErrorConverter.Parse(json));
        }

        return json;
    }

    /// <summary>
    /// 基本のレコード取得（Raw）
    /// </summary>
    /// <param name="output">取得したレコードのJSON文字列を書き込むストリーム</param>
    /// <param name="query">検索するクエリ文字列</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <param name="forceCursor">カーソルを強制的に使用するかどうか</param>
    /// <exception cref="KintoneException">Kintone API の呼び出し中にエラーが発生した場合にスローされます</exception>
    private async Task RawFindBaseJsonAsStreamAsync(Stream output, string query, IList<string>? fieldCodes = null, bool forceCursor = false) {
        if (!forceCursor) {
            // 件数取得（クエリに limit 1 を付け、totalCount だけを得る）
            var countUri = KintoneRequestBuilder.BuildRequestUri(
                this.GetBaseUri(),
                KintoneApiEndpoints.GetRecords,
                this._appId,
                KintoneRequestBuilder.BuildCountQuery(query),
                fieldCodes,
                new Dictionary<string, string> {
                    { "totalCount", "true" },
                }
            );

            using var countReq = this.CreateGetRecordsRequest(countUri);

            using var countResp = await this._httpClient.SendAsync(countReq);
            var countJson = await countResp.Content.ReadAsStringAsync();

            if (!countResp.IsSuccessStatusCode) {
                throw new KintoneException(KintoneErrorConverter.Parse(countJson));
            }

            var countResult = JsonSerializer.Deserialize<RecordCountResponse>(countJson, this._jsonOptions)
                ?? new RecordCountResponse();

            // 大規模データ → カーソルでストリーミング
            if (countResult.TotalCount > KintoneLimit) {
                await this.RawCursorFetchAllJsonAsStreamAsync(output, query, fieldCodes);
                return;
            }
        }

        // 小規模データ → 通常 API の JSON をそのまま書き込む
        var requestUri = KintoneRequestBuilder.BuildRequestUri(this.GetBaseUri(), KintoneApiEndpoints.GetRecords, this._appId, query, fieldCodes);

        using var request = this.CreateGetRecordsRequest(requestUri);

        using var response = await this._httpClient.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode) {
            throw new KintoneException(KintoneErrorConverter.Parse(json));
        }

        // 小規模データはそのまま Stream に書く
        var bytes = Encoding.UTF8.GetBytes(json);
        await output.WriteAsync(bytes);
    }

    /// <summary>
    /// カーソルで全レコード取得（Raw）
    /// </summary>
    /// <param name="output">取得したレコードのJSON文字列を書き込むストリーム</param>
    /// <param name="query">検索するクエリ文字列</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列を書き込むストリーム</returns>
    private async Task RawCursorFetchAllJsonAsStreamAsync(Stream output, string query, IList<string>? fieldCodes = null) {
        var cursorRequest = new Dictionary<string, object> {
            ["app"] = this._appId,
            ["size"] = this.CursorPageSize,
        };

        if (fieldCodes != null) {
            cursorRequest["fields"] = fieldCodes;
        }

        if (!string.IsNullOrEmpty(query)) {
            cursorRequest["query"] = query;
        }

        var cursor = await this.CreateCursorAsync(cursorRequest);

        using var writer = new Utf8JsonWriter(output);

        writer.WriteStartObject();
        writer.WritePropertyName("records");
        writer.WriteStartArray();

        // 1 ページ（最大 500 件）ずつ読み込んで書き込む。途中で失敗した場合のカーソルの削除は StreamCursorAsync で行う
        await foreach (var page in this.StreamCursorAsync(cursor)) {
            using var doc = await JsonDocument.ParseAsync(page);
            if (!doc.RootElement.TryGetProperty("records", out var records)) { continue; }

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
    public async IAsyncEnumerable<Stream> StreamCursorPagesAsync(string query, IList<string>? fields = null, int? size = null) {
        // カーソル作成
        var cursorId = await this.CreateCursorAsync(query, fields, size);

        try {
            while (true) {
                // 1ページ分の JSON をストリームで取得
                var rawStream = await this.FetchCursorPageAsStreamAsync(cursorId);

                var ms = new MemoryStream();
                await rawStream.CopyToAsync(ms);
                ms.Position = 0;

                // next（または done）を判定するために一度だけパース
                using var doc = await JsonDocument.ParseAsync(ms);
                bool hasNext =
                    (doc.RootElement.TryGetProperty("next", out var nextProp) && nextProp.GetBoolean()) ||
                    (doc.RootElement.TryGetProperty("done", out var doneProp) && !doneProp.GetBoolean());

                // 呼び出し側に返すために stream を巻き戻す
                ms.Position = 0;

                yield return ms;

                if (!hasNext) { break; }
            }

        } finally {
            // カーソル削除
            try {
                await this.DeleteCursorAsync(cursorId);
            } catch (KintoneException ex) when (ex.Detail.Contains("GAIA_CN01")) {
                // 読み切ったカーソルは削除済み。警告は DeleteCursorJsonAsync で出しているため、ここでは何もしない。
            }
        }
    }

    /// <summary>
    /// レコードをストリームで取得します
    /// </summary>
    /// <param name="query">クエリ文字列</param>
    /// <param name="fields">取得するフィールドのリスト</param>
    /// <param name="size">1ページあたりの取得件数</param>
    /// <returns>取得したレコードの JSON 要素の列挙</returns>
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
