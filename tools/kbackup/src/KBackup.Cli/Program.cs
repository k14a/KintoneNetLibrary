using System.CommandLine;
using KBackup.Cli;
using KBackup.Cli.Commands;
using KBackup.Cli.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);

// -----------------------------
// DI: Logging
// -----------------------------
builder.Services.AddLogging(config => {
    config.AddConsole();
});

// -----------------------------
// DI: kbackup / KintoneNetLibrary
// -----------------------------
builder.Services.AddKBackup();

var host = builder.Build();

// -----------------------------
// CLI 定義
// -----------------------------
var backupLogger = host.Services.GetRequiredService<ILogger<BackupCommand>>();
var restoreLogger = host.Services.GetRequiredService<ILogger<RestoreCommand>>();
var root = new RootCommand("kbackup CLI tool") {
    new BackupCommand(host, backupLogger),
    new RestoreCommand(host, restoreLogger)
};


// -----------------------------
// 実行（最小限）
// -----------------------------
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("kbackup");

try {
    return await root.Parse(args).InvokeAsync();

} catch (Exception ex) {
    logger.LogError(ex, "Unhandled exception occurred.");
    return ExitCodes.Failure;
}
