using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Infrastructure.Converters;
using KintoneNetLibrary.Infrastructure.Helpers;
using KintoneNetLibrary.Infrastructure.Internal;
using KintoneNetLibrary.Application.Interfaces;

namespace KintoneNetLibrary.Infrastructure.Api;

/// <summary>
/// Kintone API 基底クラス
/// </summary>
#pragma warning disable CA1001 // 破棄可能なフィールドを所有する型は、破棄可能でなければなりません
public partial class KintoneApi : IKintoneApi {
#pragma warning restore CA1001 // 破棄可能なフィールドを所有する型は、破棄可能でなければなりません
    #region <<Private values>>
    private readonly KintoneAccessBase _access;
    private readonly int _appId;
    private HttpClient _httpClient;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly ILogger? _logger;
    private int _cursorPageSize = KintoneConstants.CursorFetchLimit;
    private long _maxUploadFileSize = KintoneConstants.MaxUploadFileSize;
    private int _maxUploadFileCount = KintoneConstants.MaxUploadFileCount;
    #endregion // <<Private values>>

    #region <<Properties>>
    /// <summary>
    /// カーソルAPIで一度に取得する件数(省略時はKintoneの最大値である500)
    /// </summary>
    public int CursorPageSize {
        get => this._cursorPageSize;
        set {
            if (value <= 0 || value > KintoneConstants.CursorFetchLimit) {
                throw new ArgumentOutOfRangeException(nameof(this.CursorPageSize), value, $"CursorPageSizeは1以上{KintoneConstants.CursorFetchLimit}以下でなければなりません。");
            }
            this._cursorPageSize = value;
        }
    }
    /// <summary>
    /// アップロード可能なファイルサイズ(省略時はKintoneの最大値である100MB)
    /// </summary>
    public long MaxUploadFileSize {
        get => this._maxUploadFileSize;
        set {
            if (value <= 0 || value > KintoneConstants.MaxUploadFileSize) {
                throw new ArgumentOutOfRangeException(nameof(this.MaxUploadFileSize), value, $"MaxUploadFileSize は 1〜{KintoneConstants.MaxUploadFileSize}（{KintoneConstants.MaxUploadFileSize / 1024 / 1024}MB）までの値でなければなりません。");
            }
            this._maxUploadFileSize = value;
        }
    }
    /// <summary>
    /// アップロード可能なファイル数(省略時はKintoneの最大値である20)
    /// </summary>
    public int MaxUploadFileCount {
        get => this._maxUploadFileCount;
        set {
            if (value <= 0 || value > KintoneConstants.MaxUploadFileCount) {
                throw new ArgumentOutOfRangeException(nameof(this.MaxUploadFileCount), value,
                    $"MaxUploadFileCount は 1〜{KintoneConstants.MaxUploadFileCount} の間でなければなりません。");
            }
            this._maxUploadFileCount = value;
        }
    }
    #endregion // <<Properties>>

    #region <<Constructor(s)>>
    /// <summary>
    /// コンストラクタ
    /// </summary>
    /// <param name="access">Kintoneへのアクセス情報を保持するオブジェクト</param>
    /// <param name="appId">KintoneアプリケーションId</param>
    /// <param name="httpClientFactory">HTTPクライアントファクトリ</param>
    /// <param name="logger">ロガー</param>
    /// <param name="jsonOptions">JSONシリアライズオプション</param>
    /// <exception cref="ArgumentNullException">accessがnullの場合にスローされます</exception>
    public KintoneApi(
        KintoneAccessBase access,
        int appId,
        IHttpClientFactory httpClientFactory,
        ILogger? logger = null,
        JsonSerializerOptions? jsonOptions = null) {

        ArgumentNullException.ThrowIfNull(access);

        this._access = access;
        this._appId = appId;
        this._logger = logger;
        this._httpClient = httpClientFactory.CreateClient("Kintone");
        this._jsonOptions = jsonOptions ?? DefaultJsonOptions.Default;

        this.EnsureDefaultHeaders();
    }
    #endregion // <<Constructor(s)>>

    /// <summary>
    /// HTTPクライアントのデフォルトヘッダを設定します
    /// </summary>
    /// <remarks>認証ヘッダーは、リクエストごとに <see cref="SetHeaders"/> で設定します。</remarks>
    private void EnsureDefaultHeaders() {
        if (!this._httpClient.DefaultRequestHeaders.Accept.Any(x => x.MediaType == "application/json")) {
            this._httpClient.DefaultRequestHeaders.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/json"));
        }
    }

    /// <summary>
    /// APIリクエスト用のURIを構築します
    /// </summary>
    /// <param name="path">APIのパス</param>
    /// <param name="query">クエリ文字列</param>
    /// <returns>構築されたURI</returns>
    /// <exception cref="InvalidOperationException">ドメインが設定されていない場合にスローされます</exception>
    private Uri BuildRequestUri(string path, string? query = null) {
        var builder = new UriBuilder(new Uri(this.GetBaseUri(), path));

        if (!string.IsNullOrEmpty(query)) { builder.Query = query; }

        return builder.Uri;
    }

