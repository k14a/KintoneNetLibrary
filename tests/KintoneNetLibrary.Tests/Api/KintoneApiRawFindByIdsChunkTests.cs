using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Infrastructure.Api;
using KintoneNetLibrary.Tests.Helpers;
using KintoneNetLibrary.Tests.Services;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Tests.Api;

/// <summary>
/// FindByIdsAsync / RawFindByIdsAsync / RawFindByIdsAsStreamAsync が、Id が多い場合に分割して取得することを検証するテストクラス。
/// </summary>
public class KintoneApiRawFindByIdsChunkTests {
    private const string DummyDomain = "example.cybozu.com";

    #region <<Test methods>>
    /// <summary>
    /// Id が KintoneLimit 件を超える場合、KintoneLimit 件ずつ GET で取得し、records が結合されることを検証します。
    /// </summary>
    [Fact]
    public async Task RawFindByIdsAsyncWhenIdsExceedLimitFetchesInChunksAndMergesRecords() {
        var ids = Enumerable.Range(1, 250).Select(i => i.ToString()).ToList();
        var (api, requests) = CreateApi();

        var json = await api.RawFindByIdsAsync(ids);

        AssertChunkedRequests(requests);
        AssertMergedRecords(json!, ids);
    }

    /// <summary>
    /// Stream 版でも同様に分割取得され、records が結合されることを検証します。
    /// </summary>
    [Fact]
    public async Task RawFindByIdsAsStreamAsyncWhenIdsExceedLimitFetchesInChunksAndMergesRecords() {
        var ids = Enumerable.Range(1, 250).Select(i => i.ToString()).ToList();
        var (api, requests) = CreateApi();

        using var output = new MemoryStream();
        await api.RawFindByIdsAsStreamAsync(output, ids);

        AssertChunkedRequests(requests);
        AssertMergedRecords(Encoding.UTF8.GetString(output.ToArray()), ids);
    }

    /// <summary>
    /// Id が KintoneLimit 件以下の場合は 1 回の GET で取得されることを検証します。
    /// </summary>
    [Fact]
    public async Task RawFindByIdsAsyncWhenIdsWithinLimitSendsSingleRequest() {
        var ids = Enumerable.Range(1, KintoneConstants.KintoneLimit).Select(i => i.ToString()).ToList();
        var (api, requests) = CreateApi();

        var json = await api.RawFindByIdsAsync(ids);

        Assert.Single(requests);
        AssertMergedRecords(json!, ids);
    }

    /// <summary>
    /// 型付きの FindByIdsAsync で、Id の件数が分割単位ちょうど・＋1 件などの場合に、
    /// GET の回数が境界どおりになり、records が重複なく順番どおりに結合されることを検証します。
    /// </summary>
    /// <param name="count">Id の件数</param>
    /// <param name="expectedRequestCount">期待する GET の回数</param>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(KintoneConstants.KintoneLimit, 1)]
    [InlineData(KintoneConstants.KintoneLimit + 1, 2)]
    [InlineData(250, 3)]
    public async Task FindByIdsAsyncFetchesInChunksByGetAndMergesRecords(int count, int expectedRequestCount) {
        var ids = Enumerable.Range(1, count).Select(i => i.ToString()).ToList();
        var (api, requests) = CreateApi();

        var json = await api.FindByIdsAsync<KeyedSampleModel>(ids);

        Assert.Equal(expectedRequestCount, requests.Count);
        AssertMergedRecords(json!, ids);
    }

