using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Domain.Schemas;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;

namespace KintoneNetLibrary.CodeGen.Application.Emitters;

/// <summary>
/// Python 型マッパー（安全・一貫性・壊れない）
/// </summary>
public class PythonTypeMapper : ITypeMapper {
    /// <summary>
    /// Kintone フィールドを Python 型にマップする（非実装）
    /// </summary>
    /// <param name="field">Kintone フィールドメタデータ</param>
    /// <returns>対応する Python 型</returns>
    /// <exception cref="NotImplementedException">このメソッドは未実装です。</exception>
    public string Map(KintoneFieldMetadata field) { throw new NotImplementedException(); }

    /// <summary>
    /// Kintone フィールドを Python 型にマップする
    /// </summary>
    /// <param name="field">Kintone フィールドスキーマ</param>
    /// <param name="useTypeHint">型ヒントを使用するかどうか</param>
    /// <param name="subTableClassName">サブテーブルのクラス名</param>
    /// <returns>対応する Python 型</returns>
    public string MapType(KintoneFieldSchema field, bool useTypeHint, string subTableClassName = "") {
        // 型ヒントを使わない場合は str にする。複数選べる選択肢だけは、1つの文字列では受け取れないため list[str] のままにする
        if (!useTypeHint && field.FieldType is not (KintoneFieldType.CheckBox or KintoneFieldType.MultiSelect)) { return "str"; }

        return field.FieldType switch {
            // 文字列系
            KintoneFieldType.SingleLineText => "str",
            KintoneFieldType.MultiLineText => "str",
            KintoneFieldType.RichText => "str",

            // 数値（kintone の数値フィールドには整数と小数の区別がないため、常に Decimal にする）
            KintoneFieldType.Number => "Decimal | None",

            // 日付・日時
            KintoneFieldType.Date => "datetime.date | None",
            KintoneFieldType.Time => "datetime.time | None",
            KintoneFieldType.DateTime => "datetime.datetime | None",

            // 選択肢系
            KintoneFieldType.CheckBox => "list[str]",
            KintoneFieldType.MultiSelect => "list[str]",
            KintoneFieldType.RadioButton => "str",
            KintoneFieldType.DropDown => "str",

            // ファイル
            KintoneFieldType.File => "list[File]",

            // ユーザー選択
            KintoneFieldType.UserSelect => "list[User]",
            KintoneFieldType.GroupSelect => "list[Group]",
            KintoneFieldType.OrganizationSelect => "list[Organization]",

            // リンク系
            KintoneFieldType.LinkUrl => "str",
            KintoneFieldType.LinkTelephone => "str",
            KintoneFieldType.LinkEmail => "str",

            // サブテーブル
            KintoneFieldType.SubTable =>
                string.IsNullOrWhiteSpace(subTableClassName)
                    ? "list[dict]" // fallback
                    : $"list[{subTableClassName}]",

            // fallback
            _ => "str"
        };
    }
}
