using KintoneNetLibrary.Application.UseCases;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.IntegrationTests.Helpers;
using KintoneNetLibrary.IntegrationTests.Models;
using Xunit;

namespace KintoneNetLibrary.IntegrationTests.Api;

/// <summary>
/// <see cref="KintoneQuery{T}"/> が出力する条件で、期待するレコードを検索できることを確認するテスト。
/// </summary>
/// <param name="fixture">検索の対象にするレコード</param>
public class KintoneQueryTests(KintoneQueryFixture fixture) : IClassFixture<KintoneQueryFixture> {
    private static readonly DateTime DayA = new(2026, 1, 31);
    private static readonly DateTime DayB = new(2026, 2, 1);
    private static readonly DateTime DayC = new(2026, 2, 2);

    /// <summary>
    /// 条件と、一致するレコードの名前（<see cref="KintoneQueryFixture"/> の A / B / C）
    /// </summary>
    private static readonly Dictionary<string, (Func<KintoneQuery<BookModel>, KintoneQueryFixture, KintoneQuery<BookModel>> Apply, string Expected)> Conditions = new() {
        ["レコードId =="] = ((q, f) => { var id = f.GetId("B"); return q.Where(x => x.RecordId == id); }, "B"),
        ["レコードId Contains"] = ((q, f) => { var ids = new List<string?> { f.GetId("A"), f.GetId("C") }; return q.Where(x => ids.Contains(x.RecordId)); }, "AC"),
        ["レコードId In"] = ((q, f) => q.In(x => x.RecordId, f.GetId("A"), f.GetId("B")), "AB"),
        ["文字列 In"] = ((q, f) => q.In(x => x.Uuid, f.GetUuid("A"), f.GetUuid("C")), "AC"),
        ["文字列 NotIn"] = ((q, f) => q.NotIn(x => x.Uuid, f.GetUuid("A"), f.GetUuid("C")), "B"),
        ["文字列 引用符とバックスラッシュ"] = ((q, f) => { var uuid = f.GetUuid("C"); return q.Where(x => x.Uuid == uuid); }, "C"),
        ["数値 In"] = ((q, _) => q.In(x => x.Price, 100, 300), "AC"),
        ["数値 範囲"] = ((q, _) => q.Where(x => x.Price > 100 && x.Price <= 300), "BC"),
        ["ドロップダウン In"] = ((q, _) => q.In(x => x.Classification, "雑誌", "SF"), "AC"),
        ["ドロップダウン NotIn"] = ((q, _) => q.NotIn(x => x.Classification, "雑誌", "SF"), "B"),
        ["複数選択 In"] = ((q, _) => q.In(x => x.MultiSelector, "選択肢1", "選択肢4"), "AC"),
        ["複数選択 NotIn"] = ((q, _) => q.NotIn(x => x.MultiSelector, "選択肢2"), "C"),
        ["複数選択 Contains"] = ((q, _) => q.Where(x => x.MultiSelector.Contains("選択肢2")), "AB"),
        ["日付 =="] = ((q, _) => q.Where(x => x.DateField == DayB), "B"),
        ["日付 範囲"] = ((q, _) => q.Where(x => x.DateField >= DayA && x.DateField < DayC), "AB"),
        ["日付 In"] = ((q, _) => q.In(x => x.DateField, new KintoneDateTime(DayA), new KintoneDateTime(DayC)), "AC"),
        ["日付 NotIn"] = ((q, _) => q.NotIn(x => x.DateField, new KintoneDateTime(DayA), new KintoneDateTime(DayC)), "B"),
        ["時刻 =="] = ((q, _) => q.Where(x => x.TimeField == new TimeOnly(9, 0)), "A"),
        ["時刻 In"] = ((q, _) => q.In(x => x.TimeField, new KintoneTimeOnly(new TimeOnly(9, 0)), new KintoneTimeOnly(new TimeOnly(23, 59))), "AC"),
        // A の日時は、日本時間では UTC の前日になる
        ["日時 =="] = ((q, _) => q.Where(x => x.ReleaseDate == DayA.AddMinutes(30)), "A"),
        ["日時 範囲"] = ((q, _) => q.Where(x => x.ReleaseDate >= DayB && x.ReleaseDate < DayC), "B"),
        ["日時 In"] = ((q, _) => q.In(x => x.ReleaseDate, new KintoneDateTime(DayA.AddMinutes(30)), new KintoneDateTime(DayC.AddHours(9))), "AC"),
    };

