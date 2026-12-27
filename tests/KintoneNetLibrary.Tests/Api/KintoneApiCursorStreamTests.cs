using System.Net;
using System.Text;
using System.Text.Json;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Infrastructure.Api;
using KintoneNetLibrary.Tests.Helpers;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Tests.Api;

/// <summary>
/// カーソルのページをストリームで返すメソッドが、実際の HTTP 通信と同じ巻き戻せないレスポンスでも動くことを検証するテストクラス。
/// </summary>
public class KintoneApiCursorStreamTests {
    private const string DummyDomain = "example.cybozu.com";
    private const string CursorId = "dummy-cursor-id";

    #region <<Test methods>>
    /// <summary>
    /// StreamCursorStreamAsync が、巻き戻せないレスポンスでも全ページを返し、各ページを先頭から読めることを検証します。
    /// </summary>
    [Fact]
    public async Task StreamCursorStreamAsyncWhenResponseIsNotSeekableReturnsAllPages() {
        var (api, deleteCount) = CreateApi();

        var pages = await ReadAllPagesAsync(api.StreamCursorStreamAsync(CursorId));

        AssertPages(pages);
        Assert.Equal(1, deleteCount());
    }

    /// <summary>
    /// StreamCursorAsync も、巻き戻せないレスポンスで全ページを返し、各ページを先頭から読めることを検証します。
    /// </summary>
    [Fact]
    public async Task StreamCursorAsyncWhenResponseIsNotSeekableReturnsAllPages() {
        var (api, deleteCount) = CreateApi();

        var pages = await ReadAllPagesAsync(api.StreamCursorAsync(CursorId));

        AssertPages(pages);
        Assert.Equal(1, deleteCount());
    }

    /// <summary>
    /// 途中で列挙をやめた場合も、カーソルが削除されることを検証します。
    /// </summary>
    [Fact]
    public async Task StreamCursorStreamAsyncWhenEnumerationStopsEarlyDeletesCursor() {
        var (api, deleteCount) = CreateApi();

        await foreach (var page in api.StreamCursorStreamAsync(CursorId)) {
            using (page) {
                break;
            }
        }

        Assert.Equal(1, deleteCount());
    }
    #endregion // <<Test methods>>

    #region <<Private methods>>
    /// <summary>
    /// カーソル取得で 2 ページ（next: true → false）を巻き戻せないストリームで返し、削除は成功するスタブを持つ KintoneApi を作成します。
    /// </summary>
    /// <returns>KintoneApi と、カーソル削除の回数を返す関数</returns>
    private static (KintoneApi api, Func<int> deleteCount) CreateApi() {
        var fetchCount = 0;
        var deleteCount = 0;

        var httpClient = KintoneHttpTestHelper.CreateMockHttpClient(request => {
            if (request.Method == HttpMethod.Get) {
                var page = Interlocked.Increment(ref fetchCount);
                var hasNext = page == 1 ? "true" : "false";
                var json = $"{{\"records\":[{{\"$id\":{{\"type\":\"__ID__\",\"value\":\"{page}\"}}}}],\"next\":{hasNext}}}";
                var content = new StreamContent(new NonSeekableStream(Encoding.UTF8.GetBytes(json)));
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            }

            Assert.Equal(HttpMethod.Delete, request.Method);
            Interlocked.Increment(ref deleteCount);
            return new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
        });

        var factoryMock = new Mock<IHttpClientFactory>();
        factoryMock.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);

        var api = new KintoneApi(new ApiTokenAccess(DummyDomain, "dummyToken"), 123, factoryMock.Object);
        return (api, () => Volatile.Read(ref deleteCount));
    }

    /// <summary>
    /// ページを最後まで列挙し、各ページの JSON 文字列を返します。
    /// </summary>
    /// <param name="pages">ページの列挙</param>
    /// <returns>各ページの JSON 文字列</returns>
    private static async Task<List<string>> ReadAllPagesAsync(IAsyncEnumerable<Stream> pages) {
        var result = new List<string>();
        await foreach (var page in pages) {
            using (page) {
                using var reader = new StreamReader(page, Encoding.UTF8);
                result.Add(await reader.ReadToEndAsync());
            }
        }

        return result;
    }

    /// <summary>
    /// 2 ページが順番どおりに返され、それぞれ JSON として読めることを検証します。
    /// </summary>
    /// <param name="pages">各ページの JSON 文字列</param>
    private static void AssertPages(List<string> pages) {
        Assert.Equal(2, pages.Count);
        for (var i = 0; i < pages.Count; i++) {
            using var doc = JsonDocument.Parse(pages[i]);
            var id = doc.RootElement.GetProperty("records")[0].GetProperty("$id").GetProperty("value").GetString();
            Assert.Equal((i + 1).ToString(), id);
        }
    }
    #endregion // <<Private methods>>

    #region <<Nested types>>
    /// <summary>
    /// 実際の HTTP レスポンスと同じく、巻き戻せない（CanSeek が false の）読み取り専用ストリーム。
    /// </summary>
    private sealed class NonSeekableStream : Stream {
        private readonly MemoryStream _inner;

        /// <summary>
        /// 指定したバイト列を読み取る、巻き戻せないストリームを作成します。
        /// </summary>
        /// <param name="data">読み取るバイト列</param>
        public NonSeekableStream(byte[] data) {
            this._inner = new MemoryStream(data, writable: false);
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) {
            return this._inner.Read(buffer, offset, count);
        }

        public override long Seek(long offset, SeekOrigin origin) {
            throw new NotSupportedException();
        }

        public override void SetLength(long value) {
            throw new NotSupportedException();
        }

        public override void Flush() {
        }

        public override void Write(byte[] buffer, int offset, int count) {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                this._inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
    #endregion // <<Nested types>>
}
