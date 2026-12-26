using KintoneNetLibrary.Application.UseCases;
using KintoneNetLibrary.Application.UseCases.Services;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Interfaces;
using KintoneNetLibrary.Tests.Models;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Tests.Services;

/// <summary>
/// FindAsync の取得フィールドの指定と、kintone のエラーの扱いのテストクラス（#19）。
/// </summary>
public class KintoneTypedCrudServiceFindAsyncTests {
    private const string RecordsJson = """{"records":[{"$id":{"type":"__ID__","value":"1"}}]}""";
    private static readonly string[] FieldCodes = ["Title"];

    private readonly Mock<IKintoneRepository> _repository = new();
    private readonly KintoneTypedCrudService<BookModel> _service;

    /// <summary>
    /// コンストラクタ
    /// </summary>
    public KintoneTypedCrudServiceFindAsyncTests() {
        this._service = new KintoneTypedCrudService<BookModel>(this._repository.Object, null);
    }

    /// <summary>
    /// 文字列のクエリと一緒に指定した fieldCodes が、取得に使われることをテストします。
    /// </summary>
    [Fact]
    public async Task StringQueryUsesFieldCodes() {
        this._repository.Setup(r => r.FindByQueryAsync(It.IsAny<BookModel>(), "Price > 1", FieldCodes)).ReturnsAsync(RecordsJson);

        Assert.Single(await this._service.FindAsync(query: "Price > 1", fieldCodes: FieldCodes));
    }

    /// <summary>
    /// Id が 1 件の場合も、fieldCodes が取得に使われることをテストします。
    /// </summary>
    [Fact]
    public async Task SingleIdUsesFieldCodes() {
        this._repository.Setup(r => r.FindByIdsAsync(It.IsAny<BookModel>(), new[] { "1" }, FieldCodes)).ReturnsAsync(RecordsJson);

        Assert.Equal("1", Assert.Single(await this._service.FindAsync(ids: ["1"], fieldCodes: FieldCodes)).RecordId);
        this._repository.Verify(r => r.FindByIdAsync(It.IsAny<BookModel>(), It.IsAny<string>()), Times.Never);
    }

    /// <summary>
    /// fieldCodes を指定しない場合、1 件の Id は従来どおり単一取得になることをテストします。
    /// </summary>
    [Fact]
    public async Task SingleIdWithoutFieldCodesUsesSingleRecordApi() {
        this._repository.Setup(r => r.FindByIdAsync(It.IsAny<BookModel>(), "1"))
            .ReturnsAsync("""{"record":{"$id":{"type":"__ID__","value":"1"}}}""");

        Assert.Equal("1", Assert.Single(await this._service.FindAsync(ids: ["1"])).RecordId);
        Assert.Equal("1", Assert.Single(await this._service.FindAsync(ids: ["1"], fieldCodes: [])).RecordId);
    }

    /// <summary>
    /// kintone のエラーが、包み直されずにそのまま送出されることをテストします。
    /// </summary>
    [Fact]
    public async Task KintoneExceptionIsNotWrapped() {
        var expected = new KintoneException(new KintoneError { Code = "GAIA_RE01", Message = "エラー", Summary = "エラー" });
        this._repository.Setup(r => r.FindByIdAsync(It.IsAny<BookModel>(), "1")).ThrowsAsync(expected);

        var actual = await Assert.ThrowsAsync<KintoneException>(() => this._service.FindAsync(ids: ["1"]));
        Assert.Same(expected, actual);
        Assert.Equal("GAIA_RE01", actual.Error?.Code);
    }

    /// <summary>
    /// 存在しないレコードを 1 件だけ削除した場合も、例外ではなく失敗として返ることをテストします。
    /// </summary>
    [Fact]
    public async Task DeleteSingleMissingRecordReturnsFailure() {
        this._repository.Setup(r => r.FindByIdAsync(It.IsAny<BookModel>(), "9"))
            .ThrowsAsync(new KintoneException(new KintoneError { Code = "GAIA_RE01", Message = "エラー", Summary = "エラー" }));
        this._repository.Setup(r => r.FindByIdsAsync(It.IsAny<BookModel>(), It.IsAny<IList<string>>(), It.IsAny<IList<string>?>()))
            .ReturnsAsync("""{"records":[]}""");

        var result = await this._service.DeleteAsync(["9"]);
        Assert.Equal(KintoneDeleteFailureReason.RecordNotFound, Assert.Single(result.Failed).Reason);
    }
}
