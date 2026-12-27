using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.IntegrationTests.Helpers;
using KintoneNetLibrary.IntegrationTests.Models;
using Xunit;

namespace KintoneNetLibrary.IntegrationTests.Api;

/// <summary>
/// KintoneTypedCrudService による保存・検索・削除を確認するテスト。
/// </summary>
public class KintoneTypedCrudServiceTests {
    /// <summary>
    /// SaveAsync が、更新キーが一致するレコードを更新し、一致しないレコードを作成することを確認するテスト。
    /// </summary>
    [IntegrationFact]
    public async Task SaveAsyncUpdatesExistingAndCreatesNew() {
        var service = KintoneTestHelper.CreateCrudService<BookModel>();
        var runId = $"保存テスト_{Guid.NewGuid():N}";

        try {
            (await service.SaveAsync([CreateRecord(runId, "A", 100)])).ThrowIfAnyFailed();
            var original = Assert.Single(await FindAsync(runId));

            // レコード Id を持たないモデルでも、更新キー（UUID）で既存のレコードを見つける
            var result = await service.SaveAsync([CreateRecord(runId, "A", 150), CreateRecord(runId, "B", 200)]);
            result.ThrowIfAnyFailed();
            Assert.Equal(2, result.Succeeded.Count);

            var found = (await FindAsync(runId)).OrderBy(x => x.Price).ToList();
            Assert.Equal([150, 200], found.Select(x => x.Price));
            Assert.Equal(original.RecordId, found[0].RecordId);

            Assert.Equal(new DateTime(2026, 1, 31, 0, 30, 0), found[0].ReleaseDate!.Value.ToLocalTime());
            Assert.Equal(new DateOnly(2026, 1, 31), found[0].DateField.DateOnly);
            Assert.Equal(new TimeOnly(23, 59), found[0].TimeField.Value);
            Assert.Equal(["1 号店", "2 号店"], found[0].Details!.Select(x => x.StoreName));
        } finally {
            await DeleteAsync(runId);
        }
    }

    /// <summary>
    /// SendRevision が true の場合、読み込み後に更新されたレコードを上書きせず、競合として検出することを確認するテスト。
    /// </summary>
    [IntegrationFact]
    public async Task UpdateAsyncWithSendRevisionDetectsConflict() {
        var service = KintoneTestHelper.CreateCrudService<BookModel>();
        var runId = $"競合テスト_{Guid.NewGuid():N}";

        try {
            (await service.CreateAsync([CreateRecord(runId, "A", 100)])).ThrowIfAnyFailed();
            var first = Assert.Single(await FindAsync(runId));
            var second = Assert.Single(await FindAsync(runId));

            first.Price = 200;
            (await service.UpdateAsync([first])).ThrowIfAnyFailed();

            second.Price = 300;
            second.SendRevision = true;
            var result = await service.UpdateAsync([second]);

            var failure = Assert.Single(result.Failed);
            Assert.Equal("GAIA_CO02", failure.Error?.Code);
            Assert.Equal(200, Assert.Single(await FindAsync(runId)).Price);
        } finally {
            await DeleteAsync(runId);
        }
    }

    /// <summary>
    /// DeleteAsync が、存在しないレコードを失敗として返し、存在するレコードを削除することを確認するテスト。
    /// </summary>
    [IntegrationFact]
    public async Task DeleteAsyncDeletesExistingAndReportsMissing() {
        var service = KintoneTestHelper.CreateCrudService<BookModel>();
        var runId = $"削除テスト_{Guid.NewGuid():N}";

        try {
            (await service.CreateAsync([CreateRecord(runId, "A", 100), CreateRecord(runId, "B", 200)])).ThrowIfAnyFailed();
            var records = await FindAsync(runId);
            var deletedId = records[0].RecordId!;
            Assert.Empty((await service.DeleteAsync([deletedId])).Failed);

            var result = await service.DeleteAsync([deletedId, records[1].RecordId!]);

            Assert.Single(result.Failed);
            Assert.Empty(await FindAsync(runId));
        } finally {
            await DeleteAsync(runId);
        }
    }

    private static BookModel CreateRecord(string runId, string name, int price) => new() {
        Title = runId,
        Uuid = $"{runId}_{name}",
        Price = price,
        ReleaseDate = new DateTime(2026, 1, 31, 0, 30, 0),
        DateField = new KintoneDateTime(new DateOnly(2026, 1, 31)),
        TimeField = new KintoneTimeOnly(new TimeOnly(23, 59)),
        Details = [
            new BookModelDetail { No = 1, StoreName = "1 号店", DeliveryDate = new KintoneDateTime(new DateOnly(2026, 2, 1)) },
            new BookModelDetail { No = 2, StoreName = "2 号店", PackageType = ["梱包する"] },
        ],
    };

    private static async Task<List<BookModel>> FindAsync(string runId) {
        var found = await KintoneTestHelper.CreateCrudService<BookModel>().FindAsync(query: $"Title = \"{runId}\"");
        return found.ToList();
    }

    private static async Task DeleteAsync(string runId) {
        var records = await FindAsync(runId);
        if (records.Count > 0) {
            await KintoneTestHelper.CreateCrudService<BookModel>().DeleteAsync(records);
        }
    }
}
