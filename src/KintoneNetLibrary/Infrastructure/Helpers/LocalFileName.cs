namespace KintoneNetLibrary.Infrastructure.Helpers;

/// <summary>
/// kintone から取得した名前を、保存先のファイル名として使える形に変換するヘルパーです。
/// </summary>
/// <remarks>
/// KintoneNetLibrary.Backup でも、このファイルをリンクして使います。
/// </remarks>
internal static class LocalFileName {
    /// <summary>
    /// ファイル名に使えない文字を <c>_</c> に置き換えます。
    /// </summary>
    /// <remarks>
    /// 使えない文字は実行環境によって異なります。ファイル名として使える名前は、そのまま返します。
    /// </remarks>
    /// <param name="name">変換する名前</param>
    /// <returns>1 つのファイル名として使える名前</returns>
    /// <exception cref="ArgumentNullException">name が null の場合にスローされます</exception>
    public static string Create(string name) {
        ArgumentNullException.ThrowIfNull(name);

        var fileName = string.Join('_', name.Split(Path.GetInvalidFileNameChars()));

        // "." や ".." のように、ドットと空白だけの名前は、ファイル名として扱われない
        if (string.IsNullOrEmpty(fileName.Trim('.', ' '))) {
            return fileName.Length == 0 ? "_" : new string('_', fileName.Length);
        }

        return fileName;
    }
}
