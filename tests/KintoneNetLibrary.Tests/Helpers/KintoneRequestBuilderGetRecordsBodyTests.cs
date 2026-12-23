using System.Text.Json;
using KintoneNetLibrary.Infrastructure.Helpers;
using Xunit;

namespace KintoneNetLibrary.Tests.Helpers;

/// <summary>
/// KintoneRequestBuilder.BuildGetRecordsBody が、records.json の URI のクエリ文字列を JSON ボディに変換することを検証するテストクラス。
/// </summary>
public class KintoneRequestBuilderGetRecordsBodyTests {
    #region <<Test methods>>
    /// <summary>
    /// BuildFindRequestUri で組み立てた URI から、app / query / fields が元の値のまま変換されることを検証します。
    /// </summary>
    [Fact]
    public void BuildGetRecordsBodyRestoresParametersFromFindRequestUri() {
        var query = "名前 in (\"山田\", \"a&b=c\", \"x\\\"y\") order by $id asc";
        var uri = KintoneRequestBuilder.BuildFindRequestUri(new Uri("https://example.cybozu.com/k/v1/"), "records.json", 123, query, ["名前", "ステータス"]);

        using var doc = JsonDocument.Parse(KintoneRequestBuilder.BuildGetRecordsBody(uri.Query));
        var root = doc.RootElement;

        Assert.Equal(123, root.GetProperty("app").GetInt32());
        Assert.Equal(query, root.GetProperty("query").GetString());
        Assert.Equal(["$id", "$revision", "名前", "ステータス"], root.GetProperty("fields").EnumerateArray().Select(e => e.GetString()));
        Assert.False(root.TryGetProperty("totalCount", out _));
    }

    /// <summary>
    /// totalCount は真偽値に変換され、records.json に定義されていない limit は送信されないことを検証します。
    /// </summary>
    [Fact]
    public void BuildGetRecordsBodyConvertsTotalCountAndDropsUnknownParameters() {
        var uri = KintoneRequestBuilder.BuildRequestUri(
            new Uri("https://example.cybozu.com/k/v1/"),
            "records.json",
            123,
            "status = \"done\"",
            null,
            new Dictionary<string, string> { { "totalCount", "true" }, { "limit", "1" } });

        using var doc = JsonDocument.Parse(KintoneRequestBuilder.BuildGetRecordsBody(uri.Query));
        var root = doc.RootElement;

        Assert.True(root.GetProperty("totalCount").GetBoolean());
        Assert.Equal("status = \"done\"", root.GetProperty("query").GetString());
        Assert.False(root.TryGetProperty("limit", out _));
        Assert.False(root.TryGetProperty("fields", out _));
    }
    #endregion
}
