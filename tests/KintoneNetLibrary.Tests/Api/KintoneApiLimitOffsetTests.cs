using System.Net;
using System.Text;
using System.Text.Json;
using KintoneNetLibrary.Application.UseCases;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Infrastructure.Api;
using KintoneNetLibrary.Tests.Helpers;
using KintoneNetLibrary.Tests.Services;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Tests.Api;

/// <summary>
/// limit / offset を付けたクエリを、カーソルに渡さずに取得することを検証するテストクラス。
/// </summary>
public class KintoneApiLimitOffsetTests {
    private readonly List<(string Path, string Query)> _requests = [];

    /// <summary>
    /// limit がある場合は、条件に合う件数に関係なく、records.json を 1 回だけ呼び出すことを検証します。
    /// </summary>
    [Theory]
    [InlineData("status = \"done\" limit 10")]
    [InlineData("status = \"done\" order by $id asc LIMIT 10 OFFSET 5")]
    public async Task QueryWithLimitFetchesOnceWithoutCursor(string query) {
        var api = this.CreateApi(totalCount: 101);

        await api.RawFindByQueryAsync(query);
        using var output = new MemoryStream();
        await api.RawFindByQueryAsStreamAsync(output, query);

        Assert.Equal([("records.json", query), ("records.json", query)], this._requests);
        Assert.NotEqual(0, output.Length);
    }

    /// <summary>
    /// 型付きの検索でも、limit がある場合は records.json を 1 回だけ呼び出すことを検証します。
    /// </summary>
    [Fact]
    public async Task TypedQueryWithLimitFetchesOnceWithoutCursor() {
        var api = this.CreateApi(totalCount: 101);

        await api.FindByQueryAsync<KeyedSampleModel>("UpdateKey = \"a\" limit 10");
        await api.FindByKintoneQueryAsync(new KintoneQuery<KeyedSampleModel>().SetQuery("UpdateKey = \"a\"").Limit(10));

        Assert.Equal(Enumerable.Repeat(("records.json", "UpdateKey = \"a\" limit 10"), 2), this._requests);
    }

    /// <summary>
    /// offset だけの場合は、残りが 100 件以下であれば取得できることを検証します。
    /// </summary>
    [Theory]
    [InlineData(100, 0)]
    [InlineData(150, 50)]
    public async Task QueryWithOnlyOffsetFetchesWhenRemainingIsWithinLimit(int totalCount, int offset) {
        var query = $"status = \"done\" offset {offset}";

        await this.CreateApi(totalCount).RawFindByQueryAsync(query);

        Assert.Equal([("records.json", query), ("records.json", query)], this._requests);
    }

    /// <summary>
    /// offset だけで、残りが 100 件を超える場合は、limit の指定が必要なことを例外で伝えることを検証します。
    /// </summary>
    [Fact]
    public async Task QueryWithOnlyOffsetThrowsWhenRemainingExceedsLimit() {
        var ex = await Assert.ThrowsAsync<KintoneException>(
            () => this.CreateApi(totalCount: 151).RawFindByQueryAsync("status = \"done\" offset 50"));

        Assert.Contains("limit も指定してください", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(this._requests, r => r.Path == "cursor.json");
    }

    /// <summary>
    /// 値の中の limit / offset は句とみなさず、101 件以上の場合はカーソルで取得することを検証します。
    /// </summary>
    [Theory]
    [InlineData("UpdateKey = \"limit 10\"")]
    [InlineData("UpdateKey = \"a\\\" offset 5\"")]
    public async Task LimitOrOffsetInValueUsesCursor(string query) {
        await this.CreateApi(totalCount: 101).FindByQueryAsync<KeyedSampleModel>(query);

        Assert.Equal(("records.json", $"{query} limit 1"), this._requests[0]);
        Assert.Equal(("cursor.json", query), this._requests[1]);
    }

    /// <summary>
    /// 常にカーソルを使うメソッドは、limit / offset がある場合に、リクエストを送らず例外にすることを検証します。
    /// </summary>
    [Theory]
    [InlineData("status = \"done\" limit 10")]
    [InlineData("offset 10")]
    public async Task CursorMethodsRejectLimitAndOffset(string query) {
        var api = this.CreateApi(totalCount: 101);

        await Assert.ThrowsAsync<KintoneException>(() => api.CreateCursorAsync(query));
        await Assert.ThrowsAsync<KintoneException>(async () => { await foreach (var _ in api.StreamCursorPagesAsync(query)) { } });
        await Assert.ThrowsAsync<KintoneException>(async () => { await foreach (var _ in api.StreamRecordsAsync(query)) { } });

        Assert.Empty(this._requests);
    }

    /// <summary>
    /// 受信したリクエストのパスとクエリを記録し、指定した件数を返す API を作成します。
    /// </summary>
    private KintoneApi CreateApi(int totalCount) {
        var httpClient = KintoneHttpTestHelper.CreateMockHttpClient(request => {
            var path = request.RequestUri!.Segments[^1];
            if (path == "records.json") {
                var query = request.RequestUri.Query.TrimStart('?').Split('&').Single(p => p.StartsWith("query=", StringComparison.Ordinal));
                this._requests.Add((path, Uri.UnescapeDataString(query["query=".Length..])));
            } else if (request.Method == HttpMethod.Post) {
                using var body = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                this._requests.Add((path, body.RootElement.GetProperty("query").GetString()!));
            }

            var json = $"{{\"id\":\"dummy-cursor-id\",\"records\":[],\"next\":false,\"totalCount\":\"{totalCount}\"}}";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        });
        var factoryMock = new Mock<IHttpClientFactory>();
        factoryMock.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);
        return new KintoneApi(new ApiTokenAccess("example.cybozu.com", "dummyToken"), 123, factoryMock.Object);
    }
}
