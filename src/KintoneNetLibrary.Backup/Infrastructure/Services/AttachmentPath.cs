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
    /// 添付ファイルのパスを取得します。
    /// </summary>
    /// <param name="directory">添付ファイルを保存するディレクトリ</param>
    /// <param name="fileName">kintone でのファイル名</param>
    /// <returns>ファイルのパス</returns>
    public static string GetFile(string directory, string fileName) {
        return Path.Combine(directory, LocalFileName.Create(fileName));
    }
}
