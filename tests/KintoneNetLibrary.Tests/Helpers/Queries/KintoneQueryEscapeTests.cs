using KintoneNetLibrary.Application.UseCases;
using KintoneNetLibrary.Tests.Models;
using Xunit;

namespace KintoneNetLibrary.Tests.Helpers.Queries;

/// <summary>
/// KintoneQuery が、文字列の値に含まれる " と \ をエスケープすることを検証するテストクラス。
/// </summary>
public class KintoneQueryEscapeTests {
    #region <<Test methods>>
    /// <summary>
    /// 式ツリーの定数に含まれる " と \ がエスケープされることを検証します。
    /// </summary>
    [Fact]
    public void WhereConstantEscapesQuotesAndBackslashes() {
        var query = new KintoneQuery<BookModel>().Where(x => x.Title == "a\"b\\c").Build();

        Assert.Equal("Title = \"a\\\"b\\\\c\"", query);
    }

    /// <summary>
    /// 式ツリーで参照した変数の値に含まれる " がエスケープされることを検証します。
    /// </summary>
    [Fact]
    public void WhereCapturedVariableEscapesQuotes() {
        var title = "say \"hello\"";

        var query = new KintoneQuery<BookModel>().Where(x => x.Title == title).Build();

        Assert.Equal("Title = \"say \\\"hello\\\"\"", query);
    }

    /// <summary>
    /// In で指定した値に含まれる " がエスケープされることを検証します。
    /// </summary>
    [Fact]
    public void InEscapesQuotes() {
        var query = new KintoneQuery<BookModel>().In(x => x.Title, ["a\"b", "c"]).Build();

        Assert.Equal("Title in (\"a\\\"b\", \"c\")", query);
    }

    /// <summary>
    /// WhereEquals / WhereIdsEquals / Equal で指定した値がエスケープされることを検証します。
    /// </summary>
    [Fact]
    public void StringBasedConditionsEscapeQuotes() {
        Assert.Equal("Title=\"a\\\"b\"", new KintoneQuery<BookModel>().WhereEquals("Title", "a\"b").Build());
        Assert.Equal("$id=\"1\" or $id=\"2\\\"\"", new KintoneQuery<BookModel>().WhereIdsEquals(["1", "2\""]).Build());
        Assert.Equal("Title = \"a\\\\b\"", new KintoneQuery<BookModel>().Equal(x => x.Title, "a\\b").Build());
    }
    #endregion
}
