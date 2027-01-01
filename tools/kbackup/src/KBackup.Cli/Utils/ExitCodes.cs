using KBackup.Core.Interfaces;

namespace KBackup.Cli.Utils;

/// <summary>
/// kbackup の終了コード。
/// </summary>
public static class ExitCodes {
    /// <summary>成功。</summary>
    public const int Success = 0;
    /// <summary>失敗。オプションの誤りや例外も含む。</summary>
    public const int Failure = 1;
    /// <summary>処理は最後まで終わったが、警告がある（一部の添付ファイルを保存できなかった場合など）。</summary>
    public const int PartialSuccess = 2;

    /// <summary>
    /// 処理の結果に対応する終了コードを取得する。
    /// </summary>
    /// <param name="result">バックアップまたはリストアの結果</param>
    /// <returns>終了コード</returns>
    public static int FromResult(IOperationResult result) {
        if (!result.Success) {
            return Failure;
        }

        return result.IsPartialSuccess ? PartialSuccess : Success;
    }
}
