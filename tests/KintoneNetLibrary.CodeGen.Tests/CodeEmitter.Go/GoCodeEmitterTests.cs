using KintoneNetLibrary.CodeGen.Application.Emitters;
using KintoneNetLibrary.CodeGen.Domain.Models;
using KintoneNetLibrary.CodeGen.Domain.Options;
using KintoneNetLibrary.CodeGen.Domain.Schemas;
using KintoneNetLibrary.CodeGen.Infrastructure.Factories;
using KintoneNetLibrary.Domain.Enums;
using KintoneNetLibrary.Domain.Interfaces;
using Moq;
using Snapshooter.Xunit;

namespace KintoneNetLibrary.CodeGen.Tests.CodeEmitter.Go;

/// <summary>
/// GoCodeEmitter の単体テストクラス
/// </summary>
public class GoCodeEmitterTests {
    /// <summary>
    /// 全フィールドタイプを、1ファイルにまとめて出力した内容
    /// </summary>
    [Fact]
    public void Emit_AllFieldTypes_SingleFile_MatchesSnapshot() {
        var result = Emit(CreateSchema(), new GoEmitterOptions {
            SplitSubTableFiles = false,
            SplitHelperFiles = false,
            HeaderComment = "Generated for testing",
        });

        Assert.Empty(result.SubTableModels);
        Assert.Empty(result.HelperClasses);
        Snapshot.Match(result.MainModelCode);
    }

    /// <summary>
    /// サブテーブルと補助の型を、別のファイルに分けて出力した内容
    /// </summary>
    [Fact]
    public void Emit_AllFieldTypes_SplitFiles_MatchesSnapshot() {
        var result = Emit(CreateSchema(), new GoEmitterOptions());

        Assert.Equal(["App10Items"], result.SubTableModels.Select(s => s.ClassName));
        Assert.Equal(["KintoneTypes"], result.HelperClasses.Select(h => h.ClassName));
        Snapshot.Match(string.Join("\n", [
            result.MainModelCode,
            .. result.SubTableModels.Select(s => s.Code),
            .. result.HelperClasses.Select(h => h.Code),
        ]));
    }

    /// <summary>
    /// 生成結果の改行が、環境にかかわらず LF になること
    /// </summary>
    [Fact]
    public void Emit_UsesLineFeedOnly() {
        var result = Emit(CreateSchema(), new GoEmitterOptions { HeaderComment = "1行目\r\n2行目" });

        Assert.DoesNotContain('\r', result.MainModelCode);
        Assert.Contains("// 1行目\n// 2行目\n", result.MainModelCode);
    }

    /// <summary>
    /// クラス名とパッケージ名の指定が反映されること
    /// </summary>
    [Fact]
    public void Emit_MainClassNameAndPackageName_AreUsed() {
        var result = Emit(CreateSchema(), new GoEmitterOptions { MainClassName = "Order", PackageName = "orders" });

        Assert.Contains("\npackage orders\n", result.MainModelCode);
        Assert.Contains("type Order struct {", result.MainModelCode);
        Assert.Contains("\tItems []OrderItems\n", result.MainModelCode);
        Assert.Contains("\npackage orders\n", result.SubTableModels.Single().Code);
        Assert.Contains("type OrderItems struct {", result.SubTableModels.Single().Code);
        Assert.Contains("\npackage orders\n", result.HelperClasses.Single().Code);
    }

    /// <summary>
    /// 使う型の分だけ import を出力すること
    /// </summary>
    /// <param name="fieldType">フィールドタイプ</param>
    /// <param name="expected">出力される import。出力されない場合は null</param>
    [Theory]
    [InlineData(KintoneFieldType.Number, "import \"encoding/json\"\n")]
    [InlineData(KintoneFieldType.DateTime, "import \"time\"\n")]
    [InlineData(KintoneFieldType.SingleLineText, null)]
    public void Emit_ImportsOnlyUsedPackages(KintoneFieldType fieldType, string? expected) {
        var schema = new KintoneAppSchema { AppId = 10, Fields = [Field("value", "値", fieldType)] };

        var result = Emit(schema, new GoEmitterOptions());

        Assert.Empty(result.HelperClasses);
        if (expected is null) {
            Assert.DoesNotContain("import", result.MainModelCode);
        } else {
            Assert.Contains(expected, result.MainModelCode);
        }
    }

    /// <summary>
    /// 変換テーブルの指定が優先され、大文字で始まる名前になること
    /// </summary>
    [Fact]
    public void Emit_NameTable_TakesPrecedence() {
        var schema = new KintoneAppSchema {
            AppId = 10,
            Fields = [Field("顧客番号", "顧客番号", KintoneFieldType.SingleLineText)],
            SubTables = [new() { FieldCode = "明細行", Label = "明細行" }],
        };
        var converter = new GoNameConverter();
        converter.LoadNameTable(new NameTable {
            ["顧客番号"] = new() { Property = "customerNumber" },
            ["明細行"] = new() { Property = "line_items" },
        });

        var result = Emit(schema, new GoEmitterOptions(), converter);

        Assert.Contains("\tCustomerNumber string\n", result.MainModelCode);
        Assert.Contains("\tLineItems []App10LineItems\n", result.MainModelCode);
    }

