using System.Text;
using System.Text.Json.Nodes;
using KintoneNetLibrary.Application.Interfaces;
using KintoneNetLibrary.Backup.Application.DTOs;
using KintoneNetLibrary.Backup.Application.Interfaces;
using KintoneNetLibrary.Backup.Domain.Enums;
using KintoneNetLibrary.Backup.Infrastructure.Services;
using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Infrastructure.Services;
using KintoneNetLibrary.Domain.Interfaces;
using KintoneNetLibrary.Infrastructure.Api;
using KintoneNetLibrary.Infrastructure.Factories;
using KintoneNetLibrary.Infrastructure.Services;
using KintoneNetLibrary.IntegrationTests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KintoneNetLibrary.IntegrationTests.Backup;

/// <summary>
/// 添付ファイル（同名のファイル、テーブル内のファイル）を含むレコードのバックアップとリストアを確認するテスト。
/// </summary>
/// <remarks>
/// FullReplace はアプリの全レコードを削除するため、このテストが作成したもの以外のレコードがある場合は、
/// リストアを呼び出す前に失敗させます（<see cref="EnsureOnlyOwnRecordsAsync"/>）。
/// </remarks>
public sealed class BackupRestoreTests : IAsyncLifetime {
    private readonly string _runId = $"バックアップテスト_{Guid.NewGuid():N}";
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("kintone-backup-test-");
    private readonly Lazy<KintoneApi> _api = new(KintoneTestHelper.CreateApi);
    private readonly ServiceProvider _provider = CreateProvider();

    /// <inheritdoc/>
    public Task InitializeAsync() => Task.CompletedTask;

    /// <inheritdoc/>
    public async Task DisposeAsync() {
        if (TestEnv.IsConfigured) {
            var ids = (await this.FindRecordsAsync()).Select(x => int.Parse(x.Id)).ToList();
            if (ids.Count > 0) {
                await this._api.Value.RawDeleteAsync(new JsonObject {
                    ["app"] = TestEnv.Settings.AppId,
                    ["ids"] = new JsonArray(ids.Select(id => (JsonNode)id).ToArray()),
                }.ToJsonString());
            }
        }

        await this._provider.DisposeAsync();
        this._directory.Delete(recursive: true);
    }

    /// <summary>
    /// FullReplace で、全レコードがバックアップの内容に置き換わることを確認するテスト。
    /// </summary>
    [IntegrationFact]
    public async Task FullReplaceRestoresRecordsAndAttachments() {
        await this.CreateRecordAsync("A");
        await this.CreateRecordAsync("B");
        var before = await this.FindRecordsAsync();
        Assert.Equal("Files=同名.txt:A-1, 同名.txt:A-2\nDetailFiles=同名.txt:A-3, 同名.txt:A-4\nDetailFiles=同名.txt:A-5", before[0].Files);
        await this.EnsureOnlyOwnRecordsAsync();
        var backup = await this.BackupAsync();

        // バックアップの後に作成したレコードは、リストアで削除される
        await this.CreateRecordAsync("C");

        await this.EnsureOnlyOwnRecordsAsync();
        var result = await this.RestoreAsync(backup, RestoreMode.FullReplace);

        AssertSucceeded(result);
        Assert.Equal(3, result.DeletedRecords);
        Assert.Equal(2, result.AddedRecords);
        Assert.Equal(10, result.UploadedFiles);

        var after = await this.FindRecordsAsync();
        Assert.Equal(before.Select(x => x.Contents), after.Select(x => x.Contents));
        Assert.Empty(before.Select(x => x.Id).Intersect(after.Select(x => x.Id)));
    }

    /// <summary>
    /// RestoreFiles が true の Upsert で、既存のレコードを添付ファイルも含めて元に戻し、削除されたレコードを作成し直すことを確認するテスト。
    /// </summary>
    [IntegrationFact]
    public async Task UpsertWithRestoreFilesRestoresAttachments() {
        await this.CreateRecordAsync("A");
        await this.CreateRecordAsync("B");
        var before = await this.FindRecordsAsync();
        var backup = await this.BackupAsync();

        await this.ChangeRecordAsync(before[0]);
        await this.DeleteRecordAsync(before[1]);

        var result = await this.RestoreAsync(backup, RestoreMode.Upsert);

        AssertSucceeded(result);
        Assert.Equal(1, result.UpdatedRecords);
        Assert.Equal(1, result.AddedRecords);
        Assert.Equal(0, result.DeletedRecords);

        var after = await this.FindRecordsAsync();
        Assert.Equal(before.Select(x => x.Contents), after.Select(x => x.Contents));
        Assert.Equal(before[0].Id, after[0].Id);
        Assert.Equal(before[0].RowIds, after[0].RowIds);
    }

