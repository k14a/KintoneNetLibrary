using System.Net;
using System.Text;
using System.Text.Json;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Infrastructure.Api;
using KintoneNetLibrary.Tests.Helpers;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Tests.Api;

/// <summary>
/// RawFindXxx がカーソルで取得したレコードを、欠けることなく返すことを検証するテストクラス。
/// </summary>
public class KintoneApiRawCursorTests {
    private readonly List<string> _cursorMethods = [];

    /// <summary>
    /// 応答が 64KB を超える場合や、通信で細切れに届く場合も、すべてのレコードを元の内容で返すことを検証します。
    /// </summary>
    /// <param name="textLength">1 レコードあたりの文字数</param>
    /// <param name="readSize">1 回の読み込みで届く最大のバイト数</param>
    [Theory]
    [InlineData(10, int.MaxValue)]
    [InlineData(1000, int.MaxValue)]
    [InlineData(10, 1000)]
    [InlineData(1000, 1000)]
    public async Task RawFindAll_ReturnsAllRecords(int textLength, int readSize) {
        var pages = new[] { CreatePage(1, 100, textLength, true), CreatePage(101, 50, textLength, false) };

        var json = await this.CreateApi(pages, readSize).RawFindAllAsync();
        using var output = new MemoryStream();
        await this.CreateApi(pages, readSize).RawFindAllAsStreamAsync(output);

        AssertRecords(json!, textLength);
        AssertRecords(Encoding.UTF8.GetString(output.ToArray()), textLength);
    }

    /// <summary>
    /// 取得の途中で失敗した場合に、カーソルを残さず削除することを検証します。
    /// </summary>
    [Fact]
    public async Task RawFindAll_DeletesCursorOnFailure() {
        var api = this.CreateApi([CreatePage(1, 100, 10, true)], int.MaxValue);

        await Assert.ThrowsAsync<KintoneException>(() => api.RawFindAllAsync());

        Assert.Equal("DELETE", this._cursorMethods.Last());
    }

    /// <summary>
    /// 150 件のレコードが、番号の順に元の内容で含まれることを確認します。
    /// </summary>
    private static void AssertRecords(string json, int textLength) {
        using var doc = JsonDocument.Parse(json);
        var records = doc.RootElement.GetProperty("records").EnumerateArray().ToList();

        Assert.Equal(Enumerable.Range(1, 150).Select(i => i.ToString()), records.Select(r => r.GetProperty("$id").GetProperty("value").GetString()));
        Assert.All(records, r => {
            Assert.Equal(new string('あ', textLength), r.GetProperty("text").GetProperty("value").GetString());
            Assert.Equal("行", r.GetProperty("table").GetProperty("value")[0].GetProperty("value").GetProperty("item").GetProperty("value").GetString());
        });
    }

    /// <summary>
    /// カーソルの 1 ページ分の応答を作成します。
    /// </summary>
    private static byte[] CreatePage(int start, int count, int textLength, bool next) {
        var records = Enumerable.Range(start, count).Select(i => new Dictionary<string, object> {
            ["$id"] = new { type = "__ID__", value = i.ToString() },
            ["text"] = new { type = "MULTI_LINE_TEXT", value = new string('あ', textLength) },
            ["table"] = new { type = "SUBTABLE", value = new[] { new { id = "1", value = new { item = new { type = "SINGLE_LINE_TEXT", value = "行" } } } } }
        });
        return JsonSerializer.SerializeToUtf8Bytes(new { records, next });
    }

    /// <summary>
    /// 指定したページを順に返す API を作成します。ページがなくなった後の取得はエラーを返します。
    /// </summary>
    private KintoneApi CreateApi(byte[][] pages, int readSize) {
        var index = 0;
        var httpClient = KintoneHttpTestHelper.CreateMockHttpClient(request => {
            var isCursor = request.RequestUri!.AbsolutePath.EndsWith("/cursor.json", StringComparison.Ordinal);
            if (!isCursor) { return CreateJson(HttpStatusCode.OK, "{\"records\":[],\"totalCount\":\"150\"}"); }

            this._cursorMethods.Add(request.Method.Method);
            if (request.Method == HttpMethod.Post) { return CreateJson(HttpStatusCode.OK, "{\"id\":\"dummy-cursor-id\",\"totalCount\":\"150\"}"); }
            if (request.Method == HttpMethod.Delete) {
                // 読み切ったカーソルは kintone 側で削除済みになる
                return CreateJson(HttpStatusCode.NotFound, "{\"code\":\"GAIA_CN01\",\"id\":\"dummy\",\"message\":\"cursor not found\"}");
            }
            if (index >= pages.Length) { return CreateJson(HttpStatusCode.InternalServerError, "{\"code\":\"DUMMY\",\"id\":\"dummy\",\"message\":\"error\"}"); }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new SlowStream(pages[index++], readSize)) };
        });
        var factoryMock = new Mock<IHttpClientFactory>();
        factoryMock.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);
        return new KintoneApi(new ApiTokenAccess("example.cybozu.com", "dummyToken"), 123, factoryMock.Object);
    }

    /// <summary>
    /// JSON の応答を作成します。
    /// </summary>
    private static HttpResponseMessage CreateJson(HttpStatusCode status, string json) {
        return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    /// <summary>
    /// 通信のように、1 回の読み込みで一部だけを返すストリーム
    /// </summary>
    private sealed class SlowStream(byte[] data, int readSize) : MemoryStream(data) {
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, readSize));
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, readSize)]);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => Task.FromResult(this.Read(buffer, offset, count));
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromResult(this.Read(buffer.Span));
        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken) {
            this.CopyTo(destination, bufferSize);
            return Task.CompletedTask;
        }
    }
}
