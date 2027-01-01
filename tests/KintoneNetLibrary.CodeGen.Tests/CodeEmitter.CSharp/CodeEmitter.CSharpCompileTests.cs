using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using KintoneNetLibrary.CodeGen.Application.Emitters;
using KintoneNetLibrary.CodeGen.Domain.Models;
using KintoneNetLibrary.CodeGen.Domain.Options;
using KintoneNetLibrary.CodeGen.Domain.Schemas;
using KintoneNetLibrary.CodeGen.Infrastructure.Factories;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Logging.Abstractions;
using Snapshooter.Xunit;

namespace KintoneNetLibrary.CodeGen.Tests.CodeEmitter.CSharp;

/// <summary>
/// 生成したコードを実際にコンパイルし、モデルとして使えることを確認するテスト
/// </summary>
public class CSharpCodeEmitterCompileTests {
    private const string Namespace = "KintoneNetLibrary.Generated";
    private const string ModelName = "SampleModel";

    /// <summary>
    /// 生成対象に含まれない Access と AppId を補う、利用者側の partial class
    /// </summary>
    private const string CompanionCode = """
        using KintoneNetLibrary.Domain.Entities;
        namespace KintoneNetLibrary.Generated;
        public partial class SampleModel {
            public override KintoneAccessBase Access { get; init; } = new KintoneNetLibrary.Domain.Access.ApiTokenAccess("example.cybozu.com", "dummyApiToken");
            public override int AppId { get; init; } = 1;
        }
        """;

    /// <summary>
    /// 生成したコードが、どのオプションでも単独でコンパイルできること（暗黙の using は使わない）
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void GeneratedCode_Compiles(bool useLibrary, bool useRecord) {
        var result = Emit(useLibrary, useRecord);

        var errors = Compile(result, useLibrary).GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);

