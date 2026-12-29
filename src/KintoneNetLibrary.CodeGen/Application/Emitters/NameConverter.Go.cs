using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Domain.Models;
using KintoneNetLibrary.Extensions;

namespace KintoneNetLibrary.CodeGen.Application.Emitters;

/// <summary>
/// Go 用名前変換
/// </summary>
/// <remarks>
/// Go では、大文字で始まる名前だけがパッケージの外から見える。日本語には大文字がないため、日本語で始まるフィールド名には "X" を付ける。
/// </remarks>
public class GoNameConverter : INameConverter, INameTableApplicable {
    private NameTable? _nameTable;

    /// <summary>
    /// 変換テーブルを適用する。テーブルに指定がある名前を優先し、大文字で始まる名前にして使う
    /// </summary>
    /// <param name="table">適用する変換テーブル</param>
    public void LoadNameTable(NameTable table) {
        this._nameTable = table;
    }

    /// <summary>
    /// 型名（PascalCase）に変換する
    /// </summary>
    /// <remarks>メインの型名の後ろに付けて使うため、日本語で始まる名前にも "X" を付けない。</remarks>
    /// <param name="label">ラベル</param>
    /// <param name="code">コード</param>
    /// <param name="tableTemplate">変換テーブルのテンプレート用かどうか</param>
    /// <returns>変換後の型名</returns>
    public string ToClassName(string label, string code, bool tableTemplate = false) {
        var baseName = this.SelectBaseName(label, code);
        if (tableTemplate && !baseName.IsAscii()) { return string.Empty; }

        var name = ToUpperFirst(IdentifierHelper.ToPascalName(baseName));
        if (name.Length == 0) { return "Model"; }

        return char.IsDigit(name[0]) ? $"X{name}" : name;
    }

    /// <summary>
    /// フィールド名（PascalCase）に変換する
    /// </summary>
    /// <param name="label">ラベル</param>
    /// <param name="code">コード</param>
    /// <param name="tableTemplate">変換テーブルのテンプレート用かどうか。true の場合、日本語の名前は利用者が指定できるよう空文字を返す</param>
    /// <returns>変換後のフィールド名</returns>
    public string ToPropertyName(string label, string code, bool tableTemplate = false) {
        var baseName = this.SelectBaseName(label, code);
        if (tableTemplate && !baseName.IsAscii()) { return string.Empty; }

        var name = ToUpperFirst(IdentifierHelper.ToPascalName(baseName));
        if (name.Length == 0) { return "Field"; }

        return char.IsUpper(name[0]) ? name : $"X{name}";
    }

    /// <summary>
    /// 変換の元にする名前を選択する（変換テーブル、コード、ラベルの順）
    /// </summary>
    /// <param name="label">ラベル</param>
    /// <param name="code">コード</param>
    /// <returns>変換の元にする名前</returns>
    private string SelectBaseName(string label, string code) {
        var property = this._nameTable?.TryGet(code)?.Property;
        return string.IsNullOrWhiteSpace(property) ? IdentifierHelper.SelectBaseName(label, code) : property;
    }

    /// <summary>
    /// 先頭の文字を大文字にする
    /// </summary>
    /// <param name="name">元の名前</param>
    /// <returns>先頭を大文字にした名前</returns>
    private static string ToUpperFirst(string name) => name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];
}