    /// <summary>
    /// 変換できないフィールド名が、型を残したままビルドエラーになる形で出力されること
    /// </summary>
    [Fact]
    public void Emit_InvalidFieldName_EmitsPlaceholder() {
        var schema = new KintoneAppSchema {
            AppId = 10,
            Fields = [Field("単価(税込)", "単価", KintoneFieldType.Number)],
            SubTables = [new() { FieldCode = "受注明細", Label = "受注明細" }],
        };

        var result = Emit(schema, new GoEmitterOptions());

        Assert.Contains("\t// TODO: ", result.MainModelCode);
        Assert.Contains("\t[TODO_単価税込] *json.Number\n", result.MainModelCode);
        Assert.Contains("\t[TODO_受注明細] []App10受注明細\n", result.MainModelCode);
    }

    /// <summary>
    /// 変換後の名前が重なるフィールドとサブテーブルに、別の名前が付くこと
    /// </summary>
    [Fact]
    public void Emit_DuplicateNames_AreMadeUnique() {
        var schema = new KintoneAppSchema {
            AppId = 10,
            Fields = [Field("unit_price", "単価", KintoneFieldType.Number), Field("unit-price", "単価2", KintoneFieldType.Number)],
            SubTables = [new() { FieldCode = "line_items", Label = "明細1" }, new() { FieldCode = "line-items", Label = "明細2" }],
        };

        var result = Emit(schema, new GoEmitterOptions());

        Assert.Contains("\tUnitPrice *json.Number\n", result.MainModelCode);
        Assert.Contains("\tUnitPrice_2 *json.Number\n", result.MainModelCode);
        Assert.Contains("\tLineItems_2 []App10LineItems_2\n", result.MainModelCode);
    }

    /// <summary>
    /// フィールド名に改行が含まれていても、コメントが1行に収まること
    /// </summary>
    [Fact]
    public void Emit_CommentText_IsSingleLine() {
        var schema = new KintoneAppSchema { AppId = 10, Fields = [Field("status", "状態\n確認", KintoneFieldType.SingleLineText)] };

        var result = Emit(schema, new GoEmitterOptions());

        Assert.Contains("\t// 状態 確認 (FieldCode: status)\n", result.MainModelCode);
    }

    /// <summary>
    /// 指定したスキーマのコードを生成する
    /// </summary>
    private static GeneratedModelResult Emit(KintoneAppSchema schema, GoEmitterOptions options, GoNameConverter? converter = null) {
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(new DateTime(2024, 1, 1));

        return new GoCodeEmitter(new TypeMapperFactory(), clock.Object).Emit(schema, options, converter ?? new GoNameConverter());
    }

    /// <summary>
    /// フィールドを作成する
    /// </summary>
    private static KintoneFieldSchema Field(string code, string label, KintoneFieldType type) => new() { FieldCode = code, Label = label, FieldType = type };

    /// <summary>
    /// 全フィールドタイプとサブテーブルを含むスキーマを作成する
    /// </summary>
    private static KintoneAppSchema CreateSchema() {
        var status = Field("status", "状態", KintoneFieldType.DropDown);
        status.Options = ["新規", "処理中", "完了"];

        return new KintoneAppSchema {
            AppId = 10,
            AppName = "受注管理",
            Revision = 3,
            Fields = [
                Field("レコード番号", "レコード番号", KintoneFieldType.RecordNumber),
                Field("customer_name", "顧客名", KintoneFieldType.SingleLineText),
                Field("Memo", "メモ", KintoneFieldType.MultiLineText),
                Field("rich_text", "説明", KintoneFieldType.RichText),
                Field("amount", "金額", KintoneFieldType.Number),
                Field("total", "合計", KintoneFieldType.Calc),
                Field("order_date", "受注日", KintoneFieldType.Date),
                Field("order_time", "受注時刻", KintoneFieldType.Time),
                Field("shipped_at", "出荷日時", KintoneFieldType.DateTime),
                status,
                Field("priority", "優先度", KintoneFieldType.RadioButton),
                Field("tags", "タグ", KintoneFieldType.CheckBox),
                Field("areas", "地域", KintoneFieldType.MultiSelect),
                Field("url", "URL", KintoneFieldType.LinkUrl),
                Field("tel", "電話", KintoneFieldType.LinkTelephone),
                Field("mail", "メール", KintoneFieldType.LinkEmail),
                Field("担当者", "担当者", KintoneFieldType.UserSelect),
                Field("departments", "部署", KintoneFieldType.OrganizationSelect),
                Field("groups", "グループ", KintoneFieldType.GroupSelect),
                Field("請求番号", "請求番号", KintoneFieldType.SingleLineText),
            ],
            SubTables = [
                new() {
                    FieldCode = "items",
                    Label = "明細",
                    Fields = [
                        Field("item_name", "商品名", KintoneFieldType.SingleLineText),
                        Field("qty", "数量", KintoneFieldType.Number),
                        Field("photos", "写真", KintoneFieldType.File),
                    ],
                },
            ],
        };
    }
}