    /// <summary>
    /// RestoreFiles が false の Upsert で、添付ファイル以外を元に戻し、リストア先の添付ファイルを変更しないことを確認するテスト。
    /// </summary>
    [IntegrationFact]
    public async Task UpsertWithoutRestoreFilesKeepsCurrentAttachments() {
        await this.CreateRecordAsync("A");
        var before = Assert.Single(await this.FindRecordsAsync());
        var backup = await this.BackupAsync();

        await this.ChangeRecordAsync(before);
        var changed = Assert.Single(await this.FindRecordsAsync());

        var result = await this.RestoreAsync(backup, RestoreMode.Upsert, restoreFiles: false);

        AssertSucceeded(result);
        Assert.Equal(1, result.UpdatedRecords);
        Assert.Equal(0, result.UploadedFiles);

        var after = Assert.Single(await this.FindRecordsAsync());
        Assert.Equal(before.Texts, after.Texts);
        Assert.Equal(changed.Files, after.Files);
        Assert.NotEqual(before.Files, after.Files);
        Assert.Equal(before.RowIds, after.RowIds);
    }

    /// <summary>
    /// 添付ファイルが欠けたバックアップの FullReplace が、レコードを削除する前に止まることを確認するテスト。
    /// </summary>
    /// <remarks>
    /// Files の 2 つ目の同名ファイル（同名_2.txt）は、以前のバックアップとの互換性のため、欠けていても 1 つ目で代用して警告する。
    /// 列挙の順は OS によって違うため、削除するファイルを名前で指定する。
    /// </remarks>
    /// <param name="fieldCode">添付ファイルのフィールドコード</param>
    /// <param name="fileName">削除するファイルの保存名</param>
    [IntegrationTheory]
    [InlineData("Files", "同名.txt")]
    [InlineData("DetailFiles", "同名_2.txt")]
    public async Task FullReplaceWithMissingAttachmentChangesNothing(string fieldCode, string fileName) {
        await this.CreateRecordAsync("A");
        var before = await this.FindRecordsAsync();
        await this.EnsureOnlyOwnRecordsAsync();
        var backup = await this.BackupAsync();
        backup.GetDirectories("files").Single().GetDirectories(fieldCode, SearchOption.AllDirectories).Single()
            .GetFiles(fileName, SearchOption.AllDirectories).Single().Delete();

        await this.EnsureOnlyOwnRecordsAsync();
        var result = await this.RestoreAsync(backup, RestoreMode.FullReplace);

        Assert.False(result.Success);
        Assert.Equal(0, result.DeletedRecords);
        AssertUnchanged(before, await this.FindRecordsAsync());
    }

