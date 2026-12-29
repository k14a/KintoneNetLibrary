using System.Text;
using KintoneNetLibrary.Extensions;

namespace KintoneNetLibrary.CodeGen.Application.Emitters;

/// <summary>
/// フィールドコードなどから識別子を作るための補助メソッド
/// </summary>
internal static class IdentifierHelper {
    /// <summary>
    /// 英数字の名前に変換できないことを表すフィールド名（Python 用の名前変換と同じ）
    /// </summary>
    public const string InvalidFieldName = "INVALID_FIELD_NAME";

    /// <summary>
    /// 日本語フィールド名を意味ベースで英語に変換するための辞書
    /// </summary>
    private static readonly Dictionary<string, string> Dictionary = new() {
        { "顧客", "Customer" },
        { "担当者", "Assignee" },
        { "日付", "Date" },
        { "日時", "DateTime" },
        { "時間", "Time" },
        { "金額", "Amount" },
        { "数量", "Quantity" },
        { "件名", "Subject" },
        { "備考", "Note" },
        { "名", "Name" },
        { "明細", "Meisai" },
    };

    /// <summary>
    /// ベース名を選択する（code があれば code、なければ label）
    /// </summary>
    /// <param name="label">ラベル</param>
    /// <param name="code">コード</param>
    /// <returns>ベース名</returns>
    public static string SelectBaseName(string label, string code) => string.IsNullOrWhiteSpace(code) ? label : code;

    /// <summary>
    /// PascalCase の名前に変換する
    /// </summary>
    /// <remarks>
    /// ひらがなはローマ字にする。漢字やカタカナを含む場合は、一部だけを変換すると別の名前と取り違えるため、変換せずに空文字を返す。
    /// 数字で始まる場合の接頭辞は付けない。
    /// </remarks>
    /// <param name="baseName">変換対象の文字列</param>
    /// <returns>変換後の名前。英数字の名前に変換できない場合は空文字</returns>
    public static string ToPascalName(string baseName) {
        if (Dictionary.TryGetValue(baseName, out var mapped)) { return mapped; }

        var normalized = baseName.Normalize(NormalizationForm.FormKC);
        return normalized.All(c => c <= 127 || IsHiragana(c)) ? normalized.ToRoman().ToPascalCase() : string.Empty;
    }

    /// <summary>
    /// 名前に変換できないフィールドの、フィールド名の代わりに出力する文字列を作る
    /// </summary>
    /// <remarks>利用者が修正する箇所をビルドエラーで分かるように、TypeScript、Go、Python のどれでもエラーになる書き方にする。</remarks>
    /// <param name="fieldCode">フィールドコード</param>
    /// <returns>ビルドエラーになる文字列（例: [TODO_顧客番号]）</returns>
    public static string ToInvalidFieldPlaceholder(string fieldCode) => $"[{ToInvalidName(fieldCode)}]";

    /// <summary>
    /// 名前に変換できないフィールドの、仮の名前を作る
    /// </summary>
    /// <param name="fieldCode">フィールドコード</param>
    /// <returns>仮の名前（例: TODO_顧客番号）</returns>
    public static string ToInvalidName(string fieldCode) => $"TODO_{KeepLettersAndDigits(fieldCode)}";

    /// <summary>
    /// プロパティ名に変換できないことを利用者に伝える、C# の #error ディレクティブを作る
    /// </summary>
    /// <remarks>仮の名前は C# の識別子として有効で、それだけではビルドが通るため、#error で該当する行をエラーにする。</remarks>
    /// <param name="fieldCode">フィールドコード</param>
    /// <returns>#error ディレクティブ</returns>
    public static string ToCSharpErrorDirective(string fieldCode)
        => $"#error プロパティ名に変換できませんでした。{ToInvalidName(fieldCode)} を英数字の名前に修正してこの行を削除するか、名前テーブルで指定してください。(フィールドコード: {ToSingleLine(fieldCode)})";

    /// <summary>
    /// 使用済みの名前と重ならない名前を返し、使用済みに加える
    /// </summary>
    /// <param name="name">元の名前</param>
    /// <param name="usedNames">使用済みの名前</param>
    /// <returns>重なる場合は、末尾に番号を付けた名前</returns>
    public static string MakeUnique(string name, HashSet<string> usedNames) {
        var candidate = name;
        for (var i = 2; !usedNames.Add(candidate); i++) {
            candidate = $"{name}_{i}";
        }

        return candidate;
    }

    /// <summary>
    /// コメントに出力できるよう、改行を空白に置き換える
    /// </summary>
    /// <param name="text">元の文字列</param>
    /// <returns>1行にした文字列</returns>
    public static string ToSingleLine(string text) => text.ReplaceLineEndings(" ").Trim();

    /// <summary>
    /// ローマ字に変換できるひらがなかどうか（長音の「ー」を含む）
    /// </summary>
    /// <param name="c">判定対象の文字</param>
    /// <returns>変換できる場合は true</returns>
    private static bool IsHiragana(char c) => c is 'ー' or 'っ' || c.ToString().ToRoman().Length > 0 || "ゃゅょ".Contains(c);

    /// <summary>
    /// 識別子に使える文字と数字だけを、日本語も含めて残す
    /// </summary>
    /// <param name="text">元の文字列</param>
    /// <returns>文字と数字だけの文字列</returns>
    public static string KeepLettersAndDigits(string text) {
        var sb = new StringBuilder();
        foreach (var rune in text.EnumerateRunes().Where(r => Rune.IsLetter(r) || Rune.IsDigit(r))) {
            sb.Append(rune);
        }

        return sb.ToString();
    }
}
