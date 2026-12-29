using KintoneNetLibrary.CodeGen.Application.Emitters;
using KintoneNetLibrary.CodeGen.Domain.Enums;
using KintoneNetLibrary.CodeGen.Domain.Models;
using KintoneNetLibrary.CodeGen.Infrastructure.Factories;
using Microsoft.Extensions.DependencyInjection;

namespace KintoneNetLibrary.CodeGen.Tests.NameConverter.Go;

/// <summary>
/// GoNameConverter の単体テストクラス
/// </summary>
public class GoNameConverterTests {
    private readonly GoNameConverter _converter = new();

    /// <summary>
    /// フィールドコードが 大文字で始まるフィールド名になること。日本語で始まる場合は、パッケージの外から見えるよう "X" が付くこと
    /// </summary>
    [Theory]
    [InlineData("customer_name", "CustomerName")]
    [InlineData("CustomerName", "CustomerName")]
    [InlineData("VATRate", "VATRate")]
    [InlineData("ID", "ID")]
    [InlineData("2nd_name", "X2ndName")]
    [InlineData("顧客", "Customer")]
    [InlineData("日時", "DateTime")]
    [InlineData("おなまえ", "Onamae")]
    [InlineData("お客様番号", "Xお客様番号")]
    [InlineData("単価(税込)", "X単価税込")]
    [InlineData("メモ1", "Xメモ1")]
    [InlineData("1次請け", "X1次請け")]
    [InlineData("customer番号", "Customer番号")]
    [InlineData("---", "Field")]
    public void ToPropertyName_ConvertsToExportedName(string code, string expected) {
        Assert.Equal(expected, this._converter.ToPropertyName("ラベル", code));
    }

    /// <summary>
    /// フィールドコードが PascalCase の型名になること
    /// </summary>
    [Theory]
    [InlineData("line_items", "LineItems")]
    [InlineData("明細", "Meisai")]
    [InlineData("受注明細", "受注明細")]
    [InlineData("---", "Model")]
    public void ToClassName_ConvertsToPascalCase(string code, string expected) {
        Assert.Equal(expected, this._converter.ToClassName("ラベル", code));
    }

    /// <summary>
    /// 変換テーブルのテンプレートでは、日本語の名前を空欄にすること
    /// </summary>
    [Fact]
    public void ToPropertyName_TableTemplate_LeavesJapaneseBlank() {
        Assert.Equal(string.Empty, this._converter.ToPropertyName("顧客番号", "顧客番号", true));
        Assert.Equal("CustomerNumber", this._converter.ToPropertyName("顧客番号", "customer_number", true));
    }

    /// <summary>
    /// 変換テーブルの指定を優先し、小文字で始まる名前も大文字で始まる名前にすること
    /// </summary>
    [Fact]
    public void LoadNameTable_TakesPrecedence() {
        this._converter.LoadNameTable(new NameTable { ["明細"] = new() { Property = "lineItems" } });

        Assert.Equal("LineItems", this._converter.ToPropertyName("明細", "明細"));
        Assert.Equal("LineItems", this._converter.ToClassName("明細", "明細"));
    }

    /// <summary>
    /// ファクトリーから、変換テーブルを適用した名前変換を取得できること
    /// </summary>
    [Fact]
    public void Factory_CreatesConverterWithNameTable() {
        using var provider = new ServiceCollection().AddTransient<GoNameConverter>().BuildServiceProvider();
        var nameTable = new NameTable { ["code"] = new() { Property = "mapped" } };

        var converter = new NameConverterFactory(provider).Create(GenerateLanguages.Go, nameTable);

        Assert.IsType<GoNameConverter>(converter);
        Assert.Equal("Mapped", converter.ToPropertyName("ラベル", "code"));
    }
}
