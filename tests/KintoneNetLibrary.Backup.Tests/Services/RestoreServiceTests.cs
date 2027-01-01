using System.Text.Json;
using KintoneNetLibrary.Backup.Application.DTOs;
using KintoneNetLibrary.Backup.Domain.Enums;
using KintoneNetLibrary.Backup.Tests.Helpers;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Infrastructure.Api;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Backup.Tests.Services;

/// <summary>
/// RestoreService のテスト
/// </summary>
public class RestoreServiceTests {
    /// <summary>
    /// DryRun=true の場合、Kintone への書き込みが行われない
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_WhenDryRun_DoesNotWriteToKintone() {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles();

        var service = fixture.CreateService();
        var result = await service.RunRestoreAsync(
            fixture.CreateOptions(mode: RestoreMode.FullReplace, dryRun: true));

        Assert.True(result.Success);
        fixture.ApiMock.Verify(x => x.RawCreateAsync(It.IsAny<string>()), Times.Never);
        fixture.ApiMock.Verify(x => x.RawDeleteAsync(It.IsAny<string>()), Times.Never);
    }

    /// <summary>
    /// ValidateOnly=true の場合、どのモードでも検証だけを行い、レコードの読み書きを行わない
    /// </summary>
    [Theory]
    [InlineData(RestoreMode.FullReplace)]
    [InlineData(RestoreMode.Merge)]
    [InlineData(RestoreMode.Upsert)]
    public async Task RunRestoreAsync_WhenValidateOnly_DoesNotTouchRecords(RestoreMode mode) {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles();
        fixture.ApiMock
            .Setup(x => x.StreamRecordsAsync(It.IsAny<string>(), It.IsAny<IList<string>?>(), It.IsAny<int?>()))
            .Returns(() => AsyncEnumerableHelper.Create([JsonDocument.Parse("""{"$id": {"type": "__ID__", "value": "1"}}""").RootElement]));

        var result = await fixture.CreateService().RunRestoreAsync(
            fixture.CreateOptions(mode: mode, force: false, validateOnly: true));

        Assert.True(result.Success);
        Assert.Equal((0, 0, 0), (result.AddedRecords, result.UpdatedRecords, result.DeletedRecords));
        fixture.ApiMock.VerifyNoOtherCalls();
        fixture.MetadataApiMock.Verify(
            x => x.GetAppMetadataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()),
            Times.Once);
    }

    /// <summary>
    /// ValidateOnly=true でも、検証で問題が見つかった場合は失敗になる
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_WhenValidateOnlyAndSchemaMismatch_Fails() {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles();
        File.WriteAllText(
            Path.Combine(fixture.BackupDir.FullName, "fields.json"),
            """{"properties": {"Title": {"type": "SINGLE_LINE_TEXT"}}}""");
        fixture.MetadataApiMock
            .Setup(x => x.GetAppMetadataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()))
            .ReturnsAsync(new KintoneAppMetadata { AppId = 1, Revision = 1, Fields = [], Layout = new KintoneLayoutMetadata() });

        var result = await fixture.CreateService().RunRestoreAsync(
            fixture.CreateOptions(force: false, validateOnly: true));

        Assert.False(result.Success);
        Assert.Contains("Title", Assert.Single(result.Errors));
        fixture.ApiMock.VerifyNoOtherCalls();
    }

    /// <summary>
    /// FullReplace モードで正常系: 既存レコード削除 → 新規インサートが実行される
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_FullReplace_DeletesExistingAndInsertsNew() {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles();

        // 削除対象レコードを 1 件返す
        var existingRecord = JsonDocument.Parse(
            """{"$id": {"type": "__ID__", "value": "10"}}""").RootElement;

        fixture.ApiMock
            .Setup(x => x.StreamRecordsAsync(It.IsAny<string>(), It.IsAny<IList<string>?>(), It.IsAny<int?>()))
            .Returns(AsyncEnumerableHelper.Create([existingRecord]));

        var service = fixture.CreateService();
        var result = await service.RunRestoreAsync(
            fixture.CreateOptions(mode: RestoreMode.FullReplace, force: true));

        Assert.True(result.Success);
        Assert.Equal(1, result.DeletedRecords);
        Assert.Equal(1, result.AddedRecords);
        fixture.ApiMock.Verify(x => x.RawDeleteAsync(It.IsAny<string>()), Times.Once);
        fixture.ApiMock.Verify(x => x.RawCreateAsync(It.IsAny<string>()), Times.Once);
    }

    /// <summary>
    /// manifest.json が存在しない場合、リストアが失敗する
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_WhenManifestMissing_Fails() {
        using var fixture = new RestoreFixture();
        // バックアップファイルを書き込まない（空ディレクトリ）

        var service = fixture.CreateService();
        var result = await service.RunRestoreAsync(fixture.CreateOptions());

        Assert.False(result.Success);
        Assert.NotEmpty(result.Errors);
    }

    /// <summary>
    /// Force=true の場合、スキーマ検証をスキップして成功する
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_WhenForceTrue_SkipsSchemaValidation() {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles();

        var service = fixture.CreateService();
        var result = await service.RunRestoreAsync(
            fixture.CreateOptions(mode: RestoreMode.FullReplace, force: true));

        Assert.True(result.Success);
        // GetAppMetadataAsync はスキーマ検証でしか呼ばれないため、呼び出し回数は 0
        fixture.MetadataApiMock.Verify(
            x => x.GetAppMetadataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()),
            Times.Never);
    }

    private const string RecordWithId1 = """{"$id": {"type": "__ID__", "value": "1"}, "Title": {"type": "SINGLE_LINE_TEXT", "value": "既存"}}""";
    private const string RecordWithId2 = """{"$id": {"type": "__ID__", "value": "2"}, "Title": {"type": "SINGLE_LINE_TEXT", "value": "削除済み"}}""";

    /// <summary>
    /// リストア先に Id が 1 のレコードだけがある状態で、Id が 1 と 2 のバックアップを復元します
    /// </summary>
    private static async Task<(RestoreResult Result, List<string> Created, List<string> Updated)> RestoreWithExistingAsync(RestoreFixture fixture, RestoreMode mode, bool dryRun) {
        fixture.WriteBackupFiles([RecordWithId1, RecordWithId2]);
        var created = new List<string>();
        var updated = new List<string>();
        fixture.ApiMock
            .Setup(x => x.StreamRecordsAsync(It.IsAny<string>(), It.IsAny<IList<string>?>(), It.IsAny<int?>()))
            .Returns(() => AsyncEnumerableHelper.Create([JsonDocument.Parse("""{"$id": {"type": "__ID__", "value": "1"}}""").RootElement]));
        fixture.ApiMock.Setup(x => x.RawCreateAsync(Capture.In(created))).ReturnsAsync("{}");
        fixture.ApiMock.Setup(x => x.RawUpdateAsync(Capture.In(updated))).ReturnsAsync("{}");

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions(mode: mode, dryRun: dryRun));
        return (result, created, updated);
    }

    /// <summary>
    /// Merge モードでは、リストア先に存在しないレコードだけが作成される（DryRun の件数も同じ）
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunRestoreAsync_Merge_CreatesOnlyMissingRecords(bool dryRun) {
        using var fixture = new RestoreFixture();

        var (result, created, updated) = await RestoreWithExistingAsync(fixture, RestoreMode.Merge, dryRun);

        Assert.True(result.Success);
        Assert.Equal((1, 0, 0), (result.AddedRecords, result.UpdatedRecords, result.DeletedRecords));
        Assert.Empty(updated);
        AssertTitles(created, dryRun ? [] : ["削除済み"]);
        fixture.ApiMock.Verify(x => x.RawDeleteAsync(It.IsAny<string>()), Times.Never);
    }

    /// <summary>
    /// Upsert モードでは、存在するレコードを更新し、存在しないレコードを作成する（DryRun の件数も同じ）
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunRestoreAsync_Upsert_UpdatesExistingAndCreatesMissing(bool dryRun) {
        using var fixture = new RestoreFixture();

        var (result, created, updated) = await RestoreWithExistingAsync(fixture, RestoreMode.Upsert, dryRun);

        Assert.True(result.Success);
        Assert.Equal((1, 1, 0), (result.AddedRecords, result.UpdatedRecords, result.DeletedRecords));
        AssertTitles(created, dryRun ? [] : ["削除済み"]);
        if (dryRun) {
            Assert.Empty(updated);
        } else {
            using var document = JsonDocument.Parse(Assert.Single(updated));
            var record = Assert.Single(document.RootElement.GetProperty("records").EnumerateArray());
            Assert.Equal("1", record.GetProperty("id").GetString());
        }
    }

    /// <summary>
    /// Merge モードで飛ばすレコードの添付ファイルは、アップロードされない
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_Merge_DoesNotUploadFilesOfSkippedRecords() {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles(["""{"$id": {"type": "__ID__", "value": "1"}, "File": {"type": "FILE", "value": [{"name": "a.txt", "fileKey": "key"}]}}"""]);
        fixture.ApiMock
            .Setup(x => x.StreamRecordsAsync(It.IsAny<string>(), It.IsAny<IList<string>?>(), It.IsAny<int?>()))
            .Returns(AsyncEnumerableHelper.Create([JsonDocument.Parse("""{"$id": {"type": "__ID__", "value": "1"}}""").RootElement]));

        // 添付ファイルの実体を置いていないため、アップロードしようとすると失敗する
        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions(mode: RestoreMode.Merge));

        Assert.Empty(result.Errors);
        Assert.Equal(0, result.AddedRecords);
    }

    /// <summary>
    /// ファイル名に使えない文字が含まれる添付ファイルは、バックアップで保存した場所から読み込み、元の名前でアップロードする
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_UploadsFileWithOriginalName() {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles(["""{"$id": {"type": "__ID__", "value": "1"}, "File": {"type": "FILE", "value": [{"name": "../a.txt", "fileKey": "key"}]}}"""]);
        var dir = Directory.CreateDirectory(Path.Combine(fixture.BackupDir.FullName, "files", "1", "File"));
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, ".._a.txt"), "content");
        fixture.ApiMock.Setup(x => x.UploadFileAsync(It.IsAny<Stream>(), It.IsAny<string?>())).ReturnsAsync("new-key");

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions());

        Assert.Empty(result.Errors);
        fixture.ApiMock.Verify(x => x.UploadFileAsync(It.IsAny<Stream>(), "../a.txt"), Times.Once);
    }

    /// <summary>
    /// 同名の添付ファイルを、それぞれの内容でアップロードする
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_UploadsEachFileWithSameName() {
        using var fixture = new RestoreFixture();
        var uploaded = await RestoreSameNameFilesAsync(fixture, new() { ["a.txt"] = "first", ["a_2.txt"] = "second" });

        Assert.Equal([("a.txt", "first"), ("a.txt", "second")], uploaded.Files);
        Assert.Equal(2, uploaded.Result.UploadedFiles);
        Assert.Empty(uploaded.Result.Warnings);
    }

    /// <summary>
    /// 同名の添付ファイルを 1 つしか保存していない以前のバックアップは、これまでどおりリストアし、警告で知らせる
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_OldBackupWithSameName_RestoresWithWarning() {
        using var fixture = new RestoreFixture();
        var uploaded = await RestoreSameNameFilesAsync(fixture, new() { ["a.txt"] = "first" });

        Assert.Equal([("a.txt", "first"), ("a.txt", "first")], uploaded.Files);
        Assert.Contains("a.txt", Assert.Single(uploaded.Result.Warnings));
    }

    private const string RecordWithFile = """{"$id": {"type": "__ID__", "value": "1"}, "File": {"type": "FILE", "value": [{"name": "a.txt", "fileKey": "k1"}]}}""";

    /// <summary>
    /// 添付ファイルが欠けている場合は、どのモードでも、リストア先のレコードを変更せずに失敗する
    /// </summary>
    [Theory]
    [InlineData(RestoreMode.FullReplace)]
    [InlineData(RestoreMode.Merge)]
    [InlineData(RestoreMode.Upsert)]
    public async Task RunRestoreAsync_MissingFile_FailsWithoutChangingRecords(RestoreMode mode) {
        using var fixture = new RestoreFixture();
        // 欠けているのは 2 件目のレコードのファイルだけ
        fixture.WriteBackupFiles([
            RecordWithFile.Replace("\"value\": \"1\"", "\"value\": \"2\""),
            RecordWithFile
        ]);
        var dir = Directory.CreateDirectory(Path.Combine(fixture.BackupDir.FullName, "files", "2", "File"));
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, "a.txt"), "content");
        SetupExistingRecord(fixture, "99");

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions(mode: mode));

        AssertNothingWritten(fixture);
        Assert.False(result.Success);
        var error = Assert.Single(result.Errors);
        Assert.Contains("レコード 1、フィールド File、ファイル a.txt", error);
        Assert.DoesNotContain("レコード 2", error);
    }

    /// <summary>
    /// テーブル内の添付ファイルが、バックアップ時のダウンロードの失敗で欠けている場合も、レコードを削除せずに失敗する
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_MissingTableFile_FailsWithoutChangingRecords() {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithTableFile]);
        // ダウンロードに失敗した場合は、行のディレクトリだけが作成される
        Directory.CreateDirectory(Path.Combine(fixture.BackupDir.FullName, "files", "1", "File", "11"));
        SetupExistingRecord(fixture, "99");

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions());

        AssertNothingWritten(fixture);
        Assert.False(result.Success);
    }

    /// <summary>
    /// ValidateOnly と DryRun でも、欠けている添付ファイルを知らせる
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task RunRestoreAsync_MissingFile_IsReportedWithoutRestoring(bool validateOnly, bool dryRun) {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithFile]);

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions(dryRun: dryRun, validateOnly: validateOnly));

        Assert.Contains("a.txt", Assert.Single(result.Errors));
        AssertNothingWritten(fixture);
    }

    /// <summary>
    /// RestoreFiles が false の場合は、添付ファイルが欠けていてもリストアする
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_MissingFile_RestoresWhenRestoreFilesDisabled() {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithFile]);

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions(restoreFiles: false));

        Assert.Empty(result.Errors);
        Assert.Equal(1, result.AddedRecords);
    }

    /// <summary>
    /// 空（0 バイト）の添付ファイルも、どのモードでもそのままアップロードする
    /// </summary>
    [Theory]
    [InlineData(RestoreMode.FullReplace)]
    [InlineData(RestoreMode.Merge)]
    [InlineData(RestoreMode.Upsert)]
    public async Task RunRestoreAsync_UploadsEmptyFiles(RestoreMode mode) {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithFileAndTable]);
        foreach (var path in new[] { Path.Combine("File", "a.txt"), Path.Combine("RowFile", "11", "b.txt") }) {
            var file = new FileInfo(Path.Combine(fixture.BackupDir.FullName, "files", "1", path));
            file.Directory!.Create();
            file.Create().Dispose();
        }
        SetupExistingRecord(fixture, "99");

        // 空のファイルの扱いも確認するため、アップロードだけは実際の KintoneApi で行う
        using var httpClient = new HttpClient(new UploadHandler());
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(x => x.CreateClient(It.IsAny<string>())).Returns(httpClient);
        var api = new KintoneApi(new ApiTokenAccess("example.cybozu.com", "dummy-token"), 1, factory.Object);
        fixture.ApiMock
            .Setup(x => x.UploadFileAsync(It.IsAny<Stream>(), It.IsAny<string?>()))
            .Returns((Stream stream, string? name) => api.UploadFileAsync(stream, name));

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions(mode: mode));

        Assert.Empty(result.Errors);
        Assert.Equal((1, 2), (result.AddedRecords, result.UploadedFiles));
        fixture.ApiMock.Verify(x => x.RawCreateAsync(It.Is<string>(json => json.Contains("new-key") && !json.Contains("k1") && !json.Contains("k2"))), Times.Once);
    }

    /// <summary>
    /// アップロードの要求に、常に同じ fileKey を返すハンドラー
    /// </summary>
    private sealed class UploadHandler : HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage {
                Content = new StringContent("""{"fileKey": "new-key"}""", System.Text.Encoding.UTF8, "application/json")
            });
    }

    private const string RecordWithLookup = """{"$id": {"type": "__ID__", "value": "1"}, "Customer": {"type": "SINGLE_LINE_TEXT", "value": "C001"}}""";
    private const string LookupFields = """{"Customer": {"type": "SINGLE_LINE_TEXT", "code": "Customer", "lookup": {"relatedApp": {"app": "2", "code": ""}, "relatedKeyField": "Code"}}}""";

    /// <summary>
    /// ルックアップの値を登録できない設定の場合は、どのモードでも、リストア先のレコードを変更せずに失敗する
    /// </summary>
    [Theory]
    [InlineData(RestoreMode.FullReplace)]
    [InlineData(RestoreMode.Merge)]
    [InlineData(RestoreMode.Upsert)]
    public async Task RunRestoreAsync_LookupKeyNotUnique_FailsWithoutChangingRecords(RestoreMode mode) {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithLookup]);
        fixture.SetupFields(1, LookupFields);
        fixture.SetupFields(2, """{"Code": {"type": "SINGLE_LINE_TEXT", "unique": false, "expression": ""}}""");
        SetupExistingRecord(fixture, "99");

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions(mode: mode));

        AssertNothingWritten(fixture);
        Assert.False(result.Success);
        var error = Assert.Single(result.Errors);
        Assert.Contains("フィールド Customer", error);
        Assert.Contains("参照先アプリ 2 のコピー元のフィールド Code に、「値の重複を禁止する」を設定してください", error);
    }

    /// <summary>
    /// ValidateOnly と DryRun でも、値を登録できないルックアップを知らせる
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task RunRestoreAsync_LookupKeyNotUnique_IsReportedWithoutRestoring(bool validateOnly, bool dryRun) {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithLookup]);
        fixture.SetupFields(1, LookupFields);
        fixture.SetupFields(2, """{"Code": {"type": "SINGLE_LINE_TEXT", "unique": false}}""");

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions(dryRun: dryRun, validateOnly: validateOnly));

        Assert.Contains("Customer", Assert.Single(result.Errors));
        AssertNothingWritten(fixture);
    }

    /// <summary>
    /// コピー元のフィールドの設定によって、リストアできるかどうかが決まる
    /// </summary>
    [Theory]
    [InlineData("""{"Code": {"type": "SINGLE_LINE_TEXT", "unique": true, "expression": ""}}""", true)]
    [InlineData("""{"Code": {"type": "NUMBER", "unique": true}}""", true)]
    [InlineData("""{"Code": {"type": "RECORD_NUMBER"}}""", true)]
    [InlineData("""{"Code": {"type": "SINGLE_LINE_TEXT", "unique": true, "expression": "A & B"}}""", false)]
    [InlineData("""{"Code": {"type": "CALC"}}""", false)]
    [InlineData("""{"Other": {"type": "SINGLE_LINE_TEXT", "unique": true}}""", false)]
    public async Task RunRestoreAsync_ChecksLookupKeyField(string relatedFields, bool expected) {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithLookup]);
        fixture.SetupFields(1, LookupFields);
        fixture.SetupFields(2, relatedFields);

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions());

        Assert.Equal(expected, result.Success);
        Assert.Equal(expected ? 1 : 0, result.AddedRecords);
    }

    /// <summary>
    /// テーブル内のルックアップも確認する
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_LookupInTable_FailsWithoutChangingRecords() {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles(["""{"$id": {"type": "__ID__", "value": "1"}, "Table": {"type": "SUBTABLE", "value": [{"id": "11", "value": {"Customer": {"type": "SINGLE_LINE_TEXT", "value": "C001"}}}]}}"""]);
        fixture.SetupFields(1, """{"Table": {"type": "SUBTABLE", "fields": """ + LookupFields + "}}");
        fixture.SetupFields(2, """{"Code": {"type": "SINGLE_LINE_TEXT", "unique": false}}""");
        SetupExistingRecord(fixture, "99");

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions());

        Assert.Contains("Customer", Assert.Single(result.Errors));
        AssertNothingWritten(fixture);
    }

    /// <summary>
    /// 参照先アプリの権限がない場合も、レコードを削除せずに失敗し、トークンの指定を促す
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunRestoreAsync_NoPermissionForRelatedApp_FailsWithoutChangingRecords(bool lookupIsNull) {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithLookup]);
        fixture.SetupFields(1, lookupIsNull ? """{"Customer": {"type": "SINGLE_LINE_TEXT", "lookup": null}}""" : LookupFields);
        fixture.MetadataApiMock
            .Setup(x => x.GetFieldsJsonAsync(It.IsAny<string>(), It.IsAny<string>(), 2))
            .ThrowsAsync(new KintoneException("権限がありません"));
        SetupExistingRecord(fixture, "99");

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions());

        Assert.Contains("ApiToken", Assert.Single(result.Errors));
        AssertNothingWritten(fixture);
    }

    /// <summary>
    /// ルックアップに値があるレコードがなければ、参照先アプリの設定に関係なくリストアする
    /// </summary>
    [Theory]
    [InlineData("null")]
    [InlineData("\"\"")]
    public async Task RunRestoreAsync_EmptyLookup_Restores(string value) {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithLookup.Replace("\"C001\"", value)]);
        fixture.SetupFields(1, LookupFields);

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions());

        Assert.Empty(result.Errors);
        Assert.Equal(1, result.AddedRecords);
        fixture.MetadataApiMock.Verify(x => x.GetFieldsJsonAsync(It.IsAny<string>(), It.IsAny<string>(), 2), Times.Never);
    }

    /// <summary>
    /// 新しく作成するレコードがなければ、ルックアップの設定を理由に中止しない
    /// </summary>
    [Theory]
    [InlineData(RestoreMode.Merge, 0)]
    [InlineData(RestoreMode.Upsert, 1)]
    public async Task RunRestoreAsync_LookupOnlyInExistingRecords_Continues(RestoreMode mode, int updated) {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithLookup]);
        fixture.SetupFields(1, LookupFields);
        fixture.SetupFields(2, """{"Code": {"type": "SINGLE_LINE_TEXT", "unique": false}}""");
        SetupExistingRecord(fixture, "1");

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions(mode: mode));

        Assert.Empty(result.Errors);
        Assert.Equal((0, updated), (result.AddedRecords, result.UpdatedRecords));
    }

    /// <summary>
    /// リストア先に存在するレコードを設定します
    /// </summary>
    private static void SetupExistingRecord(RestoreFixture fixture, string id) {
        var json = $$$"""{"$id": {"type": "__ID__", "value": "{{{id}}}"}}""";
        fixture.ApiMock
            .Setup(x => x.StreamRecordsAsync(It.IsAny<string>(), It.IsAny<IList<string>?>(), It.IsAny<int?>()))
            .Returns(() => AsyncEnumerableHelper.Create([JsonDocument.Parse(json).RootElement]));
    }

    /// <summary>
    /// リストア先への書き込みが行われていないことを検証します
    /// </summary>
    private static void AssertNothingWritten(RestoreFixture fixture) {
        fixture.ApiMock.Verify(x => x.RawDeleteAsync(It.IsAny<string>()), Times.Never);
        fixture.ApiMock.Verify(x => x.RawCreateAsync(It.IsAny<string>()), Times.Never);
        fixture.ApiMock.Verify(x => x.RawUpdateAsync(It.IsAny<string>()), Times.Never);
        fixture.ApiMock.Verify(x => x.UploadFileAsync(It.IsAny<Stream>(), It.IsAny<string?>()), Times.Never);
    }

    private const string RecordWithTableFile = """{"$id": {"type": "__ID__", "value": "1"}, "Table": {"type": "SUBTABLE", "value": [{"id": "11", "value": {"Text": {"type": "SINGLE_LINE_TEXT", "value": "x"}, "File": {"type": "FILE", "value": [{"name": "a.txt", "fileKey": "old-key"}]}}}]}}""";

    /// <summary>
    /// テーブル内の添付ファイルをアップロードし、新しい fileKey でレコードを登録する
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_UploadsFilesInTableRows() {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithTableFile]);
        var dir = Directory.CreateDirectory(Path.Combine(fixture.BackupDir.FullName, "files", "1", "File", "11"));
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, "a.txt"), "content");
        fixture.ApiMock.Setup(x => x.UploadFileAsync(It.IsAny<Stream>(), "a.txt")).ReturnsAsync("new-key");

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions());

        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
        fixture.ApiMock.Verify(x => x.RawCreateAsync(It.Is<string>(json => json.Contains("new-key") && !json.Contains("old-key"))), Times.Once);
    }

    /// <summary>
    /// テーブル内の添付ファイルを保存していない以前のバックアップは、その添付ファイルを除いて登録し、警告で知らせる
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_OldBackupWithTableFile_CreatesWithoutFile() {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithTableFile]);

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions());

        Assert.Empty(result.Errors);
        Assert.Equal(1, result.AddedRecords);
        Assert.Contains("a.txt", Assert.Single(result.Warnings));
        fixture.ApiMock.Verify(x => x.RawCreateAsync(It.Is<string>(json => json.Contains("\"x\"") && !json.Contains("old-key"))), Times.Once);
    }

    /// <summary>
    /// 以前のバックアップで既存のレコードを更新する場合は、リストア先の添付ファイルを残すため、行 Id を指定して添付ファイルを送信しない
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_OldBackupWithTableFile_DoesNotClearFileOnUpdate() {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithTableFile]);
        fixture.ApiMock
            .Setup(x => x.StreamRecordsAsync(It.IsAny<string>(), It.IsAny<IList<string>?>(), It.IsAny<int?>()))
            .Returns(() => AsyncEnumerableHelper.Create([JsonDocument.Parse("""{"$id": {"type": "__ID__", "value": "1"}}""").RootElement]));

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions(mode: RestoreMode.Upsert));

        Assert.Empty(result.Errors);
        Assert.Single(result.Warnings);
        var row = GetUpdatedRecord(fixture).GetProperty("Table").GetProperty("value")[0];
        Assert.Equal("11", row.GetProperty("id").GetString());
        Assert.Equal("x", row.GetProperty("value").GetProperty("Text").GetProperty("value").GetString());
        Assert.False(row.GetProperty("value").TryGetProperty("File", out _));
    }

    /// <summary>
    /// RestoreFiles が false の場合、既存のレコードの更新では、テーブルの外と中の添付ファイルを変更しない
    /// </summary>
    [Fact]
    public async Task RunRestoreAsync_RestoreFilesDisabled_KeepsExistingFilesOnUpdate() {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithFileAndTable]);
        SetupExistingRecord(fixture, "1");

        var result = await fixture.CreateService().RunRestoreAsync(
            fixture.CreateOptions(mode: RestoreMode.Upsert, restoreFiles: false));

        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
        Assert.Equal(1, result.UpdatedRecords);
        var record = GetUpdatedRecord(fixture);
        Assert.Equal("title", record.GetProperty("Title").GetProperty("value").GetString());
        // 省略したフィールドは、kintone 側で変更されない
        Assert.False(record.TryGetProperty("File", out _));

        // 行 Id を省略すると行が作り直され、行の添付ファイルが消えるため、行 Id も送信する
        var row = record.GetProperty("Table").GetProperty("value")[0];
        Assert.Equal("11", row.GetProperty("id").GetString());
        Assert.Equal("x", row.GetProperty("value").GetProperty("Text").GetProperty("value").GetString());
        Assert.False(row.GetProperty("value").TryGetProperty("RowFile", out _));
    }

    /// <summary>
    /// RestoreFiles が false の場合、新しいレコードは、テーブルの外と中の添付ファイルを空にして登録する
    /// </summary>
    [Theory]
    [InlineData(RestoreMode.FullReplace)]
    [InlineData(RestoreMode.Merge)]
    [InlineData(RestoreMode.Upsert)]
    public async Task RunRestoreAsync_RestoreFilesDisabled_CreatesWithoutFiles(RestoreMode mode) {
        using var fixture = new RestoreFixture();
        fixture.WriteBackupFiles([RecordWithFileAndTable]);

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions(mode: mode, restoreFiles: false));

        Assert.Empty(result.Errors);
        Assert.Equal(1, result.AddedRecords);
        fixture.ApiMock.Verify(x => x.RawCreateAsync(It.Is<string>(json => json.Contains("title") && !json.Contains("fileKey"))), Times.Once);
    }

    private const string RecordWithFileAndTable = """{"$id": {"type": "__ID__", "value": "1"}, "Title": {"type": "SINGLE_LINE_TEXT", "value": "title"}, "File": {"type": "FILE", "value": [{"name": "a.txt", "fileKey": "k1"}]}, "Table": {"type": "SUBTABLE", "value": [{"id": "11", "value": {"Text": {"type": "SINGLE_LINE_TEXT", "value": "x"}, "RowFile": {"type": "FILE", "value": [{"name": "b.txt", "fileKey": "k2"}]}}}]}}""";

    /// <summary>
    /// 更新リクエストで送信したレコード（1 件）を取得します
    /// </summary>
    private static JsonElement GetUpdatedRecord(RestoreFixture fixture) {
        var request = Assert.Single(fixture.ApiMock.Invocations, x => x.Method.Name == "RawUpdateAsync");
        var records = JsonDocument.Parse((string)request.Arguments[0]).RootElement.GetProperty("records");
        return Assert.Single(records.EnumerateArray()).GetProperty("record");
    }

    /// <summary>
    /// a.txt という名前の添付ファイルを 2 つ持つレコードをリストアし、アップロードした名前と内容を取得します
    /// </summary>
    private static async Task<(RestoreResult Result, List<(string? Name, string Content)> Files)> RestoreSameNameFilesAsync(
        RestoreFixture fixture, Dictionary<string, string> savedFiles) {
        fixture.WriteBackupFiles(["""{"$id": {"type": "__ID__", "value": "1"}, "File": {"type": "FILE", "value": [{"name": "a.txt", "fileKey": "k1"}, {"name": "a.txt", "fileKey": "k2"}]}}"""]);
        var dir = Directory.CreateDirectory(Path.Combine(fixture.BackupDir.FullName, "files", "1", "File"));
        foreach (var (name, content) in savedFiles) {
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, name), content);
        }

        var files = new List<(string? Name, string Content)>();
        fixture.ApiMock
            .Setup(x => x.UploadFileAsync(It.IsAny<Stream>(), It.IsAny<string?>()))
            .ReturnsAsync((Stream stream, string? name) => {
                files.Add((name, new StreamReader(stream).ReadToEnd()));
                return "new-key";
            });

        var result = await fixture.CreateService().RunRestoreAsync(fixture.CreateOptions());
        Assert.Empty(result.Errors);
        return (result, files);
    }

    /// <summary>
    /// 登録リクエストに含まれるレコードの Title を検証します
    /// </summary>
    private static void AssertTitles(IEnumerable<string> requests, string[] expected) {
        var titles = requests.SelectMany(json => JsonDocument.Parse(json).RootElement.GetProperty("records").EnumerateArray()
            .Select(record => record.GetProperty("Title").GetProperty("value").GetString()));
        Assert.Equal(expected, titles);
    }
}
