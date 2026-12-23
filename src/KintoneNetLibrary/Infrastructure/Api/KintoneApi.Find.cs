using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using KintoneNetLibrary.Application.UseCases;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Infrastructure.Converters;
using KintoneNetLibrary.Infrastructure.Helpers;
using KintoneNetLibrary.Infrastructure.Internal;
using static KintoneNetLibrary.Domain.Common.KintoneConstants;
using KintoneNetLibrary.Application.Interfaces;

namespace KintoneNetLibrary.Infrastructure.Api;

/// <summary>
/// Kintone API - レコード取得
/// </summary>
public partial class KintoneApi : IKintoneApi {
    /// <summary>
    /// Idで単一レコードを取得
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="id">取得するレコードのId</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    /// <exception cref="ArgumentNullException">id が null または空白の場合にスローされます</exception>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    public async Task<string?> FindByIdAsync<T>(string id) where T : KintoneModelBase<T>, new() {
        if (string.IsNullOrWhiteSpace(id)) { throw new ArgumentNullException(nameof(id)); }

        // var appId = new T().AppId;
        var requestUri = this.BuildRequestUri(KintoneApiEndpoints.GetSingleRecord, $"app={this._appId}&id={id}");

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        this.SetHeaders(request);

        using var response = await this._httpClient.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();
        if (this._logger != null) { _logTraceException(this._logger, json, null); }

        if (!response.IsSuccessStatusCode) {
            throw new KintoneException(KintoneErrorConverter.Parse(json));
        }

