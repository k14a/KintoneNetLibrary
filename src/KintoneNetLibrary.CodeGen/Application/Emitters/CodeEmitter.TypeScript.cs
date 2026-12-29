using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Domain.Enums;
using KintoneNetLibrary.CodeGen.Domain.Models;
using KintoneNetLibrary.CodeGen.Domain.Options;
using KintoneNetLibrary.CodeGen.Domain.Schemas;
using KintoneNetLibrary.CodeGen.Infrastructure.Helpers;
using KintoneNetLibrary.CodeGen.Infrastructure.Services;
using KintoneNetLibrary.Domain.Enums;
using KintoneNetLibrary.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace KintoneNetLibrary.CodeGen.Application.Emitters;

/// <summary>
/// TypeScript コードエミッター
/// </summary>
/// <remarks>
/// 値だけを持つ interface を生成する。kintone REST API の応答（type と value の入れ子）との変換は含まない。
/// 生成結果が環境によって変わらないよう、改行は常に LF にする。
/// </remarks>
/// <param name="mapperFactory">型マッパーファクトリー</param>
/// <param name="clock">日時プロバイダー</param>
/// <param name="logger">ロガー</param>
public class TypeScriptCodeEmitter(
    ITypeMapperFactory mapperFactory,
    IDateTimeProvider? clock = null,
    ILogger<TypeScriptCodeEmitter>? logger = null) : ICodeEmitter {

    /// <summary>
    /// 補助の型を分割する場合のファイル名（拡張子なし）
    /// </summary>
    private const string HelperFileName = "KintoneTypes";

    /// <summary>
    /// 補助の型の定義
    /// </summary>
    private static readonly (string Name, string Description, string[] Properties)[] HelperTypes = [
        ("KintoneFile", "添付ファイル", ["contentType", "fileKey", "name", "size"]),
        ("KintoneUser", "ユーザー", ["code", "name"]),
        ("KintoneOrganization", "組織", ["code", "name"]),
        ("KintoneGroup", "グループ", ["code", "name"]),
    ];

    private static readonly JsonSerializerOptions StringLiteralOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly ITypeMapper _mapper = mapperFactory.Create(GenerateLanguages.TypeScript);
    private readonly IDateTimeProvider _clock = clock ?? new SystemDateTimeProvider();
    private readonly ILogger<TypeScriptCodeEmitter>? _logger = logger;

    /// <summary>
    /// 対応する生成言語
    /// </summary>
    public GenerateLanguages Language => GenerateLanguages.TypeScript;

    /// <summary>
    /// コード生成を実行します
    /// </summary>
    /// <param name="schema">Kintone アプリスキーマ</param>
    /// <param name="options">コードエミッターオプション</param>
    /// <param name="nameConverter">名前変換</param>
    /// <returns>生成されたモデル結果</returns>
    public GeneratedModelResult Emit(KintoneAppSchema schema, CodeEmitterOptions options, INameConverter nameConverter) {
        this._logger?.LogInformation("TypeScript コードの生成を開始します: AppId={AppId}", schema.AppId);

        var mainName = options.MainClassName ?? $"App{schema.AppId}";
        var typeNames = new HashSet<string>(HelperTypes.Select(h => h.Name).Append(HelperFileName).Append(mainName), StringComparer.OrdinalIgnoreCase);
        var subTables = schema.SubTables
            .Select(s => (Schema: s, Name: IdentifierHelper.MakeUnique(mainName + nameConverter.ToClassName(s.Label, s.FieldCode), typeNames)))
            .ToList();

        // 型の宣言
        var mainFields = schema.Fields
            .Where(f => !SystemFieldService.IsSystemField(f))
            .Select(f => (Field: f, TypeName: this._mapper.MapType(f, false)))
            .Concat(subTables.Select(s => this.ToSubTableField(s.Schema, s.Name)))
            .ToList();
        var mainDescription = string.IsNullOrWhiteSpace(schema.AppName) ? $"アプリ {schema.AppId} のレコード" : $"{schema.AppName}のレコード";
        var mainCode = this.EmitInterface(mainName, mainDescription, mainFields, nameConverter);
        var subTableCodes = subTables
            .Select(s => (s.Name, Code: this.EmitInterface(
                s.Name,
                $"{s.Schema.Label}の行 (FieldCode: {s.Schema.FieldCode})",
                s.Schema.Fields.Select(f => (f, this._mapper.MapType(f, false))),
                nameConverter)))
            .ToList();

        // 使用する補助の型
        var fieldTypes = schema.Fields.Concat(schema.SubTables.SelectMany(s => s.Fields)).ToList();
        var allHelpers = this.FindHelpers(fieldTypes);

        var header = this.EmitHeader(options, schema);
        var result = new GeneratedModelResult { Revision = schema.Revision };

        // メインのファイル
        var main = new StringBuilder(header);
        var imports = new List<string>();
        if (options.SplitHelperFiles) {
            var helpers = this.FindHelpers(options.SplitSubTableFiles ? schema.Fields : fieldTypes);
            if (helpers.Count > 0) { imports.Add(EmitImport(helpers, HelperFileName)); }
        }
        if (options.SplitSubTableFiles) {
            imports.AddRange(subTables.Select(s => EmitImport([s.Name], s.Name)));
        }
        AppendImports(main, imports);
        main.Append(mainCode);
        if (!options.SplitSubTableFiles) {
            foreach (var (_, code) in subTableCodes) { main.Append('\n').Append(code); }
        }
        if (!options.SplitHelperFiles) {
            foreach (var helper in allHelpers) { main.Append('\n').Append(EmitHelper(helper)); }
        }
        result.MainModelCode = main.ToString();

        // サブテーブルのファイル
        if (options.SplitSubTableFiles) {
            foreach (var ((subSchema, name), (_, code)) in subTables.Zip(subTableCodes)) {
                var sub = new StringBuilder(header);
                var helpers = this.FindHelpers(subSchema.Fields);
                if (helpers.Count > 0) {
                    AppendImports(sub, [EmitImport(helpers, options.SplitHelperFiles ? HelperFileName : mainName)]);
                }
                sub.Append(code);
                result.SubTableModels.Add(new GeneratedSubTableModel { ClassName = name, Code = sub.ToString() });
            }
        }

        // 補助の型のファイル。複数のアプリで共有できるよう、使わない型も含めて常に同じ内容にする
        if (options.SplitHelperFiles && allHelpers.Count > 0) {
            var helperCode = this.EmitHeader(options) + string.Join("\n", HelperTypes.Select(h => EmitHelper(h.Name)));
            result.HelperClasses.Add(new GeneratedHelperClass { ClassName = HelperFileName, Code = helperCode });
        }

        this._logger?.LogInformation("TypeScript コードの生成が完了しました: AppId={AppId}", schema.AppId);

        return result;
    }

    /// <summary>
    /// サブテーブルを、メインの型に含めるフィールドに変換する
    /// </summary>
    /// <param name="subTable">Kintone サブテーブルスキーマ</param>
    /// <param name="rowTypeName">行の型名</param>
    /// <returns>フィールドと型名</returns>
    private (KintoneFieldSchema Field, string TypeName) ToSubTableField(KintoneSubTableSchema subTable, string rowTypeName) {
        var field = new KintoneFieldSchema { FieldCode = subTable.FieldCode, Label = subTable.Label, FieldType = KintoneFieldType.SubTable };
        return (field, this._mapper.MapType(field, false, rowTypeName));
    }

    /// <summary>
    /// ヘッダーコメントを生成する
    /// </summary>
    /// <param name="options">コードエミッターオプション</param>
    /// <param name="schema">Kintone アプリスキーマ。複数のアプリで共有するファイルの場合は null</param>
    /// <returns>ヘッダーコメント</returns>
    private string EmitHeader(CodeEmitterOptions options, KintoneAppSchema? schema = null) {
        var lines = new List<string> {
            "-----------------------------------------------------------------------------",
            "This file was automatically generated by kmodel.",
            "Do not edit this file directly. Your changes may be overwritten.",
            string.Empty,
        };
        if (schema is not null) {
            if (!string.IsNullOrWhiteSpace(schema.AppName)) { lines.Add($"App Name : {IdentifierHelper.ToSingleLine(schema.AppName)}"); }
            lines.Add($"App Id   : {schema.AppId}");
            lines.Add($"Revision : {schema.Revision}");
        }
        lines.Add($"Generated: {this._clock.UtcNow:s} (UTC)");
        if (!string.IsNullOrWhiteSpace(options.HeaderComment)) {
            lines.AddRange(options.HeaderComment.ReplaceLineEndings("\n").Split('\n'));
        }
        lines.Add("-----------------------------------------------------------------------------");

        return string.Concat(lines.Select(l => $"{options.CommentPrefix} {l}".TrimEnd() + "\n")) + "\n";
    }

    /// <summary>
    /// interface を生成する
    /// </summary>
    /// <param name="name">型名</param>
    /// <param name="description">型の説明</param>
    /// <param name="fields">フィールドと型名</param>
    /// <param name="nameConverter">名前変換</param>
    /// <returns>interface の宣言</returns>
    private string EmitInterface(string name, string description, IEnumerable<(KintoneFieldSchema Field, string TypeName)> fields, INameConverter nameConverter) {
        var sb = new StringBuilder();
        var propertyNames = new HashSet<string>(StringComparer.Ordinal);

        sb.Append($"/** {ToDocText(description)} */\n");
        sb.Append($"export interface {name} {{\n");
        foreach (var (field, typeName) in fields) {
            var propertyName = nameConverter.ToPropertyName(field.Label, field.FieldCode);
            var summary = ToDocText($"{field.Label} (FieldCode: {field.FieldCode})");

            if (field.Options.Count > 0) {
                var choices = string.Join(", ", field.Options.OrderBy(o => o, StringComparer.Ordinal).Select(ToStringLiteral));
                sb.Append($"  /**\n   * {summary}\n   *\n   * Options: [{ToDocText(choices)}]\n   */\n");
            } else {
                sb.Append($"  /** {summary} */\n");
            }

            // 変換できない名前は、利用者が修正する箇所が分かるよう、ビルドエラーになる形で出力する
            if (propertyName == IdentifierHelper.InvalidFieldName) {
                sb.Append("  // TODO: プロパティ名に変換できませんでした。[ ] ごと英数字の名前に修正するか、名前テーブルで指定してください。\n");
                sb.Append($"  {IdentifierHelper.ToInvalidFieldPlaceholder(field.FieldCode)}: {typeName};\n");
                continue;
            }

            sb.Append($"  {ToPropertyKey(IdentifierHelper.MakeUnique(propertyName, propertyNames))}: {typeName};\n");
        }
        sb.Append("}\n");

        return sb.ToString();
    }

    /// <summary>
    /// 補助の型を生成する
    /// </summary>
    /// <param name="name">補助の型名</param>
    /// <returns>interface の宣言</returns>
    private static string EmitHelper(string name) {
        var (_, description, properties) = HelperTypes.Single(h => h.Name == name);
        return $"/** {description} */\nexport interface {name} {{\n{string.Concat(properties.Select(p => $"  {p}: string;\n"))}}}\n";
    }

    /// <summary>
    /// フィールドの型に使う補助の型を調べる
    /// </summary>
    /// <param name="fields">フィールド</param>
    /// <returns>使用する補助の型名</returns>
    private List<string> FindHelpers(IEnumerable<KintoneFieldSchema> fields) {
        var typeNames = fields.Where(f => !SystemFieldService.IsSystemField(f)).Select(f => this._mapper.MapType(f, false)).ToHashSet();
        return HelperTypes.Select(h => h.Name).Where(n => typeNames.Contains($"{n}[]")).ToList();
    }

    /// <summary>
    /// import 文を生成する
    /// </summary>
    /// <remarks>モジュール解決の設定が Node.js 向けでもバンドラー向けでも読み込めるよう、拡張子に .js を付ける。</remarks>
    /// <param name="names">読み込む型名</param>
    /// <param name="fileName">読み込むファイル名（拡張子なし）</param>
    /// <returns>import 文</returns>
    private static string EmitImport(IEnumerable<string> names, string fileName)
        => $"import type {{ {string.Join(", ", names)} }} from {ToStringLiteral($"./{fileName}.js")};\n";

    /// <summary>
    /// import 文と、その後の空行を追加する
    /// </summary>
    /// <param name="sb">文字列ビルダー</param>
    /// <param name="imports">import 文</param>
    private static void AppendImports(StringBuilder sb, List<string> imports) {
        if (imports.Count == 0) { return; }

        sb.AppendJoin(string.Empty, imports).Append('\n');
    }

    /// <summary>
    /// プロパティ名を出力用に変換する。変換テーブルで識別子に使えない名前が指定された場合は、引用符で囲む
    /// </summary>
    /// <param name="name">プロパティ名</param>
    /// <returns>出力するプロパティ名</returns>
    private static string ToPropertyKey(string name)
        => Regex.IsMatch(name, @"^[\p{L}_$][\p{L}\p{Nd}_$]*\z") ? name : ToStringLiteral(name);

    /// <summary>
    /// 文字列リテラルに変換する
    /// </summary>
    /// <param name="text">元の文字列</param>
    /// <returns>引用符で囲んだ文字列</returns>
    private static string ToStringLiteral(string text) => JsonSerializer.Serialize(text, StringLiteralOptions);

    /// <summary>
    /// ドキュメントコメントを途中で閉じないように変換する
    /// </summary>
    /// <param name="text">元の文字列</param>
    /// <returns>コメントに出力できる文字列</returns>
    private static string ToDocText(string text) => IdentifierHelper.ToSingleLine(text).Replace("*/", "*\\/");
}
