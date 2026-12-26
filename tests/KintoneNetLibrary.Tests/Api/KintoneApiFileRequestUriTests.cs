using System.Net;
using System.Net.Http.Headers;
using System.Text;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Infrastructure.Api;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Tests.Api;

/// <summary>
/// BaseAddress を設定していない HttpClient で、ファイル API を使用できることのテストクラス（#17）。
/// </summary>
public class KintoneApiFileRequestUriTests {
    private Uri? _requestUri;

    /// <summary>
    /// アップロードがドメインから組み立てた絶対 URL に送信されることをテストします。
    /// </summary>
    [Fact]
    public async Task UploadUsesAbsoluteUri() {
        var api = this.CreateApi(new StringContent("{\"fileKey\":\"key\"}", Encoding.UTF8, "application/json"));
        using var stream = new MemoryStream([1, 2, 3]);

        Assert.Equal("key", await api.UploadFileAsync(stream, "a.txt"));
        Assert.Equal("https://example.cybozu.com/k/v1/file.json", this._requestUri?.AbsoluteUri);
    }

    /// <summary>
    /// ダウンロードがドメインから組み立てた絶対 URL に送信されることをテストします。
    /// </summary>
    [Fact]
    public async Task DownloadUsesAbsoluteUri() {
        var api = this.CreateApi(CreateFileContent());

        Assert.Equal([1, 2, 3], await api.DownloadFileAsync("a/b+c=&d"));
        Assert.Equal("https://example.cybozu.com/k/v1/file.json?fileKey=a%2Fb%2Bc%3D%26d", this._requestUri?.AbsoluteUri);
    }

    /// <summary>
    /// ストリームでのダウンロードがドメインから組み立てた絶対 URL に送信されることをテストします。
    /// </summary>
    [Fact]
    public async Task DownloadStreamUsesAbsoluteUri() {
        var api = this.CreateApi(CreateFileContent());

        using var stream = await api.DownloadFileStreamAsync("key");
        Assert.Equal(1, stream.ReadByte());
        Assert.Equal("https://example.cybozu.com/k/v1/file.json?fileKey=key", this._requestUri?.AbsoluteUri);
    }

    /// <summary>
    /// 既存のファイルに保存した場合、以前の内容が末尾に残らないことをテストします。
    /// </summary>
    [Fact]
    public async Task DownloadToExistingFileReplacesContent() {
        var api = this.CreateApi(CreateFileContent());
        var path = Path.GetTempFileName();

        try {
            await File.WriteAllBytesAsync(path, [9, 9, 9, 9, 9]);
            await api.DownloadFileAsync("key", new FileInfo(path));
            Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(path));
        } finally {
            File.Delete(path);
        }
    }

    private static ByteArrayContent CreateFileContent() {
        var content = new ByteArrayContent([1, 2, 3]);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return content;
    }

    private KintoneApi CreateApi(HttpContent responseContent) {
        var handler = new StubHandler(request => {
            this._requestUri = request.RequestUri;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = responseContent };
        });
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(new HttpClient(handler));

        return new KintoneApi(new ApiTokenAccess("example.cybozu.com", "token"), 1, factory.Object);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            return Task.FromResult(responder(request));
        }
    }
}
