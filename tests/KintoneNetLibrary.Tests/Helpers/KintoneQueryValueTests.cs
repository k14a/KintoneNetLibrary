using KintoneNetLibrary.Domain.Common;
using Xunit;

namespace KintoneNetLibrary.Tests.Helpers;

/// <summary>
/// KintoneQueryValue.Quote が、クエリの文字列リテラルを正しくエスケープすることを検証するテストクラス。
/// </summary>
public class KintoneQueryValueTests {
    #region <<Test methods>>
    /// <summary>
    /// 値に含まれる " と \ がエスケープされ、引用符で囲まれることを検証します。
    /// </summary>
    /// <param name="value">入力値</param>
    /// <param name="expected">期待する文字列リテラル</param>
    [Theory]
    [InlineData("abc", "\"abc\"")]
    [InlineData("日本語", "\"日本語\"")]
    [InlineData("a\"b", "\"a\\\"b\"")]
    [InlineData("a\\b", "\"a\\\\b\"")]
    [InlineData("\\\"", "\"\\\\\\\"\"")]
    [InlineData("", "\"\"")]
    public void QuoteEscapesQuotesAndBackslashes(string value, string expected) {
        Assert.Equal(expected, KintoneQueryValue.Quote(value));
    }

    /// <summary>
    /// null は空文字列として扱われることを検証します。
    /// </summary>
    [Fact]
    public void QuoteTreatsNullAsEmpty() {
        Assert.Equal("\"\"", KintoneQueryValue.Quote(null));
    }
    #endregion
}