    /// <summary>
    /// 認証情報を付けてリクエストを作成します
    /// </summary>
    /// <param name="method">HTTPメソッド</param>
    /// <param name="path">APIのパス</param>
    /// <param name="query">クエリ文字列</param>
    /// <returns>作成したリクエスト</returns>
    private HttpRequestMessage CreateRequest(HttpMethod method, string path, string? query = null) {
        var request = new HttpRequestMessage(method, this.BuildRequestUri(path, query));
        this.SetHeaders(request);
        return request;
    }

    /// <summary>
    /// JSON を本文とするリクエストを、認証情報を付けて作成します
    /// </summary>
    /// <param name="method">HTTPメソッド</param>
    /// <param name="path">APIのパス</param>
    /// <param name="json">本文のJSON</param>
    /// <returns>作成したリクエスト</returns>
    private HttpRequestMessage CreateJsonRequest(HttpMethod method, string path, string json) {
        var request = this.CreateRequest(method, path);
        request.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        return request;
    }

    /// <summary>
    /// リクエストを送信し、レスポンスのJSONを返します。送信したリクエストは破棄します
    /// </summary>
    /// <param name="request">送信するリクエスト</param>
    /// <param name="onReceived">レスポンスを受信したときに、成功・失敗にかかわらず呼び出す処理（ログの記録用）</param>
    /// <returns>レスポンスのJSON文字列</returns>
    /// <exception cref="KintoneException">Kintone APIからのエラーが発生した場合にスローされます</exception>
    private async Task<string> SendForJsonAsync(HttpRequestMessage request, Action<ILogger, string>? onReceived = null) {
        using (request) {
            using var response = await this._httpClient.SendAsync(request);
            var json = await response.Content.ReadAsStringAsync();

            if (this._logger != null) { onReceived?.Invoke(this._logger, json); }

            if (!response.IsSuccessStatusCode) {
                throw new KintoneException(KintoneErrorConverter.Parse(json));
            }

            return json;
        }
    }

    #region <<Protected methods>>
    /// <summary>
    /// HttpClientの初期化
    /// </summary>
    protected void InitHttpClient() {
        if (this._httpClient != null) { return; }

        this._httpClient = new HttpClient {
            BaseAddress = string.IsNullOrWhiteSpace(this._access.Domain) ? null : this.GetBaseUri(),
        };

        this._httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }
    /// <summary>
    /// BaseUri作成
    /// </summary>
    /// <returns>構築されたBaseUri</returns>
    /// <exception cref="InvalidOperationException">ドメインが設定されていない場合にスローされます</exception>
    protected Uri GetBaseUri() {
        return KintoneApiEndpoints.BuildBaseUri(this._access.Domain, this._access.GuestSpaceId);
    }
    /// <summary>
    /// AppIdを取得します
    /// </summary>
    /// <typeparam name="T">Kintoneのレコードデータの型</typeparam>
    /// <returns>AppId</returns>
    /// <exception cref="InvalidOperationException">KintoneItemAttributeが定義されていない場合にスローされます</exception>
    protected int GetAppId<T>() where T : KintoneModelBase<T>, new() {
        var attr = typeof(T).GetCustomAttribute<KintoneItemAttribute>() ?? throw new InvalidOperationException($"KintoneItemAttribute is not defined on type {typeof(T).FullName}.");
        return this._appId;
    }
    /// <summary>
    /// リクエストヘッダ作成
    /// </summary>
    /// <param name="request">HTTPリクエストメッセージ</param>
    protected void SetHeaders(HttpRequestMessage request) {
        this._access.ApplyAuthentication(request);
    }

    /// <summary>
    /// レコード取得（records.json）のリクエストを作成します。
    /// URL が <see cref="KintoneConstants.KintoneGetRequestUrlMaxLength"/> を超える場合は、
    /// URL 長上限によるエラーを避けるため、POST に X-HTTP-Method-Override: GET を付け、パラメーターをボディで送信します。
    /// </summary>
    /// <param name="requestUri">GET で送信する場合のリクエスト URI</param>
    /// <returns>認証情報を設定したリクエスト</returns>
    protected HttpRequestMessage CreateGetRecordsRequest(Uri requestUri) {
        HttpRequestMessage request;

        if (requestUri.AbsoluteUri.Length <= KintoneConstants.KintoneGetRequestUrlMaxLength) {
            request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        } else {
            var body = KintoneRequestBuilder.BuildGetRecordsBody(requestUri.Query);
            request = new HttpRequestMessage(HttpMethod.Post, requestUri.GetLeftPart(UriPartial.Path)) {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
            };
            request.Headers.Add("X-HTTP-Method-Override", "GET");
        }

        this.SetHeaders(request);
        return request;
    }
    #endregion // <<Protected methods>>
    
    #region <<Logging>>
    private static readonly Action<ILogger, string, Exception?> _logWarningException =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(1001), "{Message}");
    private static readonly Action<ILogger, string, Exception?> _logErrorException =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(1002), "{Message}");
    private static readonly Action<ILogger, string, Exception?> _logTraceException =
        LoggerMessage.Define<string>(LogLevel.Trace, new EventId(1003), "{Message}");
    private static readonly Action<ILogger, string, Exception?> _logDebugException =
        LoggerMessage.Define<string>(LogLevel.Debug, new EventId(1004), "{Message}");
    private static readonly Action<ILogger, string, Exception?> _logInformationException =
        LoggerMessage.Define<string>(LogLevel.Information, new EventId(1005), "{Message}");
    #endregion // <<Logging>>
}
