namespace KintoneNetLibrary.Domain.Common;

/// <summary>
/// Kintone のクエリに埋め込む値を扱うヘルパーです。
/// </summary>
public static class KintoneQueryValue {
    /// <summary>
    /// 文字列をクエリの文字列リテラル（"..."）に変換します。
    /// 値に含まれる <c>\</c> と <c>"</c> は <c>\</c> でエスケープします。
    /// </summary>
    /// <param name="value">クエリに埋め込む値（null は空文字列として扱います）</param>
    /// <returns>引用符で囲みエスケープした文字列</returns>
    public static string Quote(string? value) {
        var escaped = (value ?? string.Empty)
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }
}