        return json;
    }
    /// <summary>
    /// Idリストで複数レコードを取得
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="ids">取得するレコードのIdリスト</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    /// <exception cref="ArgumentNullException">ids が null または空の場合にスローされます</exception>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    public async Task<string?> FindByIdsAsync<T>(IList<string> ids, IList<string>? fieldCodes = null) where T : KintoneModelBase<T>, new() {
        if (ids == null || ids.Count == 0) {
            throw new ArgumentNullException(nameof(ids));
        }

        if (ids.Count <= KintoneLimit) {
            return await this.FindByIdChunkAsync<T>(ids, fieldCodes);
        }

        // Id をすべて 1 つのクエリに入れるとクエリが長くなるため、KintoneLimit 件ずつ GET で取得して結合する
        using var ms = new MemoryStream();
        await WriteMergedRecordsAsync(ms, ids.Chunk(KintoneLimit), chunk => this.FindByIdChunkAsync<T>(chunk, fieldCodes));
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>
    /// Idリスト（<see cref="KintoneLimit"/> 件以下）でレコードを取得
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="ids">取得するレコードのIdリスト</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    private async Task<string> FindByIdChunkAsync<T>(IList<string> ids, IList<string>? fieldCodes) where T : KintoneModelBase<T>, new() {
        var query = new KintoneQuery<T>().WhereIdsEquals(ids);
        var requestUri = KintoneRequestBuilder.BuildFindRequestUri(
            this.GetBaseUri(),
            KintoneApiEndpoints.GetRecords,
            this._appId,
            query.Build(),
            fieldCodes
        );

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        this.SetHeaders(request);

        using var response = await this._httpClient.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode) {
            throw new KintoneException(KintoneErrorConverter.Parse(json));
        }

        return json;
    }

    /// <summary>
    /// 全レコード取得（条件なし）
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    public async Task<string?> FindAllAsync<T>(IList<string>? fieldCodes = null) where T : KintoneModelBase<T>, new() {
        var query = new KintoneQuery<T>();
        return await this.FindBaseJsonAsync(query, fieldCodes: fieldCodes);
    }

    /// <summary>
    /// 指定フィールド＝値 で検索
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="field">検索するフィールドコード</param>
    /// <param name="value">検索する値</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    public async Task<string?> FindByFieldAsync<T>(string field, string value) where T : KintoneModelBase<T>, new() {
        var query = new KintoneQuery<T>().WhereEquals(field, value);
        return await this.FindBaseJsonAsync(query);
    }

    /// <summary>
    /// KintoneQueryで検索
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="query">検索するKintoneQuery</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    public async Task<string?> FindByKintoneQueryAsync<T>(KintoneQuery<T> query, IList<string>? fieldCodes = null) where T : KintoneModelBase<T>, new() {
        return await this.FindBaseJsonAsync(query, fieldCodes: fieldCodes);
    }

    /// <summary>
    /// クエリ文字列で検索
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="queryStr">検索するクエリ文字列</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    public async Task<string?> FindByQueryAsync<T>(string queryStr, IList<string>? fieldCodes = null) where T : KintoneModelBase<T>, new() {
        KintoneQueryValidator.ValidateLikeClause(queryStr, msg => { if (this._logger != null) { _logWarningException(this._logger, msg, null); } });
        var query = new KintoneQuery<T>().SetQuery(queryStr);
        return await this.FindBaseJsonAsync(query, fieldCodes: fieldCodes);
    }

    /// <summary>
    /// 基本検索処理
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="query">検索クエリ</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <param name="forceCursor">カーソルAPIを強制的に使用するかどうか</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    private async Task<string?> FindBaseJsonAsync<T>(KintoneQuery<T> query, IList<string>? fieldCodes = null, bool forceCursor = false) where T : KintoneModelBase<T>, new() {
        if (!forceCursor) {
            // 1) 件数取得（limit=1 で totalCount を得る）
            var queryText = query.Build();
            var countUri = KintoneRequestBuilder.BuildRequestUri(
                this.GetBaseUri(),
                KintoneApiEndpoints.GetRecords,
                this._appId,
                queryText,
                fieldCodes,
                new Dictionary<string, string> {
                    { "totalCount", "true" },
                    { "limit", "1" },
                });

            using var countReq = new HttpRequestMessage(HttpMethod.Get, countUri);
            this.SetHeaders(countReq);

            using var countResp = await this._httpClient.SendAsync(countReq);
            var countJson = await countResp.Content.ReadAsStringAsync();

            if (!countResp.IsSuccessStatusCode) {
                throw new KintoneException(KintoneErrorConverter.Parse(countJson));
            }

            var countResult = JsonSerializer.Deserialize<RecordCountResponse>(countJson, this._jsonOptions) ?? new RecordCountResponse();

            // 実データ件数がKintoneの制限（通常100件）を超える場合はカーソル API に切り替える
            if (countResult.TotalCount > KintoneLimit) {
                return await this.CursorFetchAllJsonAsync<T>(query.Build(), fieldCodes);
            }
        }

        // 2) 通常取得（最大100件まで）
        var requestUri = KintoneRequestBuilder.BuildRequestUri(
            this.GetBaseUri(),
            KintoneApiEndpoints.GetRecords,
            this._appId,
            query.Build(),
            fieldCodes);

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        this.SetHeaders(request);

        using var response = await this._httpClient.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode) {
            throw new KintoneException(KintoneErrorConverter.Parse(json));
        }

        return json;
    }

    /// <summary>
    /// カーソルで全件取得
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="query">検索クエリ</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    private async Task<string> CursorFetchAllJsonAsync<T>(string query, IList<string>? fieldCodes = null) where T : KintoneModelBase<T>, new() {
        var effectiveFields = fieldCodes ?? typeof(T).GetKintoneFieldCodes();
        var cursorRequest = new Dictionary<string, object> {
            ["app"] = this._appId,
            ["fields"] = KintoneRequestBuilder.EnsureMinimumFields(effectiveFields) ?? effectiveFields,
            ["size"] = this.CursorPageSize,
        };
        if (!string.IsNullOrEmpty(query)) {
            cursorRequest["query"] = query;
        }

        var cursor = await this.CreateCursorAsync(cursorRequest);
        var allRecords = new List<JsonElement>();

        await foreach (var json in this.StreamCursorAsync(cursor)) {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("records", out var recordsElement)) {
                foreach (var record in recordsElement.EnumerateArray()) {
                    allRecords.Add(record.Clone());
                }
            }
        }

        return JsonSerializer.Serialize(new { records = allRecords }, this._jsonOptions);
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
}
