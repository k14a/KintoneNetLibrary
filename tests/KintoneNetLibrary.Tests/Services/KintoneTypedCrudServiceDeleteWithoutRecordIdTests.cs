using KintoneNetLibrary.Application.UseCases;
using KintoneNetLibrary.Application.UseCases.Services;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Interfaces;
using KintoneNetLibrary.Tests.Models;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Tests.Services;

/// <summary>
/// RecordId が未設定のモデルや空の Id リストで、全レコードが対象にならないことのテストクラス（#12）。
/// </summary>
public class KintoneTypedCrudServiceDeleteWithoutRecordIdTests {
    private readonly Mock<IKintoneRepository> _repository = new();
    private readonly List<string?> _deletedIds = [];
    private readonly KintoneTypedCrudService<BookModel> _service;

    /// <summary>
    /// アプリに Id が 1〜3 のレコードがある状態のリポジトリを用意します。
    /// </summary>
    public KintoneTypedCrudServiceDeleteWithoutRecordIdTests() {
        this._repository.Setup(r => r.FindAllAsync(It.IsAny<BookModel>(), It.IsAny<IList<string>?>()))
            .ReturnsAsync("""{"records":[{"$id":{"value":"1"}},{"$id":{"value":"2"}},{"$id":{"value":"3"}}]}""");
        this._repository.Setup(r => r.FindByIdAsync(It.IsAny<BookModel>(), It.IsAny<string>()))
            .ReturnsAsync((BookModel _, string id) => """{"record":{"$id":{"value":"ID"}}}""".Replace("ID", id));
        this._repository.Setup(r => r.FindByIdsAsync(It.IsAny<BookModel>(), It.IsAny<IList<string>>(), It.IsAny<IList<string>?>()))
            .ReturnsAsync((BookModel _, IList<string> ids, IList<string>? _) =>
                """{"records":[RECORDS]}""".Replace("RECORDS", string.Join(",", ids.Select(id => """{"$id":{"value":"ID"}}""".Replace("ID", id)))));
        this._repository.Setup(r => r.FindByQueryAsync(It.IsAny<BookModel>(), It.IsAny<string>(), It.IsAny<IList<string>?>()))
            .ReturnsAsync("""{"records":[{"$id":{"value":"3"}}]}""");
        this._repository.Setup(r => r.DeleteRecordsAsync(It.IsAny<IList<BookModel>>()))
            .Callback<IList<BookModel>>(models => this._deletedIds.AddRange(models.Select(m => m.RecordId)))
            .ReturnsAsync("{}");
        this._service = new KintoneTypedCrudService<BookModel>(this._repository.Object, null);
    }

    /// <summary>
    /// RecordId が未設定のモデルだけを渡した場合、何も削除せず、失敗として返すことをテストします。
    /// </summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData(null, false)]
    [InlineData("", true)]
    [InlineData("", false)]
    [InlineData(" ", true)]
    public async Task DeleteAsyncWhenNoModelHasRecordIdDeletesNothing(string? recordId, bool validateExistence) {
        var models = new List<BookModel> { new() { RecordId = recordId }, new() { RecordId = recordId } };

        var result = await this._service.DeleteAsync(models, validateExistence);

        Assert.Empty(this._deletedIds);
        Assert.Empty(result.Succeeded);
        Assert.Equal(2, result.Failed.Count);
        this._repository.Verify(r => r.FindAllAsync(It.IsAny<BookModel>(), It.IsAny<IList<string>?>()), Times.Never);
        this._repository.Verify(r => r.DeleteRecordsAsync(It.IsAny<IList<BookModel>>()), Times.Never);
    }

    /// <summary>
    /// RecordId が未設定のモデルが混ざっている場合、設定済みのモデルだけを削除し、残りを失敗として返すことをテストします。
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteAsyncWhenSomeModelsHaveNoRecordIdDeletesOnlyOthers(bool validateExistence) {
        var models = new List<BookModel> { new() { RecordId = "2" }, new() { RecordId = null } };

        var result = await this._service.DeleteAsync(models, validateExistence);

        Assert.Equal(["2"], this._deletedIds);
        Assert.Equal(["2"], result.Succeeded);
        var failure = Assert.Single(result.Failed);
        Assert.Equal(string.Empty, failure.Id);
        Assert.Equal(KintoneDeleteFailureReason.RecordNotFound, failure.Reason);
    }

    /// <summary>
    /// 空の Id リストで検索した場合、全件取得をせずに空の結果を返すことをテストします。
    /// </summary>
    [Fact]
    public async Task FindAsyncWithEmptyIdsReturnsEmpty() {
        var result = await this._service.FindAsync(ids: []);

        Assert.Empty(result);
        this._repository.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Id を指定しない（null の）場合は、従来どおり全件を取得することをテストします。
    /// </summary>
    [Fact]
    public async Task FindAsyncWithNullIdsReturnsAll() {
        Assert.Equal(3, (await this._service.FindAsync()).Count());
    }

    /// <summary>
    /// 空の Id リストと一緒にクエリを指定した場合は、従来どおりクエリで検索することをテストします。
    /// </summary>
    [Fact]
    public async Task FindAsyncWithEmptyIdsAndQueryUsesQuery() {
        Assert.Single(await this._service.FindAsync(ids: [], query: "Price > 1"));
        Assert.Single(await this._service.FindAsync(ids: [], kintoneQuery: new KintoneQuery<BookModel>().Where(x => x.Price > 1)));
    }
}
