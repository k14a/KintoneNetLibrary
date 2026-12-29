using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Domain.Models;
using KintoneNetLibrary.Extensions;

namespace KintoneNetLibrary.CodeGen.Application.Emitters;

/// <summary>
/// TypeScript 用名前変換
/// </summary>
/// <remarks>TypeScript の識別子には日本語を使えるため、ローマ字にできない名前は日本語のまま残す。</remarks>
public class TypeScriptNameConverter : INameConverter, INameTableApplicable {
    private NameTable? _nameTable;

    /// <summary>
    /// 変換テーブルを適用する。テーブルに指定がある名前は、変換せずに優先して使う
    /// </summary>
    /// <param name="table">適用する変換テーブル</param>
    public void LoadNameTable(NameTable table) {
        this._nameTable = table;
    }

    /// <summary>
    /// 型名（PascalCase）に変換する
    /// </summary>
    /// <param name="label">ラベル</param>
    /// <param name="code">コード</param>
    /// <param name="tableTemplate">変換テーブルのテンプレート用かどうか</param>
    /// <returns>変換後の型名</returns>
    public string ToClassName(string label, string code, bool tableTemplate = false) {
        var baseName = this.FindMappedName(code) ?? IdentifierHelper.SelectBaseName(label, code);
        if (tableTemplate && !baseName.IsAscii()) { return string.Empty; }

        return MakeSafeIdentifier(IdentifierHelper.ToPascalName(baseName), "Model");
    }

    /// <summary>
    /// プロパティ名（camelCase）に変換する
    /// </summary>
    /// <param name="label">ラベル</param>
    /// <param name="code">コード</param>
    /// <param name="tableTemplate">変換テーブルのテンプレート用かどうか。true の場合、日本語の名前は利用者が指定できるよう空文字を返す</param>
    /// <returns>変換後のプロパティ名</returns>
    public string ToPropertyName(string label, string code, bool tableTemplate = false) {
        var mapped = this.FindMappedName(code);
        if (mapped is not null) { return mapped; }

        var baseName = IdentifierHelper.SelectBaseName(label, code);
        if (tableTemplate && !baseName.IsAscii()) { return string.Empty; }

        return MakeSafeIdentifier(ToCamelName(IdentifierHelper.ToPascalName(baseName)), "field");
    }

    /// <summary>
    /// 変換テーブルに指定された名前を取得する
    /// </summary>
    /// <param name="code">フィールドコード</param>
    /// <returns>指定された名前。指定がない場合は null</returns>
    private string? FindMappedName(string code) {
        var property = this._nameTable?.TryGet(code)?.Property;
        return string.IsNullOrWhiteSpace(property) ? null : property;
    }

    /// <summary>
    /// PascalCase の名前を camelCase に変換する。先頭に大文字が続く場合は、最初の単語をまとめて小文字にする（例: "VATRate" → "vatRate"）
    /// </summary>
    /// <param name="name">PascalCase の名前</param>
    /// <returns>camelCase の名前</returns>
    private static string ToCamelName(string name) {
        var upperCount = name.TakeWhile(char.IsAsciiLetterUpper).Count();

        // 後ろに小文字が続く場合、最後の大文字は次の単語の先頭
        if (upperCount > 1 && upperCount < name.Length && char.IsAsciiLetterLower(name[upperCount])) { upperCount--; }

        return name[..upperCount].ToLowerInvariant() + name[upperCount..];
    }

    /// <summary>
    /// 安全な識別子に変換する
    /// </summary>
    /// <param name="name">変換後の名前</param>
    /// <param name="fallback">使える文字がない場合の名前</param>
    /// <returns>安全な識別子</returns>
    private static string MakeSafeIdentifier(string name, string fallback) {
        if (name.Length == 0) { return fallback; }

        return char.IsDigit(name[0]) ? $"_{name}" : name;
    }
}
