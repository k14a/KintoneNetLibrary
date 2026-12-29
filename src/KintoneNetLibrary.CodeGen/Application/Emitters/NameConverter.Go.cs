using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Domain.Models;
using KintoneNetLibrary.Extensions;

namespace KintoneNetLibrary.CodeGen.Application.Emitters;

/// <summary>
/// Go 用名前変換
/// </summary>
/// <remarks>
/// Go では、大文字で始まる名前だけがパッケージの外から見えるため、名前テーブルの指定も含めて大文字で始まる名前にする。
/// 漢字やカタカナを含むフィールド名は変換できないため、INVALID_FIELD_NAME を返す。
/// 型名はファイル名にも使うため、変換できない場合も日本語のまま返す。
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
    /// <param name="label">ラベル</param>
    /// <param name="code">コード</param>
    /// <param name="tableTemplate">変換テーブルのテンプレート用かどうか</param>
    /// <returns>変換後の型名</returns>
    public string ToClassName(string label, string code, bool tableTemplate = false) {
        var baseName = this.SelectBaseName(label, code);
        if (tableTemplate && !baseName.IsAscii()) { return string.Empty; }

        var name = IdentifierHelper.ToPascalName(baseName);
        if (name.Length == 0) { name = IdentifierHelper.KeepLettersAndDigits(baseName); }

        return name.Length == 0 ? "Model" : MakeSafeIdentifier(name);
    }

    /// <summary>
    /// フィールド名（PascalCase）に変換する
    /// </summary>
    /// <param name="label">ラベル</param>
    /// <param name="code">コード</param>
    /// <param name="tableTemplate">変換テーブルのテンプレート用かどうか。true の場合、日本語の名前は利用者が指定できるよう空文字を返す</param>
    /// <returns>変換後のフィールド名。変換できない場合は INVALID_FIELD_NAME</returns>
    public string ToPropertyName(string label, string code, bool tableTemplate = false) {
        var baseName = this.SelectBaseName(label, code);
        if (tableTemplate && !baseName.IsAscii()) { return string.Empty; }

        var name = IdentifierHelper.ToPascalName(baseName);
        return name.Length == 0 ? IdentifierHelper.InvalidFieldName : MakeSafeIdentifier(name);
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
    /// 数字で始まる名前に "X" を付ける
    /// </summary>
    /// <param name="name">変換後の名前</param>
    /// <returns>安全な識別子</returns>
    private static string MakeSafeIdentifier(string name) => char.IsDigit(name[0]) ? $"X{name}" : name;
}
