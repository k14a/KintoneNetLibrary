using System.Net;
using System.Text;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Infrastructure.Api;
using KintoneNetLibrary.Tests.Helpers;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Tests.Api;

/// <summary>
/// カーソル削除が GAIA_CN01（カーソルが存在しない）で失敗した場合の、ログと例外の扱いを検証するテストクラス。
/// 全件読み切ったカーソルは kintone 側で自動削除されるため、その後の削除は GAIA_CN01 になる。
/// </summary>
public class KintoneApiCursorDeleteTests {
    private const string DummyDomain = "example.cybozu.com";
    private const string CursorId = "dummy-cursor-id";
    private const string CursorNotFoundJson = "{\"code\":\"GAIA_CN01\",\"id\":\"dummy-error-id\",\"message\":\"The specified cursor does not exist.\"}";
    private const string PermissionErrorJson = "{\"code\":\"GAIA_NO01\",\"id\":\"dummy-error-id\",\"message\":\"Permission denied.\"}";

    #region <<Test methods>>
    /// <summary>
    /// 削除が GAIA_CN01 で失敗した場合、WARN を 1 回だけ出し、ERROR は出さず、例外は送出することを検証します。
    /// </summary>
    [Fact]
    public async Task DeleteCursorJsonAsyncWhenGaiaCn01LogsWarningAndThrows() {
        var (api, logger) = CreateApi(HttpStatusCode.NotFound, CursorNotFoundJson);

        var ex = await Assert.ThrowsAsync<KintoneException>(() => api.DeleteCursorAsync(CursorId));

        Assert.Contains("GAIA_CN01", ex.Detail, StringComparison.Ordinal);
        VerifyLog(logger, LogLevel.Warning, "GAIA_CN01", Times.Once());
        VerifyLog(logger, LogLevel.Error, string.Empty, Times.Never());
    }

    /// <summary>
    /// 削除が GAIA_CN01 以外で失敗した場合、従来どおり ERROR を出し、WARN は出さず、例外は送出することを検証します。
    /// </summary>
    [Fact]
    public async Task DeleteCursorJsonAsyncWhenOtherErrorLogsErrorAndThrows() {
        var (api, logger) = CreateApi(HttpStatusCode.Forbidden, PermissionErrorJson);

        var ex = await Assert.ThrowsAsync<KintoneException>(() => api.DeleteCursorAsync(CursorId));

        Assert.Contains("GAIA_NO01", ex.Detail, StringComparison.Ordinal);
        VerifyLog(logger, LogLevel.Error, "GAIA_NO01", Times.Once());
        VerifyLog(logger, LogLevel.Warning, string.Empty, Times.Never());
    }

    /// <summary>
    /// StreamCursorAsync で全件読み切った後の削除が GAIA_CN01 になっても、例外にならず、WARN は 1 回だけであることを検証します。
    /// </summary>
    [Fact]
    public async Task StreamCursorAsyncWhenDeleteReturnsGaiaCn01CompletesWithSingleWarning() {
        var (api, logger) = CreateApi(HttpStatusCode.NotFound, CursorNotFoundJson);

        var pageCount = await CountPagesAsync(api.StreamCursorAsync(CursorId));

        Assert.Equal(1, pageCount);
        VerifyLog(logger, LogLevel.Warning, "GAIA_CN01", Times.Once());
        VerifyLog(logger, LogLevel.Error, string.Empty, Times.Never());
    }

    /// <summary>
    /// StreamCursorStreamAsync で全件読み切った後の削除が GAIA_CN01 になっても、例外にならず、WARN は 1 回だけであることを検証します。
    /// </summary>
    [Fact]
    public async Task StreamCursorStreamAsyncWhenDeleteReturnsGaiaCn01CompletesWithSingleWarning() {
        var (api, logger) = CreateApi(HttpStatusCode.NotFound, CursorNotFoundJson);

        var pageCount = await CountPagesAsync(api.StreamCursorStreamAsync(CursorId));

        Assert.Equal(1, pageCount);
        VerifyLog(logger, LogLevel.Warning, "GAIA_CN01", Times.Once());
        VerifyLog(logger, LogLevel.Error, string.Empty, Times.Never());
    }

