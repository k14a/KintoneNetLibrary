namespace KintoneNetLibrary.Backup.Domain.Enums;

/// <summary>
/// リストアモード
/// </summary>
public enum RestoreMode {
    /// <summary>
    /// 完全置換
    /// </summary>
    /// <remarks>
    /// 既存レコードを全て削除し、バックアップデータのみを復元します
    /// </remarks>
    FullReplace,
    /// <summary>
    /// 更新 or 作成
    /// </summary>
    /// <remarks>
    /// バックアップデータのレコードIdが存在する場合は更新、存在しない場合は作成します。
    /// 作成したレコードには新しいレコードIdが付くため、同じバックアップを再度復元すると、もう一度作成されます
    /// </remarks>
    Upsert,
    /// <summary>
    /// 追加のみ
    /// </summary>
    /// <remarks>
    /// 既存レコードを変更せず、バックアップデータのレコードIdが存在しない場合のみ作成します。
    /// 作成したレコードには新しいレコードIdが付くため、同じバックアップを再度復元すると、もう一度作成されます
    /// </remarks>
    Merge,
}
