using System.Collections;
using System.Globalization;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;

namespace KintoneNetLibrary.Infrastructure.Helpers;

/// <summary>
/// クエリの条件に使う値と、in / not in に相当する条件を組み立てるヘルパーです。
/// </summary>
/// <remarks>
/// <c>KintoneQuery</c> のメソッド（<c>In</c> など）と、<c>Where</c> に渡すラムダ式の変換で共有します。
/// </remarks>
internal static class KintoneConditionFormatter {
    /// <summary>
    /// 値をクエリの表記に変換します。
    /// </summary>
    /// <param name="value">比較値（null と、値が設定されていない kintone の型は、空を表す <c>""</c> になる）</param>
    /// <param name="timeZone"><see cref="DateTimeKind.Unspecified"/> の日時を解釈するタイムゾーン</param>
    /// <param name="fieldType">比較するフィールドの種類（不明な場合は null）</param>
    /// <returns>クエリの表記</returns>
    public static string FormatValue(object? value, TimeZoneInfo timeZone, KintoneFieldType? fieldType = null) {
        return value switch {
            null => KintoneQueryValue.Quote(null),
            string s => KintoneQueryValue.Quote(s),
            bool b => b ? "true" : "false",
            DateTime dt => FormatDateTime(dt, timeZone, fieldType),
            DateTimeOffset dto => fieldType is KintoneFieldType.Date or KintoneFieldType.Time
                ? FormatDateTime(TimeZoneInfo.ConvertTime(dto, timeZone).DateTime, timeZone, fieldType)
                : FormatDateTime(dto.UtcDateTime, timeZone, fieldType),
            DateOnly d => KintoneQueryValue.Quote(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            TimeOnly t => KintoneQueryValue.Quote(t.ToString("HH:mm", CultureInfo.InvariantCulture)),
            KintoneDateTime kdt => kdt.HasValue
                ? FormatDateTime(kdt.Value, timeZone, fieldType ?? kdt.FieldType)
                : KintoneQueryValue.Quote(null),
            KintoneDateOnly kdo => FormatValue(kdo.Value, timeZone, fieldType),
            KintoneTimeOnly kto => FormatValue(kto.Value, timeZone, fieldType),
            KintoneUser user => KintoneQueryValue.Quote(user.Code),
            sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal
                => Convert.ToString(value, CultureInfo.InvariantCulture)!,
            _ => KintoneQueryValue.Quote(value.ToString())
        };
    }

    /// <summary>
    /// フィールドの値が、いずれかの値に一致する（しない）条件を作成します。
    /// </summary>
    /// <remarks>
    /// 日付・時刻・日時のフィールドは、kintone が in / not in に対応していないため、
    /// 同じ意味になる <c>=</c> と or（否定の場合は <c>!=</c> と and）で出力します。
    /// </remarks>
    /// <param name="fieldCode">フィールドコード</param>
    /// <param name="fieldType">フィールドの種類（不明な場合は null）</param>
    /// <param name="values">比較値のリスト</param>
    /// <param name="negate">いずれにも一致しない条件にする場合は true</param>
    /// <param name="timeZone"><see cref="DateTimeKind.Unspecified"/> の日時を解釈するタイムゾーン</param>
    /// <param name="parenthesize">複数の比較を and / or でつないだ場合に、全体を括弧で囲む場合は true</param>
    /// <returns>条件の文字列</returns>
    /// <exception cref="ArgumentNullException">比較値のリストが null の場合にスローされます</exception>
    /// <exception cref="ArgumentException">比較値のリストが空の場合にスローされます</exception>
    public static string BuildInCondition(string fieldCode, KintoneFieldType? fieldType, IEnumerable values, bool negate, TimeZoneInfo timeZone, bool parenthesize = false) {
        ArgumentNullException.ThrowIfNull(values);

        var items = Flatten(values).ToList();
        if (items.Count == 0) {
            throw new ArgumentException("値のリストが空です。", nameof(values));
        }

        var formatted = items.Select(v => FormatValue(v, timeZone, fieldType)).ToList();

        if (IsDateOrTimeField(fieldType) || (fieldType is null && items.Any(IsDateOrTimeValue))) {
            var condition = string.Join(negate ? " and " : " or ", formatted.Select(v => $"{fieldCode} {(negate ? "!=" : "=")} {v}"));
            return parenthesize && formatted.Count > 1 ? $"({condition})" : condition;
        }

        return $"{fieldCode} {(negate ? "not in" : "in")} ({string.Join(", ", formatted)})";
    }

    /// <summary>
    /// 日時を、フィールドの種類に合わせた表記に変換します。
    /// </summary>
    private static string FormatDateTime(DateTime value, TimeZoneInfo timeZone, KintoneFieldType? fieldType) {
        if (fieldType == KintoneFieldType.Date) { return FormatValue(DateOnly.FromDateTime(value), timeZone); }
        if (fieldType == KintoneFieldType.Time) { return FormatValue(TimeOnly.FromDateTime(value), timeZone); }

        var utc = value.Kind == DateTimeKind.Unspecified
            ? TimeZoneInfo.ConvertTimeToUtc(value, timeZone)
            : value.ToUniversalTime();
        return KintoneQueryValue.Quote(utc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// 値のリストの中にリストがある場合に、1 つのリストに展開します。
    /// </summary>
    private static IEnumerable<object?> Flatten(IEnumerable values) {
        foreach (var value in values) {
            if (value is IEnumerable nested and not string) {
                foreach (var item in Flatten(nested)) { yield return item; }
            } else {
                yield return value;
            }
        }
    }

    /// <summary>
    /// in / not in に対応していない、日付・時刻・日時のフィールドかどうかを判定します。
    /// </summary>
    private static bool IsDateOrTimeField(KintoneFieldType? fieldType) => fieldType
        is KintoneFieldType.Date or KintoneFieldType.Time or KintoneFieldType.DateTime
        or KintoneFieldType.CreatedTime or KintoneFieldType.UpdatedTime;

    /// <summary>
    /// 日付・時刻・日時の値かどうかを判定します。
    /// </summary>
    private static bool IsDateOrTimeValue(object? value) => value
        is DateTime or DateTimeOffset or DateOnly or TimeOnly
        or KintoneDateTime or KintoneDateOnly or KintoneTimeOnly;
}
