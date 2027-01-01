using KintoneNetLibrary.Infrastructure.Helpers;
using Xunit;

namespace KintoneNetLibrary.Tests.Helpers;

/// <summary>
/// KintoneRequestBuilder.BuildCountQuery が、件数取得用に limit 1 を付けたクエリを作成することを検証するテストクラス。
/// </summary>
public class KintoneRequestBuilderCountQueryTests {
    #region <<Test methods>>
    /// <summary>
    /// limit / offset を含まないクエリには末尾に limit 1 が付き、含むクエリはそのまま返されることを検証します。
    /// </summary>
    /// <param name="query">元のクエリ</param>
    /// <param name="expected">期待するクエリ</param>
    [Theory]
    [InlineData(null, "limit 1")]
    [InlineData("", "limit 1")]
    [InlineData("   ", "limit 1")]
    [InlineData("status = \"done\"", "status = \"done\" limit 1")]
    [InlineData("status = \"done\" order by $id asc ", "status = \"done\" order by $id asc limit 1")]
    [InlineData("status = \"done\" limit 10", "status = \"done\" limit 10")]
    [InlineData("status = \"done\" offset 20", "status = \"done\" offset 20")]
    [InlineData("status = \"done\" LIMIT 5 OFFSET 5", "status = \"done\" LIMIT 5 OFFSET 5")]
    [InlineData("memo = \"limit 10\"", "memo = \"limit 10\" limit 1")]
    [InlineData("memo = \"a\\\" offset 5\"", "memo = \"a\\\" offset 5\" limit 1")]
    public void BuildCountQueryAppendsLimitOnlyWhenNoLimitOrOffset(string? query, string expected) {
        Assert.Equal(expected, KintoneRequestBuilder.BuildCountQuery(query));
    }
    #endregion
}
