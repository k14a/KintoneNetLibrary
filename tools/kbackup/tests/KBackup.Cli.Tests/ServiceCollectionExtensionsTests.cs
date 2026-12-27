using KBackup.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KBackup.Cli.Tests;

/// <summary>
/// DI の登録のテスト
/// </summary>
public class ServiceCollectionExtensionsTests {
    /// <summary>
    /// バックアップとリストアに必要なサービスが、すべて登録されている
    /// </summary>
    [Fact]
    public void AddKBackup_ResolvesUseCases() {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKBackup();

        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<IBackupUseCase>());
        Assert.NotNull(provider.GetRequiredService<IRestoreUseCase>());
    }
}
