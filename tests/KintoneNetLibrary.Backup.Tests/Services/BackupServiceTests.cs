using System.Text.Json;
using KintoneNetLibrary.Backup.Tests.Helpers;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Backup.Tests.Services;

/// <summary>
/// BackupService のテスト
/// </summary>
public class BackupServiceTests {
    /// <summary>
    /// 正常系: レコードが存在する場合、期待されるファイルが出力される
    /// </summary>
    [Fact]
    public async Task RunBackupAsync_WithRecords_CreatesExpectedFiles() {
        using var fixture = new BackupFixture();

        var pageStream = BackupFixture.CreatePageStream([
            """{"$id": {"type": "__ID__", "value": "1"}}""",
            """{"$id": {"type": "__ID__", "value": "2"}}""",
        ]);

        fixture.ApiMock
            .Setup(x => x.StreamCursorPagesAsync(It.IsAny<string>(), It.IsAny<IList<string>?>(), It.IsAny<int?>()))
            .Returns(AsyncEnumerableHelper.Create<Stream>([pageStream]));

        var service = fixture.CreateService();
        var result = await service.RunBackupAsync(fixture.CreateOptions());

        Assert.True(result.Success);
        Assert.Equal(2, result.RecordCount);
        Assert.Single(result.PartFiles);
        Assert.NotNull(result.BackedUpDirectory);

        var root = result.BackedUpDirectory!.FullName;
        Assert.True(File.Exists(Path.Combine(root, "manifest.json")), "manifest.json が存在しない");
        Assert.True(File.Exists(Path.Combine(root, "fields.json")), "fields.json が存在しない");
        Assert.True(File.Exists(Path.Combine(root, "layout.json")), "layout.json が存在しない");
        Assert.True(File.Exists(Path.Combine(root, "data", "part_00001.json")), "part_00001.json が存在しない");
    }

    /// <summary>
    /// レコードが0件の場合、PartFiles が空になる
    /// </summary>
    [Fact]
    public async Task RunBackupAsync_WithNoRecords_ReturnsEmptyPartFiles() {
        using var fixture = new BackupFixture();
        // デフォルトで StreamCursorPagesAsync は Empty を返す

        var service = fixture.CreateService();
        var result = await service.RunBackupAsync(fixture.CreateOptions());

        Assert.True(result.Success);
        Assert.Equal(0, result.RecordCount);
        Assert.Empty(result.PartFiles);
    }

    /// <summary>
    /// DownloadFiles=false の場合、DownloadFileAsync が呼ばれない
    /// </summary>
    [Fact]
    public async Task RunBackupAsync_WhenDownloadFilesDisabled_DoesNotCallDownloadFileAsync() {
        using var fixture = new BackupFixture();

        var service = fixture.CreateService();
        var result = await service.RunBackupAsync(fixture.CreateOptions(downloadFiles: false));

        Assert.True(result.Success);
        fixture.ApiMock.Verify(x => x.DownloadFileAsync(It.IsAny<string>()), Times.Never);
    }

    /// <summary>
    /// 添付ファイルの名前にファイル名に使えない文字が含まれる場合も、フィールドのディレクトリの直下に保存する
    /// </summary>
    [Fact]
    public async Task RunBackupAsync_ReplacesInvalidFileNameChars() {
        using var fixture = new BackupFixture();
        fixture.ApiMock
            .Setup(x => x.StreamRecordsAsync(It.IsAny<string>(), It.IsAny<IList<string>?>(), It.IsAny<int?>()))
            .Returns(AsyncEnumerableHelper.Create([JsonDocument.Parse(
                """{"$id": {"type": "__ID__", "value": "1"}, "File": {"type": "FILE", "value": [{"name": "../a.txt", "fileKey": "k1"}, {"name": "b.txt", "fileKey": "k2"}]}}""").RootElement]));
        fixture.ApiMock.Setup(x => x.DownloadFileAsync(It.IsAny<string>())).ReturnsAsync([1]);

        var result = await fixture.CreateService().RunBackupAsync(fixture.CreateOptions(downloadFiles: true));

        Assert.Equal(2, result.FileDownloadedCount);
        var filesDir = Path.Combine(result.BackedUpDirectory!.FullName, "files");
        var files = Directory.GetFiles(filesDir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal);
        Assert.Equal([Path.Combine(filesDir, "1", "File", ".._a.txt"), Path.Combine(filesDir, "1", "File", "b.txt")], files);
    }