    /// <summary>
    /// 条件の名前の一覧
    /// </summary>
    public static TheoryData<string> ConditionNames => new(Conditions.Keys);

    /// <summary>
    /// 条件に一致するレコードだけを取得できることを確認するテスト。
    /// </summary>
    /// <param name="condition">条件の名前</param>
    [IntegrationTheory]
    [MemberData(nameof(ConditionNames))]
    public async Task FindsOnlyMatchingRecords(string condition) {
        var (apply, expected) = Conditions[condition];
        var runId = fixture.RunId;
        var query = apply(new KintoneQuery<BookModel>().Where(x => x.Title == runId), fixture);

        var found = await KintoneTestHelper.CreateCrudService<BookModel>().FindAsync(kintoneQuery: query);

        var actual = string.Concat(found.Select(fixture.GetName).Order());
        Assert.True(expected == actual, $"期待: {expected}、実際: {actual}、クエリ: {query.Build()}");
    }
}

/// <summary>
/// 検索のテストで共有する 3 件のレコード。
/// </summary>
public sealed class KintoneQueryFixture : IAsyncLifetime {
    private IList<BookModel> _records = [];

    /// <summary>
    /// 今回作成したレコードを区別するための値（Title に設定する）
    /// </summary>
    public string RunId { get; } = $"検索テスト_{Guid.NewGuid():N}";

    /// <summary>
    /// レコードの Id を取得します
    /// </summary>
    /// <param name="name">レコードの名前</param>
    /// <returns>レコード Id</returns>
    public string? GetId(string name) => this._records.Single(x => x.Uuid == this.GetUuid(name)).RecordId;

    /// <summary>
    /// レコードの UUID を取得します
    /// </summary>
    /// <remarks>C には、クエリでエスケープが必要な文字（引用符とバックスラッシュ）を含めます。</remarks>
    /// <param name="name">レコードの名前</param>
    /// <returns>UUID フィールドの値</returns>
    public string GetUuid(string name) => $"{this.RunId}_{name}" + (name == "C" ? "\"\\" : "");

    /// <summary>
    /// レコードの名前を取得します
    /// </summary>
    /// <param name="record">レコード</param>
    /// <returns>レコードの名前</returns>
    public string GetName(BookModel record) => record.Uuid.Substring(this.RunId.Length + 1, 1);

    /// <inheritdoc/>
    public async Task InitializeAsync() {
        if (!TestEnv.IsConfigured) { return; }

        this._records = await KintoneTestHelper.CreateRecordsInChunksAsync(KintoneTestHelper.CreateApi(), new List<BookModel> {
            this.CreateRecord("A", 100, "雑誌", new DateTime(2026, 1, 31, 0, 30, 0), new TimeOnly(9, 0), ["選択肢1", "選択肢2"]),
            this.CreateRecord("B", 200, "技術書", new DateTime(2026, 2, 1, 8, 59, 0), new TimeOnly(12, 30), ["選択肢2", "選択肢3"]),
            this.CreateRecord("C", 300, "SF", new DateTime(2026, 2, 2, 9, 0, 0), new TimeOnly(23, 59), ["選択肢4"]),
        });
    }

    /// <inheritdoc/>
    public async Task DisposeAsync() {
        if (this._records.Count > 0) {
            await KintoneTestHelper.DeleteRecordsInChunksAsync(KintoneTestHelper.CreateApi(), this._records);
        }
    }

    private BookModel CreateRecord(string name, int price, string classification, DateTime releaseDate, TimeOnly time, string[] selections) => new() {
        Title = this.RunId,
        Uuid = this.GetUuid(name),
        Price = price,
        Classification = classification,
        ReleaseDate = releaseDate,
        DateField = new KintoneDateTime(DateOnly.FromDateTime(releaseDate)),
        TimeField = new KintoneTimeOnly(time),
        MultiSelector = selections,
    };
}
