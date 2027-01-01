using System.Text;
using Humanizer;
using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Domain.Enums;
using KintoneNetLibrary.CodeGen.Domain.Models;
using KintoneNetLibrary.CodeGen.Domain.Options;
using KintoneNetLibrary.CodeGen.Domain.Schemas;
using KintoneNetLibrary.CodeGen.Infrastructure.Helpers;
using KintoneNetLibrary.CodeGen.Infrastructure.Services;
using KintoneNetLibrary.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace KintoneNetLibrary.CodeGen.Application.Emitters;

/// <summary>
/// C# コードエミッター
/// </summary>
/// <param name="mapperFactory">型マッパーファクトリー</param>
/// <param name="xml">XML コメントビルダー</param>
/// <param name="subTableEmitter">サブテーブルエミッター</param>
/// <param name="helperEmitter">ヘルパークラスエミッター</param>
/// <param name="clock">現在日時の取得元。省略した場合はシステムの時刻を使う</param>
/// <param name="logger">ロガー</param>
public class CSharpCodeEmitter(
    ITypeMapperFactory mapperFactory,
    IXmlCommentBuilder xml,
    ISubTableEmitter subTableEmitter,
    IHelperClassEmitter helperEmitter,
    IDateTimeProvider? clock = null,
    ILogger<CSharpCodeEmitter>? logger = null) : ICodeEmitter {

    private INameConverter? _converter;
    private readonly ITypeMapper _mapper = mapperFactory.Create(GenerateLanguages.CSharp);

    private readonly IXmlCommentBuilder _xml = xml;
    private readonly ISubTableEmitter _subTableEmitter = subTableEmitter;
    private readonly IHelperClassEmitter _helperEmitter = helperEmitter;
    private readonly IDateTimeProvider _clock = clock ?? new SystemDateTimeProvider();
    private readonly ILogger<CSharpCodeEmitter>? _logger = logger;

    /// <summary>
    /// 対応する生成言語
    /// </summary>
    public GenerateLanguages Language => GenerateLanguages.CSharp;

    /// <summary>
    /// Kintone アプリスキーマから C# コードを生成する
    /// </summary>
    /// <param name="schema">Kintone アプリスキーマ</param>
    /// <param name="options">コードエミッターオプション</param>
    /// <param name="nameConverter">名前変換</param>
    /// <returns>生成されたモデル結果</returns>
    public GeneratedModelResult Emit(KintoneAppSchema schema, CodeEmitterOptions options, INameConverter nameConverter) {
        this._converter = nameConverter;
        this._logger?.LogInformation("C# コードの生成を開始します: AppId={AppId}", schema.AppId);

        try {
            var csOptions = (CSharpEmitterOptions)options;
            var result = new GeneratedModelResult {
                Revision = schema.Revision
            };

            // 1. サブテーブル生成（メインモデルから行クラスを参照するため、先にクラス名を確定させる）
            foreach (var sub in schema.SubTables) {
                result.SubTableModels.Add(
                    this._subTableEmitter.EmitSubTable(sub.FieldCode, sub, csOptions, nameConverter)
                );
            }

            // 2. メインモデル生成
            var subTableClassNames = result.SubTableModels.Select(m => m.ClassName).ToList();
            result.MainModelCode = this.EmitMainModel(schema, csOptions, subTableClassNames);

            // 3. pure モードなら補助クラス生成
            if (!csOptions.UseKintoneNetLibrary) {
                result.HelperClasses.AddRange(
                    this._helperEmitter.EmitHelperClasses(csOptions)
                );
            }

            return result;

        } finally {
            this._logger?.LogInformation("C# コードの生成が完了しました: AppId={AppId}", schema.AppId);
        }
    }

    /// <summary>
    /// メインモデルを生成する
    /// </summary>
    /// <param name="schema">Kintone アプリスキーマ</param>
    /// <param name="options">C# エミッターオプション</param>
    /// <param name="subTableClassNames">生成済みのサブテーブル行クラス名（スキーマのサブテーブルと同じ順序）</param>
    /// <returns>生成されたメインモデルのコード</returns>
    private string EmitMainModel(KintoneAppSchema schema, CSharpEmitterOptions options, IReadOnlyList<string> subTableClassNames) {
        var sb = new StringBuilder();

        // ヘッダーコメント
        this.EmitHeaderComment(sb, schema, options);

        // using セクション
        this.EmitUsingSection(sb, options);

        // namespace
        sb.AppendLine($"namespace {options.Namespace};");
        sb.AppendLine();

        // class header
        this.EmitClassName(sb, schema, options);
        sb.AppendLine("{");

        // properties
        foreach (var field in schema.Fields) {
            // システムフィールドはスキップ
            if (options.UseKintoneNetLibrary && SystemFieldService.IsSystemField(field)) { continue; }
            this.EmitProperty(sb, field, options);
        }

        foreach (var (sub, className) in schema.SubTables.Zip(subTableClassNames)) {
            this.EmitSubTables(sb, sub, options, className);
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    /// <summary>
    /// ヘッダーコメントを出力する
    /// </summary>
    /// <param name="sb">文字列ビルダー</param>
    /// <param name="schema">Kintone アプリスキーマ</param>
    /// <param name="options">C# エミッターオプション</param>
    private void EmitHeaderComment(StringBuilder sb, KintoneAppSchema schema, CSharpEmitterOptions options) {
        sb.AppendLine("// -----------------------------------------------------------------------------");
        sb.AppendLine("// This file was automatically generated by kmodel.");
        sb.AppendLine("//");
        var appName = this._converter!.ToClassName(schema.AppName, schema.AppId.ToString());
        sb.AppendLine($"// App Name : {appName}");
        sb.AppendLine($"// App Id : {schema.AppId}");
        sb.AppendLine($"// Revision : {schema.Revision}");
        sb.AppendLine($"// Namespace: {options.Namespace}");
        sb.AppendLine($"// Generated: {this._clock.UtcNow:s} (UTC)");
        if (!string.IsNullOrWhiteSpace(options.HeaderComment)) {
            sb.AppendLine($"// Note : {options.HeaderComment}");
        }
        sb.AppendLine("// -----------------------------------------------------------------------------");
        sb.AppendLine();
    }

    /// <summary>
    /// using セクションを出力する
    /// </summary>
    /// <param name="sb">文字列ビルダー</param>
    /// <param name="options">C# エミッターオプション</param>
    private void EmitUsingSection(StringBuilder sb, CSharpEmitterOptions options) {
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        if (options.UseKintoneNetLibrary) {
            sb.AppendLine("using KintoneNetLibrary.Domain.Entities;");
            sb.AppendLine("using KintoneNetLibrary.Domain.Access;");
            sb.AppendLine("using KintoneNetLibrary.Domain.Enums;");
        }
        sb.AppendLine();
    }

    /// <summary>
    /// クラス名を出力する
    /// </summary>
    /// <param name="sb">文字列ビルダー</param>
    /// <param name="schema">Kintone アプリスキーマ</param>
    /// <param name="options">C# エミッターオプション</param>
    private void EmitClassName(StringBuilder sb, KintoneAppSchema schema, CSharpEmitterOptions options) {
        var className = options.MainClassName;
        // record は class（KintoneModelBase）を継承できないため、KintoneNetLibrary を使用する場合は常に class にする
        var keyword = options.UseRecord && !options.UseKintoneNetLibrary ? "record" : "class";
        var partial = options.UsePartial ? "partial " : "";
        sb.Append($"public {partial}{keyword} {className}");
        if (options.UseKintoneNetLibrary) {
            sb.Append(" : KintoneModelBase<" + className + ">");
        }
        sb.AppendLine();
    }

    /// <summary>
    /// プロパティを出力する
    /// </summary>
    /// <param name="sb">文字列ビルダー</param>
    /// <param name="field">Kintone フィールドスキーマ</param>
    /// <param name="options">C# エミッターオプション</param>
    private void EmitProperty(StringBuilder sb, KintoneFieldSchema field, CSharpEmitterOptions options) {
        var propName = this._converter!.ToPropertyName(field.Label, field.FieldCode);
        var typeName = this._mapper.MapType(field, options.UseKintoneNetLibrary);

        // 変換失敗（"_"）を検知
        if (propName == "_") {
            // 利用者が修正する箇所が分かるよう、ビルドエラーにする
            propName = IdentifierHelper.ToInvalidName(field.FieldCode);
            sb.AppendLine(IdentifierHelper.ToCSharpErrorDirective(field.FieldCode));

            // ログ出力
            this._logger?.LogWarning("プロパティの生成に失敗しました。ラベル：{Label}/フィールドコード：{FieldCode}", field.Label, field.FieldCode);
        }

        // XML コメント
        var xml = this._xml.BuildForField(field);
        sb.AppendLine(xml);

        // KintoneItemAttribute
        this.EmitAttributes(sb, field, options);

        // 初期化が必要な型の場合は初期化コードを追加
        string initializer = "";
        // List<T>は常に「new()」
        if (typeName.StartsWith("List<")) {
            initializer = " = new();";
        } else if (typeName == "string") {
            initializer = " = string.Empty;";
        }

        // プロパティ本体
        sb.AppendLine($"    public {typeName} {propName} {{ get; set; }}{initializer}");
        sb.AppendLine();
    }

    /// <summary>
    /// サブテーブルを出力する
    /// </summary>
    /// <param name="sb">文字列ビルダー</param>
    /// <param name="schema">Kintone サブテーブルスキーマ</param>
    /// <param name="options">C# エミッターオプション</param>
    /// <param name="className">サブテーブルの行クラス名</param>
    private void EmitSubTables(StringBuilder sb, KintoneSubTableSchema schema, CSharpEmitterOptions options, string className) {
        // 単数形のプロパティ名（NameTable 優先）
        var propNameSingular = this._converter!.ToPropertyName(schema.Label, schema.FieldCode, true);

        // Humanizer で複数形化
        var propNamePlural = propNameSingular.Pluralize();

        // 変換失敗（"_"）の場合は、利用者が修正する箇所が分かるよう、ビルドエラーにする
        if (propNameSingular == "_") {
            propNamePlural = IdentifierHelper.ToInvalidName(schema.FieldCode);
            sb.AppendLine(IdentifierHelper.ToCSharpErrorDirective(schema.FieldCode));
            this._logger?.LogWarning("サブテーブルのプロパティの生成に失敗しました。ラベル：{Label}/フィールドコード：{FieldCode}", schema.Label, schema.FieldCode);
        }

        // XML コメント
        sb.AppendLine(this._xml.BuildForSubTable(schema));

        // KintoneItemAttribute
        if (options.UseKintoneNetLibrary) {
            sb.AppendLine($"    [KintoneItem(FieldCode = \"{schema.FieldCode}\", FieldType = KintoneFieldType.SubTable)]");
        }

        // プロパティ本体
        sb.AppendLine($"    public List<{className}> {propNamePlural} {{ get; set; }} = new();");
        sb.AppendLine();
    }

    /// <summary>
    /// 属性を出力する
    /// </summary>
    /// <param name="sb">文字列ビルダー</param>
    /// <param name="field">Kintone フィールドスキーマ</param>
    /// <param name="options">C# エミッターオプション</param>
    private void EmitAttributes(StringBuilder sb, KintoneFieldSchema field, CSharpEmitterOptions options) {
        if (options.UseKintoneNetLibrary) {
            // 必須でない場合は既定値のため、出力しない
            var required = field.Required ? ", IsRequired = true" : "";
            sb.AppendLine($"    [KintoneItem(FieldCode = \"{field.FieldCode}\", FieldType = KintoneFieldType.{field.FieldType}{required})]");
        }
    }
}
