using System.Net;
using System.Text;
using System.Text.Json;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Infrastructure.Api;
using KintoneNetLibrary.Tests.Helpers;
using KintoneNetLibrary.Tests.Services;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Tests.Api;

/// <summary>
/// 101 件以上の取得でカーソルを作成する場合の、フィールドの指定を検証するテストクラス。
/// </summary>
public class KintoneApiCursorFieldsTests {
    /// <summary>
    /// フィールドを指定しない場合は、システムフィールドも取得できるよう fields を省略することを検証します。
    /// </summary>
    [Fact]
    public async Task CursorOmitsFieldsWhenNotSpecified() {
        var body = await GetCursorRequestAsync(null);

        Assert.False(body.TryGetProperty("fields", out _));
    }

    /// <summary>
    /// フィールドを指定した場合は、型付き・Raw のどちらの取得でも、$id / $revision を加えて送信することを検証します。
    /// </summary>
    /// <param name="raw">RawFindAllAsync で取得するかどうか</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CursorSendsSpecifiedFields(bool raw) {
        var body = await GetCursorRequestAsync(["UpdateKey"], raw);

        Assert.Equal(["$id", "$revision", "UpdateKey"], body.GetProperty("fields").EnumerateArray().Select(e => e.GetString()));
    }

    /// <summary>
    /// 101 件ある状態で全件取得を行い、カーソル作成のリクエストボディを返します。
    /// </summary>
    /// <param name="fieldCodes">取得するフィールドコード</param>
    /// <param name="raw">RawFindAllAsync で取得するかどうか</param>
    /// <returns>カーソル作成のリクエストボディ</returns>
    private static async Task<JsonElement> GetCursorRequestAsync(IList<string>? fieldCodes, bool raw = false) {
        string? cursorBody = null;
        var httpClient = KintoneHttpTestHelper.CreateMockHttpClient(request => {
            var isCursor = request.RequestUri!.AbsolutePath.EndsWith("/cursor.json", StringComparison.Ordinal);
            if (isCursor && request.Method == HttpMethod.Post) {
                cursorBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            }

            var json = !isCursor ? "{\"records\":[],\"totalCount\":\"101\"}"
                : request.Method == HttpMethod.Post ? "{\"id\":\"dummy-cursor-id\",\"totalCount\":\"101\"}"
                : "{\"records\":[],\"next\":false}";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        });
        var factoryMock = new Mock<IHttpClientFactory>();
        factoryMock.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);
        var api = new KintoneApi(new ApiTokenAccess("example.cybozu.com", "dummyToken"), 123, factoryMock.Object);

        if (raw) {
            await api.RawFindAllAsync(fieldCodes);
        } else {
            await api.FindAllAsync<KeyedSampleModel>(fieldCodes);
        }

        Assert.NotNull(cursorBody);
        return JsonDocument.Parse(cursorBody).RootElement.Clone();
    }
}
