using System.Text;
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
/// Go コードエミッター
/// </summary>
/// <remarks>
/// 値だけを持つ構造体を、gofmt の書式で生成する。kintone REST API の応答（type と value の入れ子）との変換は含まない。
/// 生成結果が環境によって変わらないよう、改行は常に LF にする。
/// </remarks>
/// <param name="mapperFactory">型マッパーファクトリー</param>
/// <param name="clock">日時プロバイダー</param>
/// <param name="logger">ロガー</param>
public class GoCodeEmitter(
    ITypeMapperFactory mapperFactory,
    IDateTimeProvider? clock = null,
    ILogger<GoCodeEmitter>? logger = null) : ICodeEmitter {

    /// <summary>
    /// 補助の型を分割する場合のファイル名（拡張子なし）
    /// </summary>
    private const string HelperFileName = "KintoneTypes";

    /// <summary>
    /// 補助の型の定義。REST API の応答に含まれる形と同じため、json タグを付ける
    /// </summary>
    private static readonly (string Name, string Code)[] HelperTypes = [
        ("KintoneFile", "// KintoneFile は添付ファイル\n"
            + "type KintoneFile struct {\n"
            + "\tContentType string `json:\"contentType\"`\n"
            + "\tFileKey     string `json:\"fileKey\"`\n"
            + "\tName        string `json:\"name\"`\n"
            + "\tSize        string `json:\"size\"`\n"
            + "}\n"),
        ("KintoneUser", CodeAndNameStruct("KintoneUser", "ユーザー")),
        ("KintoneOrganization", CodeAndNameStruct("KintoneOrganization", "組織")),
        ("KintoneGroup", CodeAndNameStruct("KintoneGroup", "グループ")),
    ];

    private readonly ITypeMapper _mapper = mapperFactory.Create(GenerateLanguages.Go);
    private readonly IDateTimeProvider _clock = clock ?? new SystemDateTimeProvider();
    private readonly ILogger<GoCodeEmitter>? _logger = logger;

    /// <summary>
    /// 対応する生成言語
    /// </summary>
    public GenerateLanguages Language => GenerateLanguages.Go;

    /// <summary>
    /// コード生成を実行します
    /// </summary>
    /// <param name="schema">Kintone アプリスキーマ</param>
    /// <param name="options">コードエミッターオプション</param>
    /// <param name="nameConverter">名前変換</param>
    /// <returns>生成されたモデル結果</returns>
    public GeneratedModelResult Emit(KintoneAppSchema schema, CodeEmitterOptions options, INameConverter nameConverter) {
        this._logger?.LogInformation("Go コードの生成を開始します: AppId={AppId}", schema.AppId);

        var goOptions = (GoEmitterOptions)options;
        var mainName = goOptions.MainClassName ?? $"App{schema.AppId}";
        var typeNames = new HashSet<string>(HelperTypes.Select(h => h.Name).Append(HelperFileName).Append(mainName), StringComparer.OrdinalIgnoreCase);

        // 同じパッケージの他のアプリと重ならないよう、行の型名にはメインの型名を付ける
        var subTables = schema.SubTables
            .Select(s => (Schema: s, Name: IdentifierHelper.MakeUnique(mainName + nameConverter.ToClassName(s.Label, s.FieldCode), typeNames)))
            .ToList();

        var mainFields = schema.Fields
            .Where(f => !SystemFieldService.IsSystemField(f))
            .Select(f => (Field: f, TypeName: this._mapper.MapType(f, false)))
            .Concat(subTables.Select(s => this.ToSubTableField(s.Schema, s.Name)))
            .ToList();
        var mainDescription = string.IsNullOrWhiteSpace(schema.AppName) ? $"アプリ {schema.AppId} のレコード" : $"{schema.AppName}のレコード";
        var mainBody = EmitStruct(mainName, mainDescription, mainFields, nameConverter);
        var subTableBodies = subTables
            .Select(s => (s.Name, Body: EmitStruct(
                s.Name,
                $"{s.Schema.Label}の行 (FieldCode: {s.Schema.FieldCode})",
                s.Schema.Fields.Select(f => (f, this._mapper.MapType(f, false))),
                nameConverter)))
            .ToList();

        var usedTypes = schema.Fields.Concat(schema.SubTables.SelectMany(s => s.Fields))
            .Where(f => !SystemFieldService.IsSystemField(f))
            .Select(f => this._mapper.MapType(f, false))
            .ToHashSet();
        var usedHelpers = HelperTypes.Where(h => usedTypes.Contains($"[]{h.Name}")).ToList();

        var result = new GeneratedModelResult { Revision = schema.Revision };

        // メインのファイル
        var bodies = new List<string> { mainBody };
        if (!goOptions.SplitSubTableFiles) { bodies.AddRange(subTableBodies.Select(s => s.Body)); }
        if (!goOptions.SplitHelperFiles) { bodies.AddRange(usedHelpers.Select(h => h.Code)); }
        result.MainModelCode = this.EmitFile(goOptions, schema, bodies);

        // サブテーブルのファイル
        if (goOptions.SplitSubTableFiles) {
            result.SubTableModels.AddRange(subTableBodies.Select(s => new GeneratedSubTableModel {
                ClassName = s.Name,
                Code = this.EmitFile(goOptions, schema, [s.Body]),
            }));
        }

        // 補助の型のファイル。同じパッケージの複数のアプリで共有できるよう、使わない型も含めて常に同じ内容にする
        if (goOptions.SplitHelperFiles && usedHelpers.Count > 0) {
            result.HelperClasses.Add(new GeneratedHelperClass {
                ClassName = HelperFileName,
                Code = this.EmitFile(goOptions, null, HelperTypes.Select(h => h.Code)),
            });
        }

        this._logger?.LogInformation("Go コードの生成が完了しました: AppId={AppId}", schema.AppId);

        return result;
    }

    /// <summary>
    /// サブテーブルを、メインの構造体に含めるフィールドに変換する
    /// </summary>
    /// <param name="subTable">Kintone サブテーブルスキーマ</param>
    /// <param name="rowTypeName">行の型名</param>
    /// <returns>フィールドと型名</returns>
    private (KintoneFieldSchema Field, string TypeName) ToSubTableField(KintoneSubTableSchema subTable, string rowTypeName) {
        var field = new KintoneFieldSchema { FieldCode = subTable.FieldCode, Label = subTable.Label, FieldType = KintoneFieldType.SubTable };
        return (field, this._mapper.MapType(field, false, rowTypeName));
    }

    /// <summary>
    /// ヘッダー、パッケージ名、import を付けて、1つのファイルの内容を生成する
    /// </summary>
    /// <param name="options">Go エミッターオプション</param>
    /// <param name="schema">Kintone アプリスキーマ。複数のアプリで共有するファイルの場合は null</param>
    /// <param name="bodies">型の宣言</param>
    /// <returns>ファイルの内容</returns>
    private string EmitFile(GoEmitterOptions options, KintoneAppSchema? schema, IEnumerable<string> bodies) {
        // 生成した後に利用者が編集する前提のため、Go の決まった書式（DO NOT EDIT）は使わない。静的解析などのツールの対象から外れるのを防ぐ
        var lines = new List<string> { "This file was automatically generated by kmodel.", string.Empty };
        if (schema is not null) {
            if (!string.IsNullOrWhiteSpace(schema.AppName)) { lines.Add($"App Name : {IdentifierHelper.ToSingleLine(schema.AppName)}"); }
            lines.Add($"App Id   : {schema.AppId}");
            lines.Add($"Revision : {schema.Revision}");
        }
        lines.Add($"Generated: {this._clock.UtcNow:s} (UTC)");
        if (!string.IsNullOrWhiteSpace(options.HeaderComment)) {
            lines.AddRange(options.HeaderComment.ReplaceLineEndings("\n").Split('\n'));
        }

        var body = string.Join("\n", bodies);
        var sb = new StringBuilder();
        foreach (var line in lines) {
            sb.Append($"{options.CommentPrefix} {line}".TrimEnd()).Append('\n');
        }
        sb.Append($"\npackage {options.PackageName}\n\n");

        // 使わない import はコンパイルエラーになるため、型の宣言に出てくるものだけを出力する
        var imports = new List<string>();
        if (body.Contains(" *json.Number\n")) { imports.Add("\"encoding/json\""); }
        if (body.Contains(" *time.Time\n")) { imports.Add("\"time\""); }
        if (imports.Count == 1) {
            sb.Append($"import {imports[0]}\n\n");
        } else if (imports.Count > 1) {
            sb.Append($"import (\n{string.Concat(imports.Select(i => $"\t{i}\n"))})\n\n");
        }

        return sb.Append(body).ToString();
    }

    /// <summary>
    /// 構造体を生成する
    /// </summary>
    /// <param name="name">型名</param>
    /// <param name="description">型の説明</param>
    /// <param name="fields">フィールドと型名</param>
    /// <param name="nameConverter">名前変換</param>
    /// <returns>構造体の宣言</returns>
    private static string EmitStruct(string name, string description, IEnumerable<(KintoneFieldSchema Field, string TypeName)> fields, INameConverter nameConverter) {
        var sb = new StringBuilder();
        var fieldNames = new HashSet<string>(StringComparer.Ordinal);

        sb.Append($"// {name} は{IdentifierHelper.ToSingleLine(description)}\n");
        sb.Append($"type {name} struct {{\n");
        foreach (var (field, typeName) in fields) {
            var fieldName = nameConverter.ToPropertyName(field.Label, field.FieldCode);

            sb.Append($"\t// {IdentifierHelper.ToSingleLine($"{field.Label} (FieldCode: {field.FieldCode})")}\n");
            if (field.Options.Count > 0) {
                var choices = string.Join(", ", field.Options.OrderBy(o => o, StringComparer.Ordinal).Select(o => $"\"{o}\""));
                sb.Append($"\t// Options: [{IdentifierHelper.ToSingleLine(choices)}]\n");
            }

            // 変換できない名前は、利用者が修正する箇所が分かるよう、ビルドエラーになる形で出力する
            if (fieldName == IdentifierHelper.InvalidFieldName) {
                sb.Append("\t// TODO: フィールド名に変換できませんでした。[ ] ごと英数字の名前に修正するか、名前テーブルで指定してください。\n");
                sb.Append($"\t{IdentifierHelper.ToInvalidFieldPlaceholder(field.FieldCode)} {typeName}\n");
                continue;
            }

            sb.Append($"\t{IdentifierHelper.MakeUnique(fieldName, fieldNames)} {typeName}\n");
        }
        sb.Append("}\n");

        return sb.ToString();
    }

    /// <summary>
    /// コードと名前を持つ補助の型を生成する
    /// </summary>
    /// <param name="name">型名</param>
    /// <param name="description">型の説明</param>
    /// <returns>構造体の宣言</returns>
    private static string CodeAndNameStruct(string name, string description)
        => $"// {name} は{description}\ntype {name} struct {{\n\tCode string `json:\"code\"`\n\tName string `json:\"name\"`\n}}\n";
}
