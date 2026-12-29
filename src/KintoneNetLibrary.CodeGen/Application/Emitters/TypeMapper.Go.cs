using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Domain.Schemas;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;

namespace KintoneNetLibrary.CodeGen.Application.Emitters;

/// <summary>
/// Go 型マッパー
/// </summary>
public class GoTypeMapper : ITypeMapper {
    /// <summary>
    /// Kintone フィールドを Go 型にマップする
    /// </summary>
    /// <param name="field">Kintone フィールドメタデータ</param>
    /// <returns>対応する Go 型</returns>
    public string Map(KintoneFieldMetadata field) => MapFieldType(field.FieldType, string.Empty);

    /// <summary>
    /// Kintone フィールドを Go 型にマップする
    /// </summary>
    /// <param name="field">Kintone フィールドスキーマ</param>
    /// <param name="useLibrary">Go では使用しない</param>
    /// <param name="subTableClassName">サブテーブルの行の型名</param>
    /// <returns>対応する Go 型</returns>
    public string MapType(KintoneFieldSchema field, bool useLibrary, string subTableClassName = "") => MapFieldType(field.FieldType, subTableClassName);

    /// <summary>
    /// フィールドタイプを Go 型にマップする
    /// </summary>
    /// <param name="fieldType">フィールドタイプ</param>
    /// <param name="subTableClassName">サブテーブルの行の型名</param>
    /// <returns>対応する Go 型</returns>
    private static string MapFieldType(KintoneFieldType fieldType, string subTableClassName) {
        return fieldType switch {
            // 数値（標準ライブラリには10進数型がなく、float64 では精度が落ちるため、元の桁を保持する json.Number にする）
            KintoneFieldType.Number => "*json.Number",

            // 日付・日時（time.Time の JSON の読み込みは RFC 3339 の日時だけに対応するため、日付と時刻は文字列にする）
            KintoneFieldType.DateTime => "*time.Time",
            KintoneFieldType.Date => "*string",
            KintoneFieldType.Time => "*string",

            // 選択肢系
            KintoneFieldType.DropDown => "*string",
            KintoneFieldType.CheckBox => "[]string",
            KintoneFieldType.MultiSelect => "[]string",

            // ファイル
            KintoneFieldType.File => "[]KintoneFile",

            // ユーザー選択
            KintoneFieldType.UserSelect => "[]KintoneUser",
            KintoneFieldType.GroupSelect => "[]KintoneGroup",
            KintoneFieldType.OrganizationSelect => "[]KintoneOrganization",

            // サブテーブル
            KintoneFieldType.SubTable =>
                string.IsNullOrWhiteSpace(subTableClassName)
                    ? "[]map[string]any" // fallback
                    : $"[]{subTableClassName}",

            // 文字列系、リンク系、計算、ラジオボタンなど
            _ => "string"
        };
    }
}
