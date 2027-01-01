using KintoneNetLibrary.Backup.Domain.Enums;

namespace KintoneNetLibrary.Backup.Application.DTOs;

/// <summary>
/// リストアオプション
/// </summary>
public sealed class RestoreOptions {
    /// <summary>
    /// Kintone サブドメイン(必須)
    /// </summary>
    public required string SubDomain { get; init; }

    /// <summary>
    /// アプリId(必須)
    /// </summary>
    public required int AppId { get; init; }

    /// <summary>
    /// APIトークン(必須)
    /// </summary>
    public required string ApiToken { get; init; }

    /// <summary>
    /// バックアップJSONファイルのパス(必須)
    /// </summary>
    public required DirectoryInfo BackupRootPath { get; init; }

    /// <summary>
    /// リストアモード
    /// </summary>
    public RestoreMode Mode { get; init; } = RestoreMode.FullReplace;

    /// <summary>
    /// 添付ファイルをリストアするかどうか
    /// </summary>
    /// <remarks>
    /// false の場合、新規作成するレコードの添付ファイルは空になり、更新する既存のレコードの添付ファイルは変更しません。
    /// ただし、テーブルはバックアップ時の行に戻すため、バックアップ後に追加された行は、添付ファイルと一緒に削除されます
    /// </remarks>
    public bool RestoreFiles { get; init; } = true;

    /// <summary>
    /// スキーマ差異があっても強制復元するかどうか
    /// </summary>
    /// <remarks>
    /// true の場合も、添付ファイルが揃っているかと、ルックアップの値を登録できる設定かは確認します
    /// </remarks>
    public bool Force { get; init; } = false;

    /// <summary>
    /// ドライランモードかどうか
    /// </summary>
    public bool DryRun { get; init; } = false;

    /// <summary>
    /// バリデーションのみ実行するかどうか
    /// </summary>
    /// <remarks>
    /// true の場合、バックアップのファイル構成、スキーマの差異、ルックアップの設定だけを確認し、レコードの削除・作成・更新と添付ファイルのアップロードは行いません。
    /// 問題が見つかった場合は、<see cref="RestoreResult.Success"/> が false になります。
    /// <see cref="Force"/> が true の場合、スキーマの差異は確認しません
    /// </remarks>
    public bool ValidateOnly { get; init; } = false;

    /// <summary>
    /// バッチサイズ（デフォルトは Kintone 一括登録上限の 100 件）
    /// </summary>
    public int BatchSize { get; init; } = 100;
}
