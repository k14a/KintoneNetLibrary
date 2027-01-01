using System.Globalization;
using System.Text.RegularExpressions;

namespace KintoneNetLibrary.Infrastructure.Helpers;

/// <summary>
/// クエリ文字列に含まれる limit 句・offset 句を判定するヘルパークラス
/// </summary>
/// <remarks>
/// 引用符で囲まれた値の中の文字（例: <c>"limit 10"</c>）は、句として扱いません。
/// </remarks>
internal static partial class KintoneQueryClause {
    /// <summary>
    /// クエリに limit 句が含まれるかどうかを判定します
    /// </summary>
    /// <param name="query">クエリ文字列</param>
    /// <returns>limit 句が含まれる場合は true</returns>
    public static bool HasLimit(string? query) => LimitPattern().IsMatch(RemoveLiterals(query));

    /// <summary>
    /// クエリに offset 句が含まれるかどうかを判定します
    /// </summary>
    /// <param name="query">クエリ文字列</param>
    /// <returns>offset 句が含まれる場合は true</returns>
    public static bool HasOffset(string? query) => OffsetPattern().IsMatch(RemoveLiterals(query));

    /// <summary>
    /// クエリの offset 句の値を取得します
    /// </summary>
    /// <param name="query">クエリ文字列</param>
    /// <returns>offset 句の値（offset 句がない場合と、値が大きすぎる場合は 0）</returns>
    public static int GetOffset(string? query) {
        var value = OffsetPattern().Match(RemoveLiterals(query)).Groups[1].Value;
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ? offset : 0;
    }

    /// <summary>
    /// 引用符で囲まれた値を、空の値（<c>""</c>）に置き換えます
    /// </summary>
    /// <param name="query">クエリ文字列</param>
    /// <returns>値を除いたクエリ文字列</returns>
    public static string RemoveLiterals(string? query) => LiteralPattern().Replace(query ?? string.Empty, "\"\"");

    [GeneratedRegex(@"""(?:\\.|[^""\\])*""", RegexOptions.Singleline)]
    private static partial Regex LiteralPattern();

    [GeneratedRegex(@"\blimit\s+[0-9]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LimitPattern();

    [GeneratedRegex(@"\boffset\s+([0-9]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OffsetPattern();
}