    /// <summary>
    /// 型付きの FindByIdsAsync で分割取得する場合も、指定したフィールドコードがすべてのリクエストに付与されることを検証します。
    /// </summary>
    [Fact]
    public async Task FindByIdsAsyncWhenChunkedPassesFieldCodesToEveryRequest() {
        var ids = Enumerable.Range(1, KintoneConstants.KintoneLimit + 1).Select(i => i.ToString()).ToList();
        var (api, requests) = CreateApi();

        await api.FindByIdsAsync<KeyedSampleModel>(ids, ["UpdateKey"]);

        Assert.Equal(2, requests.Count);
        Assert.All(requests, q => {
            Assert.Contains("fields[0]=$id", q, StringComparison.Ordinal);
            Assert.Contains("fields[1]=$revision", q, StringComparison.Ordinal);
            Assert.Contains("fields[2]=UpdateKey", q, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// RawFindByIdsAsync で、Id が KintoneLimit + 1 件の場合に 2 回に分割されることを検証します。
    /// </summary>
    [Fact]
    public async Task RawFindByIdsAsyncWhenIdsAreLimitPlusOneSendsTwoRequests() {
        var ids = Enumerable.Range(1, KintoneConstants.KintoneLimit + 1).Select(i => i.ToString()).ToList();
        var (api, requests) = CreateApi();

        var json = await api.RawFindByIdsAsync(ids);

        Assert.Equal(2, requests.Count);
        AssertMergedRecords(json!, ids);
    }

    /// <summary>
    /// RawFindByIdsAsync と FindByIdsAsync が、レコードIdのフィールド $id を条件にした同じクエリを送信することを検証します。
    /// </summary>
    [Fact]
    public async Task RawFindByIdsAsyncSendsSameQueryAsTyped() {
        var (api, requests) = CreateApi();

        await api.RawFindByIdsAsync(["1", "2"]);
        await api.FindByIdsAsync<KeyedSampleModel>(["1", "2"]);

        Assert.Equal(2, requests.Count);
        Assert.Contains("query=$id=\"1\" or $id=\"2\"", requests[0], StringComparison.Ordinal);
        Assert.Equal(requests[1], requests[0]);
    }
    #endregion

    #region <<Private method(s)>>
    /// <summary>
    /// リクエストされた Id をそのままレコードとして返すスタブを持つ KintoneApi を作成します。
    /// </summary>
    /// <returns>KintoneApi と、受信したリクエストのクエリ文字列のリスト</returns>
    private static (KintoneApi api, List<string> requests) CreateApi() {
        var requests = new List<string>();

        var httpClient = KintoneHttpTestHelper.CreateMockHttpClient(request => {
            Assert.Equal(HttpMethod.Get, request.Method);
            var query = Uri.UnescapeDataString(request.RequestUri!.Query);
            lock (requests) {
                requests.Add(query);
            }

            // クエリ中の "Id" を抜き出してレコードとして返す（in 形式・or 形式のどちらにも対応）
            var requestedIds = Regex.Matches(query, "\"(\\d+)\"").Select(m => m.Groups[1].Value);
            var records = string.Join(",", requestedIds.Select(id => $"{{\"$id\":{{\"type\":\"__ID__\",\"value\":\"{id}\"}}}}"));

            return new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent($"{{\"records\":[{records}]}}", Encoding.UTF8, "application/json")
            };
        });

        var factoryMock = new Mock<IHttpClientFactory>();
        factoryMock.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);

        return (new KintoneApi(new ApiTokenAccess(DummyDomain, "dummyToken"), 123, factoryMock.Object), requests);
    }

    /// <summary>
    /// 250 件が 100 / 100 / 50 件の 3 リクエストに分割されていることを検証します。
    /// </summary>
    /// <param name="requests">受信したリクエストのクエリ文字列のリスト</param>
    private static void AssertChunkedRequests(List<string> requests) {
        Assert.Equal(3, requests.Count);
        Assert.All(requests, q => Assert.True(Regex.Count(q, "\"\\d+\"") <= KintoneConstants.KintoneLimit));
    }

    /// <summary>
    /// 結合後の JSON に、すべての Id のレコードが順番どおりに含まれていることを検証します。
    /// </summary>
    /// <param name="json">結合後の JSON 文字列</param>
    /// <param name="ids">要求した Id のリスト</param>
    private static void AssertMergedRecords(string json, List<string> ids) {
        using var doc = JsonDocument.Parse(json);
        var actual = doc.RootElement.GetProperty("records").EnumerateArray()
            .Select(r => r.GetProperty("$id").GetProperty("value").GetString()!)
            .ToList();
        Assert.Equal(ids, actual);
    }
    #endregion
}