    /// <summary>
    /// DryRun と ValidateOnly の FullReplace が、レコードを変更しないことを確認するテスト。
    /// </summary>
    /// <param name="dryRun">DryRun を指定する場合は true</param>
    /// <param name="validateOnly">ValidateOnly を指定する場合は true</param>
    [IntegrationTheory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task FullReplacePreviewChangesNothing(bool dryRun, bool validateOnly) {
        await this.CreateRecordAsync("A");
        var before = await this.FindRecordsAsync();
        await this.EnsureOnlyOwnRecordsAsync();
        var backup = await this.BackupAsync();

        await this.EnsureOnlyOwnRecordsAsync();
        var result = await this.RestoreAsync(backup, RestoreMode.FullReplace, dryRun: dryRun, validateOnly: validateOnly);

        AssertSucceeded(result);
        AssertUnchanged(before, await this.FindRecordsAsync());
    }

    /// <summary>
    /// アプリに、このテストが作成したもの以外のレコードがないことを確認します
    /// </summary>
    private async Task EnsureOnlyOwnRecordsAsync() {
        var json = await this._api.Value.RawFindAllAsync(["$id", "Title"]);
        var others = JsonNode.Parse(json!)!["records"]!.AsArray().Count(x => GetText(x!, "Title") != this._runId);

        Assert.True(others == 0,
            $"アプリにテスト以外のレコードが {others} 件あるため、全レコードを削除する FullReplace のテストを中止しました。"
            + "テスト専用のアプリであることを確認し、不要なレコードを kintone の画面で削除してから、もう一度実行してください。");
    }

    /// <summary>
    /// このテストが作成したレコードをバックアップします
    /// </summary>
    /// <returns>バックアップの保存先</returns>
    private async Task<DirectoryInfo> BackupAsync() {
        var result = await this._provider.GetRequiredService<IBackupService>().RunBackupAsync(new BackupOptions {
            SubDomain = TestEnv.Settings.Domain,
            AppId = TestEnv.Settings.AppId,
            ApiToken = TestEnv.Settings.ApiToken,
            OutputPath = this._directory,
            Query = $"Title = \"{this._runId}\"",
        });

        var records = await this.FindRecordsAsync();
        Assert.True(result.Success, string.Join(" / ", result.Errors));
        Assert.Empty(result.Warnings);
        Assert.Equal(records.Count, result.RecordCount);
        Assert.Equal(records.Count * 5, result.FileDownloadedCount);
        return result.BackedUpDirectory;
    }

    private Task<RestoreResult> RestoreAsync(DirectoryInfo backup, RestoreMode mode, bool restoreFiles = true, bool dryRun = false, bool validateOnly = false) {
        return this._provider.GetRequiredService<IRestoreService>().RunRestoreAsync(new RestoreOptions {
            SubDomain = TestEnv.Settings.Domain,
            AppId = TestEnv.Settings.AppId,
            ApiToken = TestEnv.Settings.ApiToken,
            BackupRootPath = backup,
            Mode = mode,
            RestoreFiles = restoreFiles,
            DryRun = dryRun,
            ValidateOnly = validateOnly,
        });
    }

    /// <summary>
    /// 5 個の添付ファイルを持つレコードを作成します（Files に同名の 2 個、テーブルの 1 行目に同名の 2 個、2 行目に 1 個）
    /// </summary>
    /// <param name="name">レコードの名前</param>
    private async Task CreateRecordAsync(string name) {
        var record = new JsonObject {
            ["Title"] = Value(this._runId),
            ["UUID"] = Value($"{this._runId}_{name}"),
            ["Reviews"] = Value($"{name} の元の内容"),
            ["Checkboxes"] = Value(new JsonArray("チェック1", "チェック3")),
            ["DateField"] = Value("2026-01-31"),
            ["TimeField"] = Value("23:59"),
            ["ReleaseDate"] = Value("2026-01-30T15:30:00Z"),
            ["Files"] = await this.UploadAsync(("同名.txt", $"{name}-1"), ("同名.txt", $"{name}-2")),
            ["Details"] = Value(new JsonArray(
                new JsonObject {
                    ["value"] = new JsonObject {
                        ["StoreName"] = Value("1 号店"),
                        ["DetailFiles"] = await this.UploadAsync(("同名.txt", $"{name}-3"), ("同名.txt", $"{name}-4")),
                    },
                },
                new JsonObject {
                    ["value"] = new JsonObject {
                        ["StoreName"] = Value("2 号店"),
                        ["DetailFiles"] = await this.UploadAsync(("同名.txt", $"{name}-5")),
                    },
                })),
        };

        await this._api.Value.RawCreateAsync(new JsonObject {
            ["app"] = TestEnv.Settings.AppId,
            ["records"] = new JsonArray(record),
        }.ToJsonString());
    }

    /// <summary>
    /// レコードの文字列と添付ファイルを、バックアップと違う内容に変更します
    /// </summary>
    /// <param name="record">変更するレコード</param>
    private async Task ChangeRecordAsync(TestRecord record) {
        var rows = new JsonArray();
        foreach (var rowId in record.RowIds) {
            rows.Add(new JsonObject {
                ["id"] = rowId,
                ["value"] = new JsonObject {
                    ["StoreName"] = Value("変更後の店舗"),
                    ["DetailFiles"] = await this.UploadAsync(("変更後.txt", $"変更後-{rowId}")),
                },
            });
        }

        await this._api.Value.RawUpdateAsync(new JsonObject {
            ["app"] = TestEnv.Settings.AppId,
            ["records"] = new JsonArray(new JsonObject {
                ["id"] = record.Id,
                ["record"] = new JsonObject {
                    ["Reviews"] = Value("変更後の内容"),
                    ["Files"] = await this.UploadAsync(("変更後.txt", "変更後")),
                    ["Details"] = Value(rows),
                },
            }),
        }.ToJsonString());
    }

    private Task DeleteRecordAsync(TestRecord record) => this._api.Value.RawDeleteAsync(new JsonObject {
        ["app"] = TestEnv.Settings.AppId,
        ["ids"] = new JsonArray(int.Parse(record.Id)),
    }.ToJsonString());

    private async Task<JsonObject> UploadAsync(params (string Name, string Content)[] files) {
        var keys = new JsonArray();
        foreach (var (name, content) in files) {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
            keys.Add(new JsonObject { ["fileKey"] = await this._api.Value.UploadFileAsync(stream, name) });
        }
        return Value(keys);
    }

    /// <summary>
    /// このテストが作成したレコードを、添付ファイルの内容も含めて UUID の順に取得します
    /// </summary>
    /// <returns>レコードのリスト</returns>
    private async Task<List<TestRecord>> FindRecordsAsync() {
        var json = await this._api.Value.RawFindByQueryAsync($"Title = \"{this._runId}\" order by UUID asc");
        var records = new List<TestRecord>();

        foreach (var record in JsonNode.Parse(json!)!["records"]!.AsArray()) {
            var rows = record!["Details"]!["value"]!.AsArray();
            string[] textFields = ["UUID", "Reviews", "Checkboxes", "DateField", "TimeField", "ReleaseDate"];
            var texts = textFields.Select(code => $"{code}={GetText(record, code)}")
                .Concat(rows.Select(row => $"StoreName={GetText(row!["value"]!, "StoreName")}"));

            var files = new List<string> { $"Files={await this.ReadFilesAsync(record["Files"]!)}" };
            foreach (var row in rows) {
                files.Add($"DetailFiles={await this.ReadFilesAsync(row!["value"]!["DetailFiles"]!)}");
            }

            records.Add(new TestRecord(
                GetText(record, "$id"),
                string.Join("\n", texts),
                string.Join("\n", files),
                rows.Select(row => row!["id"]!.ToString()).ToList()));
        }

        return records;
    }

    private async Task<string> ReadFilesAsync(JsonNode field) {
        var files = new List<string>();
        foreach (var file in field["value"]!.AsArray()) {
            var content = await this._api.Value.DownloadFileAsync(file!["fileKey"]!.ToString());
            files.Add($"{file["name"]}:{Encoding.UTF8.GetString(content)}");
        }
        return string.Join(", ", files.Order(StringComparer.Ordinal));
    }

    private static void AssertSucceeded(RestoreResult result) {
        Assert.True(result.Success, string.Join(" / ", result.Errors));
        Assert.Empty(result.Warnings);
    }

    private static void AssertUnchanged(List<TestRecord> before, List<TestRecord> after) {
        Assert.Equal(before.Select(x => (x.Id, x.Contents)), after.Select(x => (x.Id, x.Contents)));
    }

    private static JsonObject Value(JsonNode value) => new() { ["value"] = value };

    private static string GetText(JsonNode record, string fieldCode) => record[fieldCode]!["value"]?.ToString() ?? string.Empty;

    private static ServiceProvider CreateProvider() {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient();
        services.AddTransient<IKintoneApiFactory, KintoneApiFactory>();
        services.AddTransient<IKintoneAccessFactory, KintoneAccessFactory>();
        services.AddTransient<IKintoneFieldParser, KintoneFieldParser>();
        services.AddTransient<IKintoneLayoutParser, KintoneLayoutParser>();
        services.AddTransient<IKintoneAppMetadataApi, KintoneAppMetadataApi>();
        services.AddTransient<IMetadataConverter, MetadataConverter>();
        services.AddTransient<ISchemaProvider, SchemaProvider>();
        services.AddTransient<IBackupService, BackupService>();
        services.AddTransient<IRestoreService, RestoreService>();
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// 比較のために取り出したレコードの内容
    /// </summary>
    /// <param name="Id">レコード Id</param>
    /// <param name="Texts">添付ファイル以外のフィールドの値</param>
    /// <param name="Files">添付ファイルの名前と内容</param>
    /// <param name="RowIds">テーブルの行 Id</param>
    private sealed record TestRecord(string Id, string Texts, string Files, List<string> RowIds) {
        /// <summary>
        /// 添付ファイルも含めた内容
        /// </summary>
        public string Contents => $"{this.Texts}\n{this.Files}";
    }
}
