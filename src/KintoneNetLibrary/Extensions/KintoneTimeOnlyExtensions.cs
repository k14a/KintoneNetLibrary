using KintoneNetLibrary.Domain.Entities;

namespace KintoneNetLibrary.Extensions;

/// <summary>
/// KintoneTimeOnly 拡張メソッド群
/// </summary>
public static class KintoneTimeOnlyExtensions {
    /// <summary>
    /// TimeSpan → KintoneTimeOnly に変換（00:00～23:59 のみ許可）
    /// </summary>
    public static KintoneTimeOnly ToKintoneTimeOnly(this TimeSpan span) {
        if (span < TimeSpan.Zero || span >= TimeSpan.FromDays(1)) {
            throw new ArgumentOutOfRangeException(nameof(span), "時刻は 00:00 から 23:59 の範囲で指定してください。");
        }

        return new KintoneTimeOnly(TimeOnly.FromTimeSpan(span));
    }

    /// <summary>
    /// "HH:mm" の文字列 → KintoneTimeOnly に変換
    /// </summary>
    public static KintoneTimeOnly ToKintoneTimeOnly(this string timeStr) {
        if (TimeOnly.TryParseExact(timeStr, "HH:mm", out var time)) {
            return new KintoneTimeOnly(time);
        }

        throw new FormatException("時刻の形式が正しくありません。HH:mm 形式で指定してください。");
    }

    /// <summary>
    /// KintoneTimeOnly を "HH:mm" 形式の文字列に変換
    /// </summary>
    public static string ToKintoneString(this KintoneTimeOnly kto) {
        return kto.Value?.ToString("HH:mm") ?? string.Empty;
    }

    /// <summary>
    /// DateOnly と結合して DateTime に変換（例: 2025-06-02 + 15:30 → 2025-06-02 15:30:00）
    /// </summary>
    public static DateTime ToDateTime(this KintoneTimeOnly kto, DateOnly baseDate) {
        if (!kto.Value.HasValue) {
            throw new InvalidOperationException("値が設定されていないため、DateTime に変換できません。");
        }
        return baseDate.ToDateTime(kto.Value.Value);
    }
}