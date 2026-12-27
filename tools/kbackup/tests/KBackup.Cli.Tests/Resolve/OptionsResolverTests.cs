using System.CommandLine;
using KBackup.Cli.Config;
using KBackup.Cli.Factories;
using KBackup.Cli.Resolve;
using KBackup.Core.Enums;
using Xunit;

namespace KBackup.Cli.Tests.Resolve;

/// <summary>
/// BackupOptionsResolver / RestoreOptionsResolver のテスト
/// </summary>
public class OptionsResolverTests {
    private static ParseResult ParseBackup(params string[] args) => new RootCommand {
        OptionFactory.SubDomain, OptionFactory.AppId, OptionFactory.ApiToken,
        OptionFactory.OutputDir, OptionFactory.DownloadFiles, OptionFactory.IncludeFieldSchema,
        OptionFactory.Overwrite, OptionFactory.Pretty, OptionFactory.EscapeUnicode,
        OptionFactory.Query, OptionFactory.SplitSize, OptionFactory.ColorMode, OptionFactory.JsonOutput
    }.Parse(["--sub-domain", "example", "--app-id", "1", .. args]);

    private static ParseResult ParseRestore(params string[] args) => new RootCommand {
        OptionFactory.SubDomain, OptionFactory.AppId, OptionFactory.ApiToken,
        OptionFactory.BackupDir, OptionFactory.Mode, OptionFactory.RestoreFiles,
        OptionFactory.Force, OptionFactory.DryRun, OptionFactory.ValidateOnly,
        OptionFactory.BatchSize, OptionFactory.ColorMode, OptionFactory.JsonOutput
    }.Parse(["--sub-domain", "example", "--app-id", "1", .. args]);

    /// <summary>
    /// 設定ファイルがない場合は、オプションの既定値を使う
    /// </summary>
    [Fact]
    public void Backup_WithoutConfig_UsesOptionDefaults() {
        var options = BackupOptionsResolver.Resolve(ParseBackup(), config: null);

        Assert.True(options.DownloadFiles);
        Assert.True(options.IncludeFieldSchema);
        Assert.True(options.EscapeUnicode);
        Assert.False(options.Overwrite);
        Assert.Equal(500, options.SplitSize);
        Assert.Equal(".", options.OutputDirectory);
    }

    /// <summary>
    /// 設定ファイルの値はオプションの既定値より優先し、コマンドラインの指定はさらに優先する
    /// </summary>
    [Fact]
    public void Backup_PrefersCommandLineThenConfig() {
        var config = new KBackupConfig { DownloadFiles = false, IncludeFieldSchema = false };

        var options = BackupOptionsResolver.Resolve(ParseBackup("--include-field-schema", "true"), config);

        Assert.False(options.DownloadFiles);
        Assert.True(options.IncludeFieldSchema);
    }

    /// <summary>
    /// 設定ファイルで出力先を省略した場合は、カレントディレクトリを使う
    /// </summary>
    [Fact]
    public void Backup_ConfigWithoutOutputDirectory_UsesCurrentDirectory() {
        var options = BackupOptionsResolver.Resolve(ParseBackup(), new KBackupConfig());

        Assert.Equal(".", options.OutputDirectory);
    }

    /// <summary>
    /// 設定ファイルがない場合は、オプションの既定値を使う
    /// </summary>
    [Fact]
    public void Restore_WithoutConfig_UsesOptionDefaults() {
        var options = RestoreOptionsResolver.Resolve(ParseRestore(), config: null);

        Assert.True(options.RestoreFiles);
        Assert.Equal(RestoreMode.Upsert, options.Mode);
        Assert.False(options.Force);
        Assert.False(options.DryRun);
        Assert.False(options.ValidateOnly);
        Assert.Equal(100, options.BatchSize);
    }

    /// <summary>
    /// --restore-files false の指定が、リストアの要求まで伝わる
    /// </summary>
    [Fact]
    public void Restore_RestoreFilesFalse_IsPassedToRequest() {
        var options = RestoreOptionsResolver.Resolve(ParseRestore("--backup-dir", ".", "--restore-files", "false"), config: null);

        Assert.False(options.RestoreFiles);
        Assert.False(RestoreRequestFactory.Create(options).RestoreFiles);
    }
}
