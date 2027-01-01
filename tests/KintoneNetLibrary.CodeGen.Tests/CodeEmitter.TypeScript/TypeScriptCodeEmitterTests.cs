using KintoneNetLibrary.CodeGen.Application.Emitters;
using KintoneNetLibrary.CodeGen.Domain.Models;
using KintoneNetLibrary.CodeGen.Domain.Options;
using KintoneNetLibrary.CodeGen.Domain.Schemas;
using KintoneNetLibrary.CodeGen.Infrastructure.Factories;
using KintoneNetLibrary.Domain.Enums;
using KintoneNetLibrary.Domain.Interfaces;
using Moq;
using Snapshooter.Xunit;

namespace KintoneNetLibrary.CodeGen.Tests.CodeEmitter.TypeScript;

/// <summary>
/// TypeScriptCodeEmitter の単体テストクラス
/// </summary>
public class TypeScriptCodeEmitterTests {
    /// <summary>
    /// 全フィールドタイプを、1ファイルにまとめて出力した内容
    /// </summary>
    [Fact]
    public void Emit_AllFieldTypes_SingleFile_MatchesSnapshot() {
        var result = Emit(CreateSchema(), new TypeScriptEmitterOptions {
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
        var result = Emit(CreateSchema(), new TypeScriptEmitterOptions());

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
        var result = Emit(CreateSchema(), new TypeScriptEmitterOptions { HeaderComment = "1行目\r\n2行目" });

        Assert.DoesNotContain('\r', result.MainModelCode);
        Assert.Contains("// 1行目\n// 2行目\n", result.MainModelCode);
    }

    /// <summary>
    /// クラス名の指定が、メインの型とサブテーブルの行の型に反映されること
    /// </summary>
    [Fact]
    public void Emit_MainClassName_IsUsedForTypeNames() {
        var result = Emit(CreateSchema(), new TypeScriptEmitterOptions { MainClassName = "Order" });

        Assert.Contains("export interface Order {", result.MainModelCode);
        Assert.Contains("import type { OrderItems } from \"./OrderItems.js\";", result.MainModelCode);
        Assert.Contains("  items: OrderItems[];", result.MainModelCode);
        Assert.Contains("export interface OrderItems {", result.SubTableModels.Single().Code);
    }

    /// <summary>
    /// サブテーブルだけを分割した場合、補助の型をメインのファイルから読み込むこと
    /// </summary>
    [Fact]
    public void Emit_SplitSubTableOnly_ImportsHelperFromMain() {
        var result = Emit(CreateSchema(), new TypeScriptEmitterOptions { SplitHelperFiles = false });

        Assert.Contains("export interface KintoneFile {", result.MainModelCode);
        Assert.Contains("import type { KintoneFile } from \"./App10.js\";", result.SubTableModels.Single().Code);
    }

    /// <summary>
    /// 補助の型を使わない場合は、補助の型のファイルも import も出力しないこと
    /// </summary>
    [Fact]
    public void Emit_WithoutHelperTypes_DoesNotEmitHelpers() {
        var schema = new KintoneAppSchema { AppId = 10, Fields = [Field("name", "名前", KintoneFieldType.SingleLineText)] };

        var result = Emit(schema, new TypeScriptEmitterOptions());

        Assert.Empty(result.HelperClasses);
        Assert.DoesNotContain("import", result.MainModelCode);
    }

    /// <summary>
    /// 変換テーブルの指定が優先され、識別子に使えない名前は引用符で囲まれること
    /// </summary>
    [Fact]
    public void Emit_NameTable_TakesPrecedence() {
        var schema = new KintoneAppSchema {
            AppId = 10,
            Fields = [Field("顧客番号", "顧客番号", KintoneFieldType.SingleLineText), Field("区分", "区分", KintoneFieldType.SingleLineText)],
            SubTables = [new() { FieldCode = "明細行", Label = "明細行" }],
        };
        var converter = new TypeScriptNameConverter();
        converter.LoadNameTable(new NameTable {
            ["顧客番号"] = new() { Property = "customerNumber" },
            ["区分"] = new() { Property = "order-type" },
            ["明細行"] = new() { Property = "lineItems" },
        });

        var result = Emit(schema, new TypeScriptEmitterOptions(), converter);

        Assert.Contains("  customerNumber: string;", result.MainModelCode);
        Assert.Contains("  \"order-type\": string;", result.MainModelCode);
        Assert.Contains("  lineItems: App10LineItems[];", result.MainModelCode);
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

        var result = Emit(schema, new TypeScriptEmitterOptions());

        Assert.Contains("  // TODO: ", result.MainModelCode);
        Assert.Contains("  [TODO_単価税込]: string | null;\n", result.MainModelCode);
        Assert.Contains("  [TODO_受注明細]: App10受注明細[];\n", result.MainModelCode);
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

        var result = Emit(schema, new TypeScriptEmitterOptions());

        Assert.Contains("  unitPrice: string | null;", result.MainModelCode);
        Assert.Contains("  unitPrice_2: string | null;", result.MainModelCode);
        Assert.Contains("  lineItems_2: App10LineItems_2[];", result.MainModelCode);
        Assert.Equal(["App10LineItems", "App10LineItems_2"], result.SubTableModels.Select(s => s.ClassName));
    }

    /// <summary>
    /// フィールド名や選択肢に含まれる文字で、コメントが途中で閉じたり改行されたりしないこと
    /// </summary>
    [Fact]
    public void Emit_CommentText_IsEscaped() {
        var field = Field("status", "状態*/\n確認", KintoneFieldType.DropDown);
        field.Options = ["a*/b"];

        var result = Emit(new KintoneAppSchema { AppId = 10, Fields = [field] }, new TypeScriptEmitterOptions());

        Assert.Contains("   * 状態*\\/ 確認 (FieldCode: status)\n", result.MainModelCode);
        Assert.Contains("   * Options: [\"a*\\/b\"]\n", result.MainModelCode);
    }

    /// <summary>
    /// 指定したスキーマのコードを生成する
    /// </summary>
    private static GeneratedModelResult Emit(KintoneAppSchema schema, TypeScriptEmitterOptions options, TypeScriptNameConverter? converter = null) {
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(new DateTime(2024, 1, 1));

        return new TypeScriptCodeEmitter(new TypeMapperFactory(), clock.Object).Emit(schema, options, converter ?? new TypeScriptNameConverter());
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