        Assert.True(!errors.Any(), string.Join(Environment.NewLine, errors) + Environment.NewLine + result.MainModelCode);
    }

    /// <summary>
    /// UseRecord の指定が、KintoneNetLibrary を使わない場合は record として反映されること
    /// </summary>
    [Fact]
    public void UseRecord_WithoutLibrary_EmitsRecord() {
        var result = Emit(useLibrary: false, useRecord: true);

        Assert.Contains($"public partial record {ModelName}", result.MainModelCode);
    }

    /// <summary>
    /// サブテーブルのフィールドコードが C# のキーワードでも、コンパイルできるクラス名になること
    /// </summary>
    [Fact]
    public void SubTable_KeywordFieldCode_Compiles() {
        var schema = CreateSchema();
        schema.SubTables[0].FieldCode = "class";

        var errors = Compile(Emit(true, false, schema), true).GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);

        Assert.Empty(errors);
    }

    /// <summary>
    /// プロパティ名に変換できないフィールドとサブテーブルが、1件ずつ、フィールドコードを含むビルドエラーになること
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvalidPropertyName_ReportsErrorForEachField(bool useLibrary) {
        var result = Emit(useLibrary, false, CreateInvalidNameSchema());

        var errors = Compile(result, useLibrary).GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();

        // 関係のない行のエラーは出ない
        Assert.All(errors, e => Assert.Equal("CS1029", e.Id));
        Assert.Equal(4, errors.Count);
        foreach (var code in new[] { "顧客番号", "単価(税込)", "受注明細", "商品番号" }) {
            Assert.Single(errors, e => e.GetMessage().Contains($"(フィールドコード: {code})"));
        }
    }

    /// <summary>
    /// 変換できない名前を変換テーブルで指定すると、コンパイルできること
    /// </summary>
    [Fact]
    public void InvalidPropertyName_WithNameTable_Compiles() {
        var nameTable = new NameTable {
            ["顧客番号"] = new() { Property = "CustomerNumber" },
            ["単価(税込)"] = new() { Property = "UnitPrice" },
            ["受注明細"] = new() { Property = "OrderItem" },
            ["商品番号"] = new() { Property = "ItemNumber" },
        };

        var result = Emit(true, false, CreateInvalidNameSchema(), nameTable);

        Assert.Empty(Compile(result, true).GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Contains("OrderItems { get; set; }", result.MainModelCode);
    }

    /// <summary>
    /// 生成したモデルで、ユーザー・グループ・組織選択とサブテーブルを含むレコードを読み込めること
    /// </summary>
    [Fact]
    public void GeneratedModel_LoadsRecord() {
        dynamic model = CreateModel();
        const string users = """[{"code":"c1","name":"n1"}]""";
        var json = $$$"""
            {
              "user": {"type":"USER_SELECT","value":{{{users}}} },
              "group": {"type":"GROUP_SELECT","value":{{{users}}} },
              "org": {"type":"ORGANIZATION_SELECT","value":{{{users}}} },
              "details": {"type":"SUBTABLE","value":[{"id":"10","value":{
                "item": {"type":"SINGLE_LINE_TEXT","value":"A"},
                "row_group": {"type":"GROUP_SELECT","value":{{{users}}} },
                "row_org": {"type":"ORGANIZATION_SELECT","value":{{{users}}} }
              } }] }
            }
            """;

        model.LoadFromJsonDictionary(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!);

        Assert.Equal("c1", Assert.Single((List<KintoneUser>)model.User).Code);
        Assert.Equal("c1", Assert.Single((List<KintoneGroup>)model.Group).Code);
        Assert.Equal("n1", Assert.Single((List<KintoneOrganization>)model.Org).Name);
        Assert.Equal(1, (int)model.Details.Count);
        Assert.Equal("10", (string)model.Details[0].Id);
        Assert.Equal("A", (string)model.Details[0].Item);
        Assert.Equal("c1", Assert.Single((List<KintoneGroup>)model.Details[0].RowGroup).Code);
        Assert.Equal("c1", Assert.Single((List<KintoneOrganization>)model.Details[0].RowOrg).Code);
    }

    /// <summary>
    /// 生成したモデルが、ライブラリの構造検証に通ること
    /// </summary>
    [Fact]
    public void GeneratedModel_PassesStructureValidation() {
        dynamic model = CreateModel();

        KintoneModelValidator.ValidateStructuredFields(model);
    }

    /// <summary>
    /// 必須のフィールドにだけ、メインのモデルとサブテーブルの行の両方で IsRequired が出力されること
    /// </summary>
    [Fact]
    public void RequiredField_EmitsIsRequired() {
        var result = Emit(useLibrary: true, useRecord: false, CreateRequiredSchema());

        Assert.Empty(Compile(result, true).GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        // 先頭のコメントは生成日時を含むため、比較から除く
        var mainCode = result.MainModelCode[result.MainModelCode.IndexOf("using System;", StringComparison.Ordinal)..];
        Snapshot.Match(string.Join(Environment.NewLine, [mainCode, .. result.SubTableModels.Select(s => s.Code)]));
    }

    /// <summary>
    /// KintoneNetLibrary を使わない場合は属性を出力しないため、IsRequired も出力されないこと
    /// </summary>
    [Fact]
    public void RequiredField_WithoutLibrary_DoesNotEmitIsRequired() {
        var result = Emit(useLibrary: false, useRecord: false, CreateRequiredSchema());

        Assert.DoesNotContain("IsRequired", result.MainModelCode);
        Assert.DoesNotContain("IsRequired", Assert.Single(result.SubTableModels).Code);
    }

    /// <summary>
    /// 必須と必須でないフィールドを、メインとサブテーブルの両方に含むスキーマを作成する
    /// </summary>
    private static KintoneAppSchema CreateRequiredSchema() => new() {
        AppId = 1,
        Fields = [
            new() { FieldCode = "company_name", Label = "会社名", FieldType = KintoneFieldType.SingleLineText, Required = true },
            new() { FieldCode = "note", Label = "備考", FieldType = KintoneFieldType.MultiLineText },
            new() { FieldCode = "tags", Label = "タグ", FieldType = KintoneFieldType.CheckBox, Required = true },
        ],
        SubTables = [
            new() {
                FieldCode = "details",
                Label = "明細",
                Fields = [
                    new() { FieldCode = "item", Label = "商品", FieldType = KintoneFieldType.SingleLineText, Required = true },
                    new() { FieldCode = "price", Label = "単価", FieldType = KintoneFieldType.Number },
                ]
            }
        ]
    };

    /// <summary>
    /// 各種のフィールドとサブテーブルを含むスキーマを作成する
    /// </summary>
    private static KintoneAppSchema CreateSchema() {
        List<KintoneFieldSchema> CreateFields(string prefix) => [
            new() { FieldCode = $"{prefix}text", Label = "文字列", FieldType = KintoneFieldType.SingleLineText },
            new() { FieldCode = $"{prefix}number", Label = "数値", FieldType = KintoneFieldType.Number },
            new() { FieldCode = $"{prefix}calc", Label = "計算", FieldType = KintoneFieldType.Calc },
            new() { FieldCode = $"{prefix}date", Label = "日付", FieldType = KintoneFieldType.Date },
            new() { FieldCode = $"{prefix}datetime", Label = "日時", FieldType = KintoneFieldType.DateTime, Required = true },
            new() { FieldCode = $"{prefix}time", Label = "時刻", FieldType = KintoneFieldType.Time },
            new() { FieldCode = $"{prefix}check", Label = "チェック", FieldType = KintoneFieldType.CheckBox },
            new() { FieldCode = $"{prefix}multi", Label = "複数選択", FieldType = KintoneFieldType.MultiSelect },
            new() { FieldCode = $"{prefix}radio", Label = "ラジオ", FieldType = KintoneFieldType.RadioButton },
            new() { FieldCode = $"{prefix}drop", Label = "ドロップダウン", FieldType = KintoneFieldType.DropDown },
            new() { FieldCode = $"{prefix}file", Label = "添付ファイル", FieldType = KintoneFieldType.File },
            new() { FieldCode = $"{prefix}link", Label = "リンク", FieldType = KintoneFieldType.LinkUrl },
            new() { FieldCode = $"{prefix}user", Label = "ユーザー", FieldType = KintoneFieldType.UserSelect },
            new() { FieldCode = $"{prefix}group", Label = "グループ", FieldType = KintoneFieldType.GroupSelect },
            new() { FieldCode = $"{prefix}org", Label = "組織", FieldType = KintoneFieldType.OrganizationSelect }
        ];

        return new KintoneAppSchema {
            AppId = 1,
            AppName = "SampleApp",
            Revision = 1,
            Fields = CreateFields(""),
            SubTables = [
                new() {
                    FieldCode = "details",
                    Label = "明細",
                    Fields = [
                        new() { FieldCode = "item", Label = "商品", FieldType = KintoneFieldType.SingleLineText },
                        .. CreateFields("row_")
                    ]
                },
                new() {
                    FieldCode = "history",
                    Label = "履歴",
                    Fields = [new() { FieldCode = "memo", Label = "メモ", FieldType = KintoneFieldType.MultiLineText }]
                }
            ]
        };
    }

    /// <summary>
    /// プロパティ名に変換できないフィールドとサブテーブルを含むスキーマを作成する
    /// </summary>
    private static KintoneAppSchema CreateInvalidNameSchema() => new() {
        AppId = 1,
        Fields = [
            new() { FieldCode = "name", Label = "名前", FieldType = KintoneFieldType.SingleLineText },
            new() { FieldCode = "顧客番号", Label = "顧客番号", FieldType = KintoneFieldType.SingleLineText },
            new() { FieldCode = "単価(税込)", Label = "単価", FieldType = KintoneFieldType.Number },
        ],
        SubTables = [
            new() {
                FieldCode = "受注明細",
                Label = "受注明細",
                Fields = [new() { FieldCode = "商品番号", Label = "商品番号", FieldType = KintoneFieldType.SingleLineText }]
            }
        ]
    };

    /// <summary>
    /// 実際の部品を組み合わせてコードを生成する
    /// </summary>
    private static GeneratedModelResult Emit(bool useLibrary, bool useRecord, KintoneAppSchema? schema = null, NameTable? nameTable = null) {
        var mapperFactory = new TypeMapperFactory();
        var xml = new CSharpXmlCommentBuilder(NullLogger<CSharpXmlCommentBuilder>.Instance);
        var emitter = new CSharpCodeEmitter(
            mapperFactory,
            xml,
            new CSharpSubTableEmitter(mapperFactory, xml, NullLogger<CSharpSubTableEmitter>.Instance),
            new CSharpHelperClassEmitter(NullLogger<CSharpHelperClassEmitter>.Instance));

        var options = new CSharpEmitterOptions {
            Namespace = Namespace,
            MainClassName = ModelName,
            UseRecord = useRecord,
            UseKintoneNetLibrary = useLibrary
        };

        var converter = new CSharpNameConverter();
        if (nameTable is not null) { converter.LoadNameTable(nameTable); }

        return emitter.Emit(schema ?? CreateSchema(), options, converter);
    }

    /// <summary>
    /// 生成したコード一式をコンパイルする
    /// </summary>
    private static CSharpCompilation Compile(GeneratedModelResult result, bool useLibrary) {
        IEnumerable<string> sources = [
            result.MainModelCode,
            .. result.SubTableModels.Select(s => s.Code),
            .. result.HelperClasses.Select(h => h.Code)
        ];
        if (useLibrary) { sources = sources.Append(CompanionCode); }

        // テストの実行に使われているアセンブリ（KintoneNetLibrary を含む）を参照する
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Append(typeof(KintoneUser).Assembly.Location)
            .Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));

        return CSharpCompilation.Create(
            $"Generated_{Guid.NewGuid():N}",
            sources.Select(code => CSharpSyntaxTree.ParseText(code)),
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    }

    /// <summary>
    /// 生成したコードをコンパイルして読み込み、モデルのインスタンスを作成する
    /// </summary>
    private static object CreateModel() {
        using var stream = new MemoryStream();
        var emitResult = Compile(Emit(useLibrary: true, useRecord: false), true).Emit(stream);
        Assert.True(emitResult.Success, string.Join(Environment.NewLine, emitResult.Diagnostics));

        stream.Position = 0;
        Assembly assembly = AssemblyLoadContext.Default.LoadFromStream(stream);
        return Activator.CreateInstance(assembly.GetType($"{Namespace}.{ModelName}")!)!;
    }
}