    /// <summary>
    /// 同じフィールドに同名の添付ファイルが複数ある場合も、すべて別のファイルとして保存する
    /// </summary>
    [Fact]
    public async Task RunBackupAsync_SavesAllFilesWithSameName() {
        using var fixture = new BackupFixture();
        fixture.ApiMock
            .Setup(x => x.StreamRecordsAsync(It.IsAny<string>(), It.IsAny<IList<string>?>(), It.IsAny<int?>()))
            .Returns(AsyncEnumerableHelper.Create([JsonDocument.Parse(
                """{"$id": {"type": "__ID__", "value": "1"}, "File": {"type": "FILE", "value": [{"name": "a.txt", "fileKey": "k1"}, {"name": "a.txt", "fileKey": "k2"}, {"name": "a_2.txt", "fileKey": "k3"}, {"name": "A.TXT", "fileKey": "k4"}]}}""").RootElement]));
        fixture.ApiMock
            .Setup(x => x.DownloadFileAsync(It.IsAny<string>()))
            .ReturnsAsync((string key) => System.Text.Encoding.UTF8.GetBytes(key));

        var result = await fixture.CreateService().RunBackupAsync(fixture.CreateOptions(downloadFiles: true));

        Assert.Equal(4, result.FileDownloadedCount);
        var dir = Path.Combine(result.BackedUpDirectory!.FullName, "files", "1", "File");
        var saved = Directory.GetFiles(dir).ToDictionary(path => Path.GetFileName(path), File.ReadAllText);
        Assert.Equal(new Dictionary<string, string> {
            ["a.txt"] = "k1",
            ["a_3.txt"] = "k2",
            ["a_2.txt"] = "k3",
            ["A_4.TXT"] = "k4",
        }, saved);
    }

    /// <summary>
    /// テーブル内の添付ファイルを、行ごとのディレクトリに保存する
    /// </summary>
    [Fact]
    public async Task RunBackupAsync_SavesFilesInTableRows() {
        using var fixture = new BackupFixture();
        fixture.ApiMock
            .Setup(x => x.StreamRecordsAsync(It.IsAny<string>(), It.IsAny<IList<string>?>(), It.IsAny<int?>()))
            .Returns(AsyncEnumerableHelper.Create([JsonDocument.Parse(
                """{"$id": {"type": "__ID__", "value": "1"}, "Table": {"type": "SUBTABLE", "value": [{"id": "11", "value": {"Text": {"type": "SINGLE_LINE_TEXT", "value": "x"}, "File": {"type": "FILE", "value": [{"name": "a.txt", "fileKey": "k1"}, {"name": "a.txt", "fileKey": "k2"}]}}}, {"id": "12", "value": {"File": {"type": "FILE", "value": [{"name": "a.txt", "fileKey": "k3"}]}}}, {"id": "13", "value": {"File": {"type": "FILE", "value": []}}}]}}""").RootElement]));
        fixture.ApiMock
            .Setup(x => x.DownloadFileAsync(It.IsAny<string>()))
            .ReturnsAsync((string key) => System.Text.Encoding.UTF8.GetBytes(key));

        var result = await fixture.CreateService().RunBackupAsync(fixture.CreateOptions(downloadFiles: true));

        Assert.Equal(3, result.FileDownloadedCount);
        var dir = Path.Combine(result.BackedUpDirectory!.FullName, "files", "1", "File");
        Assert.Equal("k1", File.ReadAllText(Path.Combine(dir, "11", "a.txt")));
        Assert.Equal("k2", File.ReadAllText(Path.Combine(dir, "11", "a_2.txt")));
        Assert.Equal("k3", File.ReadAllText(Path.Combine(dir, "12", "a.txt")));
    }

    /// <summary>
    /// Overwrite=false で出力先ディレクトリが既に存在する場合、バックアップが失敗する
    /// </summary>
    [Fact]
    public async Task RunBackupAsync_WhenDirectoryExistsAndOverwriteDisabled_Fails() {
        using var fixture = new BackupFixture();

        // バックアップ先のフォルダ名は実行時刻（UTC、秒単位）で決まる。
        // 実行中に秒が変わっても必ず衝突するよう、現在から 60 秒後までのフォルダを作成しておく
        var now = DateTime.UtcNow;
        for (var i = 0; i <= 60; i++) {
            fixture.OutputDir.CreateSubdirectory(
                Path.Combine("AppId000001", now.AddSeconds(i).ToString("yyyyMMdd_HHmmss")));
        }

        var result = await fixture.CreateService().RunBackupAsync(
            fixture.CreateOptions(overwrite: false));
        Assert.False(result.Success);
    }
}
