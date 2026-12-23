using System.Net;
using System.Text;
using System.Text.Json;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Infrastructure.Api;
using KintoneNetLibrary.Tests.Helpers;
using KintoneNetLibrary.Tests.Services;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Tests.Api;

/// <summary>
/// レコード取得で URL が長い場合に、POST + X-HTTP-Method-Override: GET に切り替わることを検証するテストクラス。
/// </summary>
public class KintoneApiGetRecordsMethodOverrideTests {
    private const string DummyDomain = "example.cybozu.com";

    #region <<Test methods>>
    /// <summary>
    /// URL が上限の目安以下の場合は、これまでどおり GET で送信されることを検証します。
    /// </summary>
    [Fact]
    public async Task RawFindByQueryAsyncWhenUrlIsShortSendsGet() {
        var (api, requests) = CreateApi();

        await api.RawFindByQueryAsync("status = \"done\"");

        Assert.NotEmpty(requests);
        Assert.All(requests, r => {
            Assert.Equal(HttpMethod.Get, r.Method);
            Assert.False(r.HasOverride);
            Assert.Contains("query=", r.Uri.Query, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// URL が上限の目安を超える場合は、POST + X-HTTP-Method-Override: GET で、パラメーターをボディに入れて送信されることを検証します。
    /// </summary>
    [Fact]
    public async Task RawFindByQueryAsyncWhenUrlIsLongSendsPostWithMethodOverride() {
        var query = CreateLongQuery();
        var (api, requests) = CreateApi();

        await api.RawFindByQueryAsync(query, ["UpdateKey"]);

        Assert.NotEmpty(requests);
        Assert.All(requests, r => {
            Assert.Equal(HttpMethod.Post, r.Method);
            Assert.True(r.HasOverride);
            Assert.Equal(string.Empty, r.Uri.Query);
            Assert.EndsWith("/k/v1/records.json", r.Uri.AbsolutePath, StringComparison.Ordinal);

            using var doc = JsonDocument.Parse(r.Body!);
            Assert.Equal(123, doc.RootElement.GetProperty("app").GetInt32());
            Assert.Equal(query, doc.RootElement.GetProperty("query").GetString());
            Assert.Equal(["$id", "$revision", "UpdateKey"], doc.RootElement.GetProperty("fields").EnumerateArray().Select(e => e.GetString()));
        });
    }

    /// <summary>
    /// 型付きの FindByQueryAsync でも、URL が長い場合は POST + X-HTTP-Method-Override: GET で送信されることを検証します。
    /// </summary>
    [Fact]
    public async Task FindByQueryAsyncWhenUrlIsLongSendsPostWithMethodOverride() {
        var query = CreateLongQuery();
        var (api, requests) = CreateApi();

        await api.FindByQueryAsync<KeyedSampleModel>(query);

        Assert.NotEmpty(requests);
        Assert.All(requests, r => {
            Assert.Equal(HttpMethod.Post, r.Method);
            Assert.True(r.HasOverride);
            using var doc = JsonDocument.Parse(r.Body!);
            Assert.Equal(query, doc.RootElement.GetProperty("query").GetString());
        });
    }
    #endregion

    #region <<Private method(s)>>
    /// <summary>
    /// URL エンコード後に上限の目安を超える長さのクエリを作成します。
    /// </summary>
    /// <returns>クエリ文字列</returns>
    private static string CreateLongQuery() {
        var values = Enumerable.Range(0, 400).Select(i => $"\"値{i}\"");
        var query = $"UpdateKey in ({string.Join(", ", values)})";
        Assert.True(Uri.EscapeDataString(query).Length > KintoneConstants.KintoneGetRequestUrlMaxLength);
        return query;
    }

    /// <summary>
    /// 受信したリクエストを記録し、0 件のレコードを返すスタブを持つ KintoneApi を作成します。
    /// </summary>
    /// <returns>KintoneApi と、受信したリクエストの記録</returns>
    private static (KintoneApi api, List<RecordedRequest> requests) CreateApi() {
        var requests = new List<RecordedRequest>();

        var httpClient = KintoneHttpTestHelper.CreateMockHttpClient(request => {
            var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult();
            var hasOverride = request.Headers.TryGetValues("X-HTTP-Method-Override", out var values) && values.Single() == "GET";
            lock (requests) {
                requests.Add(new RecordedRequest(request.Method, request.RequestUri!, hasOverride, body));
            }

            return new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent("{\"records\":[],\"totalCount\":\"0\"}", Encoding.UTF8, "application/json")
            };
        });

        var factoryMock = new Mock<IHttpClientFactory>();
        factoryMock.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);

        return (new KintoneApi(new ApiTokenAccess(DummyDomain, "dummyToken"), 123, factoryMock.Object), requests);
    }

    /// <summary>
    /// 受信したリクエストの記録
    /// </summary>
    /// <param name="Method">HTTP メソッド</param>
    /// <param name="Uri">リクエスト URI</param>
    /// <param name="HasOverride">X-HTTP-Method-Override: GET が付与されているかどうか</param>
    /// <param name="Body">リクエストボディ</param>
    private sealed record RecordedRequest(HttpMethod Method, Uri Uri, bool HasOverride, string? Body);
    #endregion
}
