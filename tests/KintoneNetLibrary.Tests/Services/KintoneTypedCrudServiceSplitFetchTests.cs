using KintoneNetLibrary.Application.UseCases.Services;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;
using KintoneNetLibrary.Domain.Interfaces;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Tests.Services;

/// <summary>
/// SaveAsync の作成・更新の振り分け時に行う既存レコード取得が、分割して行われることを検証するテストクラスです。
/// </summary>
public class KintoneTypedCrudServiceSplitFetchTests {
    #region <<Test methods>>
    /// <summary>
    /// 更新キーを持つレコードが KintoneLimit 件を超える場合、既存レコードの取得が KintoneLimit 件ずつに分割され、
    /// 取得するフィールドが更新キーに絞られることを検証します。
    /// </summary>
    [Fact]
    public async Task SaveAsyncWhenKeyedRecordsExceedLimitFetchesExistingInChunks() {
        var records = Enumerable.Range(0, 250)
            .Select(i => new KeyedSampleModel { UpdateKey = $"K{i}", FieldA = "A", RecordId = null, Revision = -1 })
            .ToList();

        var queries = new List<string>();
        var mockRepo = new Mock<IKintoneRepository>();

        // 既存レコードとして K0 のみ返す
        mockRepo.Setup(r => r.FindByQueryAsync(It.IsAny<KeyedSampleModel>(), It.IsAny<string>(), It.IsAny<IList<string>?>()))
            .Callback<KeyedSampleModel, string, IList<string>?>((_, q, fields) => {
                queries.Add(q);
                Assert.Equal(["UpdateKey"], fields);
            })
            .ReturnsAsync((KeyedSampleModel _, string q, IList<string>? _) => q.Contains("\"K0\",", StringComparison.Ordinal)
                ? "{\"records\":[{\"$id\":{\"type\":\"__ID__\",\"value\":\"1\"},\"$revision\":{\"type\":\"__REVISION__\",\"value\":\"3\"},\"UpdateKey\":{\"type\":\"SINGLE_LINE_TEXT\",\"value\":\"K0\"}}]}"
                : "{\"records\":[]}");

        IList<KeyedSampleModel>? updated = null;
        mockRepo.Setup(r => r.UpdateRecordsAsync(It.IsAny<IList<KeyedSampleModel>>()))
            .Callback<IList<KeyedSampleModel>>(list => updated = list)
            .ReturnsAsync("{\"records\":[{\"id\":\"1\",\"revision\":\"4\"}]}");

        mockRepo.Setup(r => r.CreateRecordsAsync(It.IsAny<IList<KeyedSampleModel>>()))
            .ReturnsAsync((IList<KeyedSampleModel> list) =>
                $"{{\"ids\":[{string.Join(",", list.Select((_, i) => $"\"{i + 100}\""))}],\"revisions\":[{string.Join(",", list.Select(_ => "\"1\""))}]}}");

        var service = new KintoneTypedCrudService<KeyedSampleModel>(mockRepo.Object, Options.Create(new KintoneExecutionOptions()));

        var result = await service.SaveAsync(records);

        // 250 件 → 100 / 100 / 50 の 3 回に分割されている
        Assert.Equal(3, queries.Count);
        Assert.All(queries, q => Assert.True(q.Split(',').Length <= KintoneConstants.KintoneLimit));

        // 既存の K0 だけが更新対象になり、RecordId / Revision が引き継がれている
        Assert.NotNull(updated);
        Assert.Single(updated);
        Assert.Equal("K0", updated[0].UpdateKey);
        Assert.Equal("1", updated[0].RecordId);
        Assert.Equal(250, result.Succeeded.Count);
        Assert.Empty(result.Failed);
    }

    /// <summary>
    /// 更新キーの件数が分割単位ちょうど・＋1 件の場合に、問い合わせ回数が境界どおりになり、
    /// すべてのレコードが既存レコードとして更新対象になることを検証します。
    /// </summary>
    /// <param name="count">更新キーを持つレコードの件数</param>
    /// <param name="expectedQueryCount">期待する問い合わせ回数</param>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(KintoneConstants.KintoneLimit, 1)]
    [InlineData(KintoneConstants.KintoneLimit + 1, 2)]
    [InlineData(KintoneConstants.KintoneLimit * 2, 2)]
    [InlineData(KintoneConstants.KintoneLimit * 2 + 1, 3)]
    public async Task SaveAsyncChunkBoundaryQueriesExpectedTimes(int count, int expectedQueryCount) {
        var records = Enumerable.Range(0, count)
            .Select(i => new KeyedSampleModel { UpdateKey = $"K{i}", FieldA = "A", RecordId = null, Revision = -1 })
            .ToList();

        var (service, mockRepo, queriedValues) = CreateServiceReturningAllAsExisting();

        var result = await service.SaveAsync(records);

        mockRepo.Verify(r => r.FindByQueryAsync(It.IsAny<KeyedSampleModel>(), It.IsAny<string>(), It.IsAny<IList<string>?>()), Times.Exactly(expectedQueryCount));
        Assert.Equal(count, queriedValues.Count);
        mockRepo.Verify(r => r.CreateRecordsAsync(It.IsAny<IList<KeyedSampleModel>>()), Times.Never);
        Assert.Equal(count, result.Succeeded.Count);
        Assert.All(records, r => Assert.Equal(r.UpdateKey.Substring(1), r.RecordId));
    }

    /// <summary>
    /// 更新キーを持つレコードが 0 件の場合は、既存レコードの取得を行わないことを検証します。
    /// </summary>
    [Fact]
    public async Task SaveAsyncWhenNoKeyedRecordsDoesNotQuery() {
        var records = Enumerable.Range(0, 3)
            .Select(_ => new KeyedSampleModel { UpdateKey = string.Empty, FieldA = "A", RecordId = null, Revision = -1 })
            .ToList();

        var (service, mockRepo, _) = CreateServiceReturningAllAsExisting();

        var result = await service.SaveAsync(records);

        mockRepo.Verify(r => r.FindByQueryAsync(It.IsAny<KeyedSampleModel>(), It.IsAny<string>(), It.IsAny<IList<string>?>()), Times.Never);
        Assert.Equal(3, result.Succeeded.Count);
    }

    /// <summary>
    /// 同じ更新キーのレコードが複数ある場合、キー値は重複なく問い合わせられ、
    /// 分割した結果をまとめても重複が生じず、同じキーのレコードすべてに既存レコードの情報が引き継がれることを検証します。
    /// </summary>
    [Fact]
    public async Task SaveAsyncWhenKeysDuplicateQueriesDistinctValuesAndMergesWithoutDuplicates() {
        // 150 種類のキーをそれぞれ 2 件ずつ（計 300 件）
        var records = Enumerable.Range(0, 300)
            .Select(i => new KeyedSampleModel { UpdateKey = $"K{i % 150}", FieldA = "A", RecordId = null, Revision = -1 })
            .ToList();

        var (service, mockRepo, queriedValues) = CreateServiceReturningAllAsExisting();

        var result = await service.SaveAsync(records);

        mockRepo.Verify(r => r.FindByQueryAsync(It.IsAny<KeyedSampleModel>(), It.IsAny<string>(), It.IsAny<IList<string>?>()), Times.Exactly(2));
        Assert.Equal(150, queriedValues.Count);
        Assert.Equal(150, queriedValues.Distinct().Count());
        Assert.Equal(300, result.Succeeded.Count);
        Assert.All(records, r => Assert.Equal(r.UpdateKey.Substring(1), r.RecordId));
    }

    /// <summary>
    /// 件数が KintoneLimit 件以下でも、値が長くクエリ長の目安を超える場合は分割されることを検証します。
    /// </summary>
    [Fact]
    public void ChunkKeyValuesWhenValuesAreLongSplitsByQueryLength() {
        // 日本語は URL エンコードで 1 文字 9 バイトになる
        var longValue = new string('あ', 100);
        var values = Enumerable.Range(0, 50).Select(i => (string?)$"{longValue}{i}").ToList();

        var chunks = KintoneTypedCrudService<SampleModel2>.ChunkKeyValues(values).ToList();

        Assert.True(chunks.Count > 1);
        Assert.Equal(values, chunks.SelectMany(c => c));
        Assert.All(chunks, c => {
            var length = c.Sum(v => Uri.EscapeDataString($"\"{v}\", ").Length);
            Assert.True(length <= KintoneConstants.KintoneFindQueryMaxLength);
        });
    }

    /// <summary>
    /// 件数が KintoneLimit 件以下かつ値が短い場合は分割されないことを検証します。
    /// </summary>
    [Fact]
    public void ChunkKeyValuesWhenWithinLimitsReturnsSingleChunk() {
        var values = Enumerable.Range(0, KintoneConstants.KintoneLimit).Select(i => (string?)$"K{i}").ToList();

        var chunks = KintoneTypedCrudService<SampleModel2>.ChunkKeyValues(values).ToList();

        Assert.Single(chunks);
        Assert.Equal(KintoneConstants.KintoneLimit, chunks[0].Count);
    }

    /// <summary>
    /// 値が 0 件の場合はチャンクを返さず、KintoneLimit + 1 件の場合は KintoneLimit 件と 1 件に分割されることを検証します。
    /// </summary>
    [Fact]
    public void ChunkKeyValuesBoundaryCounts() {
        Assert.Empty(KintoneTypedCrudService<SampleModel2>.ChunkKeyValues([]));

        var values = Enumerable.Range(0, KintoneConstants.KintoneLimit + 1).Select(i => (string?)$"K{i}").ToList();
        var chunks = KintoneTypedCrudService<SampleModel2>.ChunkKeyValues(values).ToList();

        Assert.Equal([KintoneConstants.KintoneLimit, 1], chunks.Select(c => c.Count));
        Assert.Equal(values, chunks.SelectMany(c => c));
    }

    /// <summary>
    /// kintone 側で更新キーの値が重複していて既存レコードが複数見つかった場合、そのキーのレコードだけが失敗となり、
    /// それ以外のレコードは通常どおり更新されることを検証します。
    /// </summary>
    /// <param name="useRetry">SaveWithRetryAsync を使用するかどうか</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveWhenExistingKeyIsDuplicatedFailsOnlyThoseRecords(bool useRetry) {
        var records = Enumerable.Range(0, 5)
            .Select(i => new KeyedSampleModel { UpdateKey = $"K{i}", FieldA = "A", RecordId = null, Revision = -1 })
            .ToList();

        var mockRepo = new Mock<IKintoneRepository>();
        mockRepo.Setup(r => r.FindByQueryAsync(It.IsAny<KeyedSampleModel>(), It.IsAny<string>(), It.IsAny<IList<string>?>()))
            .ReturnsAsync(BuildRecordsJson([("1", "K0"), ("2", "K1"), ("99", "K1"), ("3", "K2"), ("4", "K3"), ("5", "K4")]));

        IList<KeyedSampleModel>? updated = null;
        mockRepo.Setup(r => r.UpdateRecordsAsync(It.IsAny<IList<KeyedSampleModel>>()))
            .Callback<IList<KeyedSampleModel>>(list => updated = list)
            .ReturnsAsync((IList<KeyedSampleModel> list) =>
                $"{{\"records\":[{string.Join(",", list.Select(m => $"{{\"id\":\"{m.RecordId}\",\"revision\":\"2\"}}"))}]}}");

        var service = new KintoneTypedCrudService<KeyedSampleModel>(mockRepo.Object, Options.Create(new KintoneExecutionOptions()));

        var result = useRetry ? await service.SaveWithRetryAsync(records) : await service.SaveAsync(records);

        var failure = Assert.Single(result.Failed);
        Assert.Equal("K1", failure.Record.UpdateKey);
        Assert.Contains("'UpdateKey' = 'K1'", failure.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("2, 99", failure.ErrorMessage, StringComparison.Ordinal);

        Assert.NotNull(updated);
        Assert.Equal(["K0", "K2", "K3", "K4"], updated.Select(m => m.UpdateKey));
        Assert.Equal(4, result.Succeeded.Count);
        mockRepo.Verify(r => r.CreateRecordsAsync(It.IsAny<IList<KeyedSampleModel>>()), Times.Never);
    }

    /// <summary>
    /// 更新キーの値に " や \ が含まれる場合、既存レコード取得のクエリでエスケープされることを検証します。
    /// </summary>
    [Fact]
    public async Task SaveAsyncEscapesQuotesAndBackslashesInKeyValues() {
        var records = new List<KeyedSampleModel> {
            new() { UpdateKey = "a\"b\\c", FieldA = "A", RecordId = null, Revision = -1 }
        };

        string? query = null;
        var mockRepo = new Mock<IKintoneRepository>();
        mockRepo.Setup(r => r.FindByQueryAsync(It.IsAny<KeyedSampleModel>(), It.IsAny<string>(), It.IsAny<IList<string>?>()))
            .Callback<KeyedSampleModel, string, IList<string>?>((_, q, _) => query = q)
            .ReturnsAsync("{\"records\":[]}");
        mockRepo.Setup(r => r.CreateRecordsAsync(It.IsAny<IList<KeyedSampleModel>>()))
            .ReturnsAsync("{\"ids\":[\"1\"],\"revisions\":[\"1\"]}");

        var service = new KintoneTypedCrudService<KeyedSampleModel>(mockRepo.Object, Options.Create(new KintoneExecutionOptions()));

        await service.SaveAsync(records);

        Assert.Equal("UpdateKey in (\"a\\\"b\\\\c\")", query);
    }

    /// <summary>
    /// 更新キーの FieldCode を省略したモデルでも、プロパティ名で既存レコードを検索・読み込みし、更新対象と判定されることを検証します。
    /// </summary>
    [Fact]
    public async Task SaveAsyncWhenKeyFieldCodeOmittedUsesPropertyName() {
        var records = new List<SampleModel2> {
            new() { CustomUpdateKey = "K0", FieldA = "A", RecordId = null, Revision = -1 }
        };

        string? query = null;
        IList<string>? fields = null;
        var mockRepo = new Mock<IKintoneRepository>();
        mockRepo.Setup(r => r.FindByQueryAsync(It.IsAny<SampleModel2>(), It.IsAny<string>(), It.IsAny<IList<string>?>()))
            .Callback<SampleModel2, string, IList<string>?>((_, q, f) => { query = q; fields = f; })
            .ReturnsAsync("{\"records\":[{\"$id\":{\"type\":\"__ID__\",\"value\":\"7\"},\"$revision\":{\"type\":\"__REVISION__\",\"value\":\"3\"},\"CustomUpdateKey\":{\"type\":\"SINGLE_LINE_TEXT\",\"value\":\"K0\"}}]}");

        IList<SampleModel2>? updated = null;
        mockRepo.Setup(r => r.UpdateRecordsAsync(It.IsAny<IList<SampleModel2>>()))
            .Callback<IList<SampleModel2>>(list => updated = list)
            .ReturnsAsync("{\"records\":[{\"id\":\"7\",\"revision\":\"4\"}]}");

        var service = new KintoneTypedCrudService<SampleModel2>(mockRepo.Object, Options.Create(new KintoneExecutionOptions()));

        var result = await service.SaveAsync(records);

        Assert.Equal("CustomUpdateKey in (\"K0\")", query);
        Assert.Equal(["CustomUpdateKey"], fields);
        Assert.NotNull(updated);
        Assert.Equal("7", Assert.Single(updated).RecordId);
        Assert.Single(result.Succeeded);
        mockRepo.Verify(r => r.CreateRecordsAsync(It.IsAny<IList<SampleModel2>>()), Times.Never);
    }

    /// <summary>
    /// 更新キーを持つレコードと持たないレコードを混ぜて保存した場合、更新キーを持たず RecordId を持つレコードは
    /// 新規作成ではなく RecordId で更新されることを検証します。
    /// </summary>
    [Fact]
    public async Task SaveAsyncWhenMixedRecordWithOnlyRecordIdIsUpdated() {
        var keyed = new KeyedSampleModel { UpdateKey = "K0", FieldA = "A", RecordId = null, Revision = -1 };
        var idOnly = new KeyedSampleModel { UpdateKey = string.Empty, FieldA = "B", RecordId = "50", Revision = 3 };
        var newRecord = new KeyedSampleModel { UpdateKey = string.Empty, FieldA = "C", RecordId = null, Revision = -1 };

        var (service, mockRepo, _) = CreateServiceReturningAllAsExisting();

        IList<KeyedSampleModel>? updated = null;
        mockRepo.Setup(r => r.UpdateRecordsAsync(It.IsAny<IList<KeyedSampleModel>>()))
            .Callback<IList<KeyedSampleModel>>(list => updated = list)
            .ReturnsAsync((IList<KeyedSampleModel> list) =>
                $"{{\"records\":[{string.Join(",", list.Select(m => $"{{\"id\":\"{m.RecordId}\",\"revision\":\"9\"}}"))}]}}");

        IList<KeyedSampleModel>? created = null;
        mockRepo.Setup(r => r.CreateRecordsAsync(It.IsAny<IList<KeyedSampleModel>>()))
            .Callback<IList<KeyedSampleModel>>(list => created = list)
            .ReturnsAsync("{\"ids\":[\"100\"],\"revisions\":[\"1\"]}");

        var result = await service.SaveAsync([keyed, idOnly, newRecord]);

        Assert.NotNull(updated);
        Assert.Equal(["0", "50"], updated.Select(m => m.RecordId));
        Assert.NotNull(created);
        Assert.Same(newRecord, Assert.Single(created));
        Assert.Equal(3, result.Succeeded.Count);
        Assert.Empty(result.Failed);
    }
    #endregion

    #region <<Private method(s)>>
    /// <summary>
    /// 問い合わせた更新キーの値すべてを既存レコードとして返すリポジトリのモックを持つサービスを作成します。
    /// 既存レコードの RecordId は、更新キー "K{n}" の n とします。
    /// </summary>
    /// <returns>サービス、リポジトリのモック、問い合わせられた更新キーの値のリスト</returns>
    private static (KintoneTypedCrudService<KeyedSampleModel> service, Mock<IKintoneRepository> mockRepo, List<string> queriedValues) CreateServiceReturningAllAsExisting() {
        var queriedValues = new List<string>();
        var mockRepo = new Mock<IKintoneRepository>();

        mockRepo.Setup(r => r.FindByQueryAsync(It.IsAny<KeyedSampleModel>(), It.IsAny<string>(), It.IsAny<IList<string>?>()))
            .ReturnsAsync((KeyedSampleModel _, string q, IList<string>? _) => {
                // 'UpdateKey in ("K0", "K1", ...)' から値を取り出す
                var start = q.IndexOf('(', StringComparison.Ordinal) + 1;
                var end = q.LastIndexOf(')');
                var values = q[start..end].Split(", ").Select(v => v.Trim('"')).ToList();
                queriedValues.AddRange(values);

                var records = values.Select(v =>
                    $"{{\"$id\":{{\"type\":\"__ID__\",\"value\":\"{v.Substring(1)}\"}},\"$revision\":{{\"type\":\"__REVISION__\",\"value\":\"1\"}},\"UpdateKey\":{{\"type\":\"SINGLE_LINE_TEXT\",\"value\":\"{v}\"}}}}");
                return $"{{\"records\":[{string.Join(",", records)}]}}";
            });

        mockRepo.Setup(r => r.UpdateRecordsAsync(It.IsAny<IList<KeyedSampleModel>>()))
            .ReturnsAsync((IList<KeyedSampleModel> list) =>
                $"{{\"records\":[{string.Join(",", list.Select(m => $"{{\"id\":\"{m.RecordId}\",\"revision\":\"2\"}}"))}]}}");

        mockRepo.Setup(r => r.CreateRecordsAsync(It.IsAny<IList<KeyedSampleModel>>()))
            .ReturnsAsync((IList<KeyedSampleModel> list) =>
                $"{{\"ids\":[{string.Join(",", list.Select((_, i) => $"\"{i + 1000}\""))}],\"revisions\":[{string.Join(",", list.Select(_ => "\"1\""))}]}}");

        var service = new KintoneTypedCrudService<KeyedSampleModel>(mockRepo.Object, Options.Create(new KintoneExecutionOptions()));
        return (service, mockRepo, queriedValues);
    }

    /// <summary>
    /// RecordId と更新キーの組から、レコード取得 API のレスポンス JSON を作成します。
    /// </summary>
    /// <param name="records">RecordId と更新キーの値の組</param>
    /// <returns>レスポンス JSON</returns>
    private static string BuildRecordsJson(IEnumerable<(string id, string key)> records) {
        var items = records.Select(r =>
            $"{{\"$id\":{{\"type\":\"__ID__\",\"value\":\"{r.id}\"}},\"$revision\":{{\"type\":\"__REVISION__\",\"value\":\"1\"}},\"UpdateKey\":{{\"type\":\"SINGLE_LINE_TEXT\",\"value\":\"{r.key}\"}}}}");
        return $"{{\"records\":[{string.Join(",", items)}]}}";
    }
    #endregion
}

/// <summary>
/// テスト用のサンプルモデルクラスです。フィールドコードを明示した更新キー UpdateKey を持ちます。
/// </summary>
internal class KeyedSampleModel : KintoneModelBase<KeyedSampleModel> {
    public override int AppId { get; init; } = 9999;
    public override KintoneAccessBase Access { get; init; } = new ApiTokenAccess("example.cybozu.com", "dummyApiToken");

    [KintoneItem(fieldCode: "UpdateKey", fieldType: KintoneFieldType.SingleLineText, isKey: true)]
    public string UpdateKey { get; set; } = string.Empty;
    [KintoneItem(fieldCode: "FieldA", fieldType: KintoneFieldType.SingleLineText)]
    public string FieldA { get; set; } = string.Empty;
}
