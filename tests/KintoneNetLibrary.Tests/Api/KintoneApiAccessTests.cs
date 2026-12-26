using System.Net;
using System.Text;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Infrastructure.Api;
using KintoneNetLibrary.Infrastructure.Factories;
using KintoneNetLibrary.Tests.Helpers;
using KintoneNetLibrary.Tests.Services;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Tests.Api;

/// <summary>
/// 接続情報の種類ごとに、すべての操作で認証ヘッダーと URL が正しいことを検証するテストクラス。
/// </summary>
public class KintoneApiAccessTests {
    private const string Domain = "example.cybozu.com";

    /// <summary>
    /// 検証する操作
    /// </summary>
    private static readonly Dictionary<string, Func<KintoneApi, Task>> _operations = new() {
        ["Create"] = api => api.CreateAsync("{}"),
        ["Update"] = api => api.UpdateAsync<KeyedSampleModel>("{}"),
        ["RawUpdate"] = api => api.RawUpdateAsync("{}"),
        ["Delete"] = api => api.DeleteAsync("{}"),
        ["FindById"] = api => api.FindByIdAsync<KeyedSampleModel>("1"),
        ["FindAll"] = api => api.FindAllAsync<KeyedSampleModel>(),
        ["RawFindByQuery"] = api => api.RawFindByQueryAsync("Text = \"a\""),
        ["CreateCursor"] = api => api.CreateCursorAsync("Text = \"a\""),
        ["DeleteCursor"] = api => api.DeleteCursorAsync("cursor"),
        ["Upload"] = async api => {
            using var stream = new MemoryStream([1]);
            await api.UploadFileAsync(stream, "a.txt");
        },
        ["Download"] = api => api.DownloadFileAsync("key"),
        ["DownloadStream"] = api => api.DownloadFileStreamAsync("key"),
    };

    /// <summary>
    /// 操作名の一覧
    /// </summary>
    public static TheoryData<string> Operations => [.. _operations.Keys];

    /// <summary>
    /// 指定した接続情報で操作を実行し、送信されたリクエストを返します。
    /// </summary>
    /// <param name="access">接続情報</param>
    /// <param name="operation">操作名</param>
    /// <returns>送信された URL とヘッダー</returns>
    private static async Task<List<(Uri Uri, Dictionary<string, string> Headers)>> SendAsync(KintoneAccessBase access, string operation) {
        var requests = new List<(Uri, Dictionary<string, string>)>();
        var client = KintoneHttpTestHelper.CreateMockHttpClient(request => {
            requests.Add((request.RequestUri!, request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value))));
            return new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent("{\"id\":\"1\",\"fileKey\":\"key\",\"records\":[],\"totalCount\":\"0\"}", Encoding.UTF8, "application/json")
            };
        });
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(client);

        await _operations[operation](new KintoneApi(access, 1, factory.Object));

        Assert.NotEmpty(requests);
        return requests;
    }

    /// <summary>
    /// 文字列を UTF-8 の Base64 に変換します。
    /// </summary>
    private static string Base64(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));

    /// <summary>
    /// API トークンだけを指定した場合、トークン以外の認証ヘッダーを付けず、通常の URL に送信することを確認します。
    /// </summary>
    [Theory]
    [MemberData(nameof(Operations))]
    public async Task ApiToken(string operation) {
        Assert.All(await SendAsync(new ApiTokenAccess(Domain, "token"), operation), request => {
            Assert.Equal("token", request.Headers["X-Cybozu-API-Token"]);
            Assert.False(request.Headers.ContainsKey("X-Cybozu-Authorization"));
            Assert.False(request.Headers.ContainsKey("Authorization"));
            Assert.StartsWith("https://example.cybozu.com/k/v1/", request.Uri.AbsoluteUri);
        });
    }

    /// <summary>
    /// パスワード認証では、ログイン名とパスワードのヘッダーだけを付けることを確認します。
    /// </summary>
    [Theory]
    [MemberData(nameof(Operations))]
    public async Task UserPassword(string operation) {
        Assert.All(await SendAsync(new UserPasswordAccess(Domain, "user", "パスワード"), operation), request => {
            Assert.Equal(Base64("user:パスワード"), request.Headers["X-Cybozu-Authorization"]);
            Assert.False(request.Headers.ContainsKey("X-Cybozu-API-Token"));
            Assert.False(request.Headers.ContainsKey("Authorization"));
        });
    }

    /// <summary>
    /// Basic 認証とゲストスペースを指定した場合、ヘッダーとゲストスペースの URL になることを確認します。
    /// </summary>
    [Theory]
    [MemberData(nameof(Operations))]
    public async Task BasicAuthAndGuestSpace(string operation) {
        KintoneAccessBase[] accesses = [
            new ApiTokenAccess(Domain, "token", "basic", "secret", 5),
            new UserPasswordAccess(Domain, "user", "pass", "basic", "secret", 5),
        ];
        foreach (var access in accesses) {
            Assert.All(await SendAsync(access, operation), request => {
                Assert.Equal($"Basic {Base64("basic:secret")}", request.Headers["Authorization"]);
                Assert.StartsWith("https://example.cybozu.com/k/guest/5/v1/", request.Uri.AbsoluteUri);
            });
        }
    }

    /// <summary>
    /// ファクトリーで、パスワード認証の接続情報を作成できることを確認します。
    /// </summary>
    [Fact]
    public void FactoryCreatesUserPasswordAccess() {
        var access = new KintoneAccessFactory().CreateBasicAuthAccess(Domain, "user", "pass", "basic", "secret", 5);

        Assert.Equal((Domain, "user", "pass", "basic", "secret", 5),
            (access.Domain, access.LoginName, access.Password, access.BasicAuthUser, access.BasicAuthPassword, access.GuestSpaceId));
    }

    /// <summary>
    /// レコードの表示 URL が、ゲストスペースの有無に応じた形になることを確認します。
    /// </summary>
    [Theory]
    [InlineData(0, "https://example.cybozu.com/k/9999/show#record=1")]
    [InlineData(5, "https://example.cybozu.com/k/guest/5/9999/show#record=1")]
    public void ShowUrlSupportsGuestSpace(int guestSpaceId, string expected) {
        var model = new KeyedSampleModel { RecordId = "1", Access = new ApiTokenAccess(Domain, "token", guestSpaceId: guestSpaceId) };

        Assert.Equal(expected, model.ShowUrl);
    }
}
