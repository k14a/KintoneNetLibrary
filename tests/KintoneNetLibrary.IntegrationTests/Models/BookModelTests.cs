using Xunit;
using Xunit.Sdk;

namespace KintoneNetLibrary.IntegrationTests.Models;

/// <summary>
/// <see cref="BookModel"/> の表示を確認するテスト。
/// </summary>
public class BookModelTests {
    /// <summary>
    /// テストが失敗したときの出力に、API トークンが含まれないことを確認するテスト。
    /// </summary>
    [IntegrationFact]
    public void FailureMessageDoesNotContainApiToken() {
        var books = new List<BookModel> { new() { Title = "表示テスト" } };
        var error = Record.Exception(() => Assert.Contains(books, x => x.Title == "一致しない値"));

        // Assert.DoesNotContain は失敗時にトークンを出力するため使わない
        Assert.IsAssignableFrom<XunitException>(error);
        Assert.False(error.Message.Contains(TestEnv.Settings.ApiToken), "テストの出力に API トークンが含まれています。");
    }
}