    /// <summary>
    /// StreamCursorPagesAsync で全件読み切った後の削除が GAIA_CN01 になっても、例外にならず、WARN は 1 回だけであることを検証します。
    /// </summary>
    [Fact]
    public async Task StreamCursorPagesAsyncWhenDeleteReturnsGaiaCn01CompletesWithSingleWarning() {
        var (api, logger) = CreateApi(HttpStatusCode.NotFound, CursorNotFoundJson);

        var pageCount = await CountPagesAsync(api.StreamCursorPagesAsync("order by $id asc"));

        Assert.Equal(1, pageCount);
        VerifyLog(logger, LogLevel.Warning, "GAIA_CN01", Times.Once());
        VerifyLog(logger, LogLevel.Error, string.Empty, Times.Never());
    }

    /// <summary>
    /// 読み切った後の削除が GAIA_CN01 以外で失敗した場合は、従来どおり例外が呼び出し側へ伝わることを検証します。
    /// </summary>
    [Fact]
    public async Task StreamCursorPagesAsyncWhenDeleteReturnsOtherErrorThrows() {
        var (api, logger) = CreateApi(HttpStatusCode.Forbidden, PermissionErrorJson);

        await Assert.ThrowsAsync<KintoneException>(() => CountPagesAsync(api.StreamCursorPagesAsync("order by $id asc")));

        VerifyLog(logger, LogLevel.Error, "GAIA_NO01", Times.Once());
    }
    #endregion // <<Test methods>>

    #region <<Private methods>>
    /// <summary>
    /// カーソル作成・取得は成功し、カーソル削除だけ指定したステータスと本文を返すスタブを持つ KintoneApi を作成します。
    /// </summary>
    /// <param name="deleteStatus">カーソル削除のレスポンスのステータス</param>
    /// <param name="deleteBody">カーソル削除のレスポンスの本文</param>
    /// <returns>KintoneApi と、ログを検証するためのモック</returns>
    private static (KintoneApi api, Mock<ILogger> logger) CreateApi(HttpStatusCode deleteStatus, string deleteBody) {
        var httpClient = KintoneHttpTestHelper.CreateMockHttpClient(request => {
            if (request.Method == HttpMethod.Post) {
                // カーソル作成
                return CreateJsonResponse(HttpStatusCode.OK, $"{{\"id\":\"{CursorId}\",\"totalCount\":\"1\"}}");
            }

            if (request.Method == HttpMethod.Get) {
                // カーソル取得（1 ページで読み切る）
                return CreateJsonResponse(HttpStatusCode.OK, "{\"records\":[{\"$id\":{\"type\":\"__ID__\",\"value\":\"1\"}}],\"next\":false}");
            }

            Assert.Equal(HttpMethod.Delete, request.Method);
            return CreateJsonResponse(deleteStatus, deleteBody);
        });

        var factoryMock = new Mock<IHttpClientFactory>();
        factoryMock.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);

        // LoggerMessage.Define は IsEnabled が true のときだけ Log を呼ぶため、全レベルを有効にする
        var logger = new Mock<ILogger>();
        logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        var api = new KintoneApi(new ApiTokenAccess(DummyDomain, "dummyToken"), 123, factoryMock.Object, logger.Object);
        return (api, logger);
    }

    /// <summary>
    /// JSON 本文を持つレスポンスを作成します。
    /// </summary>
    /// <param name="status">ステータス</param>
    /// <param name="json">本文</param>
    /// <returns>レスポンス</returns>
    private static HttpResponseMessage CreateJsonResponse(HttpStatusCode status, string json) {
        return new HttpResponseMessage(status) {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    /// <summary>
    /// ページを最後まで列挙し、ページ数を返します。
    /// </summary>
    /// <param name="pages">ページの列挙</param>
    /// <returns>ページ数</returns>
    private static async Task<int> CountPagesAsync(IAsyncEnumerable<Stream> pages) {
        var count = 0;
        await foreach (var page in pages) {
            using (page) {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 指定したレベルで、指定した文字列を含むログが指定回数記録されたことを検証します。
    /// </summary>
    /// <param name="logger">ログのモック</param>
    /// <param name="level">ログレベル</param>
    /// <param name="expectedMessage">ログに含まれるべき文字列（空文字ならすべてのログが対象）</param>
    /// <param name="times">期待する回数</param>
    private static void VerifyLog(Mock<ILogger> logger, LogLevel level, string expectedMessage, Times times) {
        logger.Verify(l => l.Log(
            level,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((v, _) => v.ToString()!.Contains(expectedMessage)),
            It.IsAny<Exception?>(),
            (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()),
            times);
    }
    #endregion // <<Private methods>>
}
