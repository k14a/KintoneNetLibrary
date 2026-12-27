using System.Globalization;
using System.Text.Json;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;
using Xunit;

namespace KintoneNetLibrary.Tests.Entities;

/// <summary>
/// 数値フィールドの読み込みのテストクラスです。
/// </summary>
public class KintoneValueConverterNumberTests {
    /// <summary>
    /// 小数の区切りが「,」のカルチャでも、kintone の数値を正しく読み込むことを確認します。
    /// </summary>
    /// <param name="cultureName">実行時のカルチャ名</param>
    [Theory]
    [InlineData("ja-JP")]
    [InlineData("de-DE")]
    public void DecimalIsReadIndependentlyOfCulture(string cultureName) {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
        try {
            Assert.Equal(1234.5m, Read("1234.5", typeof(decimal?)));
            Assert.Equal(-0.25m, Read("-0.25", typeof(decimal)));
        } finally {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>
    /// 整数の値と、int の範囲を超える値を読み込めることを確認します。
    /// </summary>
    [Fact]
    public void DecimalReadsIntegersAndLargeValues() {
        Assert.Equal(5m, Read("5", typeof(decimal?)));
        Assert.Equal(12345678901m, Read("12345678901", typeof(decimal?)));
    }

    /// <summary>
    /// 未入力の数値フィールドが null になることを確認します。
    /// </summary>
    [Fact]
    public void EmptyNumberIsNull() {
        Assert.Null(Read("", typeof(decimal?)));
    }

    private static object? Read(string value, Type targetType) {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(value));
        return KintoneValueConverter.ConvertToCSharp(document.RootElement, KintoneFieldType.Number, targetType);
    }
}
