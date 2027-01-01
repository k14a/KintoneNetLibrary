using System.CommandLine;
using KBackup.Cli.Commands;
using KBackup.Core.Interfaces;
using KBackup.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace KBackup.Cli.Tests;

/// <summary>
/// 終了コードのテスト
/// </summary>
public class ExitCodeTests {
    private static readonly string[] _connectionArgs = ["--sub-domain", "example", "--app-id", "1", "--api-token", "token"];

    /// <summary>
    /// バックアップの結果が、終了コードに反映される
    /// </summary>
    [Theory]
    [InlineData(true, 0, false, 0)]
    [InlineData(true, 0, true, 0)]
    [InlineData(false, 0, false, 1)]
    [InlineData(false, 0, true, 1)]
    [InlineData(false, 1, false, 1)]
    [InlineData(true, 1, false, 2)]
    [InlineData(true, 1, true, 2)]
    public async Task Backup_ReturnsExitCode(bool success, int failedFiles, bool json, int expected) {
        var useCase = new Mock<IBackupUseCase>();
        useCase.Setup(x => x.RunBackupAsync(It.IsAny<BackupRequest>()))
            .ReturnsAsync(new BackupResult { Success = success, FileFailedCount = failedFiles });

        using var host = CreateHost(services => services.AddSingleton(useCase.Object));
        var command = new BackupCommand(host, NullLogger<BackupCommand>.Instance);

        Assert.Equal(expected, await InvokeAsync(command, json, "--out-dir", Path.GetTempPath()));
    }

    /// <summary>
    /// リストアの結果が、終了コードに反映される
    /// </summary>
    [Theory]
    [InlineData(true, false, false, 0)]
    [InlineData(true, false, true, 0)]
    [InlineData(false, false, false, 1)]
    [InlineData(false, false, true, 1)]
    [InlineData(true, true, false, 2)]
    [InlineData(true, true, true, 2)]
    public async Task Restore_ReturnsExitCode(bool success, bool hasWarning, bool json, int expected) {
        var useCase = new Mock<IRestoreUseCase>();
        useCase.Setup(x => x.RunRestoreAsync(It.IsAny<RestoreRequest>()))
            .ReturnsAsync(new RestoreResult { Success = success, Warnings = hasWarning ? ["警告"] : [] });

        using var host = CreateHost(services => services.AddSingleton(useCase.Object));
        var command = new RestoreCommand(host, NullLogger<RestoreCommand>.Instance);

        Assert.Equal(expected, await InvokeAsync(command, json, "--backup-dir", Path.GetTempPath()));
    }

    /// <summary>
    /// Program の終了コードに、ヘルプの表示、オプションの誤り、例外が反映される
    /// </summary>
    [Theory]
    [InlineData(0, "--help")]
    [InlineData(1, "backup", "--no-such-option")]
    [InlineData(1, "backup", "--sub-domain", "example", "--app-id", "1", "--api-token", "token", "--config", "no-such-config.json")]
    public void Program_ReturnsExitCode(int expected, params string[] args) {
        var entryPoint = typeof(BackupCommand).Assembly.EntryPoint!;

        Assert.Equal(expected, entryPoint.Invoke(null, [args]));
    }

    /// <summary>
    /// 指定したサービスを登録したホストを作成する
    /// </summary>
    private static IHost CreateHost(Action<IServiceCollection> configure) {
        var builder = Host.CreateEmptyApplicationBuilder(null);
        configure(builder.Services);
        return builder.Build();
    }

    /// <summary>
    /// コマンドを実行し、終了コードを取得する
    /// </summary>
    private static Task<int> InvokeAsync(Command command, bool json, params string[] args) {
        var root = new RootCommand { command };
        string[] jsonArgs = json ? ["--json"] : [];
        return root.Parse([command.Name, .. _connectionArgs, .. args, .. jsonArgs]).InvokeAsync();
    }
}
