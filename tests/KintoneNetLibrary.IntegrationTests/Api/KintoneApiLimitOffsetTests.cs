using KintoneNetLibrary.Infrastructure.Helpers;
using KintoneNetLibrary.IntegrationTests.Helpers;
using KintoneNetLibrary.IntegrationTests.Models;
using Xunit;

namespace KintoneNetLibrary.IntegrationTests.Api;

/// <summary>
/// 条件に合うレコードが 101 件以上ある場合に、limit / offset を付けたクエリで検索できることを確認するテスト。
/// </summary>
public class KintoneApiLimitOffsetTests {
    /// <summary>
    /// limit / offset で指定した範囲のレコードを、順番どおりに取得できることを確認するテスト。
    /// </summary>
    [IntegrationFact]
    public async Task RawFindByQueryWithLimitAndOffsetReturnsSpecifiedRange() {
        var api = KintoneTestHelper.CreateApi();
        var title = $"件数指定テスト_{Guid.NewGuid():N}";
        var created = await KintoneTestHelper.CreateRecordsInChunksAsync(api, Enumerable.Range(1, 120)
            .Select(i => new BookModel { Title = title, Price = i, Uuid = Guid.NewGuid().ToString() }).ToList());

        try {
            var query = $"Title = \"{title}\" order by Price asc";

            Assert.Equal(Enumerable.Range(1, 10), await FindPricesAsync($"{query} limit 10"));
            Assert.Equal(Enumerable.Range(6, 10), await FindPricesAsync($"{query} limit 10 offset 5"));
            Assert.Equal(Enumerable.Range(1, 120), await FindPricesAsync($"{query} limit 500"));
            Assert.Equal(Enumerable.Range(51, 70), await FindPricesAsync($"{query} offset 50"));
            Assert.Equal(Enumerable.Range(1, 120), await FindPricesAsync(query));
        } finally {
            await KintoneTestHelper.DeleteRecordsInChunksAsync(api, created);
        }

        async Task<IEnumerable<int>> FindPricesAsync(string query) {
            var records = KintoneResponseParser.ParseRecords<BookModel>(await api.RawFindByQueryAsync(query));
            return records!.Select(r => Convert.ToInt32(r.Price));
        }
    }
}
