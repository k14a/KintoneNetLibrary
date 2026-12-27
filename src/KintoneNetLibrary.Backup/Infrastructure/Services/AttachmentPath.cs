using KintoneNetLibrary.Infrastructure.Helpers;

namespace KintoneNetLibrary.Backup.Infrastructure.Services;

/// <summary>
/// バックアップ先での、添付ファイルの保存場所を組み立てるヘルパーです。
/// </summary>
/// <remarks>
/// バックアップとリストアで同じ場所を参照するために、共通で使います。
/// </remarks>
internal static class AttachmentPath {
    /// <summary>
    /// 添付ファイルを保存するディレクトリのパスを取得します。
    /// </summary>
    /// <param name="backupRoot">バックアップのルートディレクトリ</param>
    /// <param name="recordId">レコード Id</param>
    /// <param name="fieldCode">フィールドコード</param>
    /// <returns>ディレクトリのパス</returns>
    public static string GetDirectory(string backupRoot, string recordId, string fieldCode) {
        return Path.Combine(backupRoot, "files", LocalFileName.Create(recordId), LocalFileName.Create(fieldCode));
    }

    /// <summary>
    /// テーブル内の添付ファイルを保存するディレクトリのパスを取得します。
    /// </summary>
    /// <param name="backupRoot">バックアップのルートディレクトリ</param>
    /// <param name="recordId">レコード Id</param>
    /// <param name="fieldCode">テーブル内のフィールドのフィールドコード</param>
    /// <param name="rowId">テーブルの行 Id</param>
    /// <returns>ディレクトリのパス</returns>
    public static string GetTableRowDirectory(string backupRoot, string recordId, string fieldCode, string rowId) {
        return Path.Combine(GetDirectory(backupRoot, recordId, fieldCode), LocalFileName.Create(rowId));
    }

    /// <summary>
    /// 1 つのフィールドの添付ファイルについて、保存するファイル名を決めます。
    /// </summary>
    /// <remarks>
    /// 同じ名前が複数ある場合、2 つ目以降は <c>名前_2.拡張子</c> のように番号を付けます。
    /// 大文字と小文字を区別しない環境でも重複しないように、大文字と小文字の違いは無視して比較します。
    /// </remarks>
    /// <param name="fileNames">kintone でのファイル名（フィールドの値の順）</param>
    /// <returns>保存するファイル名（引数と同じ順）</returns>
    public static IReadOnlyList<string> GetFileNames(IEnumerable<string> fileNames) {
        var names = fileNames.Select(LocalFileName.Create).ToList();
        // 番号を付けた名前が、ほかの添付ファイルの元の名前と重ならないようにする
        var reserved = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < names.Count; i++) {
            if (used.Add(names[i])) { continue; }

            var baseName = Path.GetFileNameWithoutExtension(names[i]);
            var extension = Path.GetExtension(names[i]);
            var number = 2;
            string candidate;
            do {
                candidate = $"{baseName}_{number++}{extension}";
            } while (reserved.Contains(candidate) || !used.Add(candidate));

            names[i] = candidate;
        }

        return names;
    }
}
