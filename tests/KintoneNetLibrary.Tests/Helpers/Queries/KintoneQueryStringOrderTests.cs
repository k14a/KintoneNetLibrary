using KintoneNetLibrary.Application.UseCases;
using KintoneNetLibrary.Tests.Services;
using Xunit;

namespace KintoneNetLibrary.Tests.Helpers.Queries;

/// <summary>
/// 並び順を文字列で指定するメソッドのテストクラス（#23）。
/// </summary>
public class KintoneQueryStringOrderTests {
    private static KintoneQuery<KeyedSampleModel> Query() => new();

    /// <summary>
    /// 指定した並び順がクエリに出力されることをテストします。
    /// </summary>
    [Fact]
    public void OrderIsIncludedInQuery() {
        Assert.Equal("order by A asc", Query().Ascending("A").Build());
        Assert.Equal("order by A desc", Query().Descending("A").Build());
        Assert.Equal("FieldA = \"a\" order by A desc limit 5", Query().Where(x => x.FieldA == "a").Descending("A").Limit(5).Build());
    }

    /// <summary>
    /// 既存の並び順を置き換え、ThenBy で条件を追加できることをテストします。
    /// </summary>
    [Fact]
    public void OrderReplacesPreviousAndAllowsThenBy() {
        Assert.Equal("order by B desc", Query().OrderBy(x => x.FieldA).Ascending("A").Descending("B").Build());
        Assert.Equal("order by A asc, FieldA desc", Query().Ascending("A").ThenByDescending(x => x.FieldA).Build());
    }

    /// <summary>
    /// フィールドが空の場合に例外になることをテストします。
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void EmptyFieldThrows(string? field) {
        Assert.ThrowsAny<ArgumentException>(() => Query().Ascending(field!));
        Assert.ThrowsAny<ArgumentException>(() => Query().Descending(field!));
    }
}
