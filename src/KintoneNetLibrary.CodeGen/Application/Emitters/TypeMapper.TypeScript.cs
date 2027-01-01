using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Domain.Schemas;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;

namespace KintoneNetLibrary.CodeGen.Application.Emitters;

/// <summary>
/// TypeScript 型マッパー
/// </summary>
public class TypeScriptTypeMapper : ITypeMapper {
    /// <summary>
    /// Kintone フィールドを TypeScript 型にマップする
    /// </summary>
    /// <param name="field">Kintone フィールドメタデータ</param>
    /// <returns>対応する TypeScript 型</returns>
    public string Map(KintoneFieldMetadata field) => MapFieldType(field.FieldType, string.Empty);

    /// <summary>
    /// Kintone フィールドを TypeScript 型にマップする
    /// </summary>
    /// <param name="field">Kintone フィールドスキーマ</param>
    /// <param name="useLibrary">TypeScript では使用しない</param>
    /// <param name="subTableClassName">サブテーブルの行の型名</param>
    /// <returns>対応する TypeScript 型</returns>
    public string MapType(KintoneFieldSchema field, bool useLibrary, string subTableClassName = "") => MapFieldType(field.FieldType, subTableClassName);

    /// <summary>
    /// フィールドタイプを TypeScript 型にマップする
    /// </summary>
    /// <param name="fieldType">フィールドタイプ</param>
    /// <param name="subTableClassName">サブテーブルの行の型名</param>
    /// <returns>対応する TypeScript 型</returns>
    private static string MapFieldType(KintoneFieldType fieldType, string subTableClassName) {
        return fieldType switch {
            // 数値（kintone は文字列で返す。number では桁の多い値の精度が落ちるため、文字列のままにする）
            KintoneFieldType.Number => "string | null",

            // 日付・日時（kintone が返す文字列のままにする）
            KintoneFieldType.Date => "string | null",
            KintoneFieldType.Time => "string | null",
            KintoneFieldType.DateTime => "string | null",

            // 選択肢系
            KintoneFieldType.DropDown => "string | null",
            KintoneFieldType.CheckBox => "string[]",
            KintoneFieldType.MultiSelect => "string[]",

            // ファイル
            KintoneFieldType.File => "KintoneFile[]",

            // ユーザー選択
            KintoneFieldType.UserSelect => "KintoneUser[]",
            KintoneFieldType.GroupSelect => "KintoneGroup[]",
            KintoneFieldType.OrganizationSelect => "KintoneOrganization[]",

            // サブテーブル
            KintoneFieldType.SubTable =>
                string.IsNullOrWhiteSpace(subTableClassName)
                    ? "Record<string, unknown>[]" // fallback
                    : $"{subTableClassName}[]",

            // 文字列系、リンク系、計算、ラジオボタンなど
            _ => "string"
        };
    }
}
